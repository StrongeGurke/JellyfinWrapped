using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>A play in the time zone of the reader, with what the library knows about it.</summary>
/// <param name="Key">The same for every play of a film, series, artist or video.</param>
/// <param name="ItemKey">The same for every play of a film, episode or song.</param>
public sealed record Watched(
    DateTime Local,
    int Seconds,
    string Kind,
    string Key,
    string ItemKey,
    string Name,
    string? Group,
    Guid? Image,
    IReadOnlyList<string> Genres,
    int? Year,
    string? Client,
    bool Estimated)
{
    public string Title => Kind == "Episode" || Kind == "Audio" ? Group ?? Name : Name;
}

public sealed record Ranked(string Key, string Title, string? Subtitle, Guid? Id, int? Year, long Seconds, int Count);

public sealed record Share(string Name, long Seconds, double Part);

public sealed record DayFact(DateOnly Date, long Seconds, string? Title, Guid? Id, int Count);

public sealed record Streak(int Days, DateOnly Start, DateOnly End);

/// <param name="At">Local time of the reader, as yyyy-MM-ddTHH:mm.</param>
public sealed record Moment(string Title, string? Episode, Guid? Id, string At);

public sealed record Person(string Name, Guid? Id, long Seconds, int Titles, bool Director);

public sealed record Trend(string Label, long Seconds, double Change);

public sealed record Comparison(int Rank, int Of, long Average);

public sealed record Badge(string Id, string Emoji, string Title, string Text);

public sealed class Stats
{
    public required string Period { get; init; }

    public required string Kind { get; init; }

    public required string Label { get; init; }

    public DateOnly? Start { get; init; }

    public DateOnly? End { get; init; }

    public long Seconds { get; set; }

    public long SeriesSeconds { get; set; }

    public long MovieSeconds { get; set; }

    public long MusicSeconds { get; set; }

    public long VideoSeconds { get; set; }

    public int Movies { get; set; }

    public int Episodes { get; set; }

    public int Series { get; set; }

    public int Songs { get; set; }

    public int ActiveDays { get; set; }

    /// <summary>A part comes from the last-played dates of Jellyfin and is not measured.</summary>
    public bool Estimated { get; set; }

    public List<Ranked> TopSeries { get; set; } = [];

    public List<Ranked> TopMovies { get; set; } = [];

    public List<Ranked> TopArtists { get; set; } = [];

    public List<Ranked> TopSongs { get; set; } = [];

    public List<Ranked> Rewatched { get; set; } = [];

    public List<Share> Genres { get; set; } = [];

    public List<Share> Decades { get; set; } = [];

    public List<Share> Clients { get; set; } = [];

    public List<Person> Actors { get; set; } = [];

    public List<Person> Directors { get; set; } = [];

    public long[] Hours { get; set; } = new long[24];

    /// <summary>Monday first.</summary>
    public long[] Weekdays { get; set; } = new long[7];

    public long[] Months { get; set; } = new long[12];

    public SortedDictionary<string, long> Days { get; set; } = [];

    public DayFact? BusiestDay { get; set; }

    /// <summary>Most episodes of one series on one day.</summary>
    public DayFact? Binge { get; set; }

    public Streak? LongestStreak { get; set; }

    public Moment? First { get; set; }

    public Moment? Last { get; set; }

    public Ranked? Oldest { get; set; }

    public Ranked? Newest { get; set; }

    public Trend? Previous { get; set; }

    public Comparison? Comparison { get; set; }

    public Badge? Persona { get; set; }

    public List<Badge> Badges { get; set; } = [];

    /// <summary>Films and series by time, to look up who made them.</summary>
    [JsonIgnore]
    public List<Ranked> TitlesForPeople { get; set; } = [];
}
