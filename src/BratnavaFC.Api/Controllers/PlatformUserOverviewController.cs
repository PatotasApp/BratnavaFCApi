using BratnavaFC.Domain.Enums;
using BratnavaFC.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Controllers;

/// <summary>
/// Visão consolidada de um usuário para o administrador da plataforma: dados da conta,
/// última atividade e todas as patotas em que ele aparece (jogador, admin, financeiro ou
/// criador). Fica fora da listagem de usuários porque exige várias consultas.
/// Nunca devolve senha, UID do Firebase nem o conteúdo de tokens.
/// </summary>
[ApiController]
[Route("api/admin/users/{userId:guid}/overview")]
[Authorize(Roles = "GodMode")]
public sealed class PlatformUserOverviewController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id, u.FirstName, u.LastName, u.UserName, u.Email, u.Phone, u.BirthDate,
                role = (int)u.Role, status = (int)u.Status, u.CreateDate, u.InactivatedAt,
                migratedToFirebase = u.FirebaseUid != null,
            })
            .SingleOrDefaultAsync(ct);
        if (user is null) return NotFound(new { error = "Usuário não encontrado." });

        var lastSeen = await db.PlatformUserActivity.AsNoTracking().Where(x => x.UserId == userId)
            .Select(x => (DateTime?)x.LastSeenAt).SingleOrDefaultAsync(ct);
        var trackingSince = await db.PlatformAnalyticsCoverage.AsNoTracking().Where(x => x.Id == 1)
            .Select(x => (DateTime?)x.StartedAt).SingleOrDefaultAsync(ct);

        var players = await db.Players.AsNoTracking().Where(p => p.UserId == userId)
            .Select(p => new { p.GroupId, playerName = p.Name, playerStatus = (int)p.Status, p.IsGuest, p.IsGoalkeeper, p.JoinedAt })
            .ToListAsync(ct);
        var adminIn = await db.GroupAdmins.AsNoTracking().Where(a => a.UserId == userId).Select(a => a.GroupId).ToListAsync(ct);
        var financeiroIn = await db.GroupFinanceiros.AsNoTracking().Where(f => f.UserId == userId).Select(f => f.GroupId).ToListAsync(ct);
        var createdIn = await db.Groups.AsNoTracking().Where(g => g.CreatedByUserId == userId).Select(g => g.Id).ToListAsync(ct);

        var groupIds = players.Select(p => p.GroupId).Concat(adminIn).Concat(financeiroIn).Concat(createdIn).Distinct().ToList();

        var groups = await db.Groups.AsNoTracking().Where(g => groupIds.Contains(g.Id))
            .Select(g => new
            {
                g.Id, g.Name, status = (int)g.Status, g.CreateDate,
                playersCount = g.Players.Count(),
                adminsCount = g.Admins.Count(),
            })
            .ToListAsync(ct);

        var billings = await db.GroupBillings.AsNoTracking().Where(b => groupIds.Contains(b.GroupId))
            .Select(b => new { b.GroupId, b.TrialEndsAt, b.PaidUntil, b.HasPaidPeriod, b.IsLifetime })
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        string BillingState(Guid groupId)
        {
            var b = billings.FirstOrDefault(x => x.GroupId == groupId);
            if (b is null) return "none";
            if (b.IsLifetime) return "lifetime";
            if (b.PaidUntil is { } paid && paid > now) return "paid";
            if (b.TrialEndsAt > now) return "trial";
            return "expired";
        }

        var items = groups.Select(g =>
        {
            var membership = players.Where(p => p.GroupId == g.Id).ToList();
            var player = membership.FirstOrDefault();
            return new
            {
                groupId = g.Id,
                groupName = g.Name,
                groupStatus = g.status,
                groupCreatedAt = g.CreateDate,
                playersCount = g.playersCount,
                isCreator = createdIn.Contains(g.Id),
                isAdmin = adminIn.Contains(g.Id),
                isFinanceiro = financeiroIn.Contains(g.Id),
                isPlayer = player is not null,
                playerStatus = player?.playerStatus,
                isGuest = player?.IsGuest ?? false,
                isGoalkeeper = player?.IsGoalkeeper ?? false,
                joinedAt = player?.JoinedAt,
                billing = BillingState(g.Id),
                // Patota criada por ele em que ele não é mais admin nem jogador: ninguém
                // responde por ela. É o caso que o administrador quer enxergar.
                orphaned = createdIn.Contains(g.Id) && !adminIn.Contains(g.Id) && g.adminsCount == 0,
            };
        })
        .OrderByDescending(x => x.isCreator).ThenByDescending(x => x.isAdmin).ThenBy(x => x.groupName)
        .ToList();

        return Ok(new
        {
            data = new
            {
                user,
                lastSeenAt = lastSeen,
                trackingSince,
                summary = new
                {
                    groups = items.Count,
                    created = items.Count(x => x.isCreator),
                    admin = items.Count(x => x.isAdmin),
                    financeiro = items.Count(x => x.isFinanceiro),
                    player = items.Count(x => x.isPlayer),
                },
                groups = items,
            },
        });
    }
}
