using BratnavaFC.Domain.Entities;
using BratnavaFC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Application.Services;

public static class GuestMatchInvitations
{
    public const string Action = "guest_invited";

    public static async Task<HashSet<Guid>> MatchIdsAsync(AppDbContext db, Guid groupId, Guid playerId, Guid userId, CancellationToken ct)
    {
        var ids = await db.ParticipationActionHistory.AsNoTracking()
            .Where(h => h.GroupId == groupId && h.PlayerId == playerId && h.SubjectType == "match" && h.PerformedByAdmin &&
                (h.Action == Action || h.Action == "accepted" || h.Action == "waiting"))
            .Select(h => h.SubjectId).ToListAsync(ct);
        var applications = await db.MatchApplications.AsNoTracking()
            .Where(a => a.GroupId == groupId && a.UserId == userId &&
                (a.Status == MatchApplicationStatus.PendingPlayer || a.Status == MatchApplicationStatus.Accepted) &&
                (a.GuestPlayerId == null || a.GuestPlayerId == playerId))
            .Select(a => a.MatchId).ToListAsync(ct);
        ids.AddRange(applications);
        return ids.ToHashSet();
    }
}
