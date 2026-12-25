using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.JellyfinWrapped.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /* Data */

    public bool RecordPlayback { get; set; } = true;

    public bool ImportPlaybackReporting { get; set; } = true;

    public bool ImportLibraryHistory { get; set; } = true;

    /// <summary>Shorter plays do not count. Songs count from half a minute on.</summary>
    public int MinimumSeconds { get; set; } = 60;

    public bool IncludeMusic { get; set; } = true;

    /// <summary>Library ids, separated by commas.</summary>
    public string ExcludedLibraries { get; set; } = string.Empty;

    /// <summary>Genre names, separated by commas.</summary>
    public string ExcludedGenres { get; set; } = string.Empty;

    /// <summary>User ids, separated by commas. They get no Wrapped and are not counted.</summary>
    public string ExcludedUsers { get; set; } = string.Empty;

    /* Availability */

    /// <summary>The name shown to users.</summary>
    public string Title { get; set; } = "Wrapped";

    /// <summary>From this day on (MM-DD) the current year is open. Earlier years always are.</summary>
    public string OpenFrom { get; set; } = "12-01";

    public bool Announce { get; set; } = true;

    /// <summary>For how many days after opening a new Wrapped is announced, at most until the end of the year.</summary>
    public int AnnounceDays { get; set; } = 31;

    public bool AllowMonthly { get; set; } = true;

    public bool AllowAllTime { get; set; } = true;

    /// <summary>everyone, admins or off.</summary>
    public string ServerWrapped { get; set; } = "everyone";

    /// <summary>Lets users see their rank among the others, without names.</summary>
    public bool Comparison { get; set; } = true;

    public bool ShowButton { get; set; } = true;

    public bool InjectScript { get; set; } = true;

    /* Look: the defaults of every user */

    public string Theme { get; set; } = "aurora";

    public string Effect { get; set; } = "mesh";

    public string Font { get; set; } = "modern";

    public string Transition { get; set; } = "slide";

    public string ListStyle { get; set; } = "podium";

    public string Unit { get; set; } = "hours";

    public int TopCount { get; set; } = 5;

    public bool Autoplay { get; set; } = true;

    public int SlideSeconds { get; set; } = 9;

    /// <summary>Slide ids in order, separated by commas. Empty shows all.</summary>
    public string Slides { get; set; } = string.Empty;

    /// <summary>One "emoji | title | text" per line.</summary>
    public string CustomSlides { get; set; } = string.Empty;

    public bool AllowUserLook { get; set; } = true;

    public bool AllowUserSlides { get; set; } = true;

    /* AI, all optional */

    /// <summary>Empty (off), anthropic, openai, gemini, openrouter or custom.</summary>
    public string AiProvider { get; set; } = string.Empty;

    /// <summary>Only for the custom provider: an address that speaks the OpenAI chat format, for example Ollama.</summary>
    public string AiUrl { get; set; } = string.Empty;

    public string AiKey { get; set; } = string.Empty;

    public string AiModel { get; set; } = string.Empty;

    /// <summary>How often each user may use the key of the server per day.</summary>
    public int AiDailyLimit { get; set; } = 5;

    public bool AiAllowPaste { get; set; } = true;

    public bool AiAllowOwnKey { get; set; } = true;

    /// <summary>Added to every request, for example a house style.</summary>
    public string AiInstructions { get; set; } = string.Empty;
}
