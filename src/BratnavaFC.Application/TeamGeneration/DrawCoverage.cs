namespace BratnavaFC.Application.TeamGeneration;

public sealed record DrawCoverage(int WithHistory, int WithRatings, int Total)
{
    public static DrawCoverage For(IReadOnlyCollection<BalanceCandidate> participants) => new(
        participants.Count(p => p.Stats.RoleMatchesPlayed >= 3),
        participants.Count(p => p.Player.IsGoalkeeper
            ? p.Stats.FootworkRatingNorm.HasValue && p.Stats.ReflexRatingNorm.HasValue && p.Stats.PositioningRatingNorm.HasValue
            : p.Stats.AttackRatingNorm.HasValue && p.Stats.DefenseRatingNorm.HasValue && p.Stats.PhysicalRatingNorm.HasValue),
        participants.Count);
}
