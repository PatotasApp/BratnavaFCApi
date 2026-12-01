using BratnavaFC.Application.Abstractions;
using BratnavaFC.Domain.Common;
using BratnavaFC.Domain.Dtos;
using BratnavaFC.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static BratnavaFC.Application.TeamGeneration.StrategyHelpers;

namespace BratnavaFC.Application.TeamGeneration.Championship;

/// <summary>Um time sorteado: jogadores, goleiro e a soma da força (mesma medida da partida).</summary>
public sealed record ChampionshipDrawTeam(IReadOnlyList<Guid> PlayerIds, Guid? GoalkeeperPlayerId, double Strength);

/// <summary>Uma opção de sorteio. Quem ficou de fora (manual, goleiros fora do sorteio) vai em Unassigned.</summary>
public sealed record ChampionshipDrawOption(
    IReadOnlyList<ChampionshipDrawTeam> Teams,
    IReadOnlyList<Guid> UnassignedPlayerIds,
    double StrengthDifference,
    DrawCoverage? Coverage = null,
    bool? SearchLimited = null);

/// <summary>
/// Sorteio do campeonato com os mesmos métodos da partida (Manual, Aleatório, Algoritmo,
/// Por vitórias e Por perfil) e a quantidade de times como mais um parâmetro.
///
/// Não mexe no sorteio da partida: com 2 times usa as próprias estratégias dela; com 3 ou mais
/// aplica a mesma ideia de cada método para N times. Os goleiros são os marcados antes do
/// sorteio; com "incluir goleiros", cada time recebe um antes dos demais.
/// </summary>
public sealed class ChampionshipTeamDrawService
{
    private const int MaximumOptions = 10;

    private readonly IPlayerStatsService _stats;
    private readonly TeamGenerationService _twoTeams;

    public ChampionshipTeamDrawService(IPlayerStatsService stats, ILoggerFactory? loggerFactory = null)
    {
        _stats = stats ?? throw new ArgumentNullException(nameof(stats));
        _twoTeams = new TeamGenerationService(stats, loggerFactory ?? NullLoggerFactory.Instance);
    }

    public async Task<Result<List<ChampionshipDrawOption>>> GenerateAsync(
        List<PlayerRequestDto> players,
        int teamCount,
        StrategyType strategy,
        bool includeGoalkeepers,
        int optionsCount = 3,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (teamCount < 2)
            return Fail("A quantidade de times deve ser pelo menos 2.");
        if (!Enum.IsDefined(strategy))
            return Fail("Método de sorteio inválido.");
        if (players.Select(p => p.Id).Distinct().Count() != players.Count)
            return Fail("A lista de jogadores contém IDs repetidos.");
        optionsCount = Math.Clamp(optionsCount, 1, MaximumOptions);

        if (strategy == StrategyType.Manual)
        {
            // Como na partida: todos ficam sem time e o admin monta na etapa Times.
            var empty = Enumerable.Range(0, teamCount)
                .Select(_ => new ChampionshipDrawTeam([], null, 0)).ToList();
            return Result<List<ChampionshipDrawOption>>.Ok(
                [new ChampionshipDrawOption(empty, players.Select(p => p.Id).ToList(), 0)]);
        }

        var pool = includeGoalkeepers ? players : players.Where(p => !p.IsGoalkeeper).ToList();
        if (pool.Count < teamCount)
            return Fail("Há menos jogadores para sortear do que times.");

        if (pool.Count(p => p.IsGoalkeeper) > teamCount)
            return Fail("Há mais goleiros do que times. Escolha quem vai ao gol e ajuste as funções antes de sortear.");

        var statsResult = await LoadStatsByPlayerId(_stats, pool, ct).ConfigureAwait(false);
        if (!statsResult.Success)
            return Fail(statsResult.Error ?? "Não foi possível calcular a força dos jogadores.");
        var statsById = statsResult.Data!;
        PlayerStats StatsOf(PlayerRequestDto p) => GetOrCreateStats(statsById, p.Id, p.Name);

        if (strategy == StrategyType.Profile)
        {
            var unrated = pool.Where(p => !p.IsGoalkeeper).FirstOrDefault(p =>
            {
                var s = StatsOf(p);
                return !s.IsPlayingAlternateRole && (!s.AttackRatingNorm.HasValue || !s.DefenseRatingNorm.HasValue || !s.PhysicalRatingNorm.HasValue);
            });
            if (unrated is not null)
                return Fail($"Por perfil precisa das notas de ataque, defesa e físico de todos os jogadores de linha (falta {unrated.Name}).");
        }

        if (strategy is StrategyType.Algorithm or StrategyType.Profile)
        {
            var candidates = pool.Select(p => new BalanceCandidate(p, StatsOf(p))).ToList();
            var useHistory = strategy == StrategyType.Algorithm;
            var search = BalancedTeamSearch.Generate(candidates, teamCount, (pool.Count + teamCount - 1) / teamCount,
                optionsCount, useHistory, ct);
            var coverage = DrawCoverage.For(candidates);
            var excluded = players.Where(p => !includeGoalkeepers && p.IsGoalkeeper).Select(p => p.Id).ToList();
            return Result<List<ChampionshipDrawOption>>.Ok(search.Drafts.Select(draft =>
            {
                var teams = draft.Teams.Select(team => new ChampionshipDrawTeam(
                    team.Select(p => p.Player.Id).ToList(),
                    team.FirstOrDefault(p => p.Player.IsGoalkeeper)?.Player.Id,
                    BalancedTeamSearch.OnFieldStrength(team, pool.Count / teamCount, useHistory))).ToList();
                return new ChampionshipDrawOption(teams, excluded, teams.Max(t => t.Strength) - teams.Min(t => t.Strength),
                    coverage, search.SearchLimited);
            }).ToList());
        }

        List<List<List<Guid>>> byOption = teamCount == 2
            ? await TwoTeamsAsync(pool, strategy, optionsCount, ct).ConfigureAwait(false)
            : strategy switch
            {
                StrategyType.Random => RandomTeams(pool, teamCount, optionsCount),
                StrategyType.GroupByWins => ByWinsTeams(pool, teamCount, optionsCount, StatsOf),
                _ => [],
            };

        if (byOption.Count == 0 || byOption.All(o => o.All(t => t.Count == 0)))
            return Fail("Não foi possível montar uma opção de times com esse método.");

        var playersById = players.ToDictionary(p => p.Id);
        double WeightOf(Guid id) => EffectiveWeight(StatsOf(playersById[id]));

        var seen = new HashSet<string>();
        var options = new List<ChampionshipDrawOption>();
        foreach (var option in byOption)
        {
            if (includeGoalkeepers)
                SpreadGoalkeepers(option, id => playersById[id].IsGoalkeeper, WeightOf);
            if (!seen.Add(Key(option))) continue;

            var assigned = option.SelectMany(t => t).ToHashSet();
            var teamsDto = option.Select(team => new ChampionshipDrawTeam(
                team,
                team.Cast<Guid?>().FirstOrDefault(id => playersById[id!.Value].IsGoalkeeper),
                Math.Round(team.Sum(WeightOf), 4))).ToList();
            var strengths = teamsDto.Select(t => t.Strength).ToList();
            options.Add(new ChampionshipDrawOption(
                teamsDto,
                players.Where(p => !assigned.Contains(p.Id)).Select(p => p.Id).ToList(),
                Math.Round(strengths.Max() - strengths.Min(), 4)));
        }

        return Result<List<ChampionshipDrawOption>>.Ok(options.OrderBy(o => o.StrengthDifference).Take(optionsCount).ToList());
    }

    // ── 2 times: as estratégias da partida ──────────────────────────────────

    private async Task<List<List<List<Guid>>>> TwoTeamsAsync(
        List<PlayerRequestDto> pool, StrategyType strategy, int optionsCount, CancellationToken ct)
    {
        int perTeam = Math.Max(1, pool.Count / 2);
        var generated = (await _twoTeams.GenerateAsync(pool, strategy, perTeam, includeGoalkeepers: true, optionsCount, ct)
            .ConfigureAwait(false)).Data;
        var options = (generated?.Options ?? [])
            .Select(o => new List<List<Guid>>
            {
                o.TeamA.Select(p => p.PlayerId).ToList(),
                o.TeamB.Select(p => p.PlayerId).ToList(),
            })
            .ToList();

        // No campeonato, quem sobrou no sorteio aleatório ou por vitórias também recebe time.
        foreach (var option in options)
        {
            foreach (var left in pool.Where(p => !option.Any(t => t.Contains(p.Id))).OrderByDescending(p => p.IsGoalkeeper))
                option.OrderBy(t => t.Count).ThenBy(t => t.Count(id => pool.First(p => p.Id == id).IsGoalkeeper)).First().Add(left.Id);
        }
        return options;
    }

    // ── 3+ times ─────────────────────────────────────────────────────────────

    private static List<List<List<Guid>>> RandomTeams(List<PlayerRequestDto> pool, int teamCount, int optionsCount)
    {
        var options = new List<List<List<Guid>>>();
        for (var attempt = 0; attempt < Math.Max(20, optionsCount * 10) && options.Count < optionsCount * 3; attempt++)
        {
            var shuffled = pool.OrderBy(_ => Random.Shared.Next()).ToList();
            options.Add(Distribute(shuffled, teamCount, i => i % teamCount));
        }
        return options;
    }

    /// <summary>Ordena por vitórias (como na partida) e distribui em padrões diferentes.</summary>
    private static List<List<List<Guid>>> ByWinsTeams(
        List<PlayerRequestDto> pool, int teamCount, int optionsCount, Func<PlayerRequestDto, PlayerStats> statsOf)
    {
        var ordered = pool
            .OrderByDescending(p => statsOf(p).Wins)
            .ThenByDescending(p => EffectiveWeight(statsOf(p)))
            .ThenBy(p => p.Id)
            .ToList();
        Func<int, int>[] patterns =
        [
            i => i % teamCount,                                  // 1, 2, 3, 1, 2, 3…
            i => (i + 1) % teamCount,                            // começa pelo segundo time
            i => (i / teamCount) % 2 == 0                         // serpentina: 1, 2, 3, 3, 2, 1…
                ? i % teamCount
                : teamCount - 1 - i % teamCount,
        ];
        return patterns.Take(Math.Max(optionsCount, 1)).Select(p => Distribute(ordered, teamCount, p)).ToList();
    }

    // ── Auxiliares ───────────────────────────────────────────────────────────

    /// <summary>
    /// Goleiros primeiro, um por time; depois os demais na ordem dada, cada um no time que o
    /// padrão indicar (ou no próximo com vaga). Os tamanhos ficam iguais ou com 1 de diferença.
    /// </summary>
    private static List<List<Guid>> Distribute(List<PlayerRequestDto> ordered, int teamCount, Func<int, int> pattern)
    {
        var capacities = Capacities(ordered.Count, teamCount);
        var teams = Enumerable.Range(0, teamCount).Select(_ => new List<Guid>()).ToList();
        var goalkeepers = ordered.Where(p => p.IsGoalkeeper).Take(teamCount).ToList();
        for (var i = 0; i < goalkeepers.Count; i++)
            teams[i].Add(goalkeepers[i].Id);

        var rest = ordered.Where(p => !goalkeepers.Contains(p)).ToList();
        for (var i = 0; i < rest.Count; i++)
        {
            var wanted = pattern(i);
            var target = Enumerable.Range(0, teamCount)
                .Select(offset => (wanted + offset) % teamCount)
                .First(t => teams[t].Count < capacities[t]);
            teams[target].Add(rest[i].Id);
        }
        return teams;
    }

    private static int[] Capacities(int playerCount, int teamCount) =>
        Enumerable.Range(0, teamCount)
            .Select(i => playerCount / teamCount + (i < playerCount % teamCount ? 1 : 0))
            .ToArray();

    /// <summary>
    /// Garante um goleiro por time quando há goleiros para isso: um time com dois cede um
    /// para o time sem goleiro e recebe de volta o jogador de linha de força mais parecida.
    /// </summary>
    private static void SpreadGoalkeepers(List<List<Guid>> teams, Func<Guid, bool> isGoalkeeper, Func<Guid, double> weightOf)
    {
        while (true)
        {
            var without = teams.FirstOrDefault(t => t.Count > 0 && !t.Any(isGoalkeeper));
            var extra = teams.FirstOrDefault(t => t.Count(isGoalkeeper) > 1);
            if (without is null || extra is null) return;

            var goalkeeper = extra.Where(isGoalkeeper).OrderBy(weightOf).First();
            var swap = without.Where(id => !isGoalkeeper(id))
                .OrderBy(id => Math.Abs(weightOf(id) - weightOf(goalkeeper)))
                .FirstOrDefault();
            extra.Remove(goalkeeper);
            without.Add(goalkeeper);
            if (swap != Guid.Empty)
            {
                without.Remove(swap);
                extra.Add(swap);
            }
        }
    }

    private static string Key(IEnumerable<List<Guid>> teams) =>
        string.Join("|", teams.Select(t => string.Join(",", t.OrderBy(id => id))).OrderBy(k => k, StringComparer.Ordinal));

    private static Result<List<ChampionshipDrawOption>> Fail(string message) =>
        Result<List<ChampionshipDrawOption>>.Fail(message);
}
