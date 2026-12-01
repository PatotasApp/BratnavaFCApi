using BratnavaFC.Domain.Models;
using Xunit;

namespace BratnavaFC.Tests;

public sealed class MatchCapacityPolicyTests
{
    [Fact]
    public void PriorityEnabled_UsesTenFieldAndTwoGoalkeeperSlots_WhenMaximumIsTwelve()
    {
        Assert.False(MatchCapacityPolicy.HasCapacity(12, true, false, 10, 0));
        Assert.True(MatchCapacityPolicy.HasCapacity(12, true, true, 10, 0));
        Assert.True(MatchCapacityPolicy.HasCapacity(12, true, true, 11, 1));
        Assert.False(MatchCapacityPolicy.HasCapacity(12, true, true, 12, 2));
    }

    [Fact]
    public void PriorityDisabled_UsesOnlyTheOverallLimit()
    {
        Assert.True(MatchCapacityPolicy.HasCapacity(12, false, false, 11, 0));
        Assert.False(MatchCapacityPolicy.HasCapacity(12, false, true, 12, 0));
    }
}
