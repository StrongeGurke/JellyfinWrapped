using System.Text.Json;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>Choices of the users and texts written by an AI: one JSON file, replaced atomically.</summary>
public sealed class Store
{
    private readonly object _lock = new();
    private readonly string _path;
    private State _state = new();

    public Store(IApplicationPaths paths, ILogger<Store> logger)
        : this(Path.Combine(paths.DataPath, "jellyfinwrapped", "state.json"), logger)
    {
    }

    internal Store(string path, ILogger? logger = null)
    {
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            _state = JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new State();
        }
        catch (JsonException ex)
        {
            // Keep the broken file for the administrator instead of overwriting it.
            File.Move(path, path + ".broken-" + DateTime.UtcNow.Ticks, true);
            logger?.LogError(ex, "JellyfinWrapped state was unreadable and has been set aside");
        }
    }

    public T Read<T>(Func<State, T> read)
    {
        lock (_lock)
        {
            return read(_state);
        }
    }

    public T Write<T>(Func<State, T> write)
    {
        lock (_lock)
        {
            var result = write(_state);
            var temporary = _path + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(_state));
            File.Move(temporary, _path, true);
            return result;
        }
    }

    public void Write(Action<State> write) => Write(state =>
    {
        write(state);
        return true;
    });
}
