namespace BratnavaFC.Domain.Entities;

public enum GroupJoinRequestStatus : short
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4
}

public enum GroupJoinMemberType : short
{
    Monthly = 1,
    Guest = 2
}

/// <summary>Pedido de entrada iniciado pelo usuário, distinto do convite enviado pelo administrador.</summary>
public class GroupJoinRequestEntity : BaseEntity
{
    public Guid GroupId { get; private set; }
    public Guid UserId { get; private set; }
    public GroupJoinRequestStatus Status { get; private set; }
    public GroupJoinMemberType? ApprovedAs { get; private set; }
    public Guid? DecidedByUserId { get; private set; }
    public DateTime? DecidedAt { get; private set; }

    private GroupJoinRequestEntity() { }

    public GroupJoinRequestEntity(Guid groupId, Guid userId)
    {
        if (groupId == Guid.Empty || userId == Guid.Empty)
            throw new ArgumentException("Patota e usuário são obrigatórios.");
        GroupId = groupId;
        UserId = userId;
        Status = GroupJoinRequestStatus.Pending;
    }

    public void Approve(Guid adminId, GroupJoinMemberType memberType)
    {
        EnsurePending();
        if (adminId == Guid.Empty || !Enum.IsDefined(memberType))
            throw new ArgumentException("Administrador e tipo de participação válidos são obrigatórios.");
        Status = GroupJoinRequestStatus.Approved;
        ApprovedAs = memberType;
        DecidedByUserId = adminId;
        DecidedAt = DateTime.UtcNow;
    }

    public void Reject(Guid adminId)
    {
        EnsurePending();
        if (adminId == Guid.Empty) throw new ArgumentException("Administrador é obrigatório.");
        Status = GroupJoinRequestStatus.Rejected;
        DecidedByUserId = adminId;
        DecidedAt = DateTime.UtcNow;
    }

    public void Cancel()
    {
        EnsurePending();
        Status = GroupJoinRequestStatus.Cancelled;
        DecidedAt = DateTime.UtcNow;
    }

    private void EnsurePending()
    {
        if (Status != GroupJoinRequestStatus.Pending)
            throw new InvalidOperationException("A solicitação já foi encerrada.");
    }
}
