using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

public sealed record SlideInfo(string Id, string Name);

/// <summary>Everything that can be chosen. The web client draws these, so both lists must match.</summary>
public static partial class Choices
{
    public static readonly string[] Themes =
        ["aurora", "midnight", "jellyfin", "neon", "sunset", "ocean", "forest", "cinema", "candy", "retro", "amoled", "mono", "daylight", "paper"];

    public static readonly string[] Effects = ["mesh", "posters", "stars", "bubbles", "rays", "grid", "none"];

    public static readonly string[] Fonts = ["modern", "rounded", "serif", "condensed", "mono"];

    public static readonly string[] Transitions = ["slide", "fade", "zoom", "flip", "none"];

    public static readonly string[] ListStyles = ["podium", "list", "wall"];

    public static readonly string[] Units = ["hours", "minutes", "days"];

    public static readonly int[] TopCounts = [3, 5, 10];

    public static readonly SlideInfo[] Slides =
    [
        new("intro", "Welcome"),
        new("total", "Total time"),
        new("trend", "Compared with last time"),
        new("mix", "Series, movies, music"),
        new("quiz", "Quiz: your number one"),
        new("series", "Top series"),
        new("movies", "Top movies"),
        new("genres", "Favorite genres"),
        new("clock", "Time of day"),
        new("calendar", "Calendar"),
        new("records", "Records"),
        new("journey", "First and last"),
        new("people", "Actors and directors"),
        new("decades", "Decades"),
        new("rewatched", "Seen again"),
        new("music", "Music"),
        new("apps", "Apps"),
        new("community", "Among the others"),
        new("badges", "Achievements"),
        new("persona", "Your type"),
        new("ai", "Slides by your AI"),
        new("custom", "Slides of this server"),
        new("summary", "Summary"),
    ];

    public static string Pick(string[] allowed, string? wanted, string? fallback)
        => wanted is not null && allowed.Contains(wanted) ? wanted : fallback is not null && allowed.Contains(fallback) ? fallback : allowed[0];

    public static string? OrNull(string[] allowed, string? wanted) => wanted is not null && allowed.Contains(wanted) ? wanted : null;

    public static string? Color(string? value) => value is not null && Hex().IsMatch(value) ? value.ToLowerInvariant() : null;

    /// <summary>Known slides, each once. Null if nothing valid is left.</summary>
    public static List<string>? SlideList(IEnumerable<string>? wanted)
    {
        var known = Slides.Select(s => s.Id).ToHashSet();
        var list = wanted?.Select(s => s.Trim()).Where(known.Contains).Distinct().ToList();
        return list is { Count: > 0 } ? list : null;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex Hex();
}
