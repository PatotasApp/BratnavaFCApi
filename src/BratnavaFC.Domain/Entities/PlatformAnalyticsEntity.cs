namespace BratnavaFC.Domain.Entities;

/// <summary>Última atividade autenticada, removida junto à conta.</summary>
public sealed class PlatformUserActivityEntity
{
    public Guid UserId { get; set; }
    public DateTime LastSeenAt { get; set; }
}

/// <summary>Registro agregado sem identidade da conta excluída.</summary>
public sealed class PlatformAccountDeletionEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime DeletedAt { get; set; } = DateTime.UtcNow;
}

public sealed class PlatformAnalyticsCoverageEntity
{
    public int Id { get; set; } = 1;
    public DateTime StartedAt { get; set; }
}
