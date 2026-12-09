using BratnavaFC.Domain.Enums;

namespace BratnavaFC.Domain.Dtos.Players;

public sealed record UpdatePlayerDto(
    string Name,
    Guid GroupId,
    decimal SkillPoints,
    bool IsGoalkeeper,
    bool IsGuest,
    Status Status,
    int? GuestStarRating = null,
    int? AttackRating = null,
    int? DefenseRating = null,
    int? OverallRating = null,
    int? FootworkRating = null,
    int? ReflexRating = null,
    int? PositioningRating = null,
    bool UpdateGoalkeeperRatings = false,
    bool? GuestHasGroupAccess = null);
