using System.Globalization;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>Turns plays into the numbers of a review. Knows nothing about Jellyfin.</summary>
public static class StatsBuilder
{
    private const int Kept = 10;

    /// <summary>Two sittings this close together are one viewing.</summary>
    private static readonly TimeSpan SameViewing = TimeSpan.FromHours(6);

    public static Stats Build(IReadOnlyCollection<Watched> all, Period period, DateOnly today)
    {
        var plays = all.Where(p => period.Contains(p.Local)).OrderBy(p => p.Local).ToList();
        var stats = new Stats
        {
            Period = period.Key,
            Kind = period.Kind,
            Label = period.Label,
            Start = period.Kind == "all" ? (plays.Count > 0 ? DateOnly.FromDateTime(plays[0].Local) : null) : period.Start,
            End = period.Kind == "all" || today < period.End ? today : period.End.AddDays(-1),
        };
        if (plays.Count == 0)
        {
            return stats;
        }

        var viewings = Viewings(plays);
        var series = plays.Where(p => p.Kind == "Episode").ToList();
        var movies = plays.Where(p => p.Kind == "Movie").ToList();
        var music = plays.Where(p => p.Kind == "Audio").ToList();
        var watched = plays.Where(p => p.Kind != "Audio").ToList();

        stats.Seconds = Sum(plays);
        stats.SeriesSeconds = Sum(series);
        stats.MovieSeconds = Sum(movies);
        stats.MusicSeconds = Sum(music);
        stats.VideoSeconds = Sum(plays.Where(p => p.Kind == "Video"));
        stats.Series = series.Select(p => p.Key).Distinct().Count();
        stats.Episodes = series.Select(p => p.ItemKey).Distinct().Count();
        stats.Movies = movies.Select(p => p.Key).Distinct().Count();
        stats.Songs = music.Select(p => p.ItemKey).Distinct().Count();
        stats.Estimated = plays.Any(p => p.Estimated);

        stats.TopSeries = Rank(series, p => p.Key, g => g.Select(p => p.ItemKey).Distinct().Count());
        stats.TopMovies = Rank(movies, p => p.Key, g => viewings.GetValueOrDefault(g.Key));
        stats.TopArtists = Rank(music.Where(p => p.Group is not null), p => p.Key, g => g.Count());
        stats.TopSongs = music.GroupBy(p => p.ItemKey).OrderByDescending(g => g.Count()).ThenByDescending(Sum).Take(Kept)
            .Select(g => new Ranked(g.Key, g.Last().Name, g.Last().Group, Image(g), g.Last().Year, Sum(g), g.Count())).ToList();
        stats.Rewatched = watched.Where(p => p.Kind is "Movie" or "Episode").GroupBy(p => p.ItemKey).Where(g => viewings.GetValueOrDefault(g.Key) > 1)
            .OrderByDescending(g => viewings[g.Key]).ThenByDescending(Sum)
            // One episode speaks for its series.
            .DistinctBy(g => g.First().Key).Take(Kept)
            .Select(g => new Ranked(g.Key, g.Last().Title, g.Last().Kind == "Episode" ? g.Last().Name : null, Image(g), g.Last().Year, Sum(g), viewings[g.Key])).ToList();

        stats.TitlesForPeople = Rank(series.Concat(movies), p => p.Key, g => g.Count(), 200);

        // Music would drown what people watch, unless there is nothing else.
        var taste = watched.Count > 0 ? watched : plays;
        stats.Genres = Genres(taste);
        var dated = taste.Where(p => p.Year is >= 1880 and < 2200).ToList();
        stats.Decades = Shares(dated, p => (p.Year!.Value / 10 * 10).ToString(CultureInfo.InvariantCulture) + "s").OrderBy(s => s.Name, StringComparer.Ordinal).ToList();
        stats.Clients = Shares(plays.Where(p => !string.IsNullOrWhiteSpace(p.Client)), p => p.Client!).Take(Kept).ToList();
        var titles = Rank(dated, p => p.Key, g => g.Count(), int.MaxValue);
        if (titles.Count > 1)
        {
            stats.Oldest = titles.MinBy(t => t.Year);
            stats.Newest = titles.MaxBy(t => t.Year);
        }

        Times(stats, plays);
        stats.ActiveDays = stats.Days.Count;
        stats.LongestStreak = LongestStreak(stats.Days.Keys);

        var busiest = stats.Days.MaxBy(d => d.Value);
        var date = DateOnly.ParseExact(busiest.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var thatDay = plays.Where(p => DateOnly.FromDateTime(p.Local) == date).ToList();
        var main = Rank(thatDay, p => p.Key, g => g.Count(), 1).FirstOrDefault();
        stats.BusiestDay = new DayFact(date, busiest.Value, main?.Title, main?.Id, thatDay.Select(p => p.ItemKey).Distinct().Count());

        var binge = series.GroupBy(p => (Day: DateOnly.FromDateTime(p.Local.AddHours(-4)), p.Key))
            .Select(g => new DayFact(g.Key.Day, Sum(g), g.Last().Title, Image(g), g.Select(p => p.ItemKey).Distinct().Count()))
            .OrderByDescending(d => d.Count).ThenByDescending(d => d.Seconds).FirstOrDefault();
        stats.Binge = binge?.Count >= 3 ? binge : null;

        var journey = watched.Count > 0 ? watched : plays;
        stats.First = ToMoment(journey[0]);
        stats.Last = ToMoment(journey[^1]);

        if (period.Previous(today) is { } before && KnownSince(all) <= before.Start.AddDays(period.Kind == "year" ? 31 : 5))
        {
            var then = Sum(all.Where(p => before.Contains(p.Local)));
            if (then >= 3600)
            {
                stats.Previous = new Trend(before.Label, then, Math.Round((stats.Seconds - then) / (double)then, 3));
            }
        }

        stats.Persona = Character.Persona(stats);
        stats.Badges = Character.Badges(stats);
        return stats;
    }

    /// <summary>A time that was recorded only in part cannot be compared with, and estimates miss most of it.</summary>
    private static DateOnly KnownSince(IEnumerable<Watched> all)
        => all.Where(p => !p.Estimated).Select(p => DateOnly.FromDateTime(p.Local)).DefaultIfEmpty(DateOnly.MaxValue).Min();

    /// <summary>How often each title was seen, counting an evening with breaks once.</summary>
    internal static Dictionary<string, int> Viewings(IEnumerable<Watched> plays)
    {
        var count = new Dictionary<string, int>();
        var ends = new Dictionary<string, DateTime>();
        foreach (var play in plays.OrderBy(p => p.Local))
        {
            if (!ends.TryGetValue(play.ItemKey, out var end) || play.Local - end > SameViewing)
            {
                count[play.ItemKey] = count.GetValueOrDefault(play.ItemKey) + 1;
            }

            ends[play.ItemKey] = play.Local.AddSeconds(play.Seconds);
        }

        return count;
    }

    internal static Streak? LongestStreak(IEnumerable<string> days)
    {
        Streak? best = null;
        DateOnly? start = null;
        DateOnly last = default;
        foreach (var day in days.Select(d => DateOnly.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture)).Order())
        {
            if (start is null || day != last.AddDays(1))
            {
                start = day;
            }

            last = day;
            var length = day.DayNumber - start.Value.DayNumber + 1;
            if (best is null || length > best.Days)
            {
                best = new Streak(length, start.Value, day);
            }
        }

        return best;
    }

    /// <summary>Spreads each play over the hours it lasted, so a film from 23 to 1 o'clock counts for both days.</summary>
    private static void Times(Stats stats, List<Watched> plays)
    {
        foreach (var play in plays)
        {
            var at = play.Local;
            double left = play.Seconds;
            while (left > 0)
            {
                var part = Math.Min(left, (at.Date.AddHours(at.Hour + 1) - at).TotalSeconds);
                var seconds = (long)Math.Round(part);
                if (seconds > 0)
                {
                    stats.Hours[at.Hour] += seconds;
                    stats.Weekdays[((int)at.DayOfWeek + 6) % 7] += seconds;
                    stats.Months[at.Month - 1] += seconds;
                    // The night of New Year's Eve stays in the old year.
                    var day = DateOnly.FromDateTime(at);
                    if (stats.Kind == "all" || stats.Start is not { } first || (day >= first && day <= stats.End))
                    {
                        var key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        stats.Days[key] = stats.Days.GetValueOrDefault(key) + seconds;
                    }
                }

                left -= part;
                at = at.AddSeconds(Math.Max(part, 0.001));
            }
        }
    }

    private static List<Share> Genres(List<Watched> plays)
    {
        var total = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var play in plays)
        {
            // A title with three genres counts a third for each, so that the parts add up.
            foreach (var genre in play.Genres)
            {
                total[genre] = total.GetValueOrDefault(genre) + (play.Seconds / (double)play.Genres.Count);
            }
        }

        var sum = Math.Max(1, total.Values.Sum());
        return total.OrderByDescending(g => g.Value).Take(Kept * 2).Select(g => new Share(g.Key, (long)g.Value, Math.Round(g.Value / sum, 4))).ToList();
    }

    private static List<Share> Shares(IEnumerable<Watched> plays, Func<Watched, string> name)
    {
        var groups = plays.GroupBy(name).Select(g => (g.Key, Seconds: Sum(g))).OrderByDescending(g => g.Seconds).ToList();
        var sum = Math.Max(1, groups.Sum(g => g.Seconds));
        return groups.Select(g => new Share(g.Key, g.Seconds, Math.Round(g.Seconds / (double)sum, 4))).ToList();
    }

    private static List<Ranked> Rank(IEnumerable<Watched> plays, Func<Watched, string> key, Func<IGrouping<string, Watched>, int> count, int take = Kept)
        => plays.GroupBy(key).Select(g => (Group: g, Seconds: Sum(g))).OrderByDescending(g => g.Seconds).Take(take)
            .Select(g => new Ranked(g.Group.Key, g.Group.Last().Title, null, Image(g.Group), g.Group.Last().Year, g.Seconds, count(g.Group))).ToList();

    private static Guid? Image(IEnumerable<Watched> plays) => plays.LastOrDefault(p => p.Image is not null)?.Image;

    private static long Sum(IEnumerable<Watched> plays) => plays.Sum(p => (long)p.Seconds);

    private static Moment ToMoment(Watched play) => new(play.Title, play.Kind == "Movie" || play.Kind == "Video" ? null : play.Name, play.Image, play.Local.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));
}
