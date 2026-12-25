using Jellyfin.Plugin.JellyfinWrapped.Configuration;
using Jellyfin.Plugin.JellyfinWrapped.Services;
using Xunit;

namespace Unit;

public class StatsTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);
    private static readonly Period Year = Period.Parse("2026")!;

    private static Watched Episode(string at, int minutes, string series, string name, params string[] genres)
        => new(DateTime.Parse(at), minutes * 60, "Episode", "series:" + series.ToLowerInvariant(), series + name, name, series, null, genres, 2015, "Web", false);

    private static Watched Movie(string at, int minutes, string name, int year, params string[] genres)
        => new(DateTime.Parse(at), minutes * 60, "Movie", "movie:" + name, "movie:" + name, name, null, null, genres, year, "TV", false);

    [Theory]
    [InlineData("2026", "year", "2026-01-01", "2027-01-01")]
    [InlineData("2026-12", "month", "2026-12-01", "2027-01-01")]
    public void Periods_are_understood(string key, string kind, string start, string end)
    {
        var period = Period.Parse(key)!;
        Assert.Equal((kind, DateOnly.Parse(start), DateOnly.Parse(end)), (period.Kind, period.Start, period.End));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("26")]
    [InlineData("2026-13")]
    [InlineData("0000")]
    [InlineData("9999")]
    [InlineData("../2026")]
    public void Other_periods_are_refused(string? key) => Assert.Null(Period.Parse(key));

    [Fact]
    public void An_empty_year_has_no_numbers()
    {
        var stats = StatsBuilder.Build([], Year, Today);
        Assert.Equal(0, stats.Seconds);
        Assert.Null(stats.Persona);
        Assert.Null(stats.BusiestDay);
    }

    [Fact]
    public void Only_the_period_counts_and_the_total_adds_up()
    {
        var stats = StatsBuilder.Build(
            [
                Movie("2025-12-31 20:00", 120, "Old", 1999),
                Movie("2026-03-01 20:00", 90, "Sintel", 2010),
                Episode("2026-03-02 20:00", 60, "Dark", "Lies"),
                Episode("2026-03-02 21:00", 60, "Dark", "Secrets"),
            ],
            Year,
            Today);
        Assert.Equal(210 * 60, stats.Seconds);
        Assert.Equal((90 * 60, 120 * 60), (stats.MovieSeconds, stats.SeriesSeconds));
        Assert.Equal((1, 1, 2), (stats.Movies, stats.Series, stats.Episodes));
        Assert.Equal(("Dark", 2), (stats.TopSeries[0].Title, stats.TopSeries[0].Count));
        Assert.Equal(stats.Seconds, stats.Hours.Sum());
        Assert.Equal(stats.Seconds, stats.Weekdays.Sum());
        Assert.Equal(stats.Seconds, stats.Days.Values.Sum());
    }

    [Fact]
    public void A_film_over_midnight_counts_for_both_days()
    {
        var stats = StatsBuilder.Build([Movie("2026-05-01 23:30", 90, "Late", 2020)], Year, Today);
        Assert.Equal(30 * 60, stats.Days["2026-05-01"]);
        Assert.Equal(60 * 60, stats.Days["2026-05-02"]);
        Assert.Equal((30 * 60, 60 * 60), (stats.Hours[23], stats.Hours[0]));
    }

    [Fact]
    public void A_film_with_a_break_was_seen_once_and_next_week_again()
    {
        var stats = StatsBuilder.Build(
            [
                Movie("2026-05-01 20:00", 40, "Dune", 2021),
                Movie("2026-05-01 21:00", 60, "Dune", 2021),
                Movie("2026-05-08 20:00", 100, "Dune", 2021),
            ],
            Year,
            Today);
        Assert.Equal(2, stats.TopMovies[0].Count);
        Assert.Equal(2, stats.Rewatched[0].Count);
    }

    [Fact]
    public void Genres_of_one_title_share_its_time()
    {
        var stats = StatsBuilder.Build([Movie("2026-01-01 10:00", 60, "A", 2000, "Drama", "Comedy"), Movie("2026-01-02 10:00", 60, "B", 2000, "drama")], Year, Today);
        Assert.Equal(("Drama", 5400, .75), (stats.Genres[0].Name, stats.Genres[0].Seconds, stats.Genres[0].Part));
        Assert.Equal(1, stats.Genres.Sum(g => g.Part), 3);
    }

    [Fact]
    public void Streaks_need_consecutive_days()
    {
        var streak = StatsBuilder.LongestStreak(["2026-01-01", "2026-01-02", "2026-02-27", "2026-02-28", "2026-03-01", "2026-05-01"])!;
        Assert.Equal((3, new DateOnly(2026, 2, 27), new DateOnly(2026, 3, 1)), (streak.Days, streak.Start, streak.End));
    }

    [Fact]
    public void A_binge_goes_on_after_midnight()
    {
        var plays = Enumerable.Range(0, 8).Select(i => Episode(new DateTime(2026, 6, 1, 20, 0, 0).AddHours(i).ToString("O"), 50, "Dark", "E" + i)).ToList();
        var stats = StatsBuilder.Build(plays, Year, Today);
        Assert.Equal((8, new DateOnly(2026, 6, 1)), (stats.Binge!.Count, stats.Binge.Date));
        Assert.Contains(stats.Badges, b => b.Id == "binge");
    }

    [Fact]
    public void An_unfinished_year_is_compared_with_the_same_part_of_the_last_one()
    {
        var plays = new[] { Movie("2025-01-20 20:00", 120, "A", 2000), Movie("2025-11-01 20:00", 120, "B", 2000), Movie("2026-03-01 20:00", 180, "C", 2000) };
        var stats = StatsBuilder.Build(plays, Year, new DateOnly(2026, 6, 1));
        Assert.Equal((7200, .5, "2025"), (stats.Previous!.Seconds, stats.Previous.Change, stats.Previous.Label));
        Assert.Equal(-.25, StatsBuilder.Build(plays, Year, new DateOnly(2027, 1, 5)).Previous!.Change);
        Assert.Null(StatsBuilder.Build(plays, Period.Parse("all")!, Today).Previous);
    }

    [Fact]
    public void A_year_that_was_recorded_only_in_part_is_not_compared()
    {
        var plays = new[] { Movie("2025-10-01 20:00", 120, "A", 2000), Movie("2026-03-01 20:00", 180, "C", 2000) };
        Assert.Null(StatsBuilder.Build(plays, Year, Today).Previous);
    }

    [Fact]
    public void One_episode_speaks_for_a_series_that_was_seen_again()
    {
        var plays = new[] { 1, 2, 3 }.SelectMany(month => new[] { "E1", "E2" }.Select(e => Episode($"2026-0{month}-01 20:00", 50, "Dark", e))).Append(Movie("2026-04-01 20:00", 90, "A", 2000)).ToList();
        var again = Assert.Single(StatsBuilder.Build(plays, Year, Today).Rewatched);
        Assert.Equal(("Dark", 3), (again.Title, again.Count));
    }

    [Fact]
    public void Night_owls_are_recognized()
    {
        var plays = Enumerable.Range(1, 20).Select(i => Movie($"2026-04-{i:00} 01:00", 120, "M" + i, 2020)).ToList();
        Assert.Equal("owl", StatsBuilder.Build(plays, Year, Today).Persona!.Id);
    }

    [Fact]
    public void The_current_year_opens_on_its_day_and_past_ones_are_open()
    {
        var config = new PluginConfiguration();
        DateOnly[] days = [new(2024, 5, 1), new(2026, 11, 3), new(2026, 12, 1)];
        var early = Calendar.List(days, config, new DateOnly(2026, 11, 30));
        Assert.Equal(new DateOnly(2026, 12, 1), early.Single(p => p.Key == "2026").Opens);
        Assert.Equal("2024", Calendar.Default(early));
        Assert.Null(Calendar.Announced(early, config, new DateOnly(2026, 11, 30)));

        var open = Calendar.List(days, config, new DateOnly(2026, 12, 1));
        Assert.Equal("2026", Calendar.Default(open));
        Assert.Equal("2026", Calendar.Announced(open, config, new DateOnly(2026, 12, 1)));
        Assert.Equal(["2026", "2024", "2026-11", "all"], open.Select(p => p.Key));
    }

    [Theory]
    [InlineData("12-01", 31)]
    [InlineData("12-01", 365)]
    [InlineData("01-01", 31)]
    public void Every_year_is_found_and_announced_in_december_only(string openFrom, int announceDays)
    {
        var config = new PluginConfiguration { OpenFrom = openFrom, AnnounceDays = announceDays };
        var first = new DateOnly(2026, 1, 1);
        var days = new HashSet<DateOnly>();
        for (var today = first; today.Year < 2042; today = today.AddDays(1))
        {
            days.Add(today);
            var periods = Calendar.List(days, config, today);
            var year = today.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(today.Year - first.Year + 1, periods.Count(p => p.Kind == "year"));
            Assert.Equal(year, periods[0].Key);
            Assert.Equal(today.Month == 12 ? year : null, Calendar.Announced(periods, config, today));
            if (openFrom == "12-01" && today.Year > first.Year)
            {
                // From January to November people get the year that is over.
                Assert.Equal(today.Month == 12 ? year : (today.Year - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Calendar.Default(periods));
            }
        }
    }

    [Fact]
    public void A_late_opening_is_not_announced_in_january()
    {
        var config = new PluginConfiguration { OpenFrom = "12-28", AnnounceDays = 60 };
        DateOnly[] days = [new(2026, 5, 1)];
        string? On(DateOnly today) => Calendar.Announced(Calendar.List(days, config, today), config, today);
        Assert.Null(On(new(2026, 12, 27)));
        Assert.Equal("2026", On(new(2026, 12, 31)));
        Assert.Null(On(new(2027, 1, 1)));
    }

    [Theory]
    [InlineData("12-24", 12, 24)]
    [InlineData("nonsense", 12, 1)]
    [InlineData("02-30", 12, 1)]
    [InlineData(null, 12, 1)]
    public void A_wrong_opening_day_falls_back(string? value, int month, int day)
        => Assert.Equal(new DateOnly(2026, month, day), Calendar.Opening(value!, 2026));

    [Fact]
    public void Comparisons_need_three_people()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(WrappedService.Compare(a, new Dictionary<Guid, long> { [a] = 5, [b] = 9 }));
        Assert.Equal(new Comparison(2, 3, 5), WrappedService.Compare(a, new Dictionary<Guid, long> { [a] = 5, [b] = 9, [c] = 1 }));
        Assert.Null(WrappedService.Compare(Guid.NewGuid(), new Dictionary<Guid, long> { [a] = 5, [b] = 9, [c] = 1 }));
    }

    [Fact]
    public void A_replaced_file_is_the_same_title()
    {
        Assert.Equal(WrappedService.KeyOf("Movie", "Dune ", null, 2021), WrappedService.KeyOf("Movie", "dune", null, 2021));
        Assert.NotEqual(WrappedService.KeyOf("Movie", "Dune", null, 1984), WrappedService.KeyOf("Movie", "Dune", null, 2021));
    }

    [Fact]
    public void A_moved_file_is_found_by_its_name_unless_that_is_ambiguous()
    {
        static Title Dune(int? year) => new("Dune", null, Guid.NewGuid(), [], year, 0, []);
        var (old, now, copy) = (Dune(1984), Dune(2021), Dune(2021));
        Assert.Same(now, WrappedService.Pick([now], null));
        Assert.Same(now, WrappedService.Pick([now, copy], null));
        Assert.Same(old, WrappedService.Pick([old, now], 1984));
        Assert.Null(WrappedService.Pick([old, now], null));
        Assert.Null(WrappedService.Pick([old], 2021));
        Assert.Null(WrappedService.Pick([], null));
    }

    [Theory]
    [InlineData("movie:dune:2021", "movie:dune:2021", true)]
    [InlineData("movie:dune:2021", "movie:dune:", true)]
    [InlineData("movie:dune:", "movie:dune:2021", true)]
    [InlineData("movie:dune:2021", "movie:dune:1984", false)]
    [InlineData("movie:dune:part two:2024", "movie:dune:", false)]
    [InlineData("series:dark", "series:dark matter", false)]
    public void Hidden_movies_stay_hidden_when_their_year_changes(string hidden, string key, bool expected)
        => Assert.Equal(expected, WrappedService.IsHidden(new HashSet<string> { hidden }, key));
}
