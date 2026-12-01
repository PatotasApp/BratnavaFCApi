using System;
using System.Text.Json;
using BratnavaFC.Domain.Enums;
using BratnavaFC.Domain.Models;

namespace BratnavaFC.Domain.Entities;

public sealed class GroupSettingsEntity : BaseEntity
{
    private GroupSettingsEntity() { } // EF


    public GroupSettingsEntity(
        Guid groupId,
        int minPlayers,
        int maxPlayers,
        string? defaultPlaceName,
        DayOfWeek? defaultDayOfWeek,
        TimeSpan? defaultKickoffTime)
    {
        if (groupId == Guid.Empty)
            throw new InvalidOperationException("GroupId e obrigatorio.");

        GroupId = groupId;

        SetPlayerLimits(minPlayers, maxPlayers);
        SetDefaultPlaceName(defaultPlaceName);
        SetDefaultSchedule(defaultDayOfWeek, defaultKickoffTime);
    }

    public Guid GroupId { get; private set; }

    public int MinPlayers { get; private set; }
    public int MaxPlayers { get; private set; }
    public bool PrioritizeGoalkeepers { get; private set; }

    public void SetPrioritizeGoalkeepers(bool value)
    {
        if (value && MaxPlayers < 2)
            throw new InvalidOperationException("O limite deve ser de pelo menos 2 jogadores para priorizar goleiros.");
        PrioritizeGoalkeepers = value;
    }

    public string? DefaultPlaceName { get; private set; }
    public string? DefaultPlaceAddress { get; private set; }
    public double? DefaultPlaceLatitude { get; private set; }
    public double? DefaultPlaceLongitude { get; private set; }

    public void SetDefaultLocation(string? address, double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
            throw new InvalidOperationException("Latitude e longitude devem ser informadas juntas.");
        if (latitude is < -90 or > 90)
            throw new InvalidOperationException("Latitude invalida.");
        if (longitude is < -180 or > 180)
            throw new InvalidOperationException("Longitude invalida.");

        DefaultPlaceAddress = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        DefaultPlaceLatitude = latitude;
        DefaultPlaceLongitude = longitude;
    }

    public DayOfWeek? DefaultDayOfWeek { get; private set; }
    public string? DefaultDaysOfWeekJson { get; private set; }
    public TimeSpan? DefaultKickoffTime { get; private set; }

    public bool MatchSchedulingEnabled { get; private set; }
    public short MatchSchedulingMode { get; private set; }
    public DayOfWeek? MatchScheduleDayOfWeek { get; private set; }
    public TimeSpan? MatchScheduleTime { get; private set; }
    public string? ManualMatchSchedulesJson { get; private set; }

    // ── Ícones configuráveis por patota ───────────────────────────────────────
    public string? GoalIcon       { get; private set; }
    public string? GoalkeeperIcon { get; private set; }
    public string? AssistIcon     { get; private set; }
    public string? OwnGoalIcon    { get; private set; }
    public string? MvpIcon        { get; private set; }
    public string? PlayerIcon     { get; private set; }
    public string? Rank1Icon      { get; private set; }
    public string? Rank2Icon      { get; private set; }
    public string? Rank3Icon      { get; private set; }

    // ── Pagamento ─────────────────────────────────────────────────────────────
    public PaymentMode PaymentMode           { get; private set; } = PaymentMode.Monthly;
    /// <summary>Mensalidade para jogadores de linha.</summary>
    public decimal?    MonthlyFee            { get; private set; }
    /// <summary>Mensalidade para goleiros. Se nulo, usa MonthlyFee.</summary>
    public decimal?    GoalkeeperMonthlyFee  { get; private set; }

    public void SetPaymentMode(PaymentMode mode) => PaymentMode = mode;

    public void SetMonthlyFee(decimal? value)
    {
        if (value.HasValue && value.Value < 0)
            throw new InvalidOperationException("MonthlyFee nao pode ser negativo.");
        MonthlyFee = value;
    }

    public void SetGoalkeeperMonthlyFee(decimal? value)
    {
        if (value.HasValue && value.Value < 0)
            throw new InvalidOperationException("GoalkeeperMonthlyFee nao pode ser negativo.");
        GoalkeeperMonthlyFee = value;
    }

    // ── Regra de empate no MVP ────────────────────────────────────────────────
    public MvpTieRule MvpTieRule        { get; private set; } = MvpTieRule.AllMvp;
    public int        MvpTieMaxPlayers  { get; private set; } = 2;

    public void SetMvpTieRule(MvpTieRule rule, int? maxPlayers = null)
    {
        if (rule == MvpTieRule.AllMvpUpToMax)
        {
            if (!maxPlayers.HasValue || maxPlayers.Value < 2)
                throw new InvalidOperationException("MvpTieMaxPlayers deve ser pelo menos 2 quando a regra for AllMvpUpToMax.");
            MvpTieMaxPlayers = maxPlayers.Value;
        }
        MvpTieRule = rule;
    }

    // ── Visibilidade de estatísticas para jogadores ───────────────────────────
    public bool ShowPlayerStats { get; private set; } = false;
    public bool ShowStatsGeneralTab { get; private set; } = true;
    public bool ShowStatsPerMatchTab { get; private set; } = true;
    public bool ShowStatsClassificationTab { get; private set; } = true;

    public void SetShowPlayerStats(bool value) => ShowPlayerStats = value;

    // ── Campeonatos no histórico ──────────────────────────────────────────────
    /// <summary>
    /// Se o admin quer os campeonatos nas listas de histórico (histórico de partidas,
    /// últimas partidas do dashboard e histórico do jogador). Só mexe nas listas:
    /// as estatísticas seguem as regras de cada campeonato.
    /// </summary>
    public bool ShowChampionshipsInHistory { get; private set; } = false;

    public void SetShowChampionshipsInHistory(bool value) => ShowChampionshipsInHistory = value;

    // ── Página pública da patota (link compartilhado) ─────────────────────────
    /// <summary>
    /// Se a vitrine da patota (nome, logo, desde quando, números gerais, dia, horário e local
    /// do jogo) aparece para quem abre o link compartilhado, inclusive sem login. Desligada, o
    /// link mostra só "patota privada". Nunca expõe partidas, financeiro, enquetes ou presenças.
    /// </summary>
    public bool PublicPageEnabled { get; private set; } = true;

    public void SetPublicPageEnabled(bool value) => PublicPageEnabled = value;

    public void SetStatsTabs(bool general, bool perMatch, bool classification)
    {
        if (!general && !perMatch && !classification)
            throw new InvalidOperationException("Pelo menos uma aba de estatisticas deve ficar ativa.");

        ShowStatsGeneralTab = general;
        ShowStatsPerMatchTab = perMatch;
        ShowStatsClassificationTab = classification;
    }

    // ── Spotlight (slideshow do telão) ────────────────────────────────────────
    public string? SpotlightConfigJson { get; private set; }

    /// <summary>Configuração do Spotlight; padrão quando nunca foi salva ou o JSON não é lido.</summary>
    public SpotlightSettings GetSpotlightSettings()
    {
        if (string.IsNullOrWhiteSpace(SpotlightConfigJson))
            return new SpotlightSettings();

        try
        {
            return JsonSerializer.Deserialize<SpotlightSettings>(SpotlightConfigJson) ?? new SpotlightSettings();
        }
        catch (JsonException)
        {
            return new SpotlightSettings();
        }
    }

    public void SetSpotlightSettings(SpotlightSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SpotlightConfigJson = JsonSerializer.Serialize(settings.Normalized());
    }

    // ── Notificações configuráveis ────────────────────────────────────────────
    /// <summary>Dia do mês (1–28) em que a mensalidade vence. Null = sem lembrete automático.</summary>
    public int? PaymentDueDay { get; private set; }

    /// <summary>Horas após o encerramento da partida para finalizar o MVP automaticamente. Null = desativado.</summary>
    public int? AutoFinalizeMvpHours { get; private set; }

    public void SetPaymentDueDay(int? value)
    {
        if (value.HasValue && (value.Value < 1 || value.Value > 28))
            throw new InvalidOperationException("PaymentDueDay deve ser entre 1 e 28.");
        PaymentDueDay = value;
    }

    public void SetAutoFinalizeMvpHours(int? value)
    {
        if (value.HasValue && value.Value < 1)
            throw new InvalidOperationException("AutoFinalizeMvpHours deve ser maior que 0.");
        AutoFinalizeMvpHours = value;
    }

    public IReadOnlyList<ManualMatchScheduleEntry> GetManualMatchSchedules()
    {
        if (string.IsNullOrWhiteSpace(ManualMatchSchedulesJson))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<ManualMatchScheduleEntry>>(ManualMatchSchedulesJson) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public IReadOnlyList<DayOfWeek> GetDefaultDaysOfWeek()
    {
        if (!string.IsNullOrWhiteSpace(DefaultDaysOfWeekJson))
        {
            try
            {
                var days = JsonSerializer.Deserialize<List<DayOfWeek>>(DefaultDaysOfWeekJson);
                if (days is { Count: > 0 })
                    return days.Distinct().OrderBy(x => (int)x).ToList();
            }
            catch (JsonException)
            {
                // Configurações anteriores continuam usando o campo singular.
            }
        }

        return DefaultDayOfWeek.HasValue ? [DefaultDayOfWeek.Value] : [];
    }

    public DateTime? GetNextDefaultMatchAt(DateTime reference)
    {
        if (!DefaultKickoffTime.HasValue)
            return null;

        var candidates = GetDefaultDaysOfWeek()
            .Select(day =>
            {
                var offset = ((int)day - (int)reference.DayOfWeek + 7) % 7;
                var candidate = reference.Date.AddDays(offset).Add(DefaultKickoffTime.Value);
                return candidate <= reference ? candidate.AddDays(7) : candidate;
            })
            .ToList();

        return candidates.Count == 0 ? null : candidates.Min();
    }

    public void SetDefaultDaysOfWeek(IReadOnlyCollection<DayOfWeek>? days)
    {
        var normalized = (days ?? [])
            .Distinct()
            .OrderBy(x => (int)x)
            .ToList();
        DefaultDaysOfWeekJson = normalized.Count == 0
            ? null
            : JsonSerializer.Serialize(normalized);
        DefaultDayOfWeek = normalized.Count == 0 ? null : normalized[0];
    }

    public void SetMatchScheduling(
        bool enabled,
        short mode,
        DayOfWeek? scheduleDayOfWeek,
        TimeSpan? scheduleTime,
        IReadOnlyCollection<ManualMatchScheduleEntry>? manualSchedules)
    {
        if (mode is not (0 or 1))
            throw new InvalidOperationException("MatchSchedulingMode invalido.");

        if (scheduleTime.HasValue && (scheduleTime.Value < TimeSpan.Zero || scheduleTime.Value >= TimeSpan.FromDays(1)))
            throw new InvalidOperationException("MatchScheduleTime invalido.");

        MatchSchedulingEnabled = enabled;
        MatchSchedulingMode = mode;
        MatchScheduleDayOfWeek = scheduleDayOfWeek;
        MatchScheduleTime = scheduleTime;
        ManualMatchSchedulesJson = manualSchedules is { Count: > 0 }
            ? JsonSerializer.Serialize(manualSchedules.OrderBy(x => x.PlayedAt).ToList())
            : null;
    }

    public void Update(
        int minPlayers,
        int maxPlayers,
        string? defaultPlaceName,
        DayOfWeek? defaultDayOfWeek,
        TimeSpan? defaultKickoffTime)
    {
        SetPlayerLimits(minPlayers, maxPlayers);
        SetDefaultPlaceName(defaultPlaceName);
        SetDefaultSchedule(defaultDayOfWeek, defaultKickoffTime);
    }

    public void SetIcons(
        string? goalIcon,
        string? goalkeeperIcon,
        string? assistIcon,
        string? ownGoalIcon,
        string? mvpIcon,
        string? playerIcon,
        string? rank1Icon,
        string? rank2Icon,
        string? rank3Icon)
    {
        GoalIcon       = goalIcon;
        GoalkeeperIcon = goalkeeperIcon;
        AssistIcon     = assistIcon;
        OwnGoalIcon    = ownGoalIcon;
        MvpIcon        = mvpIcon;
        PlayerIcon     = playerIcon;
        Rank1Icon      = rank1Icon;
        Rank2Icon      = rank2Icon;
        Rank3Icon      = rank3Icon;
    }

    private void SetPlayerLimits(int minPlayers, int maxPlayers)
    {
        if (minPlayers <= 0)
            throw new InvalidOperationException("MinPlayers deve ser maior que 0.");

        if (maxPlayers <= 0)
            throw new InvalidOperationException("MaxPlayers deve ser maior que 0.");

        if (maxPlayers > 22)
            throw new InvalidOperationException("MaxPlayers nao pode ser maior que 22.");

        if (PrioritizeGoalkeepers && maxPlayers < 2)
            throw new InvalidOperationException("O limite deve ser de pelo menos 2 jogadores para priorizar goleiros.");

        MinPlayers = minPlayers;
        MaxPlayers = maxPlayers;
    }

    private void SetDefaultPlaceName(string? placeName)
    {
        DefaultPlaceName = string.IsNullOrWhiteSpace(placeName) ? null : placeName.Trim();
    }

    private void SetDefaultSchedule(DayOfWeek? dayOfWeek, TimeSpan? kickoffTime)
    {
        if (kickoffTime.HasValue)
        {
            if (kickoffTime.Value < TimeSpan.Zero || kickoffTime.Value >= TimeSpan.FromDays(1))
                throw new InvalidOperationException("DefaultKickoffTime invalido.");
        }

        DefaultDayOfWeek = dayOfWeek;
        DefaultKickoffTime = kickoffTime;
    }
}

public sealed class ManualMatchScheduleEntry
{
    public DateTime PlayedAt { get; set; }
    public bool Created { get; set; }
    public Guid? MatchId { get; set; }
}
