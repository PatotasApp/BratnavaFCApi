using BratnavaFC.Application.Abstractions;
using BratnavaFC.Api.Realtime;
using BratnavaFC.Domain.Common;
using BratnavaFC.Domain.Dtos;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Infrastructure.Cloudflare;
using BratnavaFC.Infrastructure.Data;
using BratnavaFC.Infrastructure.Redis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "User,Admin,GodMode")]
public class MatchesController : GroupAuthorizedController
{
    private readonly IMatchService _service;
    private readonly AppDbContext _db;
    private readonly IMatchEventPublisher _eventPublisher;
    private readonly IReplayUrlService _replayUrl;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IBetService _bets;
    private readonly IRealtimeNotifier _realtime;

    public MatchesController(IMatchService service, AppDbContext db, IMatchEventPublisher eventPublisher, IReplayUrlService replayUrl, IHttpClientFactory httpClientFactory, IBetService bets, IRealtimeNotifier realtime)
    {
        _service            = service;
        _db                 = db;
        _eventPublisher     = eventPublisher;
        _replayUrl          = replayUrl;
        _httpClientFactory  = httpClientFactory;
        _bets               = bets;
        _realtime           = realtime;
    }

    [HttpGet("group/{groupId:guid}")]
    public async Task<IActionResult> GetAll(Guid groupId, CancellationToken cancellationToken)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();
        var matches = await _service.GetAllAsync(groupId, cancellationToken);
        return Ok(matches);
    }

    [HttpGet("group/{groupId:guid}/{matchId:guid}")]
    public async Task<IActionResult> Get(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();
        var match = await _service.GetByIdAsync(groupId, matchId, cancellationToken);
        if (match is null || !match.Success || match.Data is null) return NotFound();
        return ToResponse(Result<MatchDto>.Ok(ToDto(match.Data)));
    }

    [HttpGet("group/{groupId:guid}/current")]
    public async Task<IActionResult> GetCurrent(Guid groupId, CancellationToken cancellationToken)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();
        var match = await _service.GetCurrentAsync(groupId, cancellationToken);
        if (match.Data is null) return NotFound();
        return ToResponse(Result<MatchDto>.Ok(ToDto(match.Data)));
    }

    /// <summary>
    /// Returns all non-finalized matches ordered by date ascending (nearest first).
    /// Capped at <see cref="BratnavaFC.Domain.Constants.MatchConstants.MaxSimultaneousActiveMatches"/>.
    /// </summary>
    [HttpGet("group/{groupId:guid}/upcoming")]
    public async Task<IActionResult> GetUpcoming(Guid groupId, CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var result = await _service.GetUpcomingAsync(groupId, ct);
        return ToResponse(result);
    }

    // header leve (pra stepper / status)
    [HttpGet("group/{groupId:guid}/{matchId:guid}/header")]
    public async Task<IActionResult> GetHeader(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var dto = await _service.GetHeaderAsync(groupId, matchId, ct);
        if (dto is null) return NotFound();
        return Ok(dto);
    }

    [HttpGet("group/{groupId:guid}/{matchId:guid}/acceptation")]
    public async Task<IActionResult> GetAcceptation(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var dto = await _service.GetAcceptationAsync(groupId, matchId, ct);
        if (dto is null) return NotFound();
        return Ok(dto);
    }

    /// <summary>Resumo de aceitação sem convidados — para uso no dashboard.</summary>
    [HttpGet("group/{groupId:guid}/{matchId:guid}/acceptation/summary")]
    public async Task<IActionResult> GetAcceptationSummary(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var dto = await _service.GetAcceptationSummaryAsync(groupId, matchId, ct);
        if (dto is null) return NotFound();
        return Ok(dto);
    }

    [HttpGet("group/{groupId:guid}/{matchId:guid}/matchmaking")]
    public async Task<IActionResult> GetMatchMaking(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var dto = await _service.GetMatchMakingAsync(groupId, matchId, ct);
        if (dto is null) return NotFound();
        return Ok(dto);
    }

    [HttpGet("group/{groupId:guid}/{matchId:guid}/postgame")]
    public async Task<IActionResult> GetPostGame(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        var dto = await _service.GetPostGameAsync(groupId, matchId, ct, userId);
        if (dto is null) return NotFound();
        return Ok(dto);
    }

    [HttpPost("group/{groupId:guid}")]
    public async Task<IActionResult> Create(Guid groupId, [FromBody] CreateMatchDto dto, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            var entity = new MatchEntity(groupId, dto.PlayedAt, dto.PlaceName,
                dto.PlaceAddress, dto.PlaceLatitude, dto.PlaceLongitude);
            var created = await _service.Create(groupId, entity, cancellationToken);

            if (!created.Success || created.Data is null)
                return BadRequest(new { error = created.Error ?? "Falha ao criar partida." });

            await _realtime.MatchChangedAsync(groupId, created.Data.Id, "match.created", cancellationToken);
            return CreatedAtAction(nameof(Get), new { groupId, matchId = created.Data.Id }, ToDto(created.Data));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/players/sync")]
    public async Task<IActionResult> SyncPlayers(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            await _service.SyncPlayersFromGroupAsync(groupId, matchId, cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.players.synced", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("group/{groupId:guid}/{matchId:guid}")]
    public async Task<IActionResult> Update(Guid groupId, Guid matchId, [FromBody] UpdateMatchDto dto, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            var result = await _service.UpdateAsync(groupId, matchId, dto, cancellationToken);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.details.changed", cancellationToken);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("group/{groupId:guid}/{matchId:guid}")]
    public async Task<IActionResult> Delete(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            var result = await _service.DeleteAsync(groupId, matchId, cancellationToken);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.deleted", cancellationToken);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("group/{groupId:guid}/{matchId:guid}/my-invite/accept")]
    public async Task<IActionResult> AcceptMyInviteAsync(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await _service.AcceptMyInviteAsync(groupId, matchId, userId.Value, cancellationToken);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.invite.accepted", cancellationToken);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPatch("group/{groupId:guid}/{matchId:guid}/my-invite/reject")]
    public async Task<IActionResult> RejectMyInviteAsync(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();
        try
        {
            var result = await _service.RejectMyInviteAsync(groupId, matchId, userId.Value, cancellationToken);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.invite.rejected", cancellationToken);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    /// <summary>
    /// Admin responde por qualquer jogador da patota (registrado como ação do admin). Quem não é
    /// admin só pode responder pelo PRÓPRIO playerId — compatibilidade com versões do app e do
    /// site que usam este endpoint também para o jogador confirmar a si mesmo; nesse caso a ação
    /// é registrada como do jogador, igual a <c>my-invite/accept</c>.
    /// </summary>
    [HttpPatch("group/{groupId:guid}/{matchId:guid}/invite/accept")]
    public async Task<IActionResult> AcceptInviteAsync(Guid groupId, Guid matchId, [FromBody] InviteActionDto dto, CancellationToken cancellationToken)
    {
        var isAdmin = await IsGroupAdminAsync(groupId, _db, cancellationToken);
        var selfUserId = isAdmin ? null : await GetSelfUserIdAsync(groupId, dto.PlayerId, cancellationToken);
        if (!isAdmin && selfUserId is null) return Forbid();
        try
        {
            var result = isAdmin
                ? await _service.AcceptInviteAsync(groupId, matchId, dto.PlayerId, cancellationToken, GetCurrentUserId())
                : await _service.AcceptInviteAsPlayerAsync(groupId, matchId, dto.PlayerId, selfUserId!.Value, cancellationToken);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.invite.accepted", cancellationToken);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    /// <summary>Mesma regra de <see cref="AcceptInviteAsync"/>.</summary>
    [HttpPatch("group/{groupId:guid}/{matchId:guid}/invite/reject")]
    public async Task<IActionResult> RejectInviteAsync(Guid groupId, Guid matchId, [FromBody] InviteActionDto dto, CancellationToken cancellationToken)
    {
        var isAdmin = await IsGroupAdminAsync(groupId, _db, cancellationToken);
        var selfUserId = isAdmin ? null : await GetSelfUserIdAsync(groupId, dto.PlayerId, cancellationToken);
        if (!isAdmin && selfUserId is null) return Forbid();
        try
        {
            var result = isAdmin
                ? await _service.RejectInviteAsync(groupId, matchId, dto.PlayerId, cancellationToken, GetCurrentUserId())
                : await _service.RejectInviteAsPlayerAsync(groupId, matchId, dto.PlayerId, selfUserId!.Value, cancellationToken);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.invite.rejected", cancellationToken);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    /// <summary>
    /// Devolve o userId do chamador quando <paramref name="playerId"/> é o jogador com acesso
    /// dele nesta patota; senão null.
    /// </summary>
    private async Task<Guid?> GetSelfUserIdAsync(Guid groupId, Guid playerId, CancellationToken ct)
    {
        var userId = GetCurrentUserId();
        if (userId is null) return null;

        var isSelf = await _db.Players.AnyAsync(p =>
            p.Id == playerId && p.GroupId == groupId && p.UserId == userId.Value && (!p.IsGuest || p.GuestHasGroupAccess), ct);

        return isSelf ? userId : null;
    }

    [HttpGet("group/{groupId:guid}/{matchId:guid}/players/{playerId:guid}/participation-history")]
    public async Task<IActionResult> GetParticipationHistory(Guid groupId, Guid matchId, Guid playerId, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();

        var player = await _db.Players.AsNoTracking()
            .Where(p => p.GroupId == groupId && p.Id == playerId)
            .Select(p => new { p.Name, p.UserId })
            .FirstOrDefaultAsync(ct);
        if (player is null) return NotFound();

        var rows = await _db.ParticipationActionHistory.AsNoTracking()
            .Where(h => h.GroupId == groupId && h.SubjectType == "match" && h.SubjectId == matchId && h.PlayerId == playerId)
            .OrderByDescending(h => h.CreateDate)
            .ToListAsync(ct);

        var history = rows.Select(h => new ParticipationActionHistoryDto(
            h.Id, h.SubjectType, h.SubjectId, h.PlayerId, player.Name,
            h.Action, h.Details,
            new DateTimeOffset(DateTime.SpecifyKind(h.CreateDate, DateTimeKind.Utc)),
            h.PerformedByAdmin));

        return Ok(history);
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/start")]
    public async Task<IActionResult> StartAsync(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            await _service.StartMatchAsync(groupId, matchId, cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.started", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/end")]
    public async Task<IActionResult> EndAsync(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            await _service.EndMatchAsync(groupId, matchId, cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.ended", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("group/{groupId:guid}/{matchId:guid}/clock")]
    public async Task<IActionResult> UpdateClockAsync(
        Guid groupId,
        Guid matchId,
        [FromBody] UpdateMatchClockDto dto,
        CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();

        var match = await _db.Matches
            .FirstOrDefaultAsync(m => m.GroupId == groupId && m.Id == matchId, cancellationToken);
        if (match is null) return NotFound();

        try
        {
            var now = DateTime.UtcNow;
            switch (dto.Action.Trim().ToLowerInvariant())
            {
                case "play":
                    match.PlayGameClock(now);
                    break;
                case "pause":
                    match.PauseGameClock(now);
                    break;
                case "reset":
                    match.ResetGameClock();
                    break;
                case "set":
                    if (!dto.DurationSeconds.HasValue || !dto.ElapsedSeconds.HasValue)
                        return BadRequest(new { error = "Duracao e tempo decorrido sao obrigatorios." });
                    match.SetGameClock(dto.DurationSeconds.Value, dto.ElapsedSeconds.Value, now);
                    break;
                default:
                    return BadRequest(new { error = "Acao de cronometro invalida." });
            }

            await _db.SaveChangesAsync(cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.clock.changed", cancellationToken);
            return Ok(new MatchClockDto(
                match.GameClockDurationSeconds,
                match.GetGameClockElapsedSeconds(now),
                match.GameClockRunningSinceUtc));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/vote")]
    public async Task<IActionResult> VoteAsync(Guid groupId, Guid matchId, [FromBody] VoteRequestDto dto, CancellationToken cancellationToken)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();

        try
        {
            var voterMatchPlayerId = dto.VoterPlayerId;

            // Um membro comum sempre vota com o próprio vínculo na partida. Além de
            // impedir voto em nome de terceiros, isto elimina a dependência do playerId
            // que o app tinha persistido antes de uma troca de patota ou novo login.
            if (!await IsGroupAdminAsync(groupId, _db, cancellationToken))
            {
                var currentUserId = GetCurrentUserId();
                voterMatchPlayerId = await _db.MatchPlayers
                    .AsNoTracking()
                    .Where(mp => mp.MatchId == matchId
                                 && mp.Match!.GroupId == groupId
                                 && mp.Player!.UserId == currentUserId)
                    .Select(mp => mp.Id)
                    .FirstOrDefaultAsync(cancellationToken);

                if (voterMatchPlayerId == Guid.Empty)
                    return BadRequest(new { error = "Você não está entre os participantes desta partida." });
            }

            await _service.VoteAsync(groupId, matchId, voterMatchPlayerId, dto.VotedPlayerId, cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.mvp-vote.changed", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("group/{groupId:guid}/{matchId:guid}/mvp")]
    public async Task<IActionResult> GetMvpAsync(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();
        var mvp = await _service.GetMvpAsync(groupId, matchId, cancellationToken);
        if (mvp == null) return NotFound();

        return ToResponse(Result<MatchPlayerDto>.Ok(new MatchPlayerDto(mvp.Data.Id, mvp.Data.Player?.Name ?? string.Empty, mvp.Data.IsMvp)));
    }

    [HttpPatch("group/{groupId:guid}/{matchId:guid}/score")]
    public async Task<IActionResult> SetScoreAsync(Guid groupId, Guid matchId, [FromBody] SetScoreRequestDto dto, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            await _service.SetScoreAsync(groupId, matchId, dto.TeamAGoals, dto.TeamBGoals, cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.score.changed", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("group/{groupId:guid}/{matchId:guid}/colors")]
    public async Task<IActionResult> SetMatchColorsAsync(Guid groupId, Guid matchId, [FromBody] SetMatchColorsRequestDto dto, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            await _service.SetTeamColorsAsync(groupId, matchId, dto.TeamAColorId, dto.TeamBColorId, dto.Randomize, cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.colors.changed", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/finalize")]
    public async Task<IActionResult> FinalizeAsync(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            await _service.FinalizeMatchAsync(groupId, matchId, cancellationToken);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.finalized", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [EnableRateLimiting("PerUser")]
    [HttpGet("group/{groupId:guid}/{matchId:guid}/details")]
    public async Task<ActionResult<MatchDetailsDto>> GetDetails(
        [FromRoute] Guid groupId,
        [FromRoute] Guid matchId,
        CancellationToken cancellationToken)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();
        var details = await _service.GetDetailsAsync(matchId, cancellationToken);
        if (details is null) return NotFound();
        if (details.Data?.GroupId != groupId) return NotFound();
        return Ok(details);
    }

    [EnableRateLimiting("PerUser")]
    [HttpGet("group/{groupId:guid}/{matchId:guid}/replays")]
    public async Task<IActionResult> GetReplays(
        [FromRoute] Guid groupId,
        [FromRoute] Guid matchId,
        CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        var result = await _service.GetReplaysAsync(groupId, matchId, userId, ct);
        return ToResponse(result);
    }

    [HttpPost("group/{groupId:guid}/replays/{clipId:guid}/like")]
    public async Task<IActionResult> ToggleLike(
        [FromRoute] Guid groupId,
        [FromRoute] Guid clipId,
        CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();

        var (isLiked, likeCount) = await _service.ToggleLikeAsync(clipId, userId.Value, ct);
        return Ok(new { isLiked, likeCount });
    }

    [HttpPost("group/{groupId:guid}/replays/{clipId:guid}/favorite")]
    public async Task<IActionResult> ToggleFavorite(
        [FromRoute] Guid groupId,
        [FromRoute] Guid clipId,
        CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();

        var isFavorited = await _service.ToggleFavoriteAsync(clipId, userId.Value, ct);
        return Ok(new { isFavorited });
    }

    [HttpGet("group/{groupId:guid}/replays/all")]
    public async Task<IActionResult> GetAllGroupReplays(
        [FromRoute] Guid groupId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();
        var result = await _service.GetAllGroupReplaysAsync(groupId, userId.Value, page, pageSize, ct);
        return ToResponse(result);
    }

    [HttpGet("group/{groupId:guid}/replays/liked")]
    public async Task<IActionResult> GetLikedReplays(
        [FromRoute] Guid groupId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        var result = await _service.GetLikedReplaysAsync(groupId, userId, page, pageSize, ct);
        return ToResponse(result);
    }

    /// <summary>
    /// Ranking dos replays mais curtidos (admin): colocação com empate, placar, time e quem curtiu.
    /// from/to filtram pela data da partida (to exclusivo); top = 0 traz todos.
    /// </summary>
    [HttpGet("group/{groupId:guid}/replays/liked/ranking")]
    public async Task<IActionResult> GetLikedReplaysRanking(
        [FromRoute] Guid groupId,
        [FromServices] IReplayRankingService ranking,
        [FromQuery] bool goalsOnly = true,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        [FromQuery] int minLikes = 1,
        [FromQuery] int top = 0,
        CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        var result = await ranking.GetRankingAsync(groupId, goalsOnly, from, to, minLikes, top, ct);
        return ToResponse(result);
    }

    /// <summary>Telão do Puskas (admin): top N gols mais curtidos (empatados entram) com o autor informado.</summary>
    [HttpGet("group/{groupId:guid}/replays/puskas")]
    public async Task<IActionResult> GetPuskas(
        [FromRoute] Guid groupId,
        [FromServices] IPuskasService puskas,
        [FromQuery] int top = 10,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        return ToResponse(await puskas.GetAsync(groupId, top, from, to, ct));
    }

    /// <summary>Informa (ou limpa, com playerId nulo) quem fez o gol do replay.</summary>
    [HttpPut("group/{groupId:guid}/replays/{clipId:guid}/scorer")]
    public async Task<IActionResult> SetPuskasScorer(
        [FromRoute] Guid groupId,
        [FromRoute] Guid clipId,
        [FromBody] SetPuskasScorerRequest request,
        [FromServices] IPuskasService puskas,
        CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        return ToResponse(await puskas.SetScorerAsync(groupId, clipId, request.PlayerId, ct));
    }

    /// <summary>Votação do Puskas (admin): estado atual, ou data null se ainda não foi criada.</summary>
    [HttpGet("group/{groupId:guid}/replays/puskas/poll")]
    public async Task<IActionResult> GetPuskasPoll(
        [FromRoute] Guid groupId, [FromServices] IPuskasVotingService voting, CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        return ToResponse(await voting.GetPollAsync(groupId, ct));
    }

    /// <summary>Cria/reabre a votação do Puskas com o top 10 atual (todos os autores precisam estar informados).</summary>
    [HttpPost("group/{groupId:guid}/replays/puskas/poll")]
    public async Task<IActionResult> OpenPuskasPoll(
        [FromRoute] Guid groupId, [FromServices] IPuskasVotingService voting,
        [FromQuery] bool countdown = true, CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        return ToResponse(await voting.OpenPollAsync(groupId, countdown, ct));
    }

    /// <summary>Abre ou encerra a votação do Puskas.</summary>
    [HttpPut("group/{groupId:guid}/replays/puskas/poll/open")]
    public async Task<IActionResult> SetPuskasPollOpen(
        [FromRoute] Guid groupId, [FromBody] SetPuskasPollOpenRequest request,
        [FromServices] IPuskasVotingService voting, CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        return ToResponse(await voting.SetOpenAsync(groupId, request.IsOpen, ct));
    }

    /// <summary>Apuração da votação do Puskas: votos por gol e quem votou.</summary>
    [HttpGet("group/{groupId:guid}/replays/puskas/results")]
    public async Task<IActionResult> GetPuskasResults(
        [FromRoute] Guid groupId, [FromServices] IPuskasVotingService voting, CancellationToken ct = default)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        return ToResponse(await voting.GetResultsAsync(groupId, ct));
    }

    [HttpGet("group/{groupId:guid}/replays/my-likes")]
    public async Task<IActionResult> GetMyLikes(
        [FromRoute] Guid groupId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();
        var result = await _service.GetMyLikesAsync(groupId, userId.Value, page, pageSize, ct);
        return ToResponse(result);
    }

    [HttpGet("group/{groupId:guid}/replays/{clipId:guid}/likers")]
    public async Task<IActionResult> GetClipLikers(
        [FromRoute] Guid groupId,
        [FromRoute] Guid clipId,
        CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var result = await _service.GetClipLikersAsync(clipId, ct);
        return ToResponse(result);
    }

    [HttpGet("group/{groupId:guid}/replays/my-favorites")]
    public async Task<IActionResult> GetMyFavorites(
        [FromRoute] Guid groupId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();
        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();
        var result = await _service.GetMyFavoritesAsync(groupId, userId.Value, page, pageSize, ct);
        return ToResponse(result);
    }

    [HttpGet("group/{groupId:guid}/replays/{clipId:guid}/download")]
    public async Task<IActionResult> DownloadReplay(
        [FromRoute] Guid groupId,
        [FromRoute] Guid clipId,
        CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();

        var clip = await _service.GetReplayClipAsync(groupId, clipId, ct);

        if (clip is null) return NotFound();

        var (stream, contentType) = await _replayUrl.GetObjectStreamAsync(clip.ObjectKey, ct);

        var filename = $"{clip.EventType}_{clip.RecordedAt:HH-mm-ss}.mp4";

        return File(stream, contentType, filename);
    }

    /// <summary>
    /// Proxy de streaming que encaminha Range requests ao R2 — necessário para iOS Safari.
    /// Aceita o JWT via query string "t" para uso em elementos &lt;video src&gt;.
    /// </summary>
    [HttpGet("group/{groupId:guid}/replays/{clipId:guid}/stream")]
    public async Task StreamReplay(
        [FromRoute] Guid groupId,
        [FromRoute] Guid clipId,
        CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct))
        {
            Response.StatusCode = 403;
            return;
        }

        var clip = await _service.GetReplayClipAsync(groupId, clipId, ct);

        if (clip is null)
        {
            Response.StatusCode = 404;
            return;
        }

        // Este endpoint escreve direto no Response e não passa pelo exception handler
        // global, então o 503 de storage desabilitado tem que ser tratado aqui.
        if (!_replayUrl.IsEnabled)
        {
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        var presignedUrl = _replayUrl.GeneratePresignedUrl(clip.ObjectKey);

        using var httpClient = _httpClientFactory.CreateClient();
        var r2Request = new HttpRequestMessage(HttpMethod.Get, presignedUrl);

        // Encaminha o Range header do cliente para o R2 (suporte a streaming no iOS)
        if (Request.Headers.TryGetValue("Range", out var rangeValues))
            r2Request.Headers.TryAddWithoutValidation("Range", rangeValues.ToArray());

        var r2Response = await httpClient.SendAsync(
            r2Request, HttpCompletionOption.ResponseHeadersRead, ct);

        Response.StatusCode    = (int)r2Response.StatusCode;
        Response.ContentType   = r2Response.Content.Headers.ContentType?.ToString() ?? "video/mp4";
        Response.Headers["Accept-Ranges"] = "bytes";

        if (r2Response.Content.Headers.TryGetValues("Content-Length", out var cl))
            Response.Headers["Content-Length"] = cl.First();
        if (r2Response.Content.Headers.TryGetValues("Content-Range", out var cr))
            Response.Headers["Content-Range"] = cr.First();

        await r2Response.Content.CopyToAsync(Response.Body, ct);
    }

    [HttpDelete("group/{groupId:guid}/replays/{clipId:guid}")]
    [Authorize(Roles = "GodMode")]
    public async Task<IActionResult> DeleteReplay(
        [FromRoute] Guid groupId,
        [FromRoute] Guid clipId,
        CancellationToken ct)
    {
        await _service.DeleteReplayAsync(groupId, clipId, ct);
        return NoContent();
    }

    /// <summary>Upload manual de vídeo para uma partida (admin only).</summary>
    [HttpPost("group/{groupId:guid}/{matchId:guid}/replays/upload")]
    [RequestSizeLimit(500 * 1024 * 1024)] // 500 MB
    [RequestFormLimits(MultipartBodyLengthLimit = 500 * 1024 * 1024)]
    public async Task<IActionResult> UploadReplay(
        [FromRoute] Guid groupId,
        [FromRoute] Guid matchId,
        // Sem [FromForm]: IFormFile já é bindado do multipart por padrão, e o atributo
        // explícito faz o Swashbuckle falhar ao descrever a operação.
        IFormFile file,
        [FromForm] string eventType,
        CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();

        var userId = GetCurrentUserId();
        if (userId is null) return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest(new { error = "Nenhum arquivo enviado." });

        var allowedTypes = new[] { "video/mp4", "video/quicktime", "video/webm", "video/x-msvideo" };
        if (!allowedTypes.Contains(file.ContentType.ToLowerInvariant()))
            return BadRequest(new { error = "Formato de vídeo não suportado. Use MP4, MOV, WebM ou AVI." });

        await using var stream = file.OpenReadStream();
        var result = await _service.UploadReplayAsync(
            groupId, matchId, userId.Value,
            stream, file.ContentType, file.FileName,
            eventType, ct);

        return ToResponse(result);
    }

    [EnableRateLimiting("PerUser")]
    [HttpGet("group/{groupId:guid}/{matchId:guid}/goals")]
    public async Task<IActionResult> GetGoals(Guid groupId, Guid matchId, CancellationToken cancellationToken)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();
        var goals = await _service.GetGoalsAsync(groupId, matchId, cancellationToken);
        return Ok(goals);
    }

    [HttpPut("group/{groupId:guid}/{matchId:guid}/teams")]
    public async Task<IActionResult> AssignTeams(
        Guid groupId,
        Guid matchId,
        [FromBody] AssignTeamsDto dto,
        CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        await _service.AssignTeamsAsync(groupId, matchId, dto, cancellationToken);

        // Whenever teams are (re)assigned, pending bets are stale:
        // players may have changed sides, making old selections invalid.
        await _bets.ResetBetsForMatchAsync(matchId, cancellationToken);

        await _realtime.MatchChangedAsync(groupId, matchId, "match.teams.changed", cancellationToken);
        return NoContent();
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/swap")]
    public async Task<IActionResult> SwapPlayers(
        Guid groupId,
        Guid matchId,
        [FromBody] SwapPlayersDto dto,
        CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        try
        {
            await _service.SwapPlayersByPlayerIdAsync(groupId, matchId, dto.PlayerAId, dto.PlayerBId, ct);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.teams.changed", ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("group/{groupId:guid}/{matchId:guid}/players/{matchPlayerId:guid}/no-show")]
    public async Task<IActionResult> SetNoShowAsync(
        Guid groupId, Guid matchId, Guid matchPlayerId,
        [FromBody] SetNoShowDto dto, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        var result = await _service.SetNoShowAsync(groupId, matchId, matchPlayerId, dto.DidNotPlay, cancellationToken);
        if (!result.Success) return result.Status == ResultStatus.NotFound ? NotFound(new { error = result.Error }) : BadRequest(new { error = result.Error });
        await _realtime.MatchChangedAsync(groupId, matchId, "match.player.no-show.changed", cancellationToken);
        return NoContent();
    }

    [HttpPatch("group/{groupId:guid}/{matchId:guid}/players/{matchPlayerId:guid}/role")]
    public async Task<IActionResult> SetPlayerRoleAsync(
        Guid groupId, Guid matchId, Guid matchPlayerId,
        [FromBody] SetPlayerRoleDto dto, CancellationToken cancellationToken)
    {
        if (!await IsGroupAdminAsync(groupId, _db, cancellationToken)) return Forbid();
        try
        {
            var result = await _service.SetPlayerRoleAsync(groupId, matchId, matchPlayerId, dto, cancellationToken, GetCurrentUserId());
            if (!result.Success)
                return result.Status == ResultStatus.NotFound ? NotFound(new { error = result.Error }) : BadRequest(new { error = result.Error });
            await _realtime.MatchChangedAsync(groupId, matchId, "match.player.role.changed", cancellationToken);
            return NoContent();
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/goals")]
    public async Task<IActionResult> AddGoal(
        Guid groupId,
        Guid matchId,
        [FromBody] AddGoalRequestDto dto,
        CancellationToken ct)
    {
        if (!await CanManageGoalsAsync(groupId, matchId, ct)) return Forbid();
        var result = await _service.AddGoalAsync(groupId, matchId, dto, ct);
        await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.goal.added", ct);
        return ToResponse(result);
    }

    [HttpPut("group/{groupId:guid}/{matchId:guid}/quick-goals/{team:int}")]
    [HttpPut("group/{groupId:guid}/{matchId:guid}/quick-goals/{team:int}/{quickGoalId:guid}")]
    public async Task<IActionResult> IdentifyQuickGoal(Guid groupId, Guid matchId, int team, [FromBody] AddGoalRequestDto dto, CancellationToken ct, Guid? quickGoalId = null)
    {
        if (!await CanManageGoalsAsync(groupId, matchId, ct)) return Forbid();
        var result = await _service.ChangeQuickGoalAsync(groupId, matchId, team, dto, ct, quickGoalId);
        await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.goal.changed", ct);
        return ToResponse(result);
    }

    [HttpDelete("group/{groupId:guid}/{matchId:guid}/quick-goals/{team:int}")]
    [HttpDelete("group/{groupId:guid}/{matchId:guid}/quick-goals/{team:int}/{quickGoalId:guid}")]
    public async Task<IActionResult> DeleteQuickGoal(Guid groupId, Guid matchId, int team, CancellationToken ct, Guid? quickGoalId = null)
    {
        if (!await CanManageGoalsAsync(groupId, matchId, ct)) return Forbid();
        var result = await _service.ChangeQuickGoalAsync(groupId, matchId, team, null, ct, quickGoalId);
        await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.goal.removed", ct);
        return ToResponse(result);
    }

    [HttpPut("group/{groupId:guid}/{matchId:guid}/goals/{goalId:guid}/clear-author")]
    public async Task<IActionResult> ClearGoalAuthor(Guid groupId, Guid matchId, Guid goalId, CancellationToken ct)
    {
        if (!await CanManageGoalsAsync(groupId, matchId, ct)) return Forbid();
        try
        {
            var result = await _service.ClearGoalAuthorAsync(groupId, matchId, goalId, ct);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.goal.changed", ct);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPut("group/{groupId:guid}/{matchId:guid}/goals/{goalId:guid}")]
    public async Task<IActionResult> UpdateGoal(
        Guid groupId,
        Guid matchId,
        Guid goalId,
        [FromBody] UpdateGoalRequestDto dto,
        CancellationToken ct)
    {
        if (!await CanManageGoalsAsync(groupId, matchId, ct)) return Forbid();
        try
        {
            var result = await _service.UpdateGoalAsync(groupId, matchId, goalId, dto, ct);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.goal.changed", ct);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("group/{groupId:guid}/{matchId:guid}/goals/{goalId:guid}")]
    public async Task<IActionResult> RemoveGoal(Guid groupId, Guid matchId, Guid goalId, CancellationToken ct)
    {
        if (!await CanManageGoalsAsync(groupId, matchId, ct)) return Forbid();
        try
        {
            var result = await _service.RemoveGoalAsync(groupId, matchId, goalId, ct);
            await NotifyMatchChangedIfSuccess(result, groupId, matchId, "match.goal.removed", ct);
            return ToResponse(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private async Task<bool> CanManageGoalsAsync(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return false;
        return await IsGroupAdminAsync(groupId, _db, ct) ||
            await _db.Matches.AnyAsync(m => m.GroupId == groupId && m.Id == matchId &&
                m.Status == Domain.Enums.MatchStatus.Started, ct);
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/matchmaking")]
    public async Task<IActionResult> GoToMatchMaking(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        try
        {
            await _service.GoToMatchMakingAsync(groupId, matchId, ct);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.step.changed", ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/postgame")]
    public async Task<IActionResult> GoToPostGame(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        try
        {
            await _service.GoToPostGameAsync(groupId, matchId, ct);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.step.changed", ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/goals/bulk")]
    public async Task<IActionResult> AddGoalsBulk(
        Guid groupId,
        Guid matchId,
        [FromBody] AddGoalsBulkRequestDto dto,
        CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        try
        {
            await _service.AddGoalsBulkAsync(groupId, matchId, dto, ct);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.goals.changed", ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/rewind")]
    public async Task<IActionResult> Rewind(Guid groupId, Guid matchId, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        try
        {
            var result = await _service.RewindOneStepAsync(groupId, matchId, ct);
            if (!result.Success) return ToResponse(result);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.step.changed", ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("group/{groupId:guid}/history")]
    public async Task<IActionResult> GetHistory(
        Guid groupId,
        [FromQuery] int take = 20,
        [FromQuery] int skip = 0,
        [FromQuery] Guid? playerId = null,
        [FromQuery] bool includeChampionships = false,
        CancellationToken cancellationToken = default)
    {
        if (!await IsGroupMemberAsync(groupId, _db, cancellationToken)) return Forbid();
        var currentUserId = GetCurrentUserId();
        if (currentUserId.HasValue)
        {
            var guestPlayerId = await _db.Players.AsNoTracking()
                .Where(p => p.GroupId == groupId && p.UserId == currentUserId.Value && p.IsGuest)
                .Select(p => (Guid?)p.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (guestPlayerId.HasValue) playerId = guestPlayerId;
        }
        var result = await _service.GetHistoryAsync(groupId, take, skip, cancellationToken, playerId, includeChampionships);
        if (!result.Success) return BadRequest(new { error = result.Error });
        return Ok(result);
    }

    /// <summary>
    /// Retorna as últimas N partidas finalizadas de um jogador com dados enriquecidos
    /// (time, gols, assistências, MVP) numa única query — usado pelo dashboard.
    /// </summary>
    [HttpGet("group/{groupId:guid}/player-recent")]
    public async Task<IActionResult> GetPlayerRecentMatches(
        Guid groupId,
        [FromQuery] Guid playerId,
        [FromQuery] int take = 3,
        [FromQuery] bool includeChampionships = false,
        CancellationToken ct = default)
    {
        if (playerId == Guid.Empty) return BadRequest(new { error = "playerId é obrigatório." });
        if (!await IsGroupMemberAsync(groupId, _db, ct)) return Forbid();

        var items = await _service.GetPlayerRecentMatchesAsync(groupId, playerId, take, ct, includeChampionships);
        return Ok(items);
    }

    [HttpGet("group/{groupId:guid}/player-history")]
    public async Task<IActionResult> GetPlayerHistory(
        Guid groupId,
        [FromQuery] Guid playerId,
        [FromQuery] int? year = null,
        [FromQuery] bool includeChampionships = false,
        CancellationToken ct = default)
    {
        if (playerId == Guid.Empty) return BadRequest(new { error = "playerId é obrigatório." });

        // Admins and group admins can query any player in the group.
        // Regular members can only view their own player's history.
        if (!await IsGroupAdminAsync(groupId, _db, ct))
        {
            var userId = GetCurrentUserId();
            if (userId == null) return Forbid();

            var ownsPlayer = await _db.Players
                .AnyAsync(p => p.GroupId == groupId && p.Id == playerId && p.UserId == userId.Value, ct);

            if (!ownsPlayer) return Forbid();
        }

        var items = await _service.GetPlayerHistoryAsync(groupId, playerId, year, ct, includeChampionships);
        return Ok(items);
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/guests/{playerId:guid}/invite")]
    public async Task<IActionResult> InviteLinkedGuest(Guid groupId, Guid matchId, Guid playerId, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        var adminId = GetCurrentUserId();
        if (!adminId.HasValue) return Unauthorized();
        var result = await _service.InviteLinkedGuestAsync(groupId, matchId, playerId, adminId.Value, ct);
        if (result.Success) await _realtime.MatchChangedAsync(groupId, matchId, "match.guest.invited", ct);
        return ToResponse(result);
    }

    [HttpDelete("group/{groupId:guid}/{matchId:guid}/guests/{playerId:guid}/invite")]
    public async Task<IActionResult> CancelLinkedGuestInvite(Guid groupId, Guid matchId, Guid playerId, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        var adminId = GetCurrentUserId();
        if (!adminId.HasValue) return Unauthorized();
        var result = await _service.CancelLinkedGuestInviteAsync(groupId, matchId, playerId, adminId.Value, ct);
        if (result.Success) await _realtime.MatchChangedAsync(groupId, matchId, "match.guest.invite.cancelled", ct);
        return ToResponse(result);
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/guests")]
    public async Task<IActionResult> AddGuestToMatch(
        Guid groupId,
        Guid matchId,
        [FromBody] AddGuestToMatchDto dto,
        CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct)) return Forbid();
        try
        {
            await _service.AddGuestToMatchAsync(groupId, matchId, dto, ct);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.guest.added", ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("group/{groupId:guid}/{matchId:guid}/events")]
    public async Task<IActionResult> PublishMatchEvent(
        Guid groupId,
        Guid matchId,
        [FromBody] PublishMatchEventRequest dto,
        CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct))
        {
            if (dto.Type is not (Domain.Enums.MatchEventType.GolTimeA or Domain.Enums.MatchEventType.GolTimeB or Domain.Enums.MatchEventType.Jogada) ||
                !await IsGroupMemberAsync(groupId, _db, ct) ||
                !await _db.Matches.AnyAsync(m => m.Id == matchId && m.GroupId == groupId && m.Status == Domain.Enums.MatchStatus.Started, ct)) return Forbid();
        }
        try
        {
            var queueId = await _eventPublisher.PublishAsync(groupId, matchId, dto.Type, dto.SecondsBeforeStart, dto.DurationSeconds, dto.EventTime, ct);
            if (dto.Type is Domain.Enums.MatchEventType.GolTimeA or Domain.Enums.MatchEventType.GolTimeB)
            {
                var match = await _db.Matches
                    .Include(m => m.Players)
                    .Include(m => m.Goals)
                    .FirstOrDefaultAsync(m => m.Id == matchId && m.GroupId == groupId, ct);
                if (match is null) return NotFound(new { error = "Partida não encontrada." });

                match.IncrementReplayGoal(dto.Type, dto.GoalTime);
                await _db.SaveChangesAsync(ct);
            }
            await _realtime.MatchChangedAsync(groupId, matchId, "match.replay-event.published", ct);
            return Ok(new { queueId });
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    /// <summary>Enfileira vídeo de gol cujo placar já foi atualizado.</summary>
    [HttpPost("group/{groupId:guid}/{matchId:guid}/events/replay-only")]
    public async Task<IActionResult> PublishReplayOnly(Guid groupId, Guid matchId,
        [FromBody] PublishMatchEventRequest dto, CancellationToken ct)
    {
        if (!await IsGroupAdminAsync(groupId, _db, ct) &&
            (!await IsGroupMemberAsync(groupId, _db, ct) ||
             !await _db.Matches.AnyAsync(m => m.Id == matchId && m.GroupId == groupId && m.Status == Domain.Enums.MatchStatus.Started, ct))) return Forbid();
        if (dto.Type is not (Domain.Enums.MatchEventType.GolTimeA or Domain.Enums.MatchEventType.GolTimeB))
            return BadRequest(new { error = "Selecione o time do gol." });
        if (!await _db.Matches.AnyAsync(m => m.Id == matchId && m.GroupId == groupId, ct))
            return NotFound(new { error = "Partida não encontrada." });
        try
        {
            var queueId = await _eventPublisher.PublishAsync(groupId, matchId, dto.Type,
                dto.SecondsBeforeStart, dto.DurationSeconds, dto.EventTime, ct);
            await _realtime.MatchChangedAsync(groupId, matchId, "match.replay-event.published", ct);
            return Ok(new { queueId });
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = ex.Message });
        }
    }

    // ── Linked poll ───────────────────────────────────────────────────────────

    /// <summary>
    /// Vincula ou desvincula uma votação desta partida.
    /// Envie { "pollId": "guid" } para vincular ou { "pollId": null } para desvincular.
    /// </summary>
    [HttpPatch("group/{groupId:guid}/{matchId:guid}/linked-poll")]
    public async Task<IActionResult> SetLinkedPoll(
        Guid groupId,
        Guid matchId,
        [FromBody] SetLinkedPollRequestDto dto,
        CancellationToken ct)
    {
        if (!await IsAuthorizedForGroupAsync(groupId, _db, ct)) return Forbid();

        var result = await _service.SetLinkedPollAsync(groupId, matchId, dto.PollId, ct);
        if (!result.Success)
            return result.Status == Domain.Common.ResultStatus.NotFound
                ? NotFound(new { error = result.Error })
                : BadRequest(new { error = result.Error });

        await _realtime.MatchChangedAsync(groupId, matchId, "match.linked-poll.changed", ct);
        if (dto.PollId.HasValue)
            await _realtime.PollChangedAsync(groupId, dto.PollId.Value, "poll.linked-match.changed", ct);

        return Ok(new { message = result.Message, linkedPollId = result.Data });
    }

    private async Task NotifyMatchChangedIfSuccess(ResultBase result, Guid groupId, Guid matchId, string reason, CancellationToken ct)
    {
        if (result.Success)
            await _realtime.MatchChangedAsync(groupId, matchId, reason, ct);
    }

    private static MatchDto ToDto(MatchEntity e) =>
        new(
            e.Id,
            e.GroupId,
            e.PlayedAt,
            e.TeamAGoals ?? 0,
            e.TeamBGoals ?? 0,
            e.PlaceName,
            e.TeamAColorId,
            e.TeamBColorId
        );
}
