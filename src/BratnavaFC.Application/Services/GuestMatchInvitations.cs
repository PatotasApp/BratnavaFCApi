using BratnavaFC.Domain.Entities;
using BratnavaFC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Application.Services;

public static class GuestMatchInvitations
{
    public const string Action = "guest_invited";
    public const string CancelAction = "guest_invite_cancelled";

    public static async Task<HashSet<Guid>> MatchIdsAsync(AppDbContext db, Guid groupId, Guid playerId, Guid userId, CancellationToken ct)
    {
        var events = await db.ParticipationActionHistory.AsNoTracking()
            .Where(h => h.GroupId == groupId && h.PlayerId == playerId && h.SubjectType == "match" && h.PerformedByAdmin &&
                (h.Action == Action || h.Action == CancelAction || h.Action == "accepted" || h.Action == "waiting"))
            .Select(h => new { h.SubjectId, h.Action, h.CreateDate, h.Id }).ToListAsync(ct);
        var ids = events.GroupBy(h => h.SubjectId)
            .Where(g => g.OrderByDescending(h => h.CreateDate).ThenByDescending(h => h.Id).First().Action != CancelAction)
            .Select(g => g.Key).ToHashSet();
        var applications = await db.MatchApplications.AsNoTracking()
            .Where(a => a.GroupId == groupId && a.UserId == userId &&
                (a.Status == MatchApplicationStatus.PendingPlayer || a.Status == MatchApplicationStatus.Accepted) &&
                (a.GuestPlayerId == null || a.GuestPlayerId == playerId))
            .Select(a => a.MatchId).ToListAsync(ct);
        ids.UnionWith(applications);
        return ids;
    }
}
