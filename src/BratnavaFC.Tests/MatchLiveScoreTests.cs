using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Enums;
using Xunit;

namespace BratnavaFC.Tests;

public sealed class MatchLiveScoreTests
{
    [Theory]
    [InlineData(false, 1, 0)]
    [InlineData(true, 0, 1)]
    public void ClearingAuthor_PreservesCreditedTeamTimeAndScore(bool ownGoal, int expectedA, int expectedB)
    {
        var (match, teamA, _) = StartedMatch();
        match.AddGoalByMatchPlayer(teamA.Id, null, 990, ownGoal);
        var goalId = Assert.Single(match.Goals).Id;
        match.ClearGoalAuthor(goalId);
        Assert.Empty(match.Goals);
        var anonymous = Assert.Single(match.GetQuickGoals());
        Assert.Equal(ownGoal ? 2 : 1, anonymous.Team);
        Assert.Equal("16:30", anonymous.Time);
        Assert.Equal(expectedA, match.TeamAGoals);
        Assert.Equal(expectedB, match.TeamBGoals);
    }
    [Fact]
    public void QuickGoals_KeepIndividualTimesWhenOneIsRemoved()
    {
        var (match, _, _) = StartedMatch();
        match.IncrementReplayGoal(MatchEventType.GolTimeA, "16:30");
        match.IncrementReplayGoal(MatchEventType.GolTimeA, "16:35");
        var first = match.GetQuickGoals()[0];
        var second = match.GetQuickGoals()[1];
        match.RemoveQuickGoal(1, first.Id);
        Assert.Equal("16:35", Assert.Single(match.GetQuickGoals()).Time);
        Assert.Equal(second.Id, Assert.Single(match.GetQuickGoals()).Id);
        Assert.Equal(1, match.TeamAGoals);
    }
    [Fact]
    public void QuickAndDetailedGoals_AreCombinedWithoutLosingEitherKind()
    {
        var (match, teamA, teamB) = StartedMatch();

        match.IncrementReplayGoal(MatchEventType.GolTimeA);
        match.AddGoalByMatchPlayer(teamB.Id, null, 42);

        Assert.Equal(1, match.QuickTeamAGoals);
        Assert.Equal(0, match.QuickTeamBGoals);
        Assert.Equal(1, match.TeamAGoals);
        Assert.Equal(1, match.TeamBGoals);
    }

    [Fact]
    public void EditingDetailedGoal_DoesNotEraseQuickGoal()
    {
        var (match, teamA, teamB) = StartedMatch();
        match.IncrementReplayGoal(MatchEventType.GolTimeA);
        match.AddGoalByMatchPlayer(teamB.Id, null, 15);
        var goal = Assert.Single(match.Goals);

        match.UpdateGoal(goal.Id, teamA.Id, null, 20);

        Assert.Equal(2, match.TeamAGoals);
        Assert.Equal(0, match.TeamBGoals);
    }

    [Fact]
    public void OwnGoal_IsAddedToOpponentAlongsideQuickGoals()
    {
        var (match, teamA, _) = StartedMatch();
        match.IncrementReplayGoal(MatchEventType.GolTimeB);

        match.AddGoalByMatchPlayer(teamA.Id, null, 33, isOwnGoal: true);

        Assert.Equal(0, match.TeamAGoals);
        Assert.Equal(2, match.TeamBGoals);
    }

    private static (MatchEntity Match, MatchPlayerEntity TeamA, MatchPlayerEntity TeamB) StartedMatch()
    {
        var groupId = Guid.NewGuid();
        var match = new MatchEntity(groupId, DateTime.UtcNow, "Quadra");
        var playerA = new PlayerEntity("Jogador A", Guid.NewGuid(), groupId, 0, false);
        var playerB = new PlayerEntity("Jogador B", Guid.NewGuid(), groupId, 0, false);
        var teamA = new MatchPlayerEntity(playerA.Id);
        var teamB = new MatchPlayerEntity(playerB.Id);

        match.AddPlayer(teamA, playerA);
        match.AddPlayer(teamB, playerB);
        teamA.SetTeam(1);
        teamB.SetTeam(2);
        typeof(MatchEntity).GetProperty(nameof(MatchEntity.Status))!
            .SetValue(match, MatchStatus.Started);

        return (match, teamA, teamB);
    }
}
