using BratnavaFC.Application.Services;
using BratnavaFC.Domain.Dtos;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Enums;
using FluentAssertions;

namespace BranavaFC.Tests;

[Trait("Category", "Postgres")]
public sealed class PlayerStatsRolePostgresTests : IClassFixture<CampeonatoPostgresFixture>
{
    private readonly CampeonatoPostgresFixture _fixture;
    public PlayerStatsRolePostgresTests(CampeonatoPostgresFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task MatchRoleHistory_QueryExecutesOnPostgres_AndIgnoresFieldGames()
    {
        await using var db = await _fixture.CreateDatabaseAsync("stats_rolegk");
        var group = new GroupEntity("Teste", null, Guid.NewGuid());
        db.Groups.Add(group);
        var player = new PlayerEntity("Linha", null, group.Id, 0, false);
        var opponent = new PlayerEntity("Outro", null, group.Id, 0, false);
        db.Players.AddRange(player, opponent);
        await db.SaveChangesAsync();
        foreach (var isGoalkeeper in new[] { false, true, true, true })
        {
            var match = new MatchEntity(group.Id, DateTime.UtcNow, "Arena");
            match.AddPlayer(new MatchPlayerEntity(player.Id), player);
            match.AddPlayer(new MatchPlayerEntity(opponent.Id), opponent);
            match.Players.Single(p => p.PlayerId == player.Id).SetIsGoalkeeper(isGoalkeeper);
            db.Matches.Add(match);
            match.OpenAcceptation();
            match.AcceptInvite(player.Id);
            match.AcceptInvite(opponent.Id);
            match.GoToMatchMaking();
            match.AssignTeams([player.Id], [opponent.Id]);
            match.Start();
            match.End();
            match.GoToPostGame();
            match.SetScore(1, 0);
            match.FinalizeByVotes();
            await db.SaveChangesAsync();
        }
        db.ChangeTracker.Clear();
        var result = await new PlayerStatsService(db).EnrichPlayersAsync([new PlayerRequestDto(player.Id, player.Name, true)]);
        result.Success.Should().BeTrue();
        result.Data!.Single().RoleMatchesPlayed.Should().Be(3);
        result.Data.Single().Wins.Should().Be(3);
    }
}
