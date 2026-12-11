using System.Security.Claims;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Enums;
using BratnavaFC.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Controllers;

[ApiController]
[Route("api/group-join-requests")]
[Authorize(Roles = "User,Admin,GodMode")]
[EnableRateLimiting("PerUser")]
public sealed class GroupJoinRequestsController(AppDbContext db, IMatchService matches, IPushService push, ILogger<GroupJoinRequestsController> logger) : ControllerBase
{
    public sealed record CodeInput(string Code);
    public sealed record DecisionInput(GroupJoinMemberType MemberType);
    private Guid CurrentUser => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private Task<bool> IsAdmin(Guid groupId, CancellationToken ct) => User.IsInRole("GodMode")
        ? Task.FromResult(true)
        : db.GroupAdmins.AnyAsync(a => a.GroupId == groupId && a.UserId == CurrentUser, ct);

    [HttpPost("lookup")]
    public async Task<IActionResult> Lookup(CodeInput input, CancellationToken ct)
    {
        var code = (input.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length != 8 || code.Any(c => !char.IsAsciiLetterOrDigit(c)))
            return BadRequest(new { message = "Informe o código completo da patota." });
        var group = await db.Groups.AsNoTracking().Where(g => g.Code == code && g.Status == Status.Active)
            .Select(g => new { g.Id, g.Name, g.LogoKey }).FirstOrDefaultAsync(ct);
        if (group is null) return NotFound(new { message = "Código inválido ou expirado." });
        var membership = await db.Players.AsNoTracking().AnyAsync(p => p.GroupId == group.Id && p.UserId == CurrentUser && p.Status == Status.Active && (!p.IsGuest || p.GuestHasGroupAccess), ct)
            || await db.GroupAdmins.AsNoTracking().AnyAsync(a => a.GroupId == group.Id && a.UserId == CurrentUser, ct);
        var pending = await db.GroupJoinRequests.AsNoTracking().Where(r => r.GroupId == group.Id && r.UserId == CurrentUser && r.Status == GroupJoinRequestStatus.Pending).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
        return Ok(new { group.Id, group.Name, alreadyMember = membership, pendingRequestId = pending });
    }

    [HttpPost]
    public async Task<IActionResult> Create(CodeInput input, CancellationToken ct)
    {
        var code = (input.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length != 8 || code.Any(c => !char.IsAsciiLetterOrDigit(c))) return BadRequest(new { message = "Informe o código completo da patota." });
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Code == code && g.Status == Status.Active, ct);
        if (group is null) return NotFound(new { message = "Código inválido ou expirado." });
        if (await db.Players.AnyAsync(p => p.GroupId == group.Id && p.UserId == CurrentUser && p.Status == Status.Active && (!p.IsGuest || p.GuestHasGroupAccess), ct))
            return Conflict(new { message = "Você já participa desta patota." });
        if (await db.GroupAdmins.AnyAsync(a => a.GroupId == group.Id && a.UserId == CurrentUser, ct))
            return Conflict(new { message = "Você já administra esta patota." });
        var existing = await db.GroupJoinRequests.FirstOrDefaultAsync(r => r.GroupId == group.Id && r.UserId == CurrentUser && r.Status == GroupJoinRequestStatus.Pending, ct);
        if (existing is not null) return Ok(new { id = existing.Id, groupId = group.Id, status = "pending" });
        var request = new GroupJoinRequestEntity(group.Id, CurrentUser);
        db.GroupJoinRequests.Add(request);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Conflict(new { message = "Já existe uma solicitação pendente." }); }
        try { await push.SendToGroupAdminsAsync(group.Id, "Solicitação de entrada", "Uma pessoa solicitou entrada na patota.", new() { ["type"] = "group_join_request", ["groupId"] = group.Id.ToString() }, ct); }
        catch (Exception ex) { logger.LogWarning(ex, "Não foi possível notificar administradores sobre a solicitação {RequestId}", request.Id); }
        return Ok(new { id = request.Id, groupId = group.Id, status = "pending" });
    }

    [HttpGet("mine")]
    public async Task<IActionResult> Mine(CancellationToken ct) => Ok(await (from r in db.GroupJoinRequests.AsNoTracking()
        join g in db.Groups.AsNoTracking() on r.GroupId equals g.Id
        where r.UserId == CurrentUser && r.Status == GroupJoinRequestStatus.Pending
        orderby r.CreateDate descending
        select new { r.Id, r.GroupId, groupName = g.Name, r.CreateDate }).ToListAsync(ct));

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        var request = await db.GroupJoinRequests.FirstOrDefaultAsync(r => r.Id == id && r.UserId == CurrentUser, ct);
        if (request is null) return NotFound();
        if (request.Status != GroupJoinRequestStatus.Pending) return Conflict(new { message = "Solicitação já encerrada." });
        request.Cancel();
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "A solicitação já foi atualizada. Recarregue a tela." }); }
        return Ok();
    }

    [HttpGet("group/{groupId:guid}")]
    public async Task<IActionResult> Group(Guid groupId, CancellationToken ct)
    {
        if (!await IsAdmin(groupId, ct)) return Forbid();
        return Ok(await (from r in db.GroupJoinRequests.AsNoTracking()
            join u in db.Users.AsNoTracking() on r.UserId equals u.Id
            where r.GroupId == groupId && r.Status == GroupJoinRequestStatus.Pending
            orderby r.CreateDate
            select new { r.Id, r.UserId, name = (u.FirstName + " " + u.LastName).Trim(), u.UserName, r.CreateDate }).ToListAsync(ct));
    }

    [HttpPost("group/{groupId:guid}/{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid groupId, Guid id, CancellationToken ct)
    {
        if (!await IsAdmin(groupId, ct)) return Forbid();
        var request = await db.GroupJoinRequests.FirstOrDefaultAsync(r => r.Id == id && r.GroupId == groupId, ct);
        if (request is null) return NotFound();
        if (request.Status != GroupJoinRequestStatus.Pending) return Conflict();
        request.Reject(CurrentUser);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "A solicitação já foi atualizada. Recarregue a tela." }); }
        try { await push.SendToUserAsync(request.UserId, "Solicitação de entrada", "Sua solicitação de entrada não foi aprovada.", new() { ["type"] = "group_join_decision", ["groupId"] = groupId.ToString() }, ct); }
        catch (Exception ex) { logger.LogWarning(ex, "Não foi possível notificar o resultado da solicitação {RequestId}", request.Id); }
        return Ok();
    }

    [HttpPost("group/{groupId:guid}/{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid groupId, Guid id, DecisionInput input, CancellationToken ct)
    {
        if (!await IsAdmin(groupId, ct)) return Forbid();
        if (!Enum.IsDefined(input.MemberType)) return BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var request = await db.GroupJoinRequests.FirstOrDefaultAsync(r => r.Id == id && r.GroupId == groupId, ct);
        if (request is null) return NotFound();
        if (request.Status != GroupJoinRequestStatus.Pending) return Conflict();
        if (!await db.Groups.AnyAsync(g => g.Id == groupId && g.Status == Status.Active, ct)) return Conflict(new { message = "Patota indisponível." });
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId && u.Status == Status.Active, ct);
        if (user is null) return Conflict(new { message = "Conta indisponível." });
        var player = await db.Players.FirstOrDefaultAsync(p => p.GroupId == groupId && p.UserId == request.UserId, ct);
        if (player is not null && player.Status != Status.Active) return Conflict(new { message = "Existe um cadastro inativo; reative-o antes de aprovar." });
        if (player is not null && !player.IsGuest) return Conflict(new { message = "Usuário já é mensalista." });
        var guest = input.MemberType == GroupJoinMemberType.Guest;
        if (player is null)
        {
            player = new PlayerEntity(($"{user.FirstName} {user.LastName}").Trim(), user.Id, groupId, 0, false, guest, Status.Active);
            db.Players.Add(player);
        }
        else player.SetIsGuest(guest);
        if (guest) player.SetGuestGroupAccess(true);
        else player.SetJoinedAt(DateTime.UtcNow);
        request.Approve(CurrentUser, input.MemberType);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "A solicitação já foi atualizada. Recarregue a tela." }); }
        var sync = await matches.SyncPlayerIntoActiveMatchesAsync(groupId, player.Id, ct);
        if (!sync.Success) return Conflict(new { message = "Não foi possível sincronizar o jogador nas partidas. Tente novamente." });
        await tx.CommitAsync(ct);
        try { await push.SendToUserAsync(request.UserId, "Solicitação aprovada", "Sua entrada na patota foi aprovada.", new() { ["type"] = "group_join_decision", ["groupId"] = groupId.ToString() }, ct); }
        catch (Exception ex) { logger.LogWarning(ex, "Não foi possível notificar a aprovação da solicitação {RequestId}", request.Id); }
        return Ok();
    }
}
