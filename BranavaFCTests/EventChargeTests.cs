using BratnavaFC.Application.Abstractions;
using BratnavaFC.Application.Services;
using BratnavaFC.Domain.Dtos.Payments;
using BratnavaFC.Domain.Entities;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;

namespace BranavaFC.Tests;

public class EventChargeTests
{
    [Theory]
    [InlineData(false, 80, 3)]
    [InlineData(true, 60, 2)]
    public async Task Charge_AggregatesGuests_AndCanExcludeChildren(bool excludeChildren, decimal total, int guestsCharged)
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var player = new PlayerEntity("Fulano", null, group.Id, 0, false);
        var poll = new PollEntity(group.Id, "Churrasco", null, false, true, Guid.NewGuid(), type: "event", eventDate: new DateOnly(2020, 1, 1), allowGuests: true);
        var adult = new PollGuestEntity(poll.Id, player.Id, "Adulto", true);
        var child = new PollGuestEntity(poll.Id, player.Id, "Criança", false);
        db.Groups.Add(group); db.Players.Add(player); db.Polls.Add(poll); db.PollGuests.AddRange(adult, child);
        await db.SaveChangesAsync();
        var service = new PaymentService(db, Mock.Of<IPushService>(), Mock.Of<ILogger<PaymentService>>(), Mock.Of<IFinancialTransactionService>());
        var before = DateTime.UtcNow.AddSeconds(-1);
        var result = await service.CreateEventChargeAsync(group.Id, poll.Id, new CreateEventChargeDto {
            Name = "Churrasco", Amount = 20, ExcludeChildren = excludeChildren,
            Attendees = [new EventChargeAttendeeDto { PlayerId = player.Id, IncludePlayer = true, GuestIds = [adult.Id, child.Id], AdditionalAdults = 1 }]
        }, Guid.NewGuid());
        result.Success.Should().BeTrue(result.Error);
        var payment = result.Data!.Payments.Should().ContainSingle().Subject;
        payment.Amount.Should().Be(total);
        payment.EventGuestCount.Should().Be(guestsCharged);
        payment.EventIncludesPlayer.Should().BeTrue();
        payment.EventUnitAmount.Should().Be(20);
        result.Data.EventId.Should().Be(poll.Id);
        result.Data.CreatedAt.Should().BeOnOrAfter(before);
    }

    [Fact]
    public async Task Charge_RejectsGuestFromAnotherOwner()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var player = new PlayerEntity("Fulano", null, group.Id, 0, false);
        var other = new PlayerEntity("Outro", null, group.Id, 0, false);
        var poll = new PollEntity(group.Id, "Evento", null, false, true, Guid.NewGuid(), type: "event");
        var guest = new PollGuestEntity(poll.Id, other.Id, "Convidado", true);
        db.Groups.Add(group); db.Players.AddRange(player, other); db.Polls.Add(poll); db.PollGuests.Add(guest); await db.SaveChangesAsync();
        var service = new PaymentService(db, Mock.Of<IPushService>(), Mock.Of<ILogger<PaymentService>>(), Mock.Of<IFinancialTransactionService>());
        var result = await service.CreateEventChargeAsync(group.Id, poll.Id, new CreateEventChargeDto {
            Name = "Evento", Amount = 20, Attendees = [new EventChargeAttendeeDto { PlayerId = player.Id, IncludePlayer = true, GuestIds = [guest.Id] }]
        }, Guid.NewGuid());
        result.Success.Should().BeFalse();
        db.ExtraCharges.Should().BeEmpty();
    }

    [Fact]
    public async Task LinkedGuest_CanSeeEventCharge_WithoutMonthlyCharge()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var userId = Guid.NewGuid();
        var player = new PlayerEntity("Convidado", userId, group.Id, 0, false, true);
        player.SetGuestGroupAccess(true);
        var poll = new PollEntity(group.Id, "Evento", null, false, true, Guid.NewGuid(), type: "event");
        db.Groups.Add(group); db.Players.Add(player); db.Polls.Add(poll); await db.SaveChangesAsync();
        var service = new PaymentService(db, Mock.Of<IPushService>(), Mock.Of<ILogger<PaymentService>>(), Mock.Of<IFinancialTransactionService>());
        var created = await service.CreateEventChargeAsync(group.Id, poll.Id, new CreateEventChargeDto {
            Name = "Evento", Amount = 20, Attendees = [new EventChargeAttendeeDto { PlayerId = player.Id, IncludePlayer = true }]
        }, Guid.NewGuid());
        created.Success.Should().BeTrue(created.Error);
        var charges = await service.GetMyExtraChargesAsync(group.Id, userId);
        charges.Data!.Items.Should().ContainSingle();
        var pending = await service.GetMyPendingItemsAsync(group.Id, userId);
        pending.Data.Should().ContainSingle(p => p.Type == BratnavaFC.Domain.Dtos.Payments.PendingPaymentType.Extra);
    }
}
