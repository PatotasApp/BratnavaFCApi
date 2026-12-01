using System;

namespace BratnavaFC.Domain.Dtos;

public sealed class UpsertGroupSettingsDto
{
    public int MinPlayers { get; set; }
    public int MaxPlayers { get; set; }
    public bool? PrioritizeGoalkeepers { get; set; }
    public string? DefaultPlaceName { get; set; }
    private string? _defaultPlaceAddress;
    private double? _defaultPlaceLatitude;
    private double? _defaultPlaceLongitude;

    public string? DefaultPlaceAddress
    {
        get => _defaultPlaceAddress;
        set { _defaultPlaceAddress = value; HasStructuredLocation = true; }
    }
    public double? DefaultPlaceLatitude
    {
        get => _defaultPlaceLatitude;
        set { _defaultPlaceLatitude = value; HasStructuredLocation = true; }
    }
    public double? DefaultPlaceLongitude
    {
        get => _defaultPlaceLongitude;
        set { _defaultPlaceLongitude = value; HasStructuredLocation = true; }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasStructuredLocation { get; private set; }
    public DayOfWeek? DefaultDayOfWeek { get; set; }
    public List<DayOfWeek>? DefaultDaysOfWeek { get; set; }
    public TimeSpan? DefaultKickoffTime { get; set; }

    // ── Ícones configuráveis ─────────────────────────────────────────────────
    public string? GoalIcon       { get; set; }
    public string? GoalkeeperIcon { get; set; }
    public string? AssistIcon     { get; set; }
    public string? OwnGoalIcon    { get; set; }
    public string? MvpIcon        { get; set; }
    public string? PlayerIcon     { get; set; }
    public string? Rank1Icon      { get; set; }
    public string? Rank2Icon      { get; set; }
    public string? Rank3Icon      { get; set; }

    // ── Pagamento ────────────────────────────────────────────────────────────
    /// <summary>0 = Monthly, 1 = PerGame. Null = não alterar.</summary>
    public int?     PaymentMode          { get; set; }
    public decimal? MonthlyFee           { get; set; }
    public decimal? GoalkeeperMonthlyFee { get; set; }

    // ── Regra de empate no MVP ────────────────────────────────────────────────
    /// <summary>0 = NoMvp, 1 = AllMvp, 2 = AllMvpUpToMax. Null = não alterar.</summary>
    public int? MvpTieRule       { get; set; }
    public int? MvpTieMaxPlayers { get; set; }

    // ── Visibilidade de estatísticas ──────────────────────────────────────────
    /// <summary>null = não alterar</summary>
    public bool? ShowPlayerStats { get; set; }
    public bool? ShowStatsGeneralTab { get; set; }
    public bool? ShowStatsPerMatchTab { get; set; }
    public bool? ShowStatsClassificationTab { get; set; }

    // ── Campeonatos no histórico ──────────────────────────────────────────────
    /// <summary>null = não alterar</summary>
    public bool? ShowChampionshipsInHistory { get; set; }

    /// <summary>Página pública da patota (link compartilhado). Null = não mexe.</summary>
    public bool? PublicPageEnabled { get; set; }

    // ── Notificações configuráveis ────────────────────────────────────────────
    /// <summary>Dia do mês (1–28) para vencimento da mensalidade. Null = sem lembrete.</summary>
    public int? PaymentDueDay        { get; set; }
    /// <summary>Horas após encerrar para finalizar MVP automaticamente. Null = desativado.</summary>
    public int? AutoFinalizeMvpHours { get; set; }

    // ── Agendamento automático de partidas ───────────────────────────────────
    /// <summary>0 = Manual, 1 = Recurring. Null = Manual.</summary>
    public bool? MatchSchedulingEnabled { get; set; }
    public int? MatchSchedulingMode { get; set; }
    public DayOfWeek? MatchScheduleDayOfWeek { get; set; }
    public TimeSpan? MatchScheduleTime { get; set; }
    public List<ManualMatchScheduleDto>? ManualMatchSchedules { get; set; }
}
