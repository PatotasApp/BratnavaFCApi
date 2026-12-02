using System.Security.Claims;
using BratnavaFC.Api.Controllers;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Dtos.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace BranavaFC.Tests;

public sealed class UserRoleAuthorizationTests
{
    [Fact]
    public async Task AdminNaoPodeAlterarPerfilDaPlataforma()
    {
        var service = new Mock<IUserService>();
        var controller = new UsersController(service.Object) {
            ControllerContext = new ControllerContext {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(
                    new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "test")) }
            }
        };
        var result = await controller.UpdateAsync(Guid.NewGuid(), new UpdateUserDto { Role = 3 }, CancellationToken.None);
        Assert.IsType<ForbidResult>(result);
        service.Verify(x => x.UpdateAsync(It.IsAny<Guid>(), It.IsAny<UpdateUserDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
