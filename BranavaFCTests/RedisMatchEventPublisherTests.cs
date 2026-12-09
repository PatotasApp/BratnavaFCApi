using System.Text.Json;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Application.Services;
using BratnavaFC.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using BratnavaFC.Domain.Common;
using Moq;

namespace BranavaFC.Tests;

public class RedisMatchEventPublisherTests
{
    [Theory]
    [InlineData("3f401edf-d309-4bae-97d8-28eae0da7a8a")]
    [InlineData("395f78ee-20ed-4e5d-a7a7-81ab76684946")]
    public async Task PublishAsync_EligibleGroupRecordsClickTime(string id)
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var groupId = Guid.Parse(id);
        var sut = new RedisMatchEventPublisher(Mock.Of<IRedisConnectionProvider>(), db,
            Mock.Of<ILogger<RedisMatchEventPublisher>>(), "replay_events");
        var clickedAt = new DateTimeOffset(2026, 12, 4, 22, 10, 5, TimeSpan.Zero);

        await sut.PublishAsync(groupId, Guid.NewGuid(), MatchEventType.GolTimeA, 15, 15, clickedAt);

        var row = await db.ReplayEventOutbox.SingleAsync();
        using var payload = JsonDocument.Parse(row.Payload);
        payload.RootElement.GetProperty("groupId").GetGuid().Should().Be(groupId);
        row.EventTime.Should().Be(clickedAt.AddHours(-3));
    }

    [Fact]
    public async Task PublishAsync_OtherGroupDoesNotCreateCameraRequest()
    {
        await using var db = DbContextFactory.Create(nameof(PublishAsync_OtherGroupDoesNotCreateCameraRequest));
        var sut = new RedisMatchEventPublisher(Mock.Of<IRedisConnectionProvider>(), db,
            Mock.Of<ILogger<RedisMatchEventPublisher>>());
        var result = await sut.PublishAsync(Guid.NewGuid(), Guid.NewGuid(), MatchEventType.GolTimeA, 15, 15);
        result.Should().Be("replay-disabled");
        (await db.ReplayEventOutbox.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task PublishAsync_WhenRedisUnavailable_ShouldPersistReplayEventOutbox()
    {
        await using var db = DbContextFactory.Create(nameof(PublishAsync_WhenRedisUnavailable_ShouldPersistReplayEventOutbox));
        var redis = new Mock<IRedisConnectionProvider>();
        redis.Setup(x => x.GetConnectionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((StackExchange.Redis.IConnectionMultiplexer?)null);

        var sut = new RedisMatchEventPublisher(
            redis.Object,
            db,
            Mock.Of<ILogger<RedisMatchEventPublisher>>(),
            "replay_events");

        var groupId = ReplayCapturePolicy.Bratnava;
        var matchId = Guid.NewGuid();
        var eventTime = new DateTimeOffset(2026, 7, 21, 21, 0, 0, TimeSpan.FromHours(-3));
        // O outbox grava o horário já com -3h (horário de parede da câmera/DVR).
        var expectedEventTime = eventTime.ToUniversalTime().AddHours(-3);

        var result = await sut.PublishAsync(
            groupId,
            matchId,
            MatchEventType.GolTimeA,
            secondsBeforeStart: 8,
            durationSeconds: 20,
            eventTime);

        result.Should().StartWith("db:");

        var outbox = await db.ReplayEventOutbox.SingleAsync();
        outbox.StreamKey.Should().Be("replay_events");
        outbox.GroupId.Should().Be(groupId);
        outbox.MatchId.Should().Be(matchId);
        outbox.Type.Should().Be(MatchEventType.GolTimeA);
        outbox.EventTime.Should().Be(expectedEventTime);
        outbox.SecondsBeforeStart.Should().Be(8);
        outbox.DurationSeconds.Should().Be(20);
        outbox.Status.Should().Be("Pending");
        outbox.Reason.Should().Contain("Redis");

        using var payload = JsonDocument.Parse(outbox.Payload);
        payload.RootElement.GetProperty("groupId").GetGuid().Should().Be(groupId);
        payload.RootElement.GetProperty("matchId").GetGuid().Should().Be(matchId);
        payload.RootElement.GetProperty("type").GetString().Should().Be("GolTimeA");
        payload.RootElement.GetProperty("secondsBeforeStart").GetInt32().Should().Be(8);
        payload.RootElement.GetProperty("durationSeconds").GetInt32().Should().Be(20);

        using var streamFields = JsonDocument.Parse(outbox.StreamFieldsJson);
        streamFields.RootElement.GetProperty("payload").GetString().Should().Be(outbox.Payload);
        streamFields.RootElement.GetProperty("groupId").GetString().Should().Be(groupId.ToString());
        streamFields.RootElement.GetProperty("matchId").GetString().Should().Be(matchId.ToString());
        streamFields.RootElement.GetProperty("type").GetString().Should().Be("GolTimeA");
        streamFields.RootElement.GetProperty("eventTime").GetString().Should().Be(expectedEventTime.ToString("O"));
        streamFields.RootElement.GetProperty("secondsBeforeStart").GetInt32().Should().Be(8);
        streamFields.RootElement.GetProperty("durationSeconds").GetInt32().Should().Be(20);
    }

    [Fact]
    public async Task PublishAsync_WithBrazilOffsetEventTime_ShouldPersistUtcOutbox()
    {
        await using var db = DbContextFactory.Create(nameof(PublishAsync_WithBrazilOffsetEventTime_ShouldPersistUtcOutbox));
        var redis = new Mock<IRedisConnectionProvider>();

        var sut = new RedisMatchEventPublisher(
            redis.Object,
            db,
            Mock.Of<ILogger<RedisMatchEventPublisher>>(),
            "replay_events");

        var eventTime = new DateTimeOffset(2026, 7, 21, 21, 0, 0, TimeSpan.FromHours(-3));
        // O outbox grava o horário já com -3h (horário de parede da câmera/DVR).
        var expectedEventTime = eventTime.ToUniversalTime().AddHours(-3);

        var result = await sut.PublishAsync(
            ReplayCapturePolicy.Kanelada,
            Guid.NewGuid(),
            MatchEventType.GolTimeA,
            secondsBeforeStart: 15,
            durationSeconds: 15,
            eventTime);

        result.Should().StartWith("db:");

        var outbox = await db.ReplayEventOutbox.SingleAsync();
        outbox.Type.Should().Be(MatchEventType.GolTimeA);
        outbox.EventTime.Offset.Should().Be(TimeSpan.Zero);
        outbox.EventTime.Should().Be(expectedEventTime);
    }
}
