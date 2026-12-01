using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Dtos;

namespace BratnavaFC.Application.TeamGeneration.Strategies;

/// <summary>Generates complete teams using the shared role-aware balancing search.</summary>
public sealed class ProfileStrategy : ITeamGenerationStrategy
{
    private readonly IPlayerStatsService _statsService;

    public ProfileStrategy(IPlayerStatsService statsService)
        => _statsService = statsService ?? throw new ArgumentNullException(nameof(statsService));

    public Task<TeamsOptionsResultDto> GenerateTeamsAsync(List<PlayerRequestDto> players,
        TeamGenerationSettings settings, int optionsCount = 3, CancellationToken cancellationToken = default)
        => BalancedTeamSearch.GenerateMatchAsync(_statsService, players, settings, optionsCount, false, cancellationToken);
}
