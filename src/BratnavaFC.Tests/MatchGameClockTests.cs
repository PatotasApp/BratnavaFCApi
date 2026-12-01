using BratnavaFC.Domain.Entities;
using BratnavaFC.Domain.Enums;
using Xunit;

namespace BratnavaFC.Tests;

public sealed class MatchGameClockTests
{
    [Fact]
    public void Clock_PersistsElapsedTimeAcrossPauseAndResume()
    {
        var match = StartedMatch();
        var start = new DateTime(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);

        match.PlayGameClock(start);
        match.PauseGameClock(start.AddMinutes(8).AddSeconds(15));

        Assert.Equal(495, match.GameClockElapsedSeconds);
        Assert.Null(match.GameClockRunningSinceUtc);

        match.PlayGameClock(start.AddMinutes(10));

        Assert.Equal(525, match.GetGameClockElapsedSeconds(start.AddMinutes(10).AddSeconds(30)));
    }

    [Fact]
    public void Clock_NeverExceedsConfiguredDuration()
    {
        var match = StartedMatch();
        var start = DateTime.UtcNow;
        match.SetGameClock(60, 59, start);
        match.PlayGameClock(start);

        Assert.Equal(60, match.GetGameClockElapsedSeconds(start.AddMinutes(2)));
    }

    [Fact]
    public void EndingMatch_FreezesClock()
    {
        var match = StartedMatch();
        match.PlayGameClock(DateTime.UtcNow.AddSeconds(-10));

        match.End();

        Assert.Null(match.GameClockRunningSinceUtc);
        Assert.InRange(match.GameClockElapsedSeconds, 9, 11);
    }

    private static MatchEntity StartedMatch()
    {
        var match = new MatchEntity(Guid.NewGuid(), DateTime.UtcNow, "Quadra");
        typeof(MatchEntity).GetProperty(nameof(MatchEntity.Status))!
            .SetValue(match, MatchStatus.Started);
        return match;
    }
}
