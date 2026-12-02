using System.Reflection;
using System.Security.Claims;
using BratnavaFC.Api.Controllers;
using BratnavaFC.Domain.Entities;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BranavaFC.Tests;

public sealed class CrmLeadsTests
{
    [Fact]
    public void Crm_ExigeGodModeEmTodasAsAcoes()
    {
        typeof(CrmLeadsController).GetCustomAttribute<AuthorizeAttribute>()!.Roles.Should().Be("GodMode");
        typeof(CrmLeadsController).GetMethods().Where(x => x.DeclaringType == typeof(CrmLeadsController))
            .Should().OnlyContain(x => x.GetCustomAttribute<AllowAnonymousAttribute>() == null);
    }

    [Fact]
    public async Task CadastroEAlteracao_RegistramResponsavelStatusEHistoricoERejeitamVersaoAntiga()
    {
        await using var db = DbContextFactory.Create(nameof(CadastroEAlteracao_RegistramResponsavelStatusEHistoricoERejeitamVersaoAntiga));
        var first = new UserEntity("socio1", "Ana", "Silva", "ana@example.com", "hash", null, null, UserRole.GodMode);
        var second = new UserEntity("socio2", "Beto", "Souza", "beto@example.com", "hash", null, null, UserRole.GodMode);
        db.Users.AddRange(first, second);
        await db.SaveChangesAsync();
        var sut = Controller(db, first.Id);
        var initial = new CrmLeadsController.LeadInput("  Patota Azul ", " Maria ", "(11) 99999-1234", "novo", "Primeiro contato", first.Id, null);
        (await sut.Create(initial, default)).Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(201);
        var saved = await db.CrmLeads.SingleAsync();
        saved.GroupName.Should().Be("Patota Azul");
        saved.WhatsApp.Should().Be("11999991234");
        saved.AssignedToUserId.Should().Be(first.Id);

        var update = initial with { Status = "contato", AssignedToUserId = second.Id, Version = saved.Version };
        (await sut.Update(saved.Id, update, default)).Should().BeOfType<OkObjectResult>();
        saved.Version.Should().Be(2);
        saved.AssignedToUserId.Should().Be(second.Id);
        saved.Status.Should().Be("contato");
        var activities = await db.CrmLeadActivities.OrderBy(x => x.CreatedAt).ToListAsync();
        activities.Should().HaveCount(2);
        activities[1].Description.Should().Contain("Novo → Em contato").And.Contain("Ana Silva → Beto Souza");

        (await sut.Update(saved.Id, update with { AssignedToUserId = first.Id }, default)).Should().BeOfType<ConflictObjectResult>();
        saved.AssignedToUserId.Should().Be(second.Id);
        (await db.CrmLeadActivities.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task Cadastro_RejeitaResponsavelSemGodModeENumeroInvalido()
    {
        await using var db = DbContextFactory.Create(nameof(Cadastro_RejeitaResponsavelSemGodModeENumeroInvalido));
        var ordinary = new UserEntity("user", "Ana", "Silva", "ana@example.com", "hash", null, null);
        db.Users.Add(ordinary);
        await db.SaveChangesAsync();
        var sut = Controller(db, Guid.NewGuid());
        var input = new CrmLeadsController.LeadInput("Patota", "Ana", "11999991234", "novo", "", ordinary.Id, null);
        (await sut.Create(input, default)).Should().BeOfType<BadRequestObjectResult>();
        (await sut.Create(input with { AssignedToUserId = null, WhatsApp = "12" }, default)).Should().BeOfType<BadRequestObjectResult>();
        (await db.CrmLeads.CountAsync()).Should().Be(0);
    }

    private static CrmLeadsController Controller(BratnavaFC.Infrastructure.Data.AppDbContext db, Guid actor) => new(db) {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor.ToString()), new Claim(ClaimTypes.Role, "GodMode")], "test"))
        } }
    };
}
