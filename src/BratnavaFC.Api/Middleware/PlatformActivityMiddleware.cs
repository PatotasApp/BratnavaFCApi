using System.Security.Claims;
using BratnavaFC.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace BratnavaFC.Api.Middleware;

/// <summary>Conta usuários únicos com atividade autenticada, sem gravar cada requisição.</summary>
public sealed class PlatformActivityMiddleware(RequestDelegate next, ILogger<PlatformActivityMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
        if (context.Response.StatusCode is < 200 or >= 400 ||
            context.User.Identity?.IsAuthenticated != true ||
            !context.Request.Path.StartsWithSegments("/api") ||
            context.Request.Path.StartsWithSegments("/api/admin") ||
            (HttpMethods.IsDelete(context.Request.Method) && context.Request.Path.Equals("/api/Users/me", StringComparison.OrdinalIgnoreCase)) ||
            !Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return;

        try
        {
            var db = context.RequestServices.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var threshold = now.AddMinutes(-15);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "PlatformUserActivity" ("UserId", "LastSeenAt")
                VALUES ({userId}, {now})
                ON CONFLICT ("UserId") DO UPDATE SET "LastSeenAt" = EXCLUDED."LastSeenAt"
                WHERE "PlatformUserActivity"."LastSeenAt" < {threshold}
                """, context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Não foi possível registrar atividade agregada.");
        }
    }
}
