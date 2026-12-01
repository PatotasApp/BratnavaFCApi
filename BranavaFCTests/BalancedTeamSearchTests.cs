using BratnavaFC.Application.TeamGeneration;
using BratnavaFC.Domain.Dtos;
using BratnavaFC.Domain.Models;
using Xunit;

namespace BratnavaFC.Tests;

public sealed class BalancedTeamSearchTests
{
    private static BalanceCandidate Field(double attack, double defense) => new(
        new PlayerRequestDto(Guid.NewGuid(), "Linha", false),
        new PlayerStats { Name = "Linha", AttackRatingNorm = attack, DefenseRatingNorm = defense, PhysicalRatingNorm = .5 });

    private static BalanceCandidate Keeper(double feet, double reflex) => new(
        new PlayerRequestDto(Guid.NewGuid(), "Goleiro", true),
        new PlayerStats { Name = "Goleiro", FootworkRatingNorm = feet, ReflexRatingNorm = reflex, PositioningRatingNorm = reflex });

    [Fact]
    public void CompleteTeamSearchCanCompensateStrongerKeeper()
    {
        var weakKeeper = Keeper(.2, .2);
        var strongKeeper = Keeper(.9, .9);
        var strongField = Field(.9, .9);
        var weakField = Field(.4, .4);
        var result = BalancedTeamSearch.Generate(new[] { weakKeeper, strongKeeper, strongField, weakField }, 2, 2, 1, false);
        Assert.Single(result.Drafts);
        Assert.Contains(result.Drafts[0].Teams, t => t.Contains(weakKeeper) && t.Contains(strongField));
        Assert.All(result.Drafts[0].Teams, t => Assert.Single(t.Where(p => p.Player.IsGoalkeeper)));
    }

    [Fact]
    public void OddRosterIsAssignedAndFieldStrengthAccountsForRotation()
    {
        var players = Enumerable.Range(0, 13).Select(_ => Field(.5, .5)).ToList();
        var draft = Assert.Single(BalancedTeamSearch.Generate(players, 2, 6, 1, true).Drafts);
        Assert.Empty(draft.Unassigned);
        Assert.Equal(new[] { 6, 7 }, draft.Teams.Select(t => t.Count).Order().ToArray());
        Assert.Equal(BalancedTeamSearch.OnFieldStrength(draft.Teams[0], 6, true),
            BalancedTeamSearch.OnFieldStrength(draft.Teams[1], 6, true), 6);
    }

    [Fact]
    public void SixTeamsOfFiveUseBoundedSearchAndKeepAllPlayers()
    {
        var players = Enumerable.Range(0, 24).Select(i => Field(.3 + i % 6 * .1, .4 + i % 5 * .1)).ToList();
        players.AddRange(Enumerable.Range(0, 6).Select(i => Keeper(.3 + i * .1, .8 - i * .1)));
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var result = BalancedTeamSearch.Generate(players, 6, 5, 3, true);
        timer.Stop();
        Assert.True(result.SearchLimited);
        Assert.NotEmpty(result.Drafts);
        Assert.All(result.Drafts, d => {
            Assert.Empty(d.Unassigned);
            Assert.All(d.Teams, t => { Assert.Equal(5, t.Count); Assert.Single(t.Where(p => p.Player.IsGoalkeeper)); });
        });
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(20), $"Sorteio levou {timer.Elapsed}");
    }

    [Fact]
    public void ThirteenDifferentPlayers_MatchesIndependentExhaustiveRotationOracle()
    {
        double[] strengths = { .1, .2, .25, .3, .35, .4, .45, .5, .6, .7, .8, .9, 1.0 };
        var players = strengths.Select(x => Field(x, x)).ToList();
        double optimum = double.PositiveInfinity;
        // Enumerate every six-person team independently of the production search.
        for (int mask = 0; mask < (1 << 13); mask++)
        {
            if (System.Numerics.BitOperations.PopCount((uint)mask) != 6) continue;
            double six = Enumerable.Range(0, 13).Where(i => (mask & (1 << i)) != 0).Sum(i => strengths[i]);
            var seven = Enumerable.Range(0, 13).Where(i => (mask & (1 << i)) == 0).ToArray();
            double sevenSum = seven.Sum(i => strengths[i]);
            // Each rotation has six identical physical ratings; attack = defense = .8 * rating + .1.
            var rotationScores = seven.Select(i => 2.4 * Math.Abs(six - (sevenSum - strengths[i]))).ToArray();
            optimum = Math.Min(optimum, .5 * rotationScores.Average() + .5 * rotationScores.Max());
        }
        var result = BalancedTeamSearch.Generate(players, 2, 6, 1, false);
        Assert.False(result.SearchLimited);
        Assert.Equal(optimum, Assert.Single(result.Drafts).Score, 8);
    }

    [Fact]
    public void TwentyPlayers_SearchesAllValidTeamsWithinTimeLimit()
    {
        var players = Enumerable.Range(0, 20).Select(i => Field(.1 + i * .04, .9 - i * .04)).ToList();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var result = BalancedTeamSearch.Generate(players, 2, 10, 1, true);
        Assert.False(result.SearchLimited);
        Assert.Single(result.Drafts);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(20), $"Sorteio levou {timer.Elapsed}");
    }

    [Fact]
    public void CancelledSearchStopsWithoutReturningPartialResult()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var players = Enumerable.Range(0, 20).Select(_ => Field(.5, .5)).ToList();
        Assert.Throws<OperationCanceledException>(() => BalancedTeamSearch.Generate(players, 2, 10, 1, true, source.Token));
    }
}
