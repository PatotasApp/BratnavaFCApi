using System.Security.Claims;
using BratnavaFC.Api.Controllers;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Entities;
using BratnavaFC.Infrastructure.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BratnavaFC.Domain.Common;

namespace BratnavaFC.JoinTests;
public class GroupJoinRequestsTests
{
    [Fact]
    public void Migration_GeneratesPostgresTableAndUniquePendingIndex()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=test;Password=test").Options;
        using var db = new AppDbContext(options);
        const string migration = "20261211210000_AddGroupJoinRequests";
        var migrations = db.Database.GetMigrations().ToList();
        Assert.Contains(migration, migrations);
        var previous = migrations[migrations.IndexOf(migration) - 1];
        var sql = db.GetService<IMigrator>().GenerateScript(previous, migration);
        Assert.Contains("CREATE TABLE \"GroupJoinRequests\"", sql);
        Assert.Contains("CREATE UNIQUE INDEX", sql);
        Assert.Contains("WHERE \"Status\" = 1", sql);
    }
    private static (AppDbContext db, UserEntity user, GroupEntity group) Setup()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
        var db = new AppDbContext(options);
        var user = new UserEntity("tester", "Teste", "Pessoa", "teste@example.com", "password-hash", null, null);
        var group = new GroupEntity("Patota Teste", null, Guid.NewGuid(), "ABCD2345");
        db.Users.Add(user); db.Groups.Add(group); db.SaveChanges();
        return (db, user, group);
    }
    private static GroupJoinRequestsController Controller(AppDbContext db, Guid userId, bool admin = false)
    {
        var matches = Substitute.For<IMatchService>();
        matches.SyncPlayerIntoActiveMatchesAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok()));
        var push = Substitute.For<IPushService>();
        var controller = new GroupJoinRequestsController(db, matches, push, NullLogger<GroupJoinRequestsController>.Instance);
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()), new(ClaimTypes.Role, admin ? "GodMode" : "User") };
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) } };
        return controller;
    }
    [Fact]
    public async Task ExactCode_DuplicateRequestAndRotation()
    {
        var (db, user, group) = Setup(); await using var _ = db;
        var c = Controller(db, user.Id);
        Assert.IsType<BadRequestObjectResult>(await c.Lookup(new("ABCD"), default));
        Assert.IsType<OkObjectResult>(await c.Lookup(new("abcd2345"), default));
        Assert.IsType<OkObjectResult>(await c.Create(new("ABCD2345"), default));
        Assert.IsType<OkObjectResult>(await c.Create(new("ABCD2345"), default));
        Assert.Single(db.GroupJoinRequests);
        group.RegenerateCode("WXYZ6789"); await db.SaveChangesAsync();
        Assert.IsType<NotFoundObjectResult>(await c.Lookup(new("ABCD2345"), default));
        Assert.Equal(GroupJoinRequestStatus.Pending, db.GroupJoinRequests.Single().Status);
    }
    [Fact]
    public async Task NonAdmin_CannotReadOrApproveRequests()
    {
        var (db, user, group) = Setup(); await using var _ = db;
        var request = new GroupJoinRequestEntity(group.Id, user.Id); db.GroupJoinRequests.Add(request); await db.SaveChangesAsync();
        var c = Controller(db, user.Id);
        Assert.IsType<ForbidResult>(await c.Group(group.Id, default));
        Assert.IsType<ForbidResult>(await c.Approve(group.Id, request.Id, new(GroupJoinMemberType.Monthly), default));
        Assert.Equal(GroupJoinRequestStatus.Pending, request.Status);
    }
    [Fact]
    public async Task RequestOwner_CanCancelOnlyTheirOwnRequest()
    {
        var (db, user, group) = Setup(); await using var _ = db;
        var request = new GroupJoinRequestEntity(group.Id, user.Id); db.GroupJoinRequests.Add(request); await db.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await Controller(db, Guid.NewGuid()).Cancel(request.Id, default));
        Assert.IsType<OkResult>(await Controller(db, user.Id).Cancel(request.Id, default));
        Assert.Equal(GroupJoinRequestStatus.Cancelled, request.Status);
    }
    [Fact]
    public async Task ExistingMember_CannotCreateAnotherRequest()
    {
        var (db, user, group) = Setup(); await using var _ = db;
        db.Players.Add(new PlayerEntity("Teste Pessoa", user.Id, group.Id, 0, false));
        await db.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await Controller(db, user.Id).Create(new("ABCD2345"), default));
        Assert.Empty(db.GroupJoinRequests);
    }

    [Theory]
    [InlineData(GroupJoinMemberType.Monthly)]
    [InlineData(GroupJoinMemberType.Guest)]
    public async Task AdminApproval_CreatesRequestedMembership(GroupJoinMemberType type)
    {
        var (db, user, group) = Setup(); await using var _ = db;
        var request = new GroupJoinRequestEntity(group.Id, user.Id); db.GroupJoinRequests.Add(request); await db.SaveChangesAsync();
        var result = await Controller(db, Guid.NewGuid(), admin: true).Approve(group.Id, request.Id, new(type), default);
        Assert.IsType<OkResult>(result);
        var player = Assert.Single(db.Players);
        Assert.Equal(type == GroupJoinMemberType.Guest, player.IsGuest);
        Assert.Equal(type == GroupJoinMemberType.Guest, player.GuestHasGroupAccess);
        Assert.Equal(GroupJoinRequestStatus.Approved, request.Status);
    }

    [Fact]
    public async Task AdminApproval_ReusesGuestRecordWhenPromoting()
    {
        var (db, user, group) = Setup(); await using var _ = db;
        var player = new PlayerEntity("Teste Pessoa", user.Id, group.Id, 0, false, true);
        db.Players.Add(player);
        var request = new GroupJoinRequestEntity(group.Id, user.Id); db.GroupJoinRequests.Add(request); await db.SaveChangesAsync();
        var result = await Controller(db, Guid.NewGuid(), admin: true).Approve(group.Id, request.Id, new(GroupJoinMemberType.Monthly), default);
        Assert.IsType<OkResult>(result);
        Assert.Equal(player.Id, Assert.Single(db.Players).Id);
        Assert.False(player.IsGuest);
        Assert.NotNull(player.JoinedAt);
    }
}
