using System.Text.Json;
using BratnavaFC.Api.Controllers;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Application.Services;
using BratnavaFC.Domain.Common;
using BratnavaFC.Domain.Dtos;
using BratnavaFC.Domain.Entities;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace BranavaFC.Tests;

public class GroupSettingsReplayCompatibilityTests
{
    [Theory]
    [InlineData("3f401edf-d309-4bae-97d8-28eae0da7a8a", true)]
    [InlineData("395f78ee-20ed-4e5d-a7a7-81ab76684946", true)]
    [InlineData("00000000-0000-0000-0000-000000000001", false)]
    public async Task ReplayCapability_IsAvailableAtRootAndInEnvelope(string groupId, bool expected)
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        db.Entry(group).Property(x => x.Id).CurrentValue = Guid.Parse(groupId);
        db.Groups.Add(group);
        await db.SaveChangesAsync();
        var service = new GroupSettingsService(db);
        var controller = new GroupSettingsController(service, db);
        var response = (OkObjectResult)await controller.Get(group.Id, CancellationToken.None);
        var json = JsonSerializer.SerializeToElement(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.GetProperty("success").GetBoolean().Should().BeTrue();
        json.GetProperty("replayCaptureEnabled").GetBoolean().Should().Be(expected);
        json.GetProperty("data").GetProperty("replayCaptureEnabled").GetBoolean().Should().Be(expected);
        (await service.UpsertAsync(group.Id, new UpsertGroupSettingsDto { MinPlayers = 5, MaxPlayers = 6 }, CancellationToken.None)).Success.Should().BeTrue();
        response = (OkObjectResult)await controller.Get(group.Id, CancellationToken.None);
        json = JsonSerializer.SerializeToElement(response.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.GetProperty("replayCaptureEnabled").GetBoolean().Should().Be(expected);
        json.GetProperty("data").GetProperty("replayCaptureEnabled").GetBoolean().Should().Be(expected);
    }

    [Fact]
    public async Task MissingGroupPreservesErrorResponse()
    {
        await using var db = DbContextFactory.Create(Guid.NewGuid().ToString());
        var service = new Mock<IGroupSettingsService>();
        service.Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<GroupSettingsDto>.Fail("Patota não encontrada."));
        var controller = new GroupSettingsController(service.Object, db);
        (await controller.Get(Guid.NewGuid(), CancellationToken.None)).Should().BeOfType<BadRequestObjectResult>();
    }
}
