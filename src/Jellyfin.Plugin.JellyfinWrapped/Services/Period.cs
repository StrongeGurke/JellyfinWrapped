using System.Globalization;
using Jellyfin.Plugin.JellyfinWrapped.Configuration;

namespace Jellyfin.Plugin.JellyfinWrapped.Services;

/// <summary>A year ("2026"), a month ("2026-11") or everything ("all"). The end is the first day after it.</summary>
public sealed record Period(string Key, string Kind, string Label, DateOnly Start, DateOnly End)
{
    public static Period? Parse(string? key)
    {
        if (key == "all")
        {
            return new Period("all", "all", "All time", DateOnly.MinValue, DateOnly.MaxValue);
        }

        if (DateOnly.TryParseExact(key + "-01-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var year) && year.Year < 9999)
        {
            return new Period(key!, "year", key!, year, year.AddYears(1));
        }

        return DateOnly.TryParseExact(key + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) && month.Year < 9999
            ? new Period(key!, "month", month.ToString("MMMM yyyy", CultureInfo.InvariantCulture), month, month.AddMonths(1))
            : null;
    }

    public bool Contains(DateTime local)
    {
        var day = DateOnly.FromDateTime(local);
        return day >= Start && day < End;
    }

    /// <summary>The time before that this one is compared with, up to the same day if it is not over yet.</summary>
    public Period? Previous(DateOnly today)
    {
        if (Kind == "all")
        {
            return null;
        }

        var start = Kind == "year" ? Start.AddYears(-1) : Start.AddMonths(-1);
        var end = today < End && today >= Start ? start.AddDays(today.DayNumber - Start.DayNumber + 1) : Start;
        return new Period("previous", Kind, Kind == "year" ? start.Year.ToString(CultureInfo.InvariantCulture) : start.ToString("MMMM", CultureInfo.InvariantCulture), start, end < Start ? end : Start);
    }
}

/// <param name="Opens">Set while it is still closed.</param>
public sealed record PeriodInfo(string Key, string Kind, string Label, DateOnly? Opens);

public static class Calendar
{
    private const int MonthsShown = 12;

    public static DateOnly Opening(string openFrom, int year)
        => DateOnly.TryParseExact(year.ToString("0000", CultureInfo.InvariantCulture) + "-" + openFrom?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : new DateOnly(year, 12, 1);

    /// <summary>What a user can open, newest first. Only times with something in them, except for a closed current year.</summary>
    public static List<PeriodInfo> List(IReadOnlyCollection<DateOnly> days, PluginConfiguration config, DateOnly today)
    {
        var result = new List<PeriodInfo>();
        foreach (var year in days.Select(d => d.Year).Where(y => y <= today.Year).Distinct().OrderDescending())
        {
            var opens = Opening(config.OpenFrom, year);
            result.Add(Info(year.ToString("0000", CultureInfo.InvariantCulture), year == today.Year && today < opens ? opens : null));
        }

        if (config.AllowMonthly)
        {
            var current = new DateOnly(today.Year, today.Month, 1);
            result.AddRange(days.Select(d => new DateOnly(d.Year, d.Month, 1)).Where(m => m < current && m >= current.AddMonths(-MonthsShown))
                .Distinct().OrderDescending().Select(m => Info(m.ToString("yyyy-MM", CultureInfo.InvariantCulture), null)));
        }

        if (config.AllowAllTime && days.Count > 0)
        {
            result.Add(Info("all", null));
        }

        return result;
    }

    /// <summary>The newest open year is what people come for.</summary>
    public static string? Default(IReadOnlyList<PeriodInfo> periods)
        => (periods.FirstOrDefault(p => p.Kind == "year" && p.Opens is null) ?? periods.FirstOrDefault(p => p.Opens is null))?.Key;

    /// <summary>
    /// The current year, once its review has opened. Never later than December 31: a look back is old news in January.
    /// If the year is open from its first day on, it is announced in December, when there is something to look back on.
    /// </summary>
    public static string? Announced(IReadOnlyList<PeriodInfo> periods, PluginConfiguration config, DateOnly today)
        => !config.Announce ? null : periods.FirstOrDefault(p =>
        {
            if (p.Kind != "year" || p.Opens is not null || int.Parse(p.Key, CultureInfo.InvariantCulture) != today.Year)
            {
                return false;
            }

            var opened = Opening(config.OpenFrom, today.Year);
            var age = today.DayNumber - (opened.DayOfYear == 1 ? new DateOnly(today.Year, 12, 1) : opened).DayNumber;
            return age >= 0 && age < config.AnnounceDays;
        })?.Key;

    private static PeriodInfo Info(string key, DateOnly? opens)
    {
        var period = Period.Parse(key)!;
        return new PeriodInfo(period.Key, period.Kind, period.Label, opens);
    }
}
