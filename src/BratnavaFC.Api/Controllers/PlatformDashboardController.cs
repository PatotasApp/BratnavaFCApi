using BratnavaFC.Domain.Enums;
using BratnavaFC.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Controllers;

[ApiController]
[Route("api/admin/dashboard")]
[Authorize(Roles = "GodMode")]
public sealed class PlatformDashboardController(AppDbContext db) : ControllerBase
{
    private static readonly int[] Periods = [1, 7, 30, 90, 365];

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var since = now.AddDays(-365);
        var coverage = await db.PlatformAnalyticsCoverage.AsNoTracking().Where(x => x.Id == 1)
            .Select(x => (DateTime?)x.StartedAt).SingleOrDefaultAsync(ct);

        // Contagens no banco evitam truncamento pela paginação das telas de gestão.
        var totalUsers = await db.Users.AsNoTracking().CountAsync(ct);
        var activeAccounts = await db.Users.AsNoTracking().CountAsync(x => x.Status == Status.Active, ct);
        var totalGroups = await db.Groups.AsNoTracking().CountAsync(ct);
        var activeGroups = await db.Groups.AsNoTracking().CountAsync(x => x.Status == Status.Active, ct);
        var totalPlayers = await db.Players.AsNoTracking().CountAsync(ct);

        var userDates = await db.Users.AsNoTracking().Where(x => x.CreateDate >= since && x.CreateDate <= now)
            .Select(x => x.CreateDate).ToListAsync(ct);
        var groupDates = await db.Groups.AsNoTracking().Where(x => x.CreateDate >= since && x.CreateDate <= now)
            .Select(x => x.CreateDate).ToListAsync(ct);
        var activityDates = await db.PlatformUserActivity.AsNoTracking().Where(x => x.LastSeenAt >= since && x.LastSeenAt <= now)
            .Select(x => x.LastSeenAt).ToListAsync(ct);
        var deletionDates = await db.PlatformAccountDeletions.AsNoTracking().Where(x => x.DeletedAt >= since && x.DeletedAt <= now)
            .Select(x => x.DeletedAt).ToListAsync(ct);
        var purchases = await db.BillingPurchases.AsNoTracking()
            .Where(x => x.Environment == "Production" && x.State == BillingPurchaseState.Confirmed && x.PurchasedAt >= since && x.PurchasedAt <= now)
            .Select(x => new { x.PurchasedAt, x.PriceMicros, x.Currency }).ToListAsync(ct);

        var periods = Periods.Select(days => {
            var start = now.AddDays(-days);
            var sales = purchases.Where(x => x.PurchasedAt >= start).ToList();
            return new {
                days,
                newUsers = userDates.Count(x => x >= start),
                activeUsers = activityDates.Count(x => x >= start),
                deletedAccounts = deletionDates.Count(x => x >= start),
                newGroups = groupDates.Count(x => x >= start),
                purchases = sales.Count,
                missingPrice = sales.Count(x => !x.PriceMicros.HasValue || string.IsNullOrWhiteSpace(x.Currency)),
                revenue = sales.Where(x => x.PriceMicros.HasValue && !string.IsNullOrWhiteSpace(x.Currency))
                    .GroupBy(x => x.Currency!.Trim().ToUpperInvariant())
                    .Select(g => new { currency = g.Key, amount = g.Sum(x => (decimal)x.PriceMicros!.Value) / 1_000_000m })
                    .OrderBy(x => x.currency).ToList(),
                activityComplete = coverage.HasValue && coverage.Value <= start,
                deletionsComplete = coverage.HasValue && coverage.Value <= start,
            };
        }).ToList();

        return Ok(new { data = new {
            generatedAt = now, trackingSince = coverage,
            totals = new { totalUsers, activeAccounts, totalGroups, activeGroups, totalPlayers },
            periods,
        } });
    }
}
