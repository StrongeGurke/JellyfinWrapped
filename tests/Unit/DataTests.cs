using Jellyfin.Plugin.JellyfinWrapped.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Unit;

public sealed class DataTests : IDisposable
{
    private static readonly DateTime Noon = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
    private readonly string _folder = Directory.CreateTempSubdirectory("jellyfinwrapped-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Pauses_do_not_count()
    {
        var clock = new WatchClock(Noon);
        clock.Tick(Noon, false);
        clock.Tick(Noon.AddSeconds(60), true);
        clock.Tick(Noon.AddSeconds(600), false);
        clock.Tick(Noon.AddSeconds(630), false);
        Assert.Equal(90, clock.Seconds);
    }

    [Fact]
    public void A_player_that_disappeared_does_not_count_for_hours()
    {
        var clock = new WatchClock(Noon);
        clock.Tick(Noon.AddHours(9), false);
        Assert.Equal(300, clock.Seconds);
    }

    [Fact]
    public void Plays_survive_a_restart_and_a_broken_line()
    {
        var user = Guid.NewGuid();
        var store = new PlayStore(_folder);
        store.Append(user, [new Play { Start = Noon, Seconds = 100, Item = Guid.NewGuid(), Kind = "Movie", Name = "Ä \"quoted\"" }]);
        File.AppendAllText(Directory.GetFiles(_folder).Single(), "{\"t\":\"2026-");
        store.Append(user, [new Play { Start = Noon, Seconds = 200, Kind = "Episode", Name = "Two", Group = "Show", Genres = ["Drama"] }]);

        var plays = new PlayStore(_folder).Load(user);
        Assert.Equal([100, 200], plays.Select(p => p.Seconds));
        Assert.Equal("Ä \"quoted\"", plays[0].Name);
        Assert.Equal(["Drama"], plays[1].Genres);
        Assert.Equal([user], store.Users());
        store.Delete(user);
        Assert.Empty(store.Load(user));
    }

    [Theory]
    [InlineData("Episode", "Dark - s01e02 - Lies", "Dark", "Lies")]
    [InlineData("Episode", "Mr. Robot - s1e10-e11 - A - B", "Mr. Robot", "A - B")]
    [InlineData("Episode", "Strange name", null, "Strange name")]
    [InlineData("Audio", "Artist - Song (Album)", "Artist", "Song")]
    [InlineData("Movie", "Sintel - Extended", null, "Sintel - Extended")]
    public void Names_of_playback_reporting_are_split(string kind, string text, string? group, string name)
        => Assert.Equal((group, name), Importer.SplitName(kind, text));

    [Fact]
    public void The_database_of_playback_reporting_is_read()
    {
        var path = Path.Combine(_folder, "reporting.db");
        var (user, item) = (Guid.NewGuid(), Guid.NewGuid());
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                CREATE TABLE PlaybackActivity (DateCreated DATETIME NOT NULL, UserId TEXT, ItemId TEXT, ItemType TEXT, ItemName TEXT, PlaybackMethod TEXT, ClientName TEXT, DeviceName TEXT, PlayDuration INT);
                INSERT INTO PlaybackActivity VALUES ('2026-07-01 20:00:00.1234567', '{user:N}', '{item:N}', 'Movie', 'Sintel', 'DirectPlay', 'Web', 'Firefox', 800);
                INSERT INTO PlaybackActivity VALUES ('2026-07-02 20:00:00', '{user:N}', '{item:N}', 'TvChannel', 'News', 'DirectPlay', 'Web', 'Firefox', 800);
                INSERT INTO PlaybackActivity VALUES ('broken', '{user:N}', '{item:N}', 'Movie', 'Sintel', '', NULL, NULL, 800);
                INSERT INTO PlaybackActivity VALUES ('2026-07-03 20:00:00', '{user:N}', '{item:N}', 'Movie', 'Sintel', '', NULL, NULL, NULL);
                """;
            command.ExecuteNonQuery();
        }

        var (owner, play) = Assert.Single(Importer.ReadReporting(path, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
        Assert.Equal((user, item, 800, "p"), (owner, play.Item, play.Seconds, play.Origin));
        Assert.Equal(new DateTime(2026, 7, 1, 18, 0, 0), play.Start, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Nothing_is_imported_twice_or_from_before_a_deletion()
    {
        var item = Guid.NewGuid();
        Play At(double hours, Guid? other = null) => new() { Start = Noon.AddHours(hours), Seconds = 3600, Item = other ?? item };
        var own = new[] { At(0) };
        Assert.Empty(Importer.Missing(own, [At(0), At(.01), At(-.9)], null));
        Assert.Equal(2, Importer.Missing(own, [At(5), At(0, Guid.NewGuid())], null).Count);
        Assert.Single(Importer.Missing([], [At(0), At(5)], Noon.AddHours(1)));
    }

    [Fact]
    public void Days_with_whole_series_marked_as_watched_are_left_out()
    {
        var bulk = Enumerable.Range(0, 40).Select(i => new Play { Start = Noon.AddSeconds(i), Seconds = 2400 });
        var real = new Play { Start = Noon.AddDays(3), Seconds = 2400 };
        Assert.Equal([real], Importer.WithoutBulk(bulk.Append(real)));
    }

    [Fact]
    public void A_broken_state_file_is_set_aside()
    {
        var path = Path.Combine(_folder, "state", "state.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ nope");
        var user = Guid.NewGuid();
        var store = new Store(path);
        store.Write(s => s.For(user).Seen.Add("2026"));
        Assert.Equal(["2026"], new Store(path).Read(s => s.Peek(user).Seen));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.broken-*"));
    }
}
