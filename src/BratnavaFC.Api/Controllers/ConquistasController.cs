using BratnavaFC.Application.Abstractions;
using BratnavaFC.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "User,Admin,GodMode")]
public sealed class ConquistasController : GroupAuthorizedController
{
    private readonly IConquistaService _conquistas;
    private readonly IConquistaProjectionService _projection;
    private readonly AppDbContext _db;

    public ConquistasController(IConquistaService conquistas, IConquistaProjectionService projection, AppDbContext db)
    {
        _conquistas = conquistas;
        _projection = projection;
        _db = db;
    }

    [HttpGet("available-groups")]
    public async Task<IActionResult> AvailableGroups(CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue) return Unauthorized();
        var groups = await _db.Players.AsNoTracking()
            .Where(p => p.UserId == userId && p.Status == Domain.Enums.Status.Active)
            .Select(p => new { id = p.GroupId, name = p.Group.Name, playerId = p.Id })
            .OrderBy(p => p.name).ToListAsync(ct);
        return Ok(groups);
    }

    /// <summary>Conquistas dos participantes da patota.</summary>
    [HttpGet("group/{groupId:guid}")]
    public async Task<IActionResult> GetGroup(Guid groupId, [FromQuery] Guid? seasonId, CancellationToken ct)
    {
        var hasGroupAccess = await IsGroupMemberAsync(groupId, _db, ct);
        var userId = GetCurrentUserId();
        if (!hasGroupAccess)
        {
            if (!userId.HasValue || !await _db.Players.AnyAsync(p => p.GroupId == groupId &&
                p.UserId == userId && p.IsGuest && p.Status == Domain.Enums.Status.Active, ct)) return Forbid();
        }

        var data = await _conquistas.GetGroupConquistasAsync(groupId, seasonId, ct);
        if (!hasGroupAccess) data.Players = data.Players.Where(p => p.UserId == userId).ToList();
        return Ok(new { data });
    }

    [HttpPost("group/{groupId:guid}/rebuild")]
    public async Task<IActionResult> Rebuild(Guid groupId, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        await _projection.RebuildGroupAsync(groupId, ct);
        return Ok(new { message = "Projeções reconstruídas com sucesso." });
    }
}
