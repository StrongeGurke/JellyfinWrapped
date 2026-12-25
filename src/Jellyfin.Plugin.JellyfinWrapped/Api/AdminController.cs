using System.Net.Mime;
using Jellyfin.Plugin.JellyfinWrapped.Services;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyfinWrapped.Api;

public sealed record AiTestRequest(string? Provider, string? Url, string? Key, string? Model);

/// <summary>Endpoints of the settings page. Administrators only, and without the plays of single users.</summary>
[ApiController]
[Route("JellyfinWrapped/Admin")]
[Authorize(Policy = "RequiresElevation")]
[Produces(MediaTypeNames.Application.Json)]
public class AdminController : ControllerBase
{
    private readonly Store _store;
    private readonly PlayStore _plays;
    private readonly Importer _importer;
    private readonly UserDirectory _users;
    private readonly ILibraryManager _library;
    private readonly AiClient _client;

    public AdminController(Store store, PlayStore plays, Importer importer, UserDirectory users, ILibraryManager library, AiClient client)
    {
        _store = store;
        _plays = plays;
        _importer = importer;
        _users = users;
        _library = library;
        _client = client;
    }

    [HttpGet("Status")]
    public ActionResult<object> Status()
    {
        var users = _users.All();
        var known = users.Select(u => u.Id).ToHashSet();
        var plays = _plays.Users().Where(known.Contains).Select(_plays.Load).ToList();
        var all = plays.SelectMany(p => p).ToList();
        return new
        {
            version = typeof(Plugin).Assembly.GetName().Version?.ToString(3),
            plays = all.Count,
            hours = all.Sum(p => (long)p.Seconds) / 3600,
            viewers = plays.Count(p => p.Count > 0),
            since = all.Count > 0 ? all.Min(p => p.Start) : (DateTime?)null,
            recorded = all.Count(p => p.Origin is null),
            playbackReporting = _importer.PlaybackReportingFound,
            lastImport = _store.Read(s => s.LastImport),
            designs = _store.Read(s => s.Users.Values.Sum(u => u.Designs.Count)),
            users = users.OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).Select(u => new { id = u.Id.ToString("N"), name = u.Name }),
            libraries = _library.GetVirtualFolders().Select(f => new { id = Guid.TryParse(f.ItemId, out var id) ? id.ToString("N") : string.Empty, name = f.Name }).Where(f => f.id.Length > 0),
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
            },
        };
    }

    /// <summary>Looks for older plays now, also for users who had their import already.</summary>
    [HttpPost("Import")]
    public ActionResult<object> Import()
    {
        var result = _importer.Run(true);
        return new { playbackReporting = result.PlaybackReporting, library = result.Library };
    }

    [HttpPost("Ai/Models")]
    public async Task<ActionResult<object>> Models([FromBody] AiTestRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return new { ok = true, models = await _client.ModelsAsync(AiClient.Target(request.Provider, request.Url, request.Key, request.Model), cancellationToken).ConfigureAwait(false) };
        }
        catch (AiException ex)
        {
            return new { ok = false, message = ex.Message };
        }
    }

    [HttpPost("Ai/Test")]
    public async Task<ActionResult<object>> Test([FromBody] AiTestRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await _client.AskAsync(AiClient.Target(request.Provider, request.Url, request.Key, request.Model), "Say hello to a Jellyfin user in one short, friendly sentence.", cancellationToken).ConfigureAwait(false);
            return new { ok = true, message = answer.Length > 300 ? answer[..300] : answer };
        }
        catch (AiException ex)
        {
            return new { ok = false, message = ex.Message };
        }
    }
}
