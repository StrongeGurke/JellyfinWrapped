using System.Collections.Concurrent;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>Counts the time that is really watched: without pauses and without what was skipped.</summary>
internal sealed class WatchClock
{
    /// <summary>Players report every few seconds. After a longer silence nobody knows whether it still played.</summary>
    private static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(5);

    private double _seconds;
    private bool _paused;

    public WatchClock(DateTime start)
    {
        Start = Last = start;
    }

    public DateTime Start { get; }

    public DateTime Last { get; private set; }

    public int Seconds => (int)Math.Round(_seconds);

    public void Tick(DateTime now, bool paused)
    {
        var gap = now - Last;
        if (!_paused && gap > TimeSpan.Zero)
        {
            _seconds += Math.Min(gap.TotalSeconds, MaxGap.TotalSeconds);
        }

        Last = now;
        _paused = paused;
    }
}

/// <summary>Writes down what is played on this server.</summary>
public sealed class Recorder : IHostedService, IDisposable
{
    private const int ShortestSeconds = 10;
    private static readonly TimeSpan Forgotten = TimeSpan.FromMinutes(30);

    private readonly ISessionManager _sessions;
    private readonly PlayStore _plays;
    private readonly Store _store;
    private readonly ItemCatalog _catalog;
    private readonly Importer _importer;
    private readonly ILogger<Recorder> _logger;
    private readonly ConcurrentDictionary<string, Running> _running = new();
    private readonly object _lock = new();
    private Timer? _timer;

    public Recorder(ISessionManager sessions, PlayStore plays, Store store, ItemCatalog catalog, Importer importer, ILogger<Recorder> logger)
    {
        _sessions = sessions;
        _plays = plays;
        _store = store;
        _catalog = catalog;
        _importer = importer;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart += OnProgress;
        _sessions.PlaybackProgress += OnProgress;
        _sessions.PlaybackStopped += OnStopped;
        // The first import waits until the server has started, then once a day.
        _timer = new Timer(_ => Daily(), null, TimeSpan.FromMinutes(2), TimeSpan.FromHours(24));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart -= OnProgress;
        _sessions.PlaybackProgress -= OnProgress;
        _sessions.PlaybackStopped -= OnStopped;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        foreach (var key in _running.Keys)
        {
            Finish(key, null);
        }

        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Dispose();

    private void Daily()
    {
        try
        {
            CloseForgotten();
            _importer.Run(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "JellyfinWrapped could not import older plays");
        }
    }

    private void OnStopped(object? sender, PlaybackStopEventArgs e) => Handle(e, true);

    private void OnProgress(object? sender, PlaybackProgressEventArgs e) => Handle(e, false);

    private void Handle(PlaybackProgressEventArgs e, bool stopped)
    {
        try
        {
            if (Plugin.Instance?.Configuration.RecordPlayback != true || e.Item is not { } item || ItemCatalog.KindOf(item) is null || e.Users.Count == 0)
            {
                return;
            }

            var session = e.Session?.Id ?? e.PlaySessionId ?? e.DeviceId ?? string.Empty;
            var key = session + "|" + item.Id.ToString("N");
            if (stopped)
            {
                Finish(key, DateTime.UtcNow);
                return;
            }

            // Whatever the same player showed before is over, even if it never said so.
            foreach (var other in _running.Keys.Where(k => k != key && k.StartsWith(session + "|", StringComparison.Ordinal)))
            {
                Finish(other, null);
            }

            var running = _running.GetOrAdd(key, _ => new Running(item, e.Users.Select(u => u.Id).ToList(), e.ClientName, new WatchClock(DateTime.UtcNow)));
            lock (_lock)
            {
                running.Clock.Tick(DateTime.UtcNow, e.IsPaused);
            }
        }
        catch (Exception ex)
        {
            // Never disturb the playback.
            _logger.LogError(ex, "JellyfinWrapped could not record a play");
        }
    }

    private void CloseForgotten()
    {
        foreach (var entry in _running.Where(r => DateTime.UtcNow - r.Value.Clock.Last > Forgotten))
        {
            Finish(entry.Key, null);
        }
    }

    private void Finish(string key, DateTime? now)
    {
        if (!_running.TryRemove(key, out var running))
        {
            return;
        }

        int seconds;
        lock (_lock)
        {
            if (now is { } end)
            {
                running.Clock.Tick(end, true);
            }

            seconds = running.Clock.Seconds;
        }

        if (seconds < ShortestSeconds)
        {
            return;
        }

        var play = _catalog.ToPlay(running.Item, running.Clock.Start, seconds, running.Client, null);
        foreach (var user in running.Users.Where(u => _store.Read(s => s.Peek(u).Preferences.Record)))
        {
            _plays.Append(user, [play]);
        }
    }

    private sealed record Running(BaseItem Item, IReadOnlyList<Guid> Users, string? Client, WatchClock Clock);
}
