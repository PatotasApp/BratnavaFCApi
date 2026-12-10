using BratnavaFC.Application.Services;
using BratnavaFC.Application.TeamGeneration.MultiTeam;
using BratnavaFC.Domain.Dtos.Championships;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace BranavaFC.Tests;

public sealed class ChampionshipNotificationTests
{
    [Fact]
    public async Task PresenceAndChanges_NotifyInvitedPlayersOnlyOncePerSuccessfulAction()
    {
        await using var db = DbContextFactory.Create(nameof(PresenceAndChanges_NotifyInvitedPlayersOnlyOncePerSuccessfulAction));
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var players = Enumerable.Range(0, 2).Select(i => new PlayerEntity($"P{i}", Guid.NewGuid(), group.Id, 0, false, false, Status.Active)).ToList();
        var championship = new ChampionshipEntity(group.Id, "Torneio", DateTime.UtcNow.AddDays(5), "Arena");
        db.Groups.Add(group);
        db.Players.AddRange(players);
        db.Championships.Add(championship);
        await db.SaveChangesAsync();
        var push = new PushService(db, Mock.Of<ILogger<PushService>>());
        var sut = new ChampionshipService(db, new MultiTeamGenerationService(new FakeStatsService([])), push: push);

        (await sut.OpenAcceptationAsync(group.Id, championship.Id, default)).Success.Should().BeTrue();
        (await sut.OpenAcceptationAsync(group.Id, championship.Id, default)).Success.Should().BeFalse();
        (await db.UserNotifications.CountAsync(n => n.Type == "championship_invite")).Should().Be(2);
        var update = new UpdateChampionshipDto("Torneio", championship.PlayedAt.AddDays(1), "Outra arena", championship.Rules);
        (await sut.UpdateAsync(group.Id, championship.Id, update, default)).Success.Should().BeTrue();
        (await db.UserNotifications.CountAsync(n => n.Type == "championship_updated")).Should().Be(2);
    }
}
