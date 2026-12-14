using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Enums;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Infrastructure.Data;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BratnavaFC.Application.Services;

/// <summary>Lembra o responsável de leads abertos há pelo menos três dias sem atualização.</summary>
public sealed class CrmLeadReminderJob(AppDbContext db, IPushService push, ILogger<CrmLeadReminderJob> logger)
{
    private const string ReminderActivity = "Lembrete automático de acompanhamento";
    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var staleBefore = now.AddDays(-3);
        var notifiedSince = now.AddDays(-7);
        var leads = await (from lead in db.CrmLeads.AsNoTracking()
                           join owner in db.Users.AsNoTracking() on lead.AssignedToUserId equals (Guid?)owner.Id
                           where lead.UpdatedAt <= staleBefore && lead.Status != "convertido" && lead.Status != "perdido"
                                 && owner.Role == UserRole.GodMode && owner.Status == Status.Active
                           select new { lead.Id, lead.GroupName, OwnerId = owner.Id }).ToListAsync(ct);

        foreach (var lead in leads)
        {
            var alreadySent = await db.CrmLeadActivities.AsNoTracking().AnyAsync(activity =>
                activity.LeadId == lead.Id && activity.ActorUserId == lead.OwnerId &&
                activity.Description == ReminderActivity && activity.CreatedAt > notifiedSince, ct);
            if (alreadySent) continue;
            try
            {
                // O histórico do lead não é apagado quando a pessoa exclui o aviso do sininho.
                // Registra antes do envio para respeitar o limite mesmo após reinícios.
                db.CrmLeadActivities.Add(new CrmLeadActivityEntity {
                    LeadId = lead.Id, ActorUserId = lead.OwnerId, Description = ReminderActivity, CreatedAt = now
                });
                await db.SaveChangesAsync(ct);
                await push.SendToUserAsync(lead.OwnerId, "Lead aguardando acompanhamento",
                    $"O lead \"{lead.GroupName}\" está há pelo menos 3 dias sem atualização.",
                    new Dictionary<string, string> { ["type"] = "crm_lead_reminder", ["leadId"] = lead.Id.ToString() }, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Falha ao lembrar o responsável do lead {LeadId}.", lead.Id);
            }
        }
    }
}
