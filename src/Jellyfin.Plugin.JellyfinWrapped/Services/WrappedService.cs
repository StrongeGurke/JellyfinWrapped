using System.Collections.Concurrent;
using System.Globalization;
using Jellyfin.Plugin.JellyfinWrapped.Configuration;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>Puts together the review of one user or of the whole server.</summary>
public sealed class WrappedService
{
    /// <summary>With fewer people, numbers about "the others" would tell what one person watches.</summary>
    internal const int FewestPeople = 3;
    private const int TitlesForPeople = 60;
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    private readonly PlayStore _plays;
    private readonly Store _store;
    private readonly ItemCatalog _catalog;
    private readonly UserDirectory _users;
    private readonly ConcurrentDictionary<string, (DateTime Until, object Value)> _cache = new();

    public WrappedService(PlayStore plays, Store store, ItemCatalog catalog, UserDirectory users)
    {
        _plays = plays;
        _store = store;
        _catalog = catalog;
        _users = users;
        _plays.Changed += Forget;
        if (Plugin.Instance is { } plugin)
        {
            plugin.ConfigurationChanged += (_, _) => _cache.Clear();
        }
    }

    private static PluginConfiguration Config => Plugin.Instance!.Configuration;

    public static TimeZoneInfo Zone(string? id)
        => !string.IsNullOrEmpty(id) && id.Length < 64 && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Local;

    public static DateOnly Today(TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));

    /// <summary>Drops what was calculated for a user, because something new was played.</summary>
    public void Forget(Guid user)
    {
        foreach (var key in _cache.Keys.Where(k => k.StartsWith(user.ToString("N"), StringComparison.Ordinal)))
        {
            _cache.TryRemove(key, out _);
        }
    }

    /// <summary>For changes that also concern what others see.</summary>
    public void ForgetAll() => _cache.Clear();

    public bool Excluded(Guid user) => Ids(Config.ExcludedUsers).Contains(user);

    public List<PeriodInfo> Periods(Guid user, TimeZoneInfo zone)
    {
        var days = Cached($"{user:N}|days|{zone.Id}", () => Watch(user, zone).Select(w => DateOnly.FromDateTime(w.Local)).ToHashSet());
        return Calendar.List(days, Config, Today(zone));
    }

    public Stats Personal(Guid user, Period period, TimeZoneInfo zone) => Cached($"{user:N}|stats|{period.Key}|{zone.Id}", () =>
    {
        var stats = StatsBuilder.Build(Watch(user, zone), period, Today(zone));
        AddPeople(stats);
        if (Config.Comparison && _store.Read(s => s.Peek(user).Preferences.Participate))
        {
            stats.Comparison = Compare(user, Totals(period, zone));
        }

        return stats;
    });

    /// <summary>Everybody together. Null while too few take part.</summary>
    public Stats? Server(Guid reader, Period period, TimeZoneInfo zone)
    {
        var members = Totals(period, zone).Keys.ToList();
        if (members.Count < FewestPeople)
        {
            return null;
        }

        return Cached($"{reader:N}|server|{period.Key}|{zone.Id}", () =>
        {
            var visible = new Dictionary<Guid, bool>();
            // Nobody learns about titles they have no access to.
            bool MaySee(Watched play)
            {
                if (play.Image is not { } id)
                {
                    return false;
                }

                if (!visible.TryGetValue(id, out var may))
                {
                    visible[id] = may = _catalog.MaySee(id, reader);
                }

                return may;
            }

            var stats = StatsBuilder.Build(members.SelectMany(m => Watch(m, zone)).Where(MaySee).ToList(), period, Today(zone));
            AddPeople(stats);
            // These describe a person and make no sense, or say too much, about a group.
            stats.Persona = null;
            stats.Badges = [];
            stats.Binge = null;
            stats.LongestStreak = null;
            stats.First = stats.Last = null;
            stats.Rewatched = [];
            stats.Clients = [];
            return stats;
        });
    }

    internal static Comparison? Compare(Guid user, IReadOnlyDictionary<Guid, long> totals)
        => totals.Count < FewestPeople || !totals.TryGetValue(user, out var own)
            ? null
            : new Comparison(totals.Values.Count(v => v > own) + 1, totals.Count, (long)totals.Values.Average());

    internal static HashSet<Guid> Ids(string? list)
        => (list ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Guid.TryParse(s, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).ToHashSet();

    /// <summary>The name decides, not the id: files that were replaced get a new id.</summary>
    internal static string KeyOf(string kind, string name, string? group, int? year) => kind switch
    {
        "Episode" => "series:" + Plain(group ?? name),
        "Audio" => "artist:" + Plain(group ?? name),
        "Movie" => "movie:" + Plain(name) + ":" + (year?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
        _ => "video:" + Plain(name),
    };

    /// <summary>
    /// Finds a title again whose file got a new id, for example because it was moved. Null if several titles have that name,
    /// because a wrong picture is worse than none.
    /// </summary>
    internal static Title? Pick(IReadOnlyList<Title> sameName, int? year)
    {
        var possible = sameName.Where(t => year is null || t.Year is null || t.Year == year).ToList();
        return possible.Select(t => t.Year).Distinct().Count() == 1 ? possible[0] : null;
    }

    /// <summary>The year of a movie can become known or get lost with its file. It stays hidden either way.</summary>
    internal static bool IsHidden(IReadOnlySet<string> hidden, string key)
    {
        if (hidden.Contains(key))
        {
            return true;
        }

        if (!key.StartsWith("movie:", StringComparison.Ordinal))
        {
            return false;
        }

        var name = key[..(key.LastIndexOf(':') + 1)];
        return hidden.Contains(name) || (key == name && hidden.Any(h => h.StartsWith("movie:", StringComparison.Ordinal) && h[..(h.LastIndexOf(':') + 1)] == name));
    }

    private static string Plain(string text) => text.Trim().ToLowerInvariant();

    /// <summary>How long everybody who takes part watched in that time.</summary>
    private Dictionary<Guid, long> Totals(Period period, TimeZoneInfo zone) => Cached($"totals|{period.Key}|{zone.Id}", () =>
    {
        var result = new Dictionary<Guid, long>();
        foreach (var user in _users.All().Select(u => u.Id).Where(id => !Excluded(id) && _store.Read(s => s.Peek(id).Preferences.Participate)))
        {
            var seconds = Watch(user, zone).Where(w => period.Contains(w.Local)).Sum(w => (long)w.Seconds);
            if (seconds > 0)
            {
                result[user] = seconds;
            }
        }

        return result;
    });

    private List<Watched> Watch(Guid user, TimeZoneInfo zone) => Cached($"{user:N}|plays|{zone.Id}", () =>
    {
        var config = Config;
        var state = _store.Read(s => s.Peek(user));
        var hidden = state.Preferences.Hidden.Select(h => h.Key).ToHashSet();
        var libraries = Ids(config.ExcludedLibraries);
        var genres = config.ExcludedGenres.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var plays = _plays.Load(user);
        var titles = plays.Select(p => p.Item).Distinct().ToDictionary(id => id, _catalog.Find);
        // A file that was replaced or deleted has lost its entry, but other episodes of the series still know about it.
        var relatives = new Dictionary<string, (Title Title, Guid Image)>();
        foreach (var play in plays)
        {
            if (titles[play.Item] is { } found)
            {
                relatives[KeyOf(play.Kind, found.Name, found.Group, found.Year)] = (found, found.GroupId ?? play.Item);
            }
        }

        var result = new List<Watched>();
        foreach (var play in plays)
        {
            var shortest = play.Kind == "Audio" ? Math.Min(30, config.MinimumSeconds) : config.MinimumSeconds;
            if (play.Seconds < shortest || (play.Kind == "Audio" && !config.IncludeMusic) || (state.HistoryFrom is { } from && play.Start < from))
            {
                continue;
            }

            var title = titles[play.Item];
            Guid? image = title is null ? null : title.GroupId ?? play.Item;
            var name = string.IsNullOrEmpty(title?.Name) ? play.Name : title.Name;
            var group = title?.Group ?? play.Group;
            if (title is null && relatives.TryGetValue(KeyOf(play.Kind, name, group, play.Year), out var relative))
            {
                (title, image) = relative;
            }
            else if (title is null && (play.Kind == "Episode" ? group : name) is { Length: > 0 } wanted)
            {
                title = Pick(Cached($"named|{play.Kind}|{Plain(wanted)}", () => _catalog.Named(play.Kind, wanted.Trim())), play.Kind == "Movie" ? play.Year : null);
                image = title?.GroupId;
            }

            var key = KeyOf(play.Kind, name, group, title?.Year ?? play.Year);
            if (IsHidden(hidden, key))
            {
                continue;
            }

            var known = title?.Genres is { Count: > 0 } now ? now : play.Genres ?? [];
            if ((title is not null && title.Libraries.Any(libraries.Contains)) || known.Any(genres.Contains))
            {
                continue;
            }

            result.Add(new Watched(
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(play.Start, DateTimeKind.Utc), zone),
                play.Seconds,
                play.Kind,
                key,
                play.Kind is "Episode" or "Audio" ? key + "|" + Plain(name) : key,
                name,
                group,
                image,
                known,
                title?.Year ?? play.Year,
                play.Client,
                play.Origin == "h"));
        }

        return result;
    });

    private void AddPeople(Stats stats)
    {
        var totals = new Dictionary<(string Name, bool Director), (long Seconds, int Titles)>();
        foreach (var title in stats.TitlesForPeople.Where(t => t.Id is not null).Take(TitlesForPeople))
        {
            foreach (var credit in _catalog.Credits(title.Id!.Value).DistinctBy(c => (c.Name, c.Director)))
            {
                var sum = totals.GetValueOrDefault((credit.Name, credit.Director));
                totals[(credit.Name, credit.Director)] = (sum.Seconds + title.Seconds, sum.Titles + 1);
            }
        }

        List<Person> Top(bool directors) => totals.Where(t => t.Key.Director == directors)
            .OrderByDescending(t => t.Value.Titles).ThenByDescending(t => t.Value.Seconds).Take(6)
            .Select(t => new Person(t.Key.Name, _catalog.PersonId(t.Key.Name), t.Value.Seconds, t.Value.Titles, directors)).ToList();
        stats.Actors = Top(false);
        stats.Directors = Top(true);
    }

    private T Cached<T>(string key, Func<T> make)
        where T : class
    {
        if (_cache.TryGetValue(key, out var hit) && hit.Until > DateTime.UtcNow)
        {
            return (T)hit.Value;
        }

        foreach (var old in _cache.Where(c => c.Value.Until <= DateTime.UtcNow).ToList())
        {
            _cache.TryRemove(old.Key, out _);
        }

        var value = make();
        _cache[key] = (DateTime.UtcNow + Fresh, value);
        return value;
    }
}
