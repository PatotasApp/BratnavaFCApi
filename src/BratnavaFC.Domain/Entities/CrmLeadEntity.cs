namespace BratnavaFC.Domain.Entities;

/// <summary>Contato comercial da plataforma, restrito à equipe GodMode.</summary>
public sealed class CrmLeadEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string GroupName { get; set; } = "";
    public string ContactName { get; set; } = "";
    public string WhatsApp { get; set; } = "";
    public string Status { get; set; } = "novo";
    public string Notes { get; set; } = "";
    public Guid? AssignedToUserId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int Version { get; set; } = 1;
}

public sealed class CrmLeadActivityEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LeadId { get; set; }
    public Guid ActorUserId { get; set; }
    public string Description { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
