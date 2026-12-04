using BratnavaFC.Domain.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace BranavaFC.Tests;

public class UniformSnapshotTests
{
    [Fact]
    public async Task UniformSelection_IsPreservedAfterEdit_AndChangesWhenReassigned()
    {
        await using var db = DbContextFactory.Create(nameof(UniformSelection_IsPreservedAfterEdit_AndChangesWhenReassigned));
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var red = new TeamColorEntity(group.Id, "Roma", "#A00000");
        var blue = new TeamColorEntity(group.Id, "Lazio", "#0088FF");
        var replacement = new TeamColorEntity(group.Id, "Novo", "#112233");
        var a = new PlayerEntity("A", Guid.NewGuid(), group.Id, 0, false);
        var b = new PlayerEntity("B", Guid.NewGuid(), group.Id, 0, false);
        var match = new MatchEntity(group.Id, DateTime.UtcNow, "Quadra");
        match.AddPlayer(new MatchPlayerEntity(a.Id), a);
        match.AddPlayer(new MatchPlayerEntity(b.Id), b);
        match.OpenAcceptation(); match.AcceptInvite(a.Id); match.AcceptInvite(b.Id); match.GoToMatchMaking();
        match.SetTeamColors(red.Id, blue.Id);
        db.Groups.Add(group); db.TeamColors.AddRange(red, blue, replacement); db.Players.AddRange(a, b); db.Matches.Add(match);
        await db.SaveChangesAsync();

        red.SetName("Editado"); red.SetHexValue("#FFFFFF");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.Matches.SingleAsync(m => m.Id == match.Id);
        saved.TeamAColorNameSnapshot.Should().Be("Roma");
        saved.TeamAColorHexSnapshot.Should().Be("#A00000");
        saved.TeamBColorNameSnapshot.Should().Be("Lazio");
        saved.SetTeamColors(replacement.Id, null);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        saved = await db.Matches.SingleAsync(m => m.Id == match.Id);
        saved.TeamAColorNameSnapshot.Should().Be("Novo");
        saved.TeamAColorHexSnapshot.Should().Be("#112233");
        saved.TeamBColorNameSnapshot.Should().BeNull();
    }

    [Fact]
    public async Task ChampionshipTeam_PreservesItsSelectedColor()
    {
        await using var db = DbContextFactory.Create(nameof(ChampionshipTeam_PreservesItsSelectedColor));
        var groupId = Guid.NewGuid();
        var color = new TeamColorEntity(groupId, "Azul", "#123456");
        var team = new ChampionshipTeamEntity(Guid.NewGuid(), "Time", color.Id, 1);
        db.TeamColors.Add(color); db.Set<ChampionshipTeamEntity>().Add(team);
        await db.SaveChangesAsync();
        color.SetHexValue("#FFFFFF"); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var saved = await db.Set<ChampionshipTeamEntity>().SingleAsync();
        saved.ColorHexSnapshot.Should().Be("#123456");
        saved.ColorNameSnapshot.Should().Be("Azul");
    }
}
