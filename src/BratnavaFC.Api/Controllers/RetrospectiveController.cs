using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Common;
using BratnavaFC.Domain.Dtos.Retrospective;
using BratnavaFC.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Controllers;

/// <summary>Retrospectiva individual da temporada (docs/retrospectiva/RETROSPECTIVA.md).</summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "User,Admin,GodMode")]
public sealed class RetrospectiveController : GroupAuthorizedController
{
    private readonly IPlayerRetrospectiveService _retrospective;
    private readonly AppDbContext _db;

    public RetrospectiveController(IPlayerRetrospectiveService retrospective, AppDbContext db)
    {
        _retrospective = retrospective;
        _db = db;
    }

    private async Task<bool> IsParticipant(Guid groupId, CancellationToken ct)
    {
        if (await IsGroupAdminAsync(groupId, _db, ct)) return true;
        var userId = GetCurrentUserId();
        return userId.HasValue && await _db.Players.AnyAsync(p => p.GroupId == groupId &&
            p.UserId == userId && p.Status == Domain.Enums.Status.Active, ct);
    }

    [HttpGet("available-groups")]
    public async Task<IActionResult> AvailableGroups(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue) return Unauthorized();
        var groups = await _db.Groups.AsNoTracking()
            .Where(g => g.RetrospectiveEnabled &&
                (_db.Players.Any(p => p.GroupId == g.Id && p.UserId == userId && p.Status == Domain.Enums.Status.Active) ||
                 _db.GroupAdmins.Any(a => a.GroupId == g.Id && a.UserId == userId)))
            .OrderBy(g => g.Name).Select(g => new { id = g.Id, name = g.Name }).ToListAsync(ct);
        return Ok(groups);
    }

    [HttpGet("group/{groupId:guid}/access")]
    public async Task<IActionResult> Access(Guid groupId, CancellationToken ct)
    {
        if (!await IsParticipant(groupId, ct)) return Forbid();
        var enabled = await _db.Groups.AsNoTracking().Where(g => g.Id == groupId)
            .Select(g => (bool?)g.RetrospectiveEnabled).FirstOrDefaultAsync(ct);
        return enabled is null ? NotFound() : Ok(new { enabled });
    }

    /// <summary>
    /// Em patotas liberadas, participantes veem a retrospectiva de qualquer jogador (playerId;
    /// sem ele, a do próprio participante, ou o primeiro jogador). A resposta traz a lista para escolher.
    /// Período: year (padrão: o atual, ou o último com jogos) ou from/to (datas inclusivas, Brasília).
    /// </summary>
    [HttpGet("group/{groupId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PlayerRetrospectiveDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(
        [FromRoute] Guid groupId,
        [FromQuery] Guid? playerId,
        [FromQuery] int? year,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken ct)
    {
        if (!await IsParticipant(groupId, ct)) return Forbid();
        if (!await _db.Groups.AsNoTracking().AnyAsync(g => g.Id == groupId && g.RetrospectiveEnabled, ct)) return Forbid();

        var targetId = playerId;
        if (targetId is null)
        {
            var userId = GetCurrentUserId();
            targetId = userId is null ? null : await _db.Players.AsNoTracking()
                .Where(p => p.GroupId == groupId && p.UserId == userId)
                .Select(p => (Guid?)p.Id)
                .FirstOrDefaultAsync(ct);
        }

        // Administrador que não joga na patota começa pelo primeiro jogador.
        targetId ??= await _db.Players.AsNoTracking()
            .Where(p => p.GroupId == groupId)
            .OrderBy(p => p.Name)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
        if (targetId is null)
            return ToResponse(Result<PlayerRetrospectiveDto>.Fail("A patota ainda não tem jogadores.", ResultStatus.NotFound));

        var result = await _retrospective.GetAsync(groupId, targetId.Value, year, from, to, withPlayerList: true, ct);
        return ToResponse(result);
    }
}
