namespace BratnavaFC.Domain.Models;

public static class MatchCapacityPolicy
{
    public const int ReservedGoalkeeperSlots = 2;

    public static bool HasCapacity(
        int maxPlayers,
        bool prioritizeGoalkeepers,
        bool isGoalkeeper,
        int acceptedPlayers,
        int acceptedGoalkeepers)
    {
        if (maxPlayers <= 0) return true;
        if (!prioritizeGoalkeepers) return acceptedPlayers < maxPlayers;

        var goalkeeperCapacity = Math.Min(ReservedGoalkeeperSlots, maxPlayers);
        var fieldCapacity = Math.Max(0, maxPlayers - goalkeeperCapacity);
        var acceptedInPosition = isGoalkeeper
            ? acceptedGoalkeepers
            : acceptedPlayers - acceptedGoalkeepers;
        var positionCapacity = isGoalkeeper ? goalkeeperCapacity : fieldCapacity;
        return acceptedInPosition < positionCapacity;
    }
}
