namespace WarcraftArchive.Api.Application.Services;

public static class WowResetSchedule
{
    private const int ResetHourUtc = 15;

    public static DateTime GetNextResetUtc(string frequency, DateTime nowUtc)
    {
        var now = AsUtc(nowUtc);
        return frequency.ToLowerInvariant() switch
        {
            "hourly" => new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc).AddHours(1),
            "daily" => NextDaily(now),
            "weekly" => NextWeekly(now),
            "monthly" => new DateTime(now.Year, now.Month, 1, ResetHourUtc, 0, 0, DateTimeKind.Utc).AddMonths(1),
            _ => NextWeekly(now),
        };
    }

    public static DateTime GetCurrentPeriodStartUtc(string frequency, DateTime nowUtc)
    {
        var now = AsUtc(nowUtc);
        return frequency.ToLowerInvariant() switch
        {
            "hourly" => new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc),
            "daily" => CurrentDaily(now),
            "weekly" => CurrentWeekly(now),
            "monthly" => CurrentMonthly(now),
            _ => CurrentWeekly(now),
        };
    }

    public static DateTime GetPreviousPeriodStartUtc(string frequency, DateTime nowUtc)
    {
        var current = GetCurrentPeriodStartUtc(frequency, nowUtc);
        return frequency.ToLowerInvariant() switch
        {
            "hourly" => current.AddHours(-1),
            "daily" => current.AddDays(-1),
            "weekly" => current.AddDays(-7),
            "monthly" => current.AddMonths(-1),
            _ => current.AddDays(-7),
        };
    }

    private static DateTime NextDaily(DateTime now)
    {
        var candidate = now.Date.AddHours(ResetHourUtc);
        return candidate <= now ? candidate.AddDays(1) : candidate;
    }

    private static DateTime CurrentDaily(DateTime now)
    {
        var candidate = now.Date.AddHours(ResetHourUtc);
        return candidate > now ? candidate.AddDays(-1) : candidate;
    }

    private static DateTime NextWeekly(DateTime now)
    {
        var candidate = now.Date.AddDays(((int)DayOfWeek.Tuesday - (int)now.DayOfWeek + 7) % 7).AddHours(ResetHourUtc);
        return candidate <= now ? candidate.AddDays(7) : candidate;
    }

    private static DateTime CurrentWeekly(DateTime now)
    {
        var candidate = now.Date.AddDays(-((int)now.DayOfWeek - (int)DayOfWeek.Tuesday + 7) % 7).AddHours(ResetHourUtc);
        return candidate > now ? candidate.AddDays(-7) : candidate;
    }

    private static DateTime CurrentMonthly(DateTime now)
    {
        var candidate = new DateTime(now.Year, now.Month, 1, ResetHourUtc, 0, 0, DateTimeKind.Utc);
        return candidate > now ? candidate.AddMonths(-1) : candidate;
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
