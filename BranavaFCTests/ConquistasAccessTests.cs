using System.Security.Claims;
using BratnavaFC.Api.Controllers;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Application.Services;
using BratnavaFC.Domain.Dtos.Conquistas;
using BratnavaFC.Domain.Entities;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace BranavaFC.Tests;

public sealed class ConquistasAccessTests
{
    [Fact]
    public async Task ConvidadoVinculado_RecebeApenasAsPropriasConquistas()
    {
        await using var db = DbContextFactory.Create(nameof(ConvidadoVinculado_RecebeApenasAsPropriasConquistas));
        var userId = Guid.NewGuid();
        var group = new GroupEntity("Patota", null, Guid.NewGuid());
        var guest = new PlayerEntity("Convidado", userId, group.Id, 3m, false);
        guest.SetIsGuest(true);
        var other = new PlayerEntity("Outro", Guid.NewGuid(), group.Id, 3m, false);
        db.Groups.Add(group); db.Players.AddRange(guest, other); await db.SaveChangesAsync();
        var service = new Mock<IConquistaService>();
        service.Setup(s => s.GetGroupConquistasAsync(group.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GroupConquistasDto { Players = [new() { PlayerId = guest.Id, UserId = userId }, new() { PlayerId = other.Id, UserId = other.UserId }] });
        var controller = new ConquistasController(service.Object, Mock.Of<IConquistaProjectionService>(), db) {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, "User")], "Tests")) } }
        };
        var response = (OkObjectResult)await controller.GetGroup(group.Id, null, CancellationToken.None);
        var result = (GroupConquistasDto)response.Value!.GetType().GetProperty("data")!.GetValue(response.Value)!;
        result.Players.Select(p => p.PlayerId).Should().Equal(guest.Id);
    }

    [Fact]
    public async Task ConvidadoComConta_ApareceNoResultadoDasConquistas()
    {
        await using var db = DbContextFactory.Create(nameof(ConvidadoComConta_ApareceNoResultadoDasConquistas));
        var groupId = Guid.NewGuid();
        var guest = new PlayerEntity("Convidado", Guid.NewGuid(), groupId, 3m, false);
        guest.SetIsGuest(true);
        db.Players.Add(guest); await db.SaveChangesAsync();
        var service = new ConquistaService(db, Mock.Of<IConquistaProjectionService>());
        var result = await service.GetGroupConquistasAsync(groupId);
        result.Players.Should().ContainSingle(p => p.PlayerId == guest.Id);
    }
}
