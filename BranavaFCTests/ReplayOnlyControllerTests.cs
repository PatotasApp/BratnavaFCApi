using System.Security.Claims;
using BratnavaFC.Api.Controllers;
using BratnavaFC.Api.Realtime;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Dtos;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Enums;
using BratnavaFC.Infrastructure.Cloudflare;
using BratnavaFC.Infrastructure.Redis;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace BranavaFC.Tests;

public class ReplayOnlyControllerTests
{
    [Fact]
    public async Task MemberCanPublishPlayOnlyDuringOwnGroupsStartedMatch()
    {
        await using var db = DbContextFactory.Create(nameof(MemberCanPublishPlayOnlyDuringOwnGroupsStartedMatch));
        var groupId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var a = new PlayerEntity("A", userId, groupId, 0, false);
        var b = new PlayerEntity("B", Guid.NewGuid(), groupId, 0, false);
        var match = new MatchEntity(groupId, DateTime.UtcNow, "Quadra");
        match.AddPlayer(new MatchPlayerEntity(a.Id), a);
        match.AddPlayer(new MatchPlayerEntity(b.Id), b);
        match.OpenAcceptation();
        match.AcceptInvite(a.Id);
        match.AcceptInvite(b.Id);
        match.GoToMatchMaking();
        match.AssignTeams([a.Id], [b.Id]);
        match.Start();
        var beforeA = match.TeamAGoals;
        var beforeB = match.TeamBGoals;
        db.Players.AddRange(a, b);
        db.Matches.Add(match);
        await db.SaveChangesAsync();
        var publisher = new Mock<IMatchEventPublisher>();
        publisher.Setup(p => p.PublishAsync(groupId, match.Id, MatchEventType.Jogada, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync("ok");
        var controller = new MatchesController(Mock.Of<IMatchService>(), db, publisher.Object,
            Mock.Of<IReplayUrlService>(), Mock.Of<IHttpClientFactory>(), Mock.Of<IBetService>(), Mock.Of<IRealtimeNotifier>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"))
            }}
        };

        (await controller.PublishMatchEvent(groupId, match.Id, new PublishMatchEventRequest(MatchEventType.Jogada), CancellationToken.None)).Should().BeOfType<OkObjectResult>();
        (await controller.PublishMatchEvent(Guid.NewGuid(), match.Id, new PublishMatchEventRequest(MatchEventType.Jogada), CancellationToken.None)).Should().BeOfType<ForbidResult>();
        (await controller.PublishMatchEvent(groupId, Guid.NewGuid(), new PublishMatchEventRequest(MatchEventType.Jogada), CancellationToken.None)).Should().BeOfType<ForbidResult>();
        match.TeamAGoals.Should().Be(beforeA);
        match.TeamBGoals.Should().Be(beforeB);
        publisher.Verify(p => p.PublishAsync(groupId, match.Id, MatchEventType.Jogada, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task QuickGoal_PreservesPreviouslyRecordedDetailedAndOwnGoals()
    {
        await using var db = DbContextFactory.Create(nameof(QuickGoal_PreservesPreviouslyRecordedDetailedAndOwnGoals));
        var groupId = Guid.NewGuid();
        var match = new MatchEntity(groupId, DateTime.UtcNow, "Quadra");
        var a = new PlayerEntity("A", Guid.NewGuid(), groupId, 0, false);
        var b = new PlayerEntity("B", Guid.NewGuid(), groupId, 0, false);
        var playerA = new MatchPlayerEntity(a.Id);
        var playerB = new MatchPlayerEntity(b.Id);
        match.AddPlayer(playerA, a);
        match.AddPlayer(playerB, b);
        match.OpenAcceptation();
        match.AcceptInvite(a.Id);
        match.AcceptInvite(b.Id);
        match.GoToMatchMaking();
        match.AssignTeams([a.Id], [b.Id]);
        match.Start();
        match.AddGoalByMatchPlayer(playerA.Id, null, 20);
        match.AddGoalByMatchPlayer(playerA.Id, null, 30, isOwnGoal: true);
        db.Matches.Add(match);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var publisher = new Mock<IMatchEventPublisher>();
        publisher.Setup(p => p.PublishAsync(groupId, match.Id, MatchEventType.GolTimeB, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync("ok");
        var controller = new MatchesController(Mock.Of<IMatchService>(), db, publisher.Object,
            Mock.Of<IReplayUrlService>(), Mock.Of<IHttpClientFactory>(), Mock.Of<IBetService>(), Mock.Of<IRealtimeNotifier>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "GodMode")], "test"))
            }}
        };
        var result = await controller.PublishMatchEvent(groupId, match.Id,
            new PublishMatchEventRequest(MatchEventType.GolTimeB), CancellationToken.None);
        result.Should().BeOfType<OkObjectResult>();
        var saved = await db.Matches.AsNoTracking().SingleAsync(m => m.Id == match.Id);
        saved.TeamAGoals.Should().Be(1);
        saved.TeamBGoals.Should().Be(2);
        saved.QuickTeamBGoals.Should().Be(1);
    }

    [Fact]
    public async Task OtherGroup_GoalUpdatesScoreWithoutEnqueuingCameraRequest()
    {
        await using var db = DbContextFactory.Create(nameof(OtherGroup_GoalUpdatesScoreWithoutEnqueuingCameraRequest));
        var groupId = Guid.NewGuid();
        var match = new MatchEntity(groupId, DateTime.UtcNow, "Quadra");
        var a = new PlayerEntity("A", Guid.NewGuid(), groupId, 0, false);
        var b = new PlayerEntity("B", Guid.NewGuid(), groupId, 0, false);
        match.AddPlayer(new MatchPlayerEntity(a.Id), a);
        match.AddPlayer(new MatchPlayerEntity(b.Id), b);
        match.OpenAcceptation();
        match.AcceptInvite(a.Id);
        match.AcceptInvite(b.Id);
        match.GoToMatchMaking();
        match.AssignTeams([a.Id], [b.Id]);
        match.Start();
        db.Matches.Add(match);
        await db.SaveChangesAsync();
        var publisher = new RedisMatchEventPublisher(Mock.Of<IRedisConnectionProvider>(), db,
            Mock.Of<ILogger<RedisMatchEventPublisher>>());
        var controller = new MatchesController(Mock.Of<IMatchService>(), db, publisher,
            Mock.Of<IReplayUrlService>(), Mock.Of<IHttpClientFactory>(), Mock.Of<IBetService>(), Mock.Of<IRealtimeNotifier>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "GodMode")], "test"))
            }}
        };
        var response = await controller.PublishMatchEvent(groupId, match.Id,
            new PublishMatchEventRequest(MatchEventType.GolTimeA), CancellationToken.None);
        response.Should().BeOfType<OkObjectResult>();
        match.TeamAGoals.Should().Be(1);
        (await db.ReplayEventOutbox.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task DetailedGoalReplay_RecordsTeamAndClickTimeWithoutChangingScore()
    {
        await using var db = DbContextFactory.Create(nameof(DetailedGoalReplay_RecordsTeamAndClickTimeWithoutChangingScore));
        var groupId = Guid.NewGuid();
        var match = new MatchEntity(groupId, DateTime.UtcNow, "Quadra");
        db.Matches.Add(match);
        await db.SaveChangesAsync();
        var beforeA = match.TeamAGoals;
        var beforeB = match.TeamBGoals;
        var clickedAt = new DateTimeOffset(2026, 12, 4, 22, 10, 5, TimeSpan.Zero);
        var publisher = new Mock<IMatchEventPublisher>();
        publisher.Setup(p => p.PublishAsync(groupId, match.Id, MatchEventType.GolTimeA, 15, 15, clickedAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync("db:id");
        var controller = new MatchesController(Mock.Of<IMatchService>(), db, publisher.Object,
            Mock.Of<IReplayUrlService>(), Mock.Of<IHttpClientFactory>(), Mock.Of<IBetService>(), Mock.Of<IRealtimeNotifier>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "GodMode")], "test"))
            }}
        };
        var response = await controller.PublishReplayOnly(groupId, match.Id,
            new PublishMatchEventRequest(MatchEventType.GolTimeA, EventTime: clickedAt), CancellationToken.None);
        response.Should().BeOfType<OkObjectResult>();
        match.TeamAGoals.Should().Be(beforeA);
        match.TeamBGoals.Should().Be(beforeB);
        publisher.VerifyAll();
    }
}
