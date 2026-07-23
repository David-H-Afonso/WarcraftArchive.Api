using Microsoft.EntityFrameworkCore;
using WarcraftArchive.Api.Application.Interfaces;
using WarcraftArchive.Api.Infrastructure.Persistence;
using WarcraftArchive.Api.Contracts;
using WarcraftArchive.Api.Domain.Entities.Warcraft;
using WarcraftArchive.Api.Domain.Enums;

namespace WarcraftArchive.Api.Application.Services;

public class DashboardService : IDashboardService
{
    private readonly AppDbContext _context;

    public DashboardService(AppDbContext context) => _context = context;

    /// <summary>
    /// Aggregates all Weekly trackings grouped by status, plus the full list.
    /// Used as the home screen overview for farming progress.
    /// </summary>
    public async Task<WeeklyDashboardDto> GetWeeklyAsync(Guid ownerUserId, CancellationToken cancellationToken = default)
    {
        var items = await _context.Trackings
            .AsNoTracking()
            .Include(t => t.Character)
            .Include(t => t.Content)
            .Where(t => t.Frequency == Frequency.Weekly
                && t.Character.OwnerUserId == ownerUserId
                && t.Content.OwnerUserId == ownerUserId)
            .OrderBy(t => t.Status)
            .ThenBy(t => t.Content.Expansion)
            .ThenBy(t => t.Content.Name)
            .ToListAsync(cancellationToken);

        return new WeeklyDashboardDto(
            Total: items.Count,
            NotStarted: items.Count(t => t.Status == TrackingStatus.NotStarted),
            Pending: items.Count(t => t.Status == TrackingStatus.Pending),
            InProgress: items.Count(t => t.Status == TrackingStatus.InProgress),
            LastDay: items.Count(t => t.Status == TrackingStatus.LastDay),
            LastWeek: items.Count(t => t.Status == TrackingStatus.LastWeek),
            Finished: items.Count(t => t.Status == TrackingStatus.Finished),
            Items: items.Select(TrackingService.ToDto).ToList());
    }

    /// <summary>
    /// Counts only records where both related entities belong to the requested owner.
    /// </summary>
    public async Task<QuickStatusDashboardDto> GetQuickStatusAsync(Guid ownerUserId, CancellationToken cancellationToken = default)
    {
        var counts = await _context.Trackings
            .AsNoTracking()
            .Where(t => t.Character.OwnerUserId == ownerUserId
                     && t.Content.OwnerUserId == ownerUserId)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Total = group.Count(),
                NotStarted = group.Count(t => t.Status == TrackingStatus.NotStarted),
                Pending = group.Count(t => t.Status == TrackingStatus.Pending),
                InProgress = group.Count(t => t.Status == TrackingStatus.InProgress),
                LastDay = group.Count(t => t.Status == TrackingStatus.LastDay),
                LastWeek = group.Count(t => t.Status == TrackingStatus.LastWeek),
                Finished = group.Count(t => t.Status == TrackingStatus.Finished),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return new QuickStatusDashboardDto(
            counts?.Total ?? 0,
            counts?.NotStarted ?? 0,
            counts?.Pending ?? 0,
            counts?.InProgress ?? 0,
            counts?.LastDay ?? 0,
            counts?.LastWeek ?? 0,
            counts?.Finished ?? 0,
            DateTime.UtcNow);
    }
}
