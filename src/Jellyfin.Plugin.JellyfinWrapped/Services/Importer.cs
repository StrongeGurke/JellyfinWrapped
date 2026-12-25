using System.Globalization;
using System.Text.RegularExpressions;
using Jellyfin.Data.Enums;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

public sealed record ImportResult(int PlaybackReporting, int Library);

/// <summary>Brings in what was watched before this plugin was there. Running it again adds nothing twice.</summary>
public sealed partial class Importer
{
    /// <summary>More than this on one day was marked as watched, not watched.</summary>
    private const double MostHoursPerDay = 16;
    private const int LongestSeconds = 12 * 3600;
    private static readonly TimeSpan Same = TimeSpan.FromMinutes(5);

    private readonly string _database;
    private readonly PlayStore _plays;
    private readonly Store _store;
    private readonly ItemCatalog _catalog;
    private readonly UserDirectory _directory;
    private readonly IUserManager _users;
    private readonly ILibraryManager _library;
    private readonly IUserDataManager _userData;
    private readonly ILogger<Importer> _logger;
    private readonly object _lock = new();

    public Importer(
        IApplicationPaths paths,
        PlayStore plays,
        Store store,
        ItemCatalog catalog,
        UserDirectory directory,
        IUserManager users,
        ILibraryManager library,
        IUserDataManager userData,
        ILogger<Importer> logger)
    {
        _database = Path.Combine(paths.DataPath, "playback_reporting.db");
        _plays = plays;
        _store = store;
        _catalog = catalog;
        _directory = directory;
        _users = users;
        _library = library;
        _userData = userData;
        _logger = logger;
    }

    public bool PlaybackReportingFound => File.Exists(_database);

    /// <param name="again">Also reads the library of users for whom that was done before.</param>
    public ImportResult Run(bool again)
    {
        var config = Plugin.Instance!.Configuration;
        lock (_lock)
        {
            var reporting = config.ImportPlaybackReporting && PlaybackReportingFound ? ImportReporting() : 0;
            var library = config.ImportLibraryHistory ? ImportLibrary(again) : 0;
            _store.Write(s => s.LastImport = DateTime.UtcNow);
            if (reporting + library > 0)
            {
                _logger.LogInformation("JellyfinWrapped imported {Reporting} plays from Playback Reporting and {Library} from the library", reporting, library);
            }

            return new ImportResult(reporting, library);
        }
    }

    /// <summary>Reads the database of the Playback Reporting plugin. Its times are local ones.</summary>
    internal static List<(Guid User, Play Play)> ReadReporting(string path, TimeZoneInfo zone)
    {
        var result = new List<(Guid, Play)>();
        var source = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
        using var connection = new SqliteConnection(source.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DateCreated, UserId, ItemId, ItemType, ItemName, ClientName, PlayDuration FROM PlaybackActivity";
        using var reader = command.ExecuteReader();
        string Text(int column) => reader.IsDBNull(column) ? string.Empty : Convert.ToString(reader.GetValue(column), CultureInfo.InvariantCulture) ?? string.Empty;
        while (reader.Read())
        {
            if (!DateTime.TryParse(Text(0), CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
                || !Guid.TryParse(Text(1), out var user) || !Guid.TryParse(Text(2), out var item)
                || !int.TryParse(Text(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                || Text(3) is not ("Movie" or "Episode" or "Audio" or "Video" or "MusicVideo") || seconds <= 0)
            {
                continue;
            }

            local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            if (zone.IsInvalidTime(local))
            {
                local = local.AddHours(1);
            }

            var kind = Text(3) == "MusicVideo" ? "Video" : Text(3);
            var (group, name) = SplitName(kind, Text(4));
            result.Add((user, new Play
            {
                Start = TimeZoneInfo.ConvertTimeToUtc(local, zone),
                Seconds = Math.Min(seconds, LongestSeconds),
                Item = item,
                Kind = kind,
                Name = name,
                Group = group,
                Client = Text(5),
                Origin = "p",
            }));
        }

        return result;
    }

    /// <summary>"Dark - s01e02 - Lies" is an episode, "Artist - Song (Album)" a song.</summary>
    internal static (string? Group, string Name) SplitName(string kind, string text)
    {
        if (kind == "Episode" && EpisodeName().Match(text) is { Success: true } episode)
        {
            return (episode.Groups[1].Value, episode.Groups[2].Value);
        }

        if (kind == "Audio" && text.Split(" - ", 2) is { Length: 2 } parts)
        {
            return (parts[0], AlbumSuffix().Replace(parts[1], string.Empty));
        }

        return (null, text);
    }

    /// <summary>What is new: not yet there, and not from before the user deleted the history.</summary>
    internal static List<Play> Missing(IEnumerable<Play> existing, IEnumerable<Play> candidates, DateTime? from)
    {
        var known = existing.ToLookup(p => p.Item);
        return candidates.Where(c => (from is null || c.Start >= from) && !known[c.Item].Any(k => Overlap(k, c))).ToList();
    }

    /// <summary>Drops days on which somebody marked whole series as watched.</summary>
    internal static List<Play> WithoutBulk(IEnumerable<Play> plays)
        => plays.GroupBy(p => p.Start.Date).Where(d => d.Sum(p => (double)p.Seconds) <= MostHoursPerDay * 3600).SelectMany(d => d).ToList();

    private static bool Overlap(Play a, Play b)
        => a.Start < b.Start.AddSeconds(b.Seconds) + Same && b.Start < a.Start.AddSeconds(a.Seconds) + Same;

    private int ImportReporting()
    {
        List<(Guid User, Play Play)> rows;
        try
        {
            rows = ReadReporting(_database, TimeZoneInfo.Local);
        }
        catch (SqliteException ex)
        {
            _logger.LogWarning("JellyfinWrapped could not read the Playback Reporting database: {Message}", ex.Message);
            return 0;
        }

        var users = _directory.All().Select(u => u.Id).ToHashSet();
        var count = 0;
        foreach (var group in rows.GroupBy(r => r.User).Where(g => users.Contains(g.Key)))
        {
            var state = _store.Read(s => s.Peek(group.Key));
            if (!state.Preferences.Record)
            {
                continue;
            }

            var missing = Missing(_plays.Load(group.Key), group.Select(r => r.Play), state.HistoryFrom).Select(Enrich).ToList();
            _plays.Append(group.Key, missing);
            count += missing.Count;
        }

        return count;
    }

    /// <summary>Adds genres and year while the title is still in the library.</summary>
    private Play Enrich(Play play)
        => _catalog.Find(play.Item) is not { } title ? play : play with
        {
            Name = title.Name.Length > 0 ? title.Name : play.Name,
            Group = title.Group ?? play.Group,
            Genres = title.Genres.Count > 0 ? title.Genres : null,
            Year = title.Year,
        };

    /// <summary>Jellyfin itself remembers only the last time something was watched. Better than nothing for the time before.</summary>
    private int ImportLibrary(bool again)
    {
        var count = 0;
        foreach (var known in _directory.All())
        {
            var state = _store.Read(s => s.Peek(known.Id));
            if ((state.LibraryImported && !again) || !state.Preferences.Record || _users.GetUserById(known.Id) is not { } user)
            {
                continue;
            }

            var existing = _plays.Load(known.Id);
            var until = existing.Where(p => p.Origin != "h").Select(p => p.Start).DefaultIfEmpty(DateTime.UtcNow).Min();
            var items = _library.GetItemList(new InternalItemsQuery(user)
            {
                IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Episode],
                IsPlayed = true,
                Recursive = true,
            });
            var candidates = new List<Play>();
            foreach (var item in items)
            {
                if (_userData.GetUserData(user, item)?.LastPlayedDate is { } last && item.RunTimeTicks is > 0)
                {
                    var end = DateTime.SpecifyKind(last, DateTimeKind.Utc);
                    var seconds = (int)Math.Min(TimeSpan.FromTicks(item.RunTimeTicks.Value).TotalSeconds, LongestSeconds);
                    if (end < until)
                    {
                        candidates.Add(_catalog.ToPlay(item, end.AddSeconds(-seconds), seconds, null, "h"));
                    }
                }
            }

            var missing = Missing(existing, WithoutBulk(candidates), state.HistoryFrom);
            _plays.Append(known.Id, missing);
            _store.Write(s => s.For(known.Id).LibraryImported = true);
            count += missing.Count;
        }

        return count;
    }

    [GeneratedRegex(@"^(.+?) - s\d+e\d+(?:-e?\d+)? - (.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex EpisodeName();

    [GeneratedRegex(@"\s*\([^()]*\)$")]
    private static partial Regex AlbumSuffix();
}
