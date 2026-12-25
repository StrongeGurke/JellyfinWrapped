using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>One stretch of watching or listening. Short names keep the files small.</summary>
public sealed record Play
{
    /// <summary>When it started, in UTC.</summary>
    [JsonPropertyName("t")]
    public DateTime Start { get; init; }

    [JsonPropertyName("s")]
    public int Seconds { get; init; }

    [JsonPropertyName("i")]
    public Guid Item { get; init; }

    /// <summary>Movie, Episode, Audio or Video.</summary>
    [JsonPropertyName("k")]
    public string Kind { get; init; } = string.Empty;

    [JsonPropertyName("n")]
    public string Name { get; init; } = string.Empty;

    /// <summary>The series of an episode, the artist of a song.</summary>
    [JsonPropertyName("g")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Group { get; init; }

    [JsonPropertyName("c")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Client { get; init; }

    /// <summary>Kept so that a title still counts after it was deleted.</summary>
    [JsonPropertyName("e")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Genres { get; init; }

    [JsonPropertyName("y")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Year { get; init; }

    /// <summary>Where it comes from: null recorded, "p" Playback Reporting, "h" the history of Jellyfin.</summary>
    [JsonPropertyName("o")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Origin { get; init; }
}

/// <summary>What one user chose. Null means the default of the server.</summary>
public sealed class Preferences
{
    public string? Theme { get; set; }

    public string? Accent { get; set; }

    public string? Accent2 { get; set; }

    public string? Background { get; set; }

    public string? Effect { get; set; }

    public string? Font { get; set; }

    public string? Transition { get; set; }

    public string? ListStyle { get; set; }

    public string? Unit { get; set; }

    public int? TopCount { get; set; }

    public bool? Autoplay { get; set; }

    public int? SlideSeconds { get; set; }

    public List<string>? Slides { get; set; }

    /// <summary>Titles this user does not want to see in the own Wrapped.</summary>
    public List<HiddenTitle> Hidden { get; set; } = [];

    /// <summary>Counts for the comparison and the Wrapped of the server.</summary>
    public bool Participate { get; set; } = true;

    public bool Record { get; set; } = true;

    public bool UseAi { get; set; } = true;
}

public sealed record HiddenTitle(string Key, string Title);

public sealed class UserState
{
    public Preferences Preferences { get; set; } = new();

    /// <summary>Everything before this moment was deleted by the user and is not imported again.</summary>
    public DateTime? HistoryFrom { get; set; }

    public bool LibraryImported { get; set; }

    /// <summary>Periods whose announcement was answered.</summary>
    public List<string> Seen { get; set; } = [];

    /// <summary>What an AI wrote, by period.</summary>
    public Dictionary<string, AiDesign> Designs { get; set; } = [];

    public DateOnly AiDay { get; set; }

    public int AiCount { get; set; }
}

public sealed class State
{
    public Dictionary<string, UserState> Users { get; set; } = [];

    public DateTime? LastImport { get; set; }

    public UserState For(Guid userId)
    {
        var key = userId.ToString("N");
        if (!Users.TryGetValue(key, out var user))
        {
            Users[key] = user = new UserState();
        }

        return user;
    }

    /// <summary>For reading: does not add an entry.</summary>
    public UserState Peek(Guid userId) => Users.GetValueOrDefault(userId.ToString("N")) ?? new UserState();
}

public sealed class AiDesign
{
    public DateTime Created { get; set; }

    public string? Source { get; set; }

    public AiPersona? Persona { get; set; }

    public Dictionary<string, string> Headlines { get; set; } = [];

    public List<AiSlide> Slides { get; set; } = [];

    public List<string> Order { get; set; } = [];

    public AiTheme? Theme { get; set; }

    public string? Closing { get; set; }
}

public sealed record AiPersona(string Emoji, string Title, string Text);

public sealed record AiSlide(string Emoji, string Title, string Text);

public sealed record AiTheme(string Name, string Accent, string Accent2, string Background, string Text, string? Effect, string? Font);
