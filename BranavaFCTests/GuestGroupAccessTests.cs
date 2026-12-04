using BratnavaFC.Application.Abstractions;
using BratnavaFC.Application.Services;
using BratnavaFC.Domain.Dtos.Polls;
using BratnavaFC.Domain.Entities;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BranavaFC.Tests;

public class GuestGroupAccessTests
{
    [Fact]
    public void GroupAccess_RequiresLinkedGuest_AndIsClearedOnUnlink()
    {
        var player = new PlayerEntity("Convidado", null, Guid.NewGuid(), 0, false, true);
        var enable = () => player.SetGuestGroupAccess(true);
        enable.Should().Throw<InvalidOperationException>();
        player.SetUser(Guid.NewGuid());
        player.SetGuestGroupAccess(true);
        player.GuestHasGroupAccess.Should().BeTrue();
        player.ClearUser();
        player.GuestHasGroupAccess.Should().BeFalse();
    }

    [Fact]
    public async Task LinkedGuest_IsNotIncludedInMonthlyCharges()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("G", null, Guid.NewGuid());
        var member = new PlayerEntity("Mensalista", Guid.NewGuid(), group.Id, 0, false);
        var guest = new PlayerEntity("Convidado", Guid.NewGuid(), group.Id, 0, false, true);
        guest.SetGuestGroupAccess(true);
        db.Groups.Add(group);
        db.Players.AddRange(member, guest);
        await db.SaveChangesAsync();
        var sut = new PaymentService(db, Mock.Of<IPushService>(), Mock.Of<ILogger<PaymentService>>(), Mock.Of<IFinancialTransactionService>());
        var result = await sut.GetMonthlyGridAsync(group.Id, DateTime.UtcNow.Year);
        result.Success.Should().BeTrue();
        result.Data!.Players.Should().ContainSingle(p => p.PlayerId == member.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EventGuestVote_RespectsAllowGuests_ForPlayerAndAdmin(bool allowGuests)
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var groupId = Guid.NewGuid();
        var player = new PlayerEntity("Convidado", Guid.NewGuid(), groupId, 0, false, true);
        player.SetGuestGroupAccess(true);
        var poll = new PollEntity(groupId, "Evento", null, false, true, Guid.NewGuid(),
            type: "event", allowGuests: allowGuests);
        var option = new PollOptionEntity(poll.Id, "Sim", null, null);
        db.Players.Add(player);
        db.Polls.Add(poll);
        db.PollOptions.Add(option);
        await db.SaveChangesAsync();
        var sut = new PollService(db, Mock.Of<IPushService>(), Mock.Of<INotificationScheduler>(), Mock.Of<ILogger<PollService>>());

        var userVote = await sut.CastVoteAsync(groupId, poll.Id, player.Id,
            new CastVoteDto { OptionIds = [option.Id] });
        userVote.Success.Should().Be(allowGuests);
        var adminVote = await sut.AdminCastVoteAsync(groupId, poll.Id,
            new AdminCastVoteDto { PlayerId = player.Id, OptionIds = [option.Id] });
        adminVote.Success.Should().Be(allowGuests);
    }
}
