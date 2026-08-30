using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;

namespace WarcraftArchive.Api.Application.Services;

public static class TrackingResetTransitions
{
    public static bool Apply(Tracking tracking, DateTime nowUtc)
    {
        var frequency = tracking.Frequency.ToString().ToLowerInvariant();
        var currentPeriod = WowResetSchedule.GetCurrentPeriodStartUtc(frequency, nowUtc);
        var previousPeriod = WowResetSchedule.GetPreviousPeriodStartUtc(frequency, nowUtc);
        var changed = false;

        if (tracking.Status == TrackingStatus.Finished)
        {
            var completedAt = AsUtc(tracking.LastCompletedAt ?? tracking.UpdatedAt);
            if (completedAt < currentPeriod)
            {
                tracking.Status = completedAt >= previousPeriod
                    ? PreviousPeriodStatus(tracking.Frequency)
                    : TrackingStatus.NotStarted;
                changed = true;
            }
        }
        else if (tracking.Status is TrackingStatus.LastDay or TrackingStatus.LastWeek)
        {
            var completedAt = AsUtc(tracking.LastCompletedAt ?? tracking.UpdatedAt);
            if (completedAt < previousPeriod)
            {
                tracking.Status = TrackingStatus.NotStarted;
                changed = true;
            }
        }
        else if (tracking.Status is TrackingStatus.Pending or TrackingStatus.InProgress)
        {
            if (AsUtc(tracking.UpdatedAt) < currentPeriod)
            {
                tracking.Status = TrackingStatus.NotStarted;
                changed = true;
            }
        }

        return changed;
    }

    private static TrackingStatus PreviousPeriodStatus(Frequency frequency) => frequency switch
    {
        Frequency.Daily => TrackingStatus.LastDay,
        Frequency.Weekly => TrackingStatus.LastWeek,
        _ => TrackingStatus.NotStarted,
    };

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
