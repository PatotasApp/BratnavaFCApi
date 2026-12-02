using System.Security.Claims;
using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Dtos.Users;
using BratnavaFC.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BratnavaFC.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "User,Admin,GodMode")]
public sealed class UsersController : BaseApiController
{
    private readonly IUserService _userService;

    public UsersController(IUserService userService)
    {
        _userService = userService;
    }

    /// <summary>
    /// Perfil interno do usuário autenticado. O cadastro não tem endpoint: a conta é criada no
    /// Firebase pelo front-end e provisionada aqui no primeiro acesso autenticado.
    ///
    /// Também reconcilia o e-mail com o do token — ver SyncEmailFromTokenAsync no UserService.
    /// </summary>
    [HttpGet("me")]
    public async Task<IActionResult> GetMeAsync(CancellationToken cancellationToken)
    {
        if (!TryGetInternalUserId(out var userId))
            return Unauthorized();

        // MapInboundClaims está desligado, então a claim chega como "email"; o nome longo do
        // .NET fica como segundo caminho para não depender dessa configuração.
        var tokenEmail = User.FindFirstValue("email")
                      ?? User.FindFirstValue(ClaimTypes.Email);

        var result = await _userService.GetMeAsync(userId, tokenEmail, cancellationToken);
        return ToResponse(result);
    }

    /// <summary>
    /// Edita o próprio perfil. Um campo "email" no payload é ignorado — e-mail é read-only,
    /// gerenciado no Firebase.
    /// </summary>
    [HttpPut("me")]
    public async Task<IActionResult> UpdateMeAsync(
        [FromBody] UpdateMeDto dto,
        CancellationToken cancellationToken)
    {
        if (dto == null) return BadRequest();

        if (!TryGetInternalUserId(out var userId))
            return Unauthorized();

        var result = await _userService.UpdateMeAsync(userId, dto, cancellationToken);
        return ToResponse(result);
    }

    /// <summary>
    /// Identidade INTERNA, injetada pelo FirebaseIdentityMiddleware. Nunca é o UID do Firebase.
    /// </summary>
    private bool TryGetInternalUserId(out Guid userId)
        => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);

    [HttpGet("{userId:guid}")]
    public async Task<IActionResult> GetUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var result = await _userService.GetUserByIdAsync(userId, cancellationToken);
        return ToResponse(result);
    }

    [HttpGet]
    public async Task<IActionResult> GetAllAsync(
        [FromQuery] string? search,
        [FromQuery] string? userName,
        [FromQuery] Status? status,
        [FromQuery] int? role,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool includeInactive = false,
        CancellationToken cancellationToken = default)
    {
        var req = new ListUsersRequestDto
        {
            Search = search,
            UserName = userName,
            Status = status,
            Role = role,
            Page = page,
            PageSize = pageSize,
            IncludeInactive = includeInactive
        };

        var result = await _userService.GetAllAsync(req, cancellationToken);
        return ToResponse(result);
    }

    /// <summary>
    /// Fluxo administrativo: altera perfil, role e status de QUALQUER usuário.
    ///
    /// Restrito a Admin/GodMode. Sem isso, a role da classe (que inclui "User") deixaria
    /// qualquer autenticado alterar o perfil alheio passando o GUID — e o UpdateUserDto
    /// aceita Role, então um usuário comum poderia se promover a GodMode numa request.
    /// O usuário comum edita o próprio perfil por PUT /api/users/me.
    /// </summary>
    [Authorize(Roles = "Admin,GodMode")]
    [HttpPut("{userId:guid}")]
    public async Task<IActionResult> UpdateAsync(Guid userId, [FromBody] UpdateUserDto dto, CancellationToken cancellationToken)
    {
        if (dto == null) return BadRequest();
        // Alterar o perfil da plataforma é reservado a GodMode; admins de patota
        // não podem se promover nem promover outras contas por chamada direta à API.
        if (dto.Role.HasValue && !User.IsInRole("GodMode")) return Forbid();

        var result = await _userService.UpdateAsync(userId, dto, cancellationToken);
        return ToResponse(result);
    }

    /// <summary>
    /// Troca a própria foto. O alvo vem da identidade do token, não da URL: um userId na rota
    /// seria um alvo escolhido pelo cliente, e a autorização passaria a depender de comparar o
    /// que ele mandou com quem ele é.
    /// </summary>
    [HttpPost("me/photo")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadMyPhotoAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (!TryGetInternalUserId(out var userId))
            return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest("Selecione uma foto.");
        if (file.Length > 5 * 1024 * 1024)
            return BadRequest("A foto deve ter no máximo 5 MB.");

        await using var stream = file.OpenReadStream();

        var result = await _userService.SetPhotoAsync(userId, stream, cancellationToken);
        return ToResponse(result);
    }

    /// <summary>
    /// Exclusão definitiva da própria conta, exigida pela Google Play para qualquer app com
    /// cadastro. O alvo vem do token, nunca da rota — mesmo motivo do me/photo: um userId
    /// escolhido pelo cliente transformaria a autorização em "comparar o que ele mandou com
    /// quem ele é".
    ///
    /// Responde 409 com a lista de patotas quando ele é o único administrador de alguma.
    /// A lista é acionável de propósito: o cliente leva a pessoa até cada uma para promover
    /// outro administrador.
    /// </summary>
    [HttpDelete("me")]
    public async Task<IActionResult> DeleteMyAccountAsync(CancellationToken cancellationToken)
    {
        if (!TryGetInternalUserId(out var userId))
            return Unauthorized();

        var result = await _userService.DeleteMyAccountAsync(userId, cancellationToken);
        return ToResponse(result);
    }

    /// <summary>Remove a própria foto. Mesmo motivo do POST para o alvo vir do token.</summary>
    [HttpDelete("me/photo")]
    public async Task<IActionResult> DeleteMyPhotoAsync(CancellationToken cancellationToken)
    {
        if (!TryGetInternalUserId(out var userId))
            return Unauthorized();

        var result = await _userService.RemovePhotoAsync(userId, cancellationToken);
        return ToResponse(result);
    }

    [Authorize(Roles = "Admin,GodMode")]
    [HttpPut("{userId:guid}/inactivate")]
    public async Task<IActionResult> InactivateAsync(Guid userId, CancellationToken cancellationToken)
    {
        var result = await _userService.InactivateAsync(userId, cancellationToken);
        return ToResponse(result);
    }

    [Authorize(Roles = "Admin,GodMode")]
    [HttpPut("{userId:guid}/reactivate")]
    public async Task<IActionResult> ReactivateAsync(Guid userId, CancellationToken cancellationToken)
    {
        var result = await _userService.ReactivateAsync(userId, cancellationToken);
        return ToResponse(result);
    }
}
