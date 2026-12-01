namespace BratnavaFC.Domain.Dtos;

public sealed record UpdateMatchClockDto(
    string Action,
    int? DurationSeconds = null,
    int? ElapsedSeconds = null);

public sealed record MatchClockDto(
    int DurationSeconds,
    int ElapsedSeconds,
    DateTime? RunningSinceUtc);
