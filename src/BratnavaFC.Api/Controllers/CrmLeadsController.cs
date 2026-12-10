using System.Security.Claims;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Enums;
using BratnavaFC.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Controllers;

[ApiController]
[Route("api/admin/crm")]
[Authorize(Roles = "GodMode")]
public sealed class CrmLeadsController(AppDbContext db, IPushService? push = null, ILogger<CrmLeadsController>? logger = null) : ControllerBase
{
    private static readonly HashSet<string> Statuses = ["novo", "contato", "negociacao", "convertido", "perdido"];
    private static readonly Dictionary<string, string> StatusLabels = new()
    {
        ["novo"] = "Novo", ["contato"] = "Em contato", ["negociacao"] = "Em negociação",
        ["convertido"] = "Convertido", ["perdido"] = "Perdido"
    };

    public sealed record LeadInput(string? GroupName, string? ContactName, string? WhatsApp,
        string? Status, string? Notes, Guid? AssignedToUserId, int? Version);

    private Guid ActorId() => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id : throw new UnauthorizedAccessException();

    [HttpGet("owners")]
    public async Task<IActionResult> Owners(CancellationToken ct)
    {
        var owners = await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.GodMode && u.Status == Status.Active)
            .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
            .Select(u => new { id = u.Id, name = (u.FirstName + " " + u.LastName).Trim() })
            .ToListAsync(ct);
        return Ok(new { data = owners });
    }

    [HttpGet("leads")]
    public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] string? status,
        [FromQuery] Guid? ownerId, [FromQuery] bool unassigned = false,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 30, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.CrmLeads.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(x => x.GroupName.ToLower().Contains(term) ||
                x.ContactName.ToLower().Contains(term) || x.WhatsApp.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
        if (ownerId.HasValue) query = query.Where(x => x.AssignedToUserId == ownerId);
        if (unassigned) query = query.Where(x => x.AssignedToUserId == null);
        var total = await query.CountAsync(ct);
        var leads = await query.OrderByDescending(x => x.UpdatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var owners = await OwnerNames(leads.Select(x => x.AssignedToUserId).OfType<Guid>(), ct);
        return Ok(new { data = new { items = leads.Select(x => LeadDto(x, owners)), total, page, pageSize } });
    }

    [HttpGet("leads/{id:guid}/activity")]
    public async Task<IActionResult> Activity(Guid id, CancellationToken ct)
    {
        if (!await db.CrmLeads.AnyAsync(x => x.Id == id, ct)) return NotFound();
        var entries = await db.CrmLeadActivities.AsNoTracking().Where(x => x.LeadId == id)
            .OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);
        var names = await OwnerNames(entries.Select(x => x.ActorUserId), ct);
        return Ok(new { data = entries.Select(x => new {
            x.Id, x.Description, x.CreatedAt, x.ActorUserId,
            actorName = names.GetValueOrDefault(x.ActorUserId, "Usuário indisponível")
        }) });
    }

    [HttpPost("leads")]
    public async Task<IActionResult> Create([FromBody] LeadInput input, CancellationToken ct)
    {
        var error = Validate(input, out var phone);
        if (error != null) return BadRequest(new { message = error });
        if (!await ValidOwner(input.AssignedToUserId, ct)) return BadRequest(new { message = "Responsável deve ser um usuário GodMode ativo." });
        var actor = ActorId();
        var lead = new CrmLeadEntity {
            GroupName = input.GroupName!.Trim(), ContactName = input.ContactName!.Trim(), WhatsApp = phone,
            Status = input.Status!, Notes = input.Notes?.Trim() ?? "", AssignedToUserId = input.AssignedToUserId,
            CreatedByUserId = actor
        };
        db.CrmLeads.Add(lead);
        db.CrmLeadActivities.Add(new CrmLeadActivityEntity { LeadId = lead.Id, ActorUserId = actor, Description = "Lead cadastrado" });
        await db.SaveChangesAsync(ct);
        await NotifyNewOwnerAsync(lead, actor, ct);
        var names = await OwnerNames(lead.AssignedToUserId.HasValue ? [lead.AssignedToUserId.Value] : [], ct);
        return StatusCode(201, new { data = LeadDto(lead, names) });
    }

    [HttpPut("leads/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] LeadInput input, CancellationToken ct)
    {
        var error = Validate(input, out var phone);
        if (error != null) return BadRequest(new { message = error });
        if (!input.Version.HasValue || input.Version < 1) return BadRequest(new { message = "Versão do lead obrigatória." });
        var lead = await db.CrmLeads.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (lead == null) return NotFound();
        if (lead.Version != input.Version) return Conflict(new { message = "Este lead foi atualizado por outra pessoa. Recarregue antes de salvar." });
        if (lead.AssignedToUserId != input.AssignedToUserId && !await ValidOwner(input.AssignedToUserId, ct))
            return BadRequest(new { message = "Responsável deve ser um usuário GodMode ativo." });

        var previousOwnerId = lead.AssignedToUserId;
        var changes = new List<string>();
        if (lead.Status != input.Status) changes.Add($"Status: {StatusLabels[lead.Status]} → {StatusLabels[input.Status!]}");
        if (lead.AssignedToUserId != input.AssignedToUserId)
        {
            var names = await OwnerNames(new[] { lead.AssignedToUserId, input.AssignedToUserId }.OfType<Guid>(), ct);
            string Name(Guid? userId) => userId.HasValue ? names.GetValueOrDefault(userId.Value, "Usuário indisponível") : "Sem responsável";
            changes.Add($"Responsável: {Name(lead.AssignedToUserId)} → {Name(input.AssignedToUserId)}");
        }
        if (lead.GroupName != input.GroupName!.Trim() || lead.ContactName != input.ContactName!.Trim() || lead.WhatsApp != phone)
            changes.Add("Dados do contato atualizados");
        if (lead.Notes != (input.Notes?.Trim() ?? "")) changes.Add("Observações atualizadas");
        if (changes.Count == 0) return Ok(new { data = LeadDto(lead, await OwnerNames(lead.AssignedToUserId.HasValue ? [lead.AssignedToUserId.Value] : [], ct)) });

        lead.GroupName = input.GroupName.Trim();
        lead.ContactName = input.ContactName!.Trim();
        lead.WhatsApp = phone;
        lead.Status = input.Status!;
        lead.Notes = input.Notes?.Trim() ?? "";
        lead.AssignedToUserId = input.AssignedToUserId;
        lead.UpdatedAt = DateTime.UtcNow;
        lead.Version++;
        db.CrmLeadActivities.Add(new CrmLeadActivityEntity {
            LeadId = lead.Id, ActorUserId = ActorId(), Description = string.Join("; ", changes)
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { message = "Este lead foi atualizado por outra pessoa. Recarregue antes de salvar." }); }
        if (previousOwnerId != lead.AssignedToUserId)
            await NotifyNewOwnerAsync(lead, ActorId(), ct);
        var owners = await OwnerNames(lead.AssignedToUserId.HasValue ? [lead.AssignedToUserId.Value] : [], ct);
        return Ok(new { data = LeadDto(lead, owners) });
    }

    private async Task NotifyNewOwnerAsync(CrmLeadEntity lead, Guid actorId, CancellationToken ct)
    {
        if (push is null || !lead.AssignedToUserId.HasValue || lead.AssignedToUserId == actorId) return;
        try
        {
            await push.SendToUserAsync(lead.AssignedToUserId.Value, "Novo lead atribuído",
                $"Você é responsável pelo acompanhamento de \"{lead.GroupName}\".",
                new Dictionary<string, string> { ["type"] = "crm_lead_assigned", ["leadId"] = lead.Id.ToString() }, ct);
        }
        catch (Exception ex) { logger?.LogWarning(ex, "Falha ao notificar responsável do lead {LeadId}.", lead.Id); }
    }

    private async Task<bool> ValidOwner(Guid? id, CancellationToken ct) => !id.HasValue ||
        await db.Users.AnyAsync(x => x.Id == id && x.Role == UserRole.GodMode && x.Status == Status.Active, ct);

    private async Task<Dictionary<Guid, string>> OwnerNames(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var distinctIds = ids.Distinct().ToArray();
        return await db.Users.AsNoTracking().Where(x => distinctIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => (x.FirstName + " " + x.LastName).Trim(), ct);
    }

    private static object LeadDto(CrmLeadEntity x, Dictionary<Guid, string> owners) => new {
        x.Id, x.GroupName, x.ContactName, x.WhatsApp, x.Status, x.Notes, x.AssignedToUserId,
        assignedToName = x.AssignedToUserId.HasValue ? owners.GetValueOrDefault(x.AssignedToUserId.Value, "Usuário indisponível") : null,
        x.CreatedByUserId, x.CreatedAt, x.UpdatedAt, x.Version
    };

    private static string? Validate(LeadInput input, out string phone)
    {
        phone = new string((input.WhatsApp ?? "").Where(char.IsAsciiDigit).ToArray());
        if (string.IsNullOrWhiteSpace(input.GroupName) || input.GroupName.Trim().Length > 160) return "Informe o nome da patota (até 160 caracteres).";
        if (string.IsNullOrWhiteSpace(input.ContactName) || input.ContactName.Trim().Length > 160) return "Informe o nome do contato (até 160 caracteres).";
        if (phone.Length is < 10 or > 15) return "Informe um WhatsApp com DDD ou código do país (10 a 15 dígitos).";
        if (input.Status == null || !Statuses.Contains(input.Status)) return "Selecione um status válido.";
        if (input.Notes?.Length > 4000) return "As observações devem ter até 4.000 caracteres.";
        return null;
    }
}
