using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Common;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Infrastructure.Data;
using FirebaseAdmin.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BratnavaFC.Application.Services;

public class PushService : IPushService
{
    private readonly AppDbContext _context;
    private readonly ILogger<PushService> _logger;

    public PushService(AppDbContext context, ILogger<PushService> logger)
    {
        _context = context;
        _logger = logger;
    }

    // ── Registro de token ─────────────────────────────────────────────────────

    public async Task<Result> RegisterTokenAsync(
        Guid userId, string token, string platform, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(token))
                return Result.Fail("Token é obrigatório.");

            platform = platform.ToLowerInvariant().Trim();
            if (platform != "android" && platform != "ios")
                return Result.Fail("Platform deve ser 'android' ou 'ios'.");

            // Mantemos o histórico por usuário, mas somente o vínculo da conta
            // atualmente autenticada permanece ativo neste dispositivo.
            var tokenRows = await _context.PushTokens
                .Where(t => t.Token == token)
                .ToListAsync(cancellationToken);
            var existing = tokenRows.FirstOrDefault(t => t.UserId == userId);

            // Uma instalação possui uma única conta ativa. Vínculos anteriores
            // deste aparelho não podem continuar recebendo notificações.
            foreach (var otherOwner in tokenRows.Where(t => t.UserId != userId && t.IsActive))
                otherOwner.Deactivate();

            if (existing is not null)
            {
                // Linha já existe para este usuário — apenas reativar
                existing.Reactivate();
            }
            else
            {
                // Primeiro registro deste par (usuário, token)
                var newToken = new PushTokenEntity(userId, token, platform);
                _context.PushTokens.Add(newToken);
            }

            await _context.SaveChangesAsync(cancellationToken);
            return Result.Ok("Token registrado com sucesso.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao registrar push token para usuário {UserId}.", userId);
            throw;
        }
    }

    // ── Envio de notificações ─────────────────────────────────────────────────

    public async Task<Result> UnregisterTokenAsync(
        Guid userId, string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
            return Result.Fail("Token é obrigatório.");

        var rows = await _context.PushTokens
            .Where(t => t.UserId == userId && t.Token == token && t.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
            row.Deactivate();

        await _context.SaveChangesAsync(cancellationToken);
        return Result.Ok("Token desregistrado com sucesso.");
    }

    public async Task SendToUserAsync(
        Guid userId, string title, string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default,
        Guid? groupId = null)
    {
        groupId ??= GroupIdFromData(data);
        if ((await FilterGuestRecipientsAsync([userId], groupId, data, cancellationToken)).Count == 0) return;
        var tokens = await _context.PushTokens
            .Where(t => t.UserId == userId && t.IsActive)
            .Select(t => t.Token)
            .ToListAsync(cancellationToken);

        _logger.LogInformation(
            "[Push] SendToUser userId={UserId} | tokens={Count} | title={Title}",
            userId, tokens.Count, title);

        var prefixedTitle = groupId.HasValue
            ? await PrefixWithGroupNameAsync(title, groupId.Value, cancellationToken)
            : title;

        // Mantém o destinatário e a patota no payload para rastreamento e
        // roteamento. O groupId não pode existir apenas na coluna do inbox:
        // o FCM e o app também dependem dele para trocar o contexto ativo.
        var enrichedData = EnrichContext(data, userId, groupId);

        // Persiste na caixa de entrada independente de ter token ativo
        await PersistAsync([userId], groupId, prefixedTitle, body, enrichedData, cancellationToken);

        if (tokens.Count == 0)
        {
            _logger.LogWarning("[Push] Nenhum token ativo para usuário {UserId}. Push ignorado, notificação salva.", userId);
            return;
        }

        await SendToTokensAsync(tokens, prefixedTitle, body, enrichedData, cancellationToken);
    }

    public async Task SendDataOnlyToGroupAsync(
        Guid groupId, Dictionary<string, string> data,
        CancellationToken cancellationToken = default)
    {
        data = EnrichContext(data, groupId: groupId);

        // Prefixa o title dentro do data dict com o nome do grupo
        if (data.TryGetValue("title", out var rawTitle))
        {
            data["title"] = await PrefixWithGroupNameAsync(rawTitle, groupId, cancellationToken);
        }

        var userIds = await _context.Players
            .Where(p => p.GroupId == groupId && p.UserId != null && (!p.IsGuest || (p.GuestHasGroupAccess && p.Status == Domain.Enums.Status.Active)))
            .Select(p => p.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        userIds = await FilterGuestRecipientsAsync(userIds, groupId, data, cancellationToken);

        // Persiste no sininho usando title/body do payload data
        data.TryGetValue("title", out var inboxTitle);
        data.TryGetValue("body",  out var inboxBody);
        data.TryGetValue("type",  out var inboxType);
        if (!string.IsNullOrEmpty(inboxTitle))
            await PersistAsync(userIds, groupId, inboxTitle, inboxBody ?? string.Empty, data, cancellationToken, inboxType);

        if (userIds.Count == 0)
        {
            _logger.LogWarning("[Push DataOnly] Grupo {GroupId} não possui usuários destinatários.", groupId);
            return;
        }

        var tokens = await _context.PushTokens
            .Where(t => userIds.Contains(t.UserId) && t.IsActive)
            .Select(t => t.Token)
            .ToListAsync(cancellationToken);

        if (tokens.Count == 0)
        {
            _logger.LogWarning(
                "[Push DataOnly] Nenhum token ativo para {UserCount} usuários do grupo {GroupId}.",
                userIds.Count, groupId);
            return;
        }

        // Envia sem campo Notification — o Flutter exibe a notificação local com botões
        var tokenList = tokens.Distinct().ToList();
        const int batchSize = 500;
        var batches = tokenList
            .Select((t, i) => (t, i))
            .GroupBy(x => x.i / batchSize)
            .Select(g => g.Select(x => x.t).ToList());

        foreach (var batch in batches)
        {
            var message = new MulticastMessage
            {
                Tokens      = batch,
                Notification = null,   // data-only: sem banner automático do sistema
                Data        = data,
                Android     = new AndroidConfig { Priority = Priority.High },
                Apns        = new ApnsConfig
                {
                    Aps = new Aps { ContentAvailable = true }, // acorda o handler no iOS
                },
            };

            try
            {
                var response = await FirebaseMessaging.DefaultInstance
                    .SendEachForMulticastAsync(message, cancellationToken);
                _logger.LogInformation(
                    "[Push DataOnly] FCM batch: {S} enviados, {F} falhas.",
                    response.SuccessCount, response.FailureCount);

                var invalid = new List<string>();
                for (int i = 0; i < response.Responses.Count; i++)
                {
                    if (response.Responses[i].IsSuccess) continue;
                    var code = response.Responses[i].Exception?.MessagingErrorCode;
                    if (code is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument)
                        invalid.Add(batch[i]);
                }
                if (invalid.Count > 0)
                    await DeactivateTokensAsync(invalid, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao enviar batch data-only via FCM.");
            }
        }
    }

    public async Task SendDataOnlyToUsersAsync(
        List<Guid> userIds,
        Dictionary<string, string> data,
        Guid? groupId = null,
        CancellationToken cancellationToken = default)
    {
        groupId ??= GroupIdFromData(data);
        userIds = await FilterGuestRecipientsAsync(userIds, groupId, data, cancellationToken);
        if (userIds.Count == 0)
        {
            _logger.LogWarning("[Push DataOnly] Nenhum usuário destinatário para a notificação.");
            return;
        }

        data = EnrichContext(data, groupId: groupId);

        if (groupId.HasValue && data.TryGetValue("title", out var rawTitle))
        {
            data["title"] = await PrefixWithGroupNameAsync(rawTitle, groupId.Value, cancellationToken);
        }

        // Persiste no sininho a partir das chaves title/body do payload
        data.TryGetValue("title", out var inboxTitle);
        data.TryGetValue("body",  out var inboxBody);
        data.TryGetValue("type",  out var inboxType);
        if (!string.IsNullOrEmpty(inboxTitle))
            await PersistAsync(userIds, groupId, inboxTitle, inboxBody ?? string.Empty, data, cancellationToken, inboxType);

        var tokens = await _context.PushTokens
            .Where(t => userIds.Contains(t.UserId) && t.IsActive)
            .Select(t => t.Token)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (tokens.Count == 0) return;

        const int batchSize = 500;
        var batches = tokens
            .Select((t, i) => (t, i))
            .GroupBy(x => x.i / batchSize)
            .Select(g => g.Select(x => x.t).ToList());

        foreach (var batch in batches)
        {
            var message = new MulticastMessage
            {
                Tokens       = batch,
                Notification = null,
                Data         = data,
                Android      = new AndroidConfig { Priority = Priority.High },
                Apns         = new ApnsConfig { Aps = new Aps { ContentAvailable = true } },
            };

            try
            {
                var response = await FirebaseMessaging.DefaultInstance
                    .SendEachForMulticastAsync(message, cancellationToken);

                var invalid = batch
                    .Where((_, i) => !response.Responses[i].IsSuccess &&
                        response.Responses[i].Exception?.MessagingErrorCode
                            is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument)
                    .ToList();

                if (invalid.Count > 0)
                    await DeactivateTokensAsync(invalid, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Erro ao enviar batch data-only (users) via FCM.");
            }
        }
    }

    public async Task SendToGroupAsync(
        Guid groupId, string title, string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        var groupName = await GetGroupNameAsync(groupId, cancellationToken);
        var userIds = await _context.Players
            .Where(p => p.GroupId == groupId && p.UserId != null && (!p.IsGuest || (p.GuestHasGroupAccess && p.Status == Domain.Enums.Status.Active)))
            .Select(p => p.UserId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

        await SendToUserListAsync(userIds, $"{groupName} · {title}", body, data, cancellationToken, groupId);
    }

    public async Task SendToGroupAdminsAsync(
        Guid groupId, string title, string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        var groupName = await GetGroupNameAsync(groupId, cancellationToken);
        var userIds = await _context.GroupAdmins
            .Where(ga => ga.GroupId == groupId)
            .Select(ga => ga.UserId)
            .ToListAsync(cancellationToken);

        await SendToUserListAsync(userIds, $"{groupName} · {title}", body, data, cancellationToken, groupId);
    }

    public async Task SendToGroupFinanceirosAsync(
        Guid groupId, string title, string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        var groupName = await GetGroupNameAsync(groupId, cancellationToken);
        var userIds = await _context.GroupFinanceiros
            .Where(gf => gf.GroupId == groupId)
            .Select(gf => gf.UserId)
            .ToListAsync(cancellationToken);

        await SendToUserListAsync(userIds, $"{groupName} · {title}", body, data, cancellationToken, groupId);
    }

    public Task SendToUsersAsync(
        List<Guid> userIds, string title, string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default,
        Guid? groupId = null)
        => SendToUserListAsync(userIds, title, body, data, cancellationToken, groupId);

    private async Task SendToUserListAsync(
        List<Guid> userIds, string title, string body,
        Dictionary<string, string>? data,
        CancellationToken cancellationToken,
        Guid? groupId = null)
    {
        groupId ??= GroupIdFromData(data);
        userIds = await FilterGuestRecipientsAsync(userIds, groupId, data, cancellationToken);
        if (userIds.Count == 0)
        {
            _logger.LogWarning("[Push] Nenhum usuário destinatário para a notificação {Title}.", title);
            return;
        }

        var contextualData = EnrichContext(data, groupId: groupId);
        var prefixedTitle = groupId.HasValue
            ? await PrefixWithGroupNameAsync(title, groupId.Value, cancellationToken)
            : title;

        await PersistAsync(userIds, groupId, prefixedTitle, body, contextualData, cancellationToken);

        // Busca tokens agrupados por usuário para enriquecer o payload de cada destinatário.
        var tokensByUser = await _context.PushTokens
            .Where(t => userIds.Contains(t.UserId) && t.IsActive)
            .Select(t => new { t.UserId, t.Token })
            .ToListAsync(cancellationToken);

        if (tokensByUser.Count == 0)
        {
            _logger.LogWarning(
                "[Push] Nenhum token ativo para {UserCount} usuários. Notificação {Title} salva apenas no inbox.",
                userIds.Count, title);
            return;
        }

        // Agrupa por usuário sem alterar o título visível da notificação.
        foreach (var group in tokensByUser.GroupBy(t => t.UserId))
        {
            var tokens = group.Select(t => t.Token).ToList();
            var enrichedData = EnrichContext(contextualData, group.Key, groupId);
            await SendToTokensAsync(tokens, prefixedTitle, body, enrichedData, cancellationToken);
        }
    }

    public async Task SendToTokensAsync(
        IEnumerable<string> tokens, string title, string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default,
        Guid? groupId = null)
    {
        var tokenList = tokens.Distinct().ToList();
        if (tokenList.Count == 0) return;

        var contextualData = EnrichContext(data, groupId: groupId);
        var prefixedTitle = groupId.HasValue
            ? await PrefixWithGroupNameAsync(title, groupId.Value, cancellationToken)
            : title;

        // Firebase aceita no máximo 500 tokens por lote
        const int batchSize = 500;
        var batches = tokenList
            .Select((t, i) => (t, i))
            .GroupBy(x => x.i / batchSize)
            .Select(g => g.Select(x => x.t).ToList());

        foreach (var batch in batches)
        {
            await SendBatchAsync(batch, prefixedTitle, body, contextualData, cancellationToken);
        }
    }

    // ── Persistência no sininho ───────────────────────────────────────────────

    private async Task PersistAsync(
        List<Guid> userIds, Guid? groupId,
        string title, string body,
        Dictionary<string, string>? data,
        CancellationToken ct,
        string? typeOverride = null)
    {
        if (userIds.Count == 0) return;

        var type     = typeOverride ?? data?.GetValueOrDefault("type");
        var dataJson = data is { Count: > 0 }
            ? System.Text.Json.JsonSerializer.Serialize(data)
            : null;

        foreach (var uid in userIds)
        {
            _context.UserNotifications.Add(
                new UserNotificationEntity(uid, groupId, title, body, type, dataJson));
        }

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Push] Falha ao persistir notificações no inbox para {Count} usuário(s).", userIds.Count);
        }
    }

    // ── Helpers privados ──────────────────────────────────────────────────────

    /// <summary>
    /// Injeta o destinatário e a patota no payload de dados. Os argumentos do
    /// serviço são a fonte autoritativa e sobrescrevem valores inconsistentes.
    /// </summary>
    private static Guid? GroupIdFromData(Dictionary<string, string>? data) =>
        data is not null && data.TryGetValue("groupId", out var raw) && Guid.TryParse(raw, out var id)
            ? id : null;

    private async Task<List<Guid>> FilterGuestRecipientsAsync(List<Guid> userIds, Guid? groupId,
        Dictionary<string, string>? data, CancellationToken ct)
    {
        if (!groupId.HasValue || userIds.Count == 0) return userIds;
        var memberships = await _context.Players.AsNoTracking()
            .Where(p => p.GroupId == groupId.Value && p.UserId != null && userIds.Contains(p.UserId.Value))
            .Select(p => new { p.Id, UserId = p.UserId!.Value, p.IsGuest, p.GuestHasGroupAccess })
            .ToListAsync(ct);
        var guests = memberships.Where(p => p.IsGuest && !memberships.Any(m => m.UserId == p.UserId && !m.IsGuest)).ToList();
        if (guests.Count == 0) return userIds;

        var type = data?.GetValueOrDefault("type") ?? "";
        var isCalendarEvent = type is "event_created" or "event_deleted" or "event_reminder";
        var isPollEvent = false;
        if (type.StartsWith("poll_", StringComparison.Ordinal) &&
            Guid.TryParse(data?.GetValueOrDefault("pollId"), out var pollId))
            isPollEvent = await _context.Polls.AsNoTracking().AnyAsync(p => p.Id == pollId && p.GroupId == groupId.Value && p.Type == "event" && p.AllowGuests, ct);

        var matchType = type is "match_invite" or "match_invite_reminder" or "match_started" or "match_ended" or
            "match_finalized" or "teams_assigned" or "match_mvp" or "mvp_voting_reminder" or
            "match_waiting_list" or "match_waiting_promoted" or "match_application_invite" or
            "match_application_closed" or "match_application_rejected";
        var hasMatchId = Guid.TryParse(data?.GetValueOrDefault("matchId"), out var matchId);
        var blocked = new HashSet<Guid>();
        foreach (var group in guests.GroupBy(p => p.UserId))
        {
            var allowed = group.Any(p => p.GuestHasGroupAccess) && (isCalendarEvent || isPollEvent);
            if (!allowed && matchType && hasMatchId)
                foreach (var guest in group)
                {
                    allowed = (await GuestMatchInvitations.MatchIdsAsync(_context, groupId.Value, guest.Id, guest.UserId, ct)).Contains(matchId);
                    if (!allowed && (type is "match_application_closed" or "match_application_rejected"))
                        allowed = await _context.MatchApplications.AsNoTracking().AnyAsync(a => a.GroupId == groupId.Value &&
                            a.MatchId == matchId && a.UserId == guest.UserId && a.Source == MatchApplicationSource.AdminInvite &&
                            (a.GuestPlayerId == null || a.GuestPlayerId == guest.Id), ct);
                    if (allowed) break;
                }
            if (!allowed) blocked.Add(group.Key);
        }
        return userIds.Where(id => !blocked.Contains(id)).ToList();
    }

    private static Dictionary<string, string> EnrichContext(
        Dictionary<string, string>? data,
        Guid? userId = null,
        Guid? groupId = null)
    {
        var enriched = data is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string>(data);
        // Nunca envie um payload impossível de interpretar. Os casos de
        // negócio devem informar um tipo específico; generic é a proteção
        // final para notificações administrativas sem destino dedicado.
        if (!enriched.TryGetValue("type", out var type) || string.IsNullOrWhiteSpace(type))
            enriched["type"] = "generic";
        if (userId.HasValue)
            enriched["userId"] = userId.Value.ToString();
        if (groupId.HasValue)
            enriched["groupId"] = groupId.Value.ToString();
        return enriched;
    }

    /// <summary>Retorna o nome do grupo ou string vazia se não encontrado.</summary>
    private async Task<string> GetGroupNameAsync(Guid groupId, CancellationToken ct)
    {
        return await _context.Groups
            .Where(g => g.Id == groupId)
            .Select(g => g.Name)
            .FirstOrDefaultAsync(ct) ?? string.Empty;
    }

    private async Task<string> PrefixWithGroupNameAsync(string title, Guid groupId, CancellationToken ct)
    {
        var name = await GetGroupNameAsync(groupId, ct);
        return NotificationTitle.WithGroup(title, name);
    }

    private async Task SendBatchAsync(
        List<string> tokens, string title, string body,
        Dictionary<string, string>? data,
        CancellationToken cancellationToken)
    {
        var message = new MulticastMessage
        {
            Tokens = tokens,
            Notification = new Notification
            {
                Title = title,
                Body = body,
            },
            Data = data ?? new Dictionary<string, string>(),
            Android = new AndroidConfig
            {
                Priority = Priority.High,
                Notification = new AndroidNotification
                {
                    Sound = "default",
                },
            },
            Apns = new ApnsConfig
            {
                Aps = new Aps
                {
                    Sound = "default",
                    Badge = 1,
                },
            },
        };

        BatchResponse response;
        try
        {
            response = await FirebaseMessaging.DefaultInstance
                .SendEachForMulticastAsync(message, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao enviar batch de {Count} notificações via FCM.", tokens.Count);
            return;
        }

        _logger.LogInformation(
            "FCM batch: {Success} enviados, {Failure} falhas (total {Total}).",
            response.SuccessCount, response.FailureCount, tokens.Count);

        // Desativar tokens inválidos
        var invalidTokens = new List<string>();
        for (int i = 0; i < response.Responses.Count; i++)
        {
            if (response.Responses[i].IsSuccess) continue;

            var errorCode = response.Responses[i].Exception?.MessagingErrorCode;
            if (errorCode is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument)
            {
                invalidTokens.Add(tokens[i]);
                _logger.LogWarning("Token inválido/expirado desativado: {Token}", tokens[i]);
            }
        }

        if (invalidTokens.Count > 0)
        {
            await DeactivateTokensAsync(invalidTokens, cancellationToken);
        }
    }

    private async Task DeactivateTokensAsync(
        List<string> tokenValues, CancellationToken cancellationToken)
    {
        var entities = await _context.PushTokens
            .Where(t => tokenValues.Contains(t.Token))
            .ToListAsync(cancellationToken);

        foreach (var entity in entities)
            entity.Deactivate();

        await _context.SaveChangesAsync(cancellationToken);
    }
}
