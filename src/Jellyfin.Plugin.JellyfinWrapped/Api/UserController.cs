using System.Net.Mime;
using System.Security.Claims;
using Jellyfin.Plugin.JellyfinWrapped.Configuration;
using Jellyfin.Plugin.JellyfinWrapped.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyfinWrapped.Api;

public sealed record AiRequest(string? Period, string? Zone, string? Wish, string? Language, string? Provider, string? Key, string? Model);

public sealed record AiAnswer(string? Period, string? Text);

public sealed record SeenRequest(string? Period);

/// <summary>What a signed-in user can see and change: only their own data.</summary>
[ApiController]
[Route("JellyfinWrapped")]
[Authorize]
public class UserController : ControllerBase
{
    private const int MostHidden = 200;

    private readonly Store _store;
    private readonly PlayStore _plays;
    private readonly WrappedService _wrapped;
    private readonly AiService _ai;
    private readonly AiClient _client;

    public UserController(Store store, PlayStore plays, WrappedService wrapped, AiService ai, AiClient client)
    {
        _store = store;
        _plays = plays;
        _wrapped = wrapped;
        _ai = ai;
        _client = client;
    }

    private static PluginConfiguration Config => Plugin.Instance!.Configuration;

    private Guid UserId => Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var id) ? id : Guid.Empty;

    private bool IsAdmin => User.IsInRole("Administrator") || User.HasClaim(ClaimTypes.Role, "Administrator");

    [HttpGet("client.js")]
    [AllowAnonymous]
    public ActionResult Script() => Resource("client.js", "application/javascript");

    [HttpGet("client.css")]
    [AllowAnonymous]
    public ActionResult Style() => Resource("client.css", "text/css");

    [HttpGet("Me")]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<object> Me([FromQuery] string? zone)
    {
        var userId = UserId;
        if (userId == Guid.Empty)
        {
            return BadRequest();
        }

        var config = Config;
        if (_wrapped.Excluded(userId))
        {
            return new { enabled = false };
        }

        var time = WrappedService.Zone(zone);
        var periods = _wrapped.Periods(userId, time);
        var admin = IsAdmin;
        // Administrators may look ahead, so that they can prepare everything.
        var shown = admin ? periods.Select(p => p with { Opens = null }).ToList() : periods;
        var announced = Services.Calendar.Announced(periods, config, WrappedService.Today(time));
        return _store.Read<object>(s =>
        {
            var state = s.Peek(userId);
            return new
            {
                enabled = true,
                title = string.IsNullOrWhiteSpace(config.Title) ? "Wrapped" : config.Title.Trim(),
                name = User.Identity?.Name,
                isAdmin = admin,
                button = config.ShowButton,
                periods = shown,
                period = Services.Calendar.Default(periods) ?? Services.Calendar.Default(shown),
                announce = announced is not null && !state.Seen.Contains(announced) ? announced : null,
                server = config.ServerWrapped == "everyone" || (config.ServerWrapped == "admins" && admin),
                look = Look(state.Preferences, config),
                standard = Look(new Preferences(), config),
                custom = Custom(config.CustomSlides),
                own = state.Preferences,
                choices = new
                {
                    themes = Choices.Themes,
                    effects = Choices.Effects,
                    fonts = Choices.Fonts,
                    transitions = Choices.Transitions,
                    listStyles = Choices.ListStyles,
                    units = Choices.Units,
                    topCounts = Choices.TopCounts,
                    slides = Choices.Slides,
                    look = config.AllowUserLook,
                    order = config.AllowUserSlides,
                },
                ai = new
                {
                    server = AiService.ServerReady,
                    remaining = _ai.Remaining(userId),
                    paste = config.AiAllowPaste,
                    ownKey = config.AiAllowOwnKey,
                    providers = AiClient.Known,
                },
            };
        });
    }

    /// <summary>The numbers of one period, for the user or for the whole server.</summary>
    [HttpGet("Me/Wrapped")]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<object> Wrapped([FromQuery] string? period, [FromQuery] string? zone, [FromQuery] string? scope)
    {
        var userId = UserId;
        if (Open(period, zone) is not { } open)
        {
            return NotFound();
        }

        var time = WrappedService.Zone(zone);
        if (scope == "server")
        {
            if (Config.ServerWrapped != "everyone" && !(Config.ServerWrapped == "admins" && IsAdmin))
            {
                return NotFound();
            }

            return new { stats = _wrapped.Server(userId, open, time), needed = WrappedService.FewestPeople };
        }

        return new { stats = _wrapped.Personal(userId, open, time), design = _store.Read(s => s.Peek(userId).Designs.GetValueOrDefault(open.Key)) };
    }

    [HttpPost("Me/Preferences")]
    public ActionResult SavePreferences([FromBody] Preferences wanted)
    {
        var userId = UserId;
        if (userId == Guid.Empty)
        {
            return BadRequest();
        }

        var clean = new Preferences
        {
            Theme = wanted.Theme is "ai" or "custom" ? wanted.Theme : Choices.OrNull(Choices.Themes, wanted.Theme),
            Accent = Choices.Color(wanted.Accent),
            Accent2 = Choices.Color(wanted.Accent2),
            Background = Choices.Color(wanted.Background),
            Effect = Choices.OrNull(Choices.Effects, wanted.Effect),
            Font = Choices.OrNull(Choices.Fonts, wanted.Font),
            Transition = Choices.OrNull(Choices.Transitions, wanted.Transition),
            ListStyle = Choices.OrNull(Choices.ListStyles, wanted.ListStyle),
            Unit = Choices.OrNull(Choices.Units, wanted.Unit),
            TopCount = wanted.TopCount is { } top && Choices.TopCounts.Contains(top) ? top : null,
            Autoplay = wanted.Autoplay,
            SlideSeconds = wanted.SlideSeconds is { } seconds ? Math.Clamp(seconds, 4, 30) : null,
            Slides = Choices.SlideList(wanted.Slides),
            Hidden = (wanted.Hidden ?? []).Where(h => h is { Key.Length: > 0 and < 400 }).DistinctBy(h => h.Key).Take(MostHidden)
                .Select(h => new HiddenTitle(h.Key, (h.Title ?? h.Key)[..Math.Min((h.Title ?? h.Key).Length, 200)])).ToList(),
            Participate = wanted.Participate,
            Record = wanted.Record,
            UseAi = wanted.UseAi,
        };
        var recount = _store.Write(s =>
        {
            var state = s.For(userId);
            var before = state.Preferences;
            state.Preferences = clean;
            return before.Participate != clean.Participate || !before.Hidden.SequenceEqual(clean.Hidden);
        });
        if (recount)
        {
            _wrapped.ForgetAll();
        }

        return NoContent();
    }

    [HttpPost("Me/Seen")]
    public ActionResult Seen([FromBody] SeenRequest request)
    {
        var userId = UserId;
        if (userId == Guid.Empty || Period.Parse(request.Period) is not { } period)
        {
            return BadRequest();
        }

        _store.Write(s =>
        {
            var seen = s.For(userId).Seen;
            if (!seen.Contains(period.Key) && seen.Count < 100)
            {
                seen.Add(period.Key);
            }
        });
        return NoContent();
    }

    /// <summary>Deletes everything this plugin knows about the user, for good.</summary>
    [HttpDelete("Me/History")]
    public ActionResult DeleteHistory()
    {
        var userId = UserId;
        if (userId == Guid.Empty)
        {
            return BadRequest();
        }

        _store.Write(s =>
        {
            var state = s.For(userId);
            state.HistoryFrom = DateTime.UtcNow;
            state.Designs.Clear();
        });
        _plays.Delete(userId);
        _wrapped.ForgetAll();
        return NoContent();
    }

    /// <summary>The text to give to any AI chat, with no key at all.</summary>
    [HttpPost("Me/Ai/Prompt")]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<object> Prompt([FromBody] AiRequest request)
    {
        if (!Config.AiAllowPaste || Open(request.Period, request.Zone) is not { } period)
        {
            return NotFound();
        }

        var stats = _wrapped.Personal(UserId, period, WrappedService.Zone(request.Zone));
        return new { prompt = AiService.Prompt(stats, request.Wish, request.Language, Config.AiInstructions) };
    }

    [HttpPost("Me/Ai/Paste")]
    [Produces(MediaTypeNames.Application.Json)]
    public ActionResult<object> Paste([FromBody] AiAnswer request)
    {
        if (!Config.AiAllowPaste || Open(request.Period, null) is not { } period)
        {
            return NotFound();
        }

        try
        {
            return new { ok = true, design = _ai.Save(UserId, period.Key, request.Text ?? string.Empty, null) };
        }
        catch (AiException ex)
        {
            return new { ok = false, message = ex.Message };
        }
    }

    /// <summary>
    /// Asks the AI of the server, or the provider the user sends a key for. This can take minutes: the result is also
    /// kept if a proxy or the browser gives up earlier.
    /// </summary>
    [HttpPost("Me/Ai")]
    [Produces(MediaTypeNames.Application.Json)]
    public async Task<ActionResult<object>> Create([FromBody] AiRequest request)
    {
        if (Open(request.Period, request.Zone) is not { } period)
        {
            return NotFound();
        }

        try
        {
            var own = OwnTarget(request);
            if (own is null && !string.IsNullOrWhiteSpace(request.Provider))
            {
                // Do not quietly use up the AI of the server instead.
                return NotFound();
            }

            var stats = _wrapped.Personal(UserId, period, WrappedService.Zone(request.Zone));
            var design = await _ai.CreateAsync(UserId, stats, own, request.Wish, request.Language, CancellationToken.None).ConfigureAwait(false);
            return new { ok = true, design, remaining = _ai.Remaining(UserId) };
        }
        catch (AiException ex)
        {
            return new { ok = false, message = ex.Message, remaining = _ai.Remaining(UserId) };
        }
    }

    [HttpPost("Me/Ai/Models")]
    [Produces(MediaTypeNames.Application.Json)]
    public async Task<ActionResult<object>> Models([FromBody] AiRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return OwnTarget(request) is not { } target
                ? NotFound()
                : new { ok = true, models = await _client.ModelsAsync(target, cancellationToken).ConfigureAwait(false) };
        }
        catch (AiException ex)
        {
            return new { ok = false, message = ex.Message };
        }
    }

    [HttpDelete("Me/Ai")]
    public ActionResult DeleteDesign([FromQuery] string? period)
    {
        var userId = UserId;
        if (userId == Guid.Empty)
        {
            return BadRequest();
        }

        _store.Write(s => s.For(userId).Designs.Remove(period ?? string.Empty));
        return NoContent();
    }

    /// <summary>What applies to a user: the own choice if it is allowed, else the default of the server.</summary>
    internal static object Look(Preferences own, PluginConfiguration config)
    {
        var look = config.AllowUserLook ? own : new Preferences();
        return new
        {
            theme = look.Theme is "ai" or "custom" ? look.Theme : Choices.Pick(Choices.Themes, look.Theme, config.Theme),
            accent = look.Accent,
            accent2 = look.Accent2,
            background = look.Background,
            effect = Choices.Pick(Choices.Effects, look.Effect, config.Effect),
            font = Choices.Pick(Choices.Fonts, look.Font, config.Font),
            transition = Choices.Pick(Choices.Transitions, look.Transition, config.Transition),
            listStyle = Choices.Pick(Choices.ListStyles, look.ListStyle, config.ListStyle),
            unit = Choices.Pick(Choices.Units, look.Unit, config.Unit),
            topCount = look.TopCount ?? (Choices.TopCounts.Contains(config.TopCount) ? config.TopCount : 5),
            autoplay = look.Autoplay ?? config.Autoplay,
            slideSeconds = look.SlideSeconds ?? Math.Clamp(config.SlideSeconds, 4, 30),
            slides = (config.AllowUserSlides ? own.Slides : null) ?? Choices.SlideList(config.Slides.Split(',')) ?? Choices.Slides.Select(s => s.Id).ToList(),
        };
    }

    /// <summary>One "emoji | title | text" per line.</summary>
    internal static List<AiSlide> Custom(string? lines)
        => (lines ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Split('|', 3, StringSplitOptions.TrimEntries))
            .Where(p => p.Length >= 2)
            .Select(p => new AiSlide(p[0], p[1], p.Length > 2 ? p[2] : string.Empty)).Take(10).ToList();

    private AiTarget? OwnTarget(AiRequest request)
        => !Config.AiAllowOwnKey || string.IsNullOrWhiteSpace(request.Provider) || !AiClient.Known.Contains(request.Provider)
            ? null
            : AiClient.Target(request.Provider, null, request.Key, request.Model);

    /// <summary>Null for unknown times and for those that are still closed for this user.</summary>
    private Period? Open(string? key, string? zone)
    {
        var userId = UserId;
        if (userId == Guid.Empty || _wrapped.Excluded(userId) || Period.Parse(key) is not { } period)
        {
            return null;
        }

        var info = _wrapped.Periods(userId, WrappedService.Zone(zone)).FirstOrDefault(p => p.Key == period.Key);
        return info is not null && (info.Opens is null || IsAdmin) ? period : null;
    }

    private ActionResult Resource(string name, string contentType)
    {
        var stream = typeof(Plugin).Assembly.GetManifestResourceStream(typeof(Plugin).Namespace + ".Web." + name);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-cache";
        return File(stream, contentType + "; charset=utf-8");
    }
}
