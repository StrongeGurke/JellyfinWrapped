using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>What the library knows about something that was played.</summary>
public sealed record Title(
    string Name,
    string? Group,
    Guid? GroupId,
    IReadOnlyList<string> Genres,
    int? Year,
    double RuntimeSeconds,
    IReadOnlyList<Guid> Libraries);

public sealed record Credit(string Name, bool Director);

public sealed class ItemCatalog
{
    private readonly ILibraryManager _library;
    private readonly IUserManager _users;

    public ItemCatalog(ILibraryManager library, IUserManager users)
    {
        _library = library;
        _users = users;
    }

    /// <summary>Null for what does not belong into a review, such as trailers and live TV.</summary>
    public static string? KindOf(BaseItem item) => item switch
    {
        Trailer => null,
        Movie => "Movie",
        Episode => "Episode",
        Audio => item.GetBaseItemKind() == BaseItemKind.AudioBook ? null : "Audio",
        _ => item.GetBaseItemKind() is BaseItemKind.Video or BaseItemKind.MusicVideo ? "Video" : null,
    };

    public Title? Find(Guid id) => id != Guid.Empty && _library.GetItemById(id) is { } item ? Describe(item) : null;

    /// <summary>Series or movies with exactly this name. <see cref="Title.GroupId"/> is the one to show.</summary>
    public List<Title> Named(string kind, string name)
    {
        if (kind is not ("Episode" or "Movie"))
        {
            return [];
        }

        var items = _library.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [kind == "Movie" ? BaseItemKind.Movie : BaseItemKind.Series],
            Name = name,
            Recursive = true,
        });
        return items.Where(i => string.Equals(i.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase))
            .Select(i => Describe(i) with { GroupId = i.Id }).ToList();
    }

    public Play ToPlay(BaseItem item, DateTime start, int seconds, string? client, string? origin)
    {
        var title = Describe(item);
        return new Play
        {
            Start = start,
            Seconds = seconds,
            Item = item.Id,
            Kind = KindOf(item) ?? "Video",
            Name = title.Name,
            Group = title.Group,
            Genres = title.Genres.Count > 0 ? title.Genres : null,
            Year = title.Year,
            Client = client,
            Origin = origin,
        };
    }

    public bool MaySee(Guid itemId, Guid userId)
        => itemId != Guid.Empty && _users.GetUserById(userId) is { } user
            && _library.GetItemById(itemId) is { } item && item.IsVisibleStandalone(user);

    public IReadOnlyList<Credit> Credits(Guid id)
    {
        if (_library.GetItemById(id) is not { } item)
        {
            return [];
        }

        var people = _library.GetPeople(item);
        return people.Where(p => p.Type == PersonKind.Director).Take(3).Select(p => new Credit(p.Name, true))
            .Concat(people.Where(p => p.Type == PersonKind.Actor).Take(12).Select(p => new Credit(p.Name, false)))
            .ToList();
    }

    public Guid? PersonId(string name) => _library.GetPerson(name)?.Id;

    private Title Describe(BaseItem item)
    {
        var libraries = _library.GetCollectionFolders(item).Select(f => f.Id).ToList();
        var runtime = TimeSpan.FromTicks(item.RunTimeTicks ?? 0).TotalSeconds;
        switch (item)
        {
            case Episode episode:
                var series = episode.Series;
                var name = string.IsNullOrEmpty(episode.SeriesName) ? series?.Name : episode.SeriesName;
                return new Title(item.Name ?? string.Empty, name, series?.Id, series?.Genres ?? item.Genres ?? [], series?.ProductionYear ?? item.ProductionYear, runtime, libraries);
            case Audio audio:
                var artist = audio.AlbumArtists?.FirstOrDefault() ?? audio.Artists?.FirstOrDefault();
                return new Title(item.Name ?? string.Empty, artist, audio.AlbumEntity?.Id, item.Genres ?? [], item.ProductionYear, runtime, libraries);
            default:
                return new Title(item.Name ?? string.Empty, null, null, item.Genres ?? [], item.ProductionYear, runtime, libraries);
        }
    }
}
