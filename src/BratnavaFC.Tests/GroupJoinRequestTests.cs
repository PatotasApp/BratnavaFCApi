using BratnavaFC.Domain.Entities;
using Xunit;

namespace BratnavaFC.Tests;

public class GroupJoinRequestTests
{
    [Theory]
    [InlineData(GroupJoinMemberType.Monthly)]
    [InlineData(GroupJoinMemberType.Guest)]
    public void Approve_RecordsSelectedTypeAndPreventsSecondDecision(GroupJoinMemberType type)
    {
        var request = new GroupJoinRequestEntity(Guid.NewGuid(), Guid.NewGuid());
        var admin = Guid.NewGuid();
        request.Approve(admin, type);
        Assert.Equal(GroupJoinRequestStatus.Approved, request.Status);
        Assert.Equal(type, request.ApprovedAs);
        Assert.Equal(admin, request.DecidedByUserId);
        Assert.NotNull(request.DecidedAt);
        Assert.Throws<InvalidOperationException>(() => request.Cancel());
    }

    [Fact]
    public void Cancel_PreventsApproval()
    {
        var request = new GroupJoinRequestEntity(Guid.NewGuid(), Guid.NewGuid());
        request.Cancel();
        Assert.Equal(GroupJoinRequestStatus.Cancelled, request.Status);
        Assert.Throws<InvalidOperationException>(() => request.Approve(Guid.NewGuid(), GroupJoinMemberType.Monthly));
    }
}
