using System.Text;
using System.Text.Json;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>What everybody watched: one file per user, one line per play, only ever appended to.</summary>
public sealed class PlayStore
{
    private readonly object _lock = new();
    private readonly string _folder;

    public PlayStore(IApplicationPaths paths)
        : this(Path.Combine(paths.DataPath, "jellyfinwrapped", "plays"))
    {
    }

    internal PlayStore(string folder)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
    }

    /// <summary>Raised with the user whose plays changed.</summary>
    public event Action<Guid>? Changed;

    public IReadOnlyList<Guid> Users()
        => Directory.EnumerateFiles(_folder, "*.jsonl")
            .Select(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f), "N", out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty).ToList();

    public List<Play> Load(Guid user)
    {
        var plays = new List<Play>();
        lock (_lock)
        {
            var path = PathOf(user);
            if (!File.Exists(path))
            {
                return plays;
            }

            foreach (var line in File.ReadLines(path))
            {
                try
                {
                    if (line.Length > 0 && JsonSerializer.Deserialize<Play>(line) is { } play)
                    {
                        plays.Add(play);
                    }
                }
                catch (JsonException)
                {
                    // A line cut off by a power failure costs one play, not the whole history.
                }
            }
        }

        return plays;
    }

    public void Append(Guid user, IReadOnlyCollection<Play> plays)
    {
        if (plays.Count == 0)
        {
            return;
        }

        var text = new StringBuilder();
        foreach (var play in plays)
        {
            text.Append(JsonSerializer.Serialize(play)).Append('\n');
        }

        lock (_lock)
        {
            using var file = new FileStream(PathOf(user), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            if (file.Length > 0)
            {
                // Do not continue a line that was cut off.
                file.Seek(-1, SeekOrigin.End);
                if (file.ReadByte() != '\n')
                {
                    text.Insert(0, '\n');
                }
            }

            file.Seek(0, SeekOrigin.End);
            file.Write(Encoding.UTF8.GetBytes(text.ToString()));
        }

        Changed?.Invoke(user);
    }

    public void Delete(Guid user)
    {
        lock (_lock)
        {
            File.Delete(PathOf(user));
        }

        Changed?.Invoke(user);
    }

    private string PathOf(Guid user) => Path.Combine(_folder, user.ToString("N") + ".jsonl");
}
