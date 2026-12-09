using BratnavaFC.Application.Services;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Entities;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BranavaFC.Tests;

public class GuestNotificationPolicyTests
{
    [Fact]
    public async Task MatchRemindersIncludeOnlyInvitedPendingGuests()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var invited = new PlayerEntity("Convidado", Guid.NewGuid(), group.Id, 0, false, true);
        var notInvited = new PlayerEntity("Outro", Guid.NewGuid(), group.Id, 0, false, true);
        invited.SetGuestGroupAccess(true); notInvited.SetGuestGroupAccess(true);
        var match = new MatchEntity(group.Id, DateTime.UtcNow.AddDays(1), "Campo");
        match.AddPlayer(new MatchPlayerEntity(invited.Id), invited);
        match.AddPlayer(new MatchPlayerEntity(notInvited.Id), notInvited);
        match.OpenAcceptation();
        db.Groups.Add(group); db.Players.AddRange(invited, notInvited); db.Matches.Add(match);
        db.ParticipationActionHistory.Add(new ParticipationActionHistoryEntity(group.Id, "match", match.Id, invited.Id,
            GuestMatchInvitations.Action, performedByUserId: Guid.NewGuid(), performedByAdmin: true));
        await db.SaveChangesAsync();
        var push = new Mock<IPushService>();
        var job = new MatchReminderJob(db, push.Object, Mock.Of<ILogger<MatchReminderJob>>());
        await job.ExecuteAsync(match.Id, group.Id, "24h");
        push.Verify(p => p.SendToUserAsync(invited.UserId!.Value, It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>(), group.Id), Times.Once);
        push.Verify(p => p.SendToUserAsync(notInvited.UserId!.Value, It.IsAny<string>(), It.IsAny<string>(),
            It.IsAny<Dictionary<string, string>>(), It.IsAny<CancellationToken>(), group.Id), Times.Never);
    }

    [Fact]
    public async Task GroupNotifications_GuestsReceiveOnlyAllowedEvents()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var member = new PlayerEntity("Membro", Guid.NewGuid(), group.Id, 0, false);
        var guest = new PlayerEntity("Convidado", Guid.NewGuid(), group.Id, 0, false, true);
        guest.SetGuestGroupAccess(true);
        var allowedEvent = new PollEntity(group.Id, "Evento", null, false, true, Guid.NewGuid(), type: "event", allowGuests: true);
        var restrictedEvent = new PollEntity(group.Id, "Evento restrito", null, false, true, Guid.NewGuid(), type: "event", allowGuests: false);
        db.Groups.Add(group); db.Players.AddRange(member, guest); db.Polls.AddRange(allowedEvent, restrictedEvent); await db.SaveChangesAsync();
        var push = new PushService(db, Mock.Of<ILogger<PushService>>());
        await push.SendToGroupAsync(group.Id, "Aviso", "Teste", new() { ["type"] = "birthday" });
        await push.SendToGroupAsync(group.Id, "Evento", "Teste", new() { ["type"] = "poll_created", ["pollId"] = allowedEvent.Id.ToString() });
        await push.SendToGroupAsync(group.Id, "Restrito", "Teste", new() { ["type"] = "poll_created", ["pollId"] = restrictedEvent.Id.ToString() });
        db.UserNotifications.Where(n => n.UserId == member.UserId).Should().HaveCount(3);
        db.UserNotifications.Where(n => n.UserId == guest.UserId).Should().ContainSingle(n => n.Title.Contains("Evento"));
    }

    [Fact]
    public async Task DirectNotifications_RequireInvitationForThatMatch()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var userId = Guid.NewGuid();
        var guest = new PlayerEntity("Convidado", userId, group.Id, 0, false, true);
        guest.SetGuestGroupAccess(true);
        var matchId = Guid.NewGuid();
        var otherMatch = Guid.NewGuid();
        db.Groups.Add(group); db.Players.Add(guest);
        db.ParticipationActionHistory.Add(new ParticipationActionHistoryEntity(group.Id, "match", matchId, guest.Id,
            GuestMatchInvitations.Action, performedByUserId: Guid.NewGuid(), performedByAdmin: true));
        await db.SaveChangesAsync();
        var push = new PushService(db, Mock.Of<ILogger<PushService>>());
        await push.SendToUserAsync(userId, "Cobrança", "Teste", new() { ["type"] = "payment_pending" }, groupId: group.Id);
        await push.SendToUserAsync(userId, "Jogo errado", "Teste", new() { ["type"] = "match_started", ["matchId"] = otherMatch.ToString() }, groupId: group.Id);
        await push.SendToUserAsync(userId, "Seu jogo", "Teste", new() { ["type"] = "match_started", ["matchId"] = matchId.ToString() }, groupId: group.Id);
        await push.SendDataOnlyToUsersAsync([userId], new() { ["type"] = "match_invite", ["matchId"] = matchId.ToString(), ["title"] = "Convite", ["body"] = "Teste" }, group.Id);
        db.UserNotifications.Where(n => n.UserId == userId).Select(n => n.Title).Should().BeEquivalentTo("Patota · Seu jogo", "Patota · Convite");
    }

    [Fact]
    public async Task MembershipInAnotherGroupKeepsItsNormalNotifications()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var userId = Guid.NewGuid();
        var guestGroup = new GroupEntity("G", null, Guid.NewGuid());
        var memberGroup = new GroupEntity("M", null, Guid.NewGuid());
        var guest = new PlayerEntity("Convidado", userId, guestGroup.Id, 0, false, true);
        guest.SetGuestGroupAccess(true);
        var member = new PlayerEntity("Membro", userId, memberGroup.Id, 0, false);
        db.Groups.AddRange(guestGroup, memberGroup); db.Players.AddRange(guest, member); await db.SaveChangesAsync();
        var push = new PushService(db, Mock.Of<ILogger<PushService>>());
        await push.SendToUserAsync(userId, "Aviso convidado", "Teste", new() { ["type"] = "birthday" }, groupId: guestGroup.Id);
        await push.SendToUserAsync(userId, "Aviso membro", "Teste", new() { ["type"] = "birthday" }, groupId: memberGroup.Id);
        db.UserNotifications.Should().ContainSingle(n => n.GroupId == memberGroup.Id);
    }
}
