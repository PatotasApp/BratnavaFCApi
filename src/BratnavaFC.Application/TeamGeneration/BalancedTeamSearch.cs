using BratnavaFC.Domain.Dtos;
using BratnavaFC.Domain.Models;
using BratnavaFC.Application.Abstractions;

namespace BratnavaFC.Application.TeamGeneration;

public sealed record BalanceCandidate(PlayerRequestDto Player, PlayerStats Stats);
public sealed record BalanceDraft(List<List<BalanceCandidate>> Teams, List<BalanceCandidate> Unassigned, double Score, double Synergy = 0);
public sealed record BalanceSearchResult(List<BalanceDraft> Drafts, bool SearchLimited);

/// <summary>Searches complete formations, including goalkeeper contributions. Missing ratings are neutral.</summary>
public static class BalancedTeamSearch
{
    public static double OnFieldStrength(List<BalanceCandidate> team, int onFieldCount, bool useHistory)
    {
        var variants = team.Count > onFieldCount
            ? team.Where(p => !p.Player.IsGoalkeeper).Select(p => team.Where(x => x != p).ToList()).ToList()
            : new List<List<BalanceCandidate>> { team };
        if (variants.Count == 0) variants.Add(team);
        return variants.Select(t => Strength(t, useHistory)).Average(s => 0.45 * s.Attack + 0.45 * s.Defense + 0.10 * s.Physical);
    }
    public static async Task<TeamsOptionsResultDto> GenerateMatchAsync(IPlayerStatsService statsService,
        List<PlayerRequestDto> players, TeamGenerationSettings settings, int optionsCount, bool useHistory, CancellationToken ct)
    {
        if (players.Count == 0) return new TeamsOptionsResultDto([]);
        var selected = StrategyHelpers.FilterCandidates(players, settings);
        var result = await StrategyHelpers.LoadStatsByPlayerId(statsService, selected, ct).ConfigureAwait(false);
        if (!result.Success) return StrategyHelpers.BuildEmptyResult(players);
        var lookup = result.Data!;
        var candidates = selected.Select(p => new BalanceCandidate(p, StrategyHelpers.GetOrCreateStats(lookup, p.Id, p.Name))).ToList();
        if (!useHistory && candidates.Any(p => !p.Player.IsGoalkeeper && !p.Stats.IsPlayingAlternateRole &&
            (!p.Stats.AttackRatingNorm.HasValue || !p.Stats.DefenseRatingNorm.HasValue || !p.Stats.PhysicalRatingNorm.HasValue)))
            return StrategyHelpers.BuildEmptyResult(players);
        var search = Generate(candidates, 2, settings.PlayersPerTeam, optionsCount, useHistory, ct);
        PlayerWeightDto Convert(BalanceCandidate c) => new(c.Player.Id, StrategyHelpers.EffectiveWeight(c.Stats))
        {
            AttackRatingNorm = c.Player.IsGoalkeeper ? null : c.Stats.AttackRatingNorm,
            DefenseRatingNorm = c.Player.IsGoalkeeper ? null : c.Stats.DefenseRatingNorm,
            PhysicalRatingNorm = c.Player.IsGoalkeeper ? null : c.Stats.PhysicalRatingNorm
        };
        var excluded = players.Where(p => !selected.Any(s => s.Id == p.Id)).Select(p => new PlayerWeightDto(p.Id, 0)).ToList();
        return new TeamsOptionsResultDto(search.Drafts.Select(d =>
        {
            var a = d.Teams[0].Select(Convert).ToList();
            var b = d.Teams[1].Select(Convert).ToList();
            int onField = Math.Min(a.Count, b.Count);
            double ExpectedTotal(List<BalanceCandidate> team, Func<BalanceCandidate, double> weight)
            {
                double total = team.Sum(weight);
                if (team.Count <= onField) return total;
                var rotation = team.Where(p => !p.Player.IsGoalkeeper).ToList();
                return total - (rotation.Count > 0 ? rotation.Average(weight) : 0);
            }
            double HistoricalWeight(BalanceCandidate p) => StrategyHelpers.EffectiveWeight(p.Stats);
            double aw = ExpectedTotal(d.Teams[0], HistoricalWeight), bw = ExpectedTotal(d.Teams[1], HistoricalWeight);
            var coverage = DrawCoverage.For(d.Teams.SelectMany(t => t).ToList());
            double? Diff(Func<PlayerStats, double?> rating)
            {
                var all = d.Teams.SelectMany(t => t).Where(p => !p.Player.IsGoalkeeper).ToList();
                if (!all.Any(p => rating(p.Stats).HasValue)) return null;
                double FieldRating(BalanceCandidate p) => p.Player.IsGoalkeeper ? 0 : rating(p.Stats) ?? 0.5;
                return Math.Abs(ExpectedTotal(d.Teams[0], FieldRating) - ExpectedTotal(d.Teams[1], FieldRating));
            }
            return new TeamOptionDto(a, b, d.Unassigned.Select(Convert).Concat(excluded).ToList(), aw, bw,
                Math.Abs(aw - bw), d.Synergy, d.Score)
            {
                ParticipantsWithRoleHistory = coverage.WithHistory,
                ParticipantsWithRoleRatings = coverage.WithRatings,
                ParticipantsEvaluated = coverage.Total,
                SearchLimited = search.SearchLimited,
                AttackDiff = Diff(s => s.AttackRatingNorm),
                DefenseDiff = Diff(s => s.DefenseRatingNorm),
                PhysicalDiff = Diff(s => s.PhysicalRatingNorm),
                Explanation = new TeamOptionExplanationDto {
                    Resumo = "Times comparados considerando jogadores de linha e goleiros.",
                    Conclusao = "Dimensões: ataque, defesa e físico da linha; jogo com os pés, reflexo e posicionamento no gol."
                }
            };
        }).ToList());
    }

    private static int ProfileImbalance(IReadOnlyList<List<BalanceCandidate>> teams)
    {
        int penalty = 0;
        for (int i = 0; i < teams.Count; i++)
        for (int j = i + 1; j < teams.Count; j++)
        {
            int Count(List<BalanceCandidate> t, bool offensive) => t.Count(p => !p.Player.IsGoalkeeper &&
                (offensive ? (p.Stats.AttackRatingNorm ?? 0.5) > (p.Stats.DefenseRatingNorm ?? 0.5)
                           : (p.Stats.DefenseRatingNorm ?? 0.5) > (p.Stats.AttackRatingNorm ?? 0.5)));
            penalty += Math.Max(0, Math.Abs(Count(teams[i], true) - Count(teams[j], true)) - 1);
            penalty += Math.Max(0, Math.Abs(Count(teams[i], false) - Count(teams[j], false)) - 1);
        }
        return penalty;
    }

    public static BalanceSearchResult Generate(IReadOnlyList<BalanceCandidate> candidates, int teamCount,
        int playersPerTeam, int optionsCount, bool useHistory, CancellationToken ct = default)
    {
        var search = Search(candidates, teamCount, playersPerTeam, optionsCount, useHistory, ct);
        if (useHistory || search.Drafts.Count < 2) return search;
        var minimum = search.Drafts.Min(d => ProfileImbalance(d.Teams));
        return search with { Drafts = search.Drafts.Where(d => ProfileImbalance(d.Teams) == minimum).ToList() };
    }

    private static BalanceSearchResult Search(IReadOnlyList<BalanceCandidate> candidates, int teamCount,
        int playersPerTeam, int optionsCount, bool useHistory, CancellationToken ct)
    {
        if (teamCount < 2 || playersPerTeam < 1) throw new ArgumentOutOfRangeException();
        // Preserve caller order for reserve selection; never select reserves by estimated strength.
        int capacity = teamCount * playersPerTeam;
        if (teamCount == 2 && candidates.Count == capacity + 1) capacity++;
        var active = candidates.Take(capacity).ToList();
        var reserves = candidates.Skip(active.Count).ToList();
        // Stable hash ordering avoids privileging the incoming roster order if the search is capped.
        active = active.OrderBy(p => p.Player.Id.GetHashCode()).ThenBy(p => p.Player.Id).ToList();
        if (active.Count > 20 || (teamCount > 2 && active.Count > 14))
            return Approximate(active, reserves, teamCount, optionsCount, useHistory, ct);
        int minSize = active.Count / teamCount, maxSize = (active.Count + teamCount - 1) / teamCount;
        int keepers = active.Count(p => p.Player.IsGoalkeeper);
        int minGk = keepers / teamCount, maxGk = (keepers + teamCount - 1) / teamCount;
        var teams = Enumerable.Range(0, teamCount).Select(_ => new List<BalanceCandidate>()).ToArray();
        var best = new List<BalanceDraft>();
        bool hasSynergy = useHistory && active.Any(p => p.Stats.SynergyWith.Count > 0);
        int evaluated = 0;
        int limit = teamCount > 2 ? 50_000 : 500_000;
        bool limited = false;

        void Visit(int i)
        {
            if (evaluated >= limit) { limited = true; return; }
            if ((evaluated & 1023) == 0) ct.ThrowIfCancellationRequested();
            if (i == active.Count)
            {
                if (teams.Any(t => t.Count < minSize || t.Count(p => p.Player.IsGoalkeeper) < minGk)) return;
                evaluated++;
                double score = Score(teams, useHistory);
                bool full = best.Count >= Math.Max(1, optionsCount);
                if (full && (score > best[^1].Score || (!hasSynergy && score == best[^1].Score))) return;
                double synergy = hasSynergy ? TeamSynergy(teams) : 0;
                if (full && score == best[^1].Score && synergy <= best[^1].Synergy) return;
                var draft = new BalanceDraft(teams.Select(t => t.ToList()).ToList(), reserves.ToList(), score, synergy);
                int idx = best.FindIndex(x => x.Score > score || (x.Score == score && x.Synergy < synergy));
                if (idx < 0) best.Add(draft); else best.Insert(idx, draft);
                if (best.Count > Math.Max(1, optionsCount)) best.RemoveAt(best.Count - 1);
                return;
            }
            var player = active[i];
            bool triedEmpty = false;
            foreach (var team in teams)
            {
                if (team.Count >= maxSize || (player.Player.IsGoalkeeper && team.Count(p => p.Player.IsGoalkeeper) >= maxGk)) continue;
                if (team.Count == 0) { if (triedEmpty) continue; triedEmpty = true; }
                team.Add(player);
                Visit(i + 1);
                team.RemoveAt(team.Count - 1);
                if (limited) return;
            }
        }
        Visit(0);
        return new BalanceSearchResult(best, limited);
    }

    private static BalanceSearchResult Approximate(List<BalanceCandidate> active, List<BalanceCandidate> reserves,
        int teamCount, int optionsCount, bool useHistory, CancellationToken ct)
    {
        var random = new Random(active.Aggregate(17, (n, p) => unchecked(n * 31 + p.Player.Id.GetHashCode())));
        var best = new List<BalanceDraft>();
        var seen = new HashSet<string>();
        int maxSize = (active.Count + teamCount - 1) / teamCount;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var teams = Enumerable.Range(0, teamCount).Select(_ => new List<BalanceCandidate>()).ToArray();
            var keepers = active.Where(p => p.Player.IsGoalkeeper).OrderBy(_ => random.Next()).ToList();
            var fields = active.Where(p => !p.Player.IsGoalkeeper).OrderBy(_ => random.Next()).ToList();
            for (int i = 0; i < keepers.Count; i++) teams[i % teamCount].Add(keepers[i]);
            foreach (var player in fields)
            {
                int min = teams.Where(t => t.Count < maxSize).Min(t => t.Count);
                var possible = teams.Where(t => t.Count == min).ToList();
                possible[random.Next(possible.Count)].Add(player);
            }
            double current = Score(teams, useHistory);
            for (int iteration = 0; iteration < 3; iteration++)
            {
                double bestScore = current;
                (int a, int ai, int b, int bi)? move = null;
                for (int a = 0; a < teamCount; a++)
                for (int b = a + 1; b < teamCount; b++)
                for (int ai = 0; ai < teams[a].Count; ai++)
                for (int bi = 0; bi < teams[b].Count; bi++)
                {
                    if (teams[a][ai].Player.IsGoalkeeper != teams[b][bi].Player.IsGoalkeeper) continue;
                    (teams[a][ai], teams[b][bi]) = (teams[b][bi], teams[a][ai]);
                    double score = Score(teams, useHistory);
                    (teams[a][ai], teams[b][bi]) = (teams[b][bi], teams[a][ai]);
                    if (score + 1e-9 < bestScore) { bestScore = score; move = (a, ai, b, bi); }
                }
                if (move is not { } m) break;
                (teams[m.a][m.ai], teams[m.b][m.bi]) = (teams[m.b][m.bi], teams[m.a][m.ai]);
                current = bestScore;
            }
            string key = string.Join("|", teams.Select(t => string.Join(",", t.Select(p => p.Player.Id).Order())).Order());
            if (seen.Add(key)) best.Add(new BalanceDraft(teams.Select(t => t.ToList()).ToList(), reserves.ToList(), current, useHistory ? TeamSynergy(teams) : 0));
        }
        return new BalanceSearchResult(best.OrderBy(d => d.Score).ThenByDescending(d => d.Synergy).Take(Math.Max(1, optionsCount)).ToList(), true);
    }

    private static double TeamSynergy(IReadOnlyList<List<BalanceCandidate>> teams)
    {
        double synergy = 0;
        foreach (var team in teams)
        for (int i = 0; i < team.Count; i++)
        for (int j = i + 1; j < team.Count; j++)
        {
            var a = team[i];
            var b = team[j];
            if (a.Stats.RoleMatchesPlayed < 3 || b.Stats.RoleMatchesPlayed < 3) continue;
            if (a.Stats.SynergyWith.TryGetValue(b.Player.Id, out double value) ||
                b.Stats.SynergyWith.TryGetValue(a.Player.Id, out value))
                synergy += value;
        }
        return synergy;
    }

    private static double Score(IReadOnlyList<List<BalanceCandidate>> teams, bool useHistory)
    {
        int onField = teams.Min(t => t.Count);
        var variations = teams.Select(t => t.Count == onField
            ? new List<(double Attack, double Defense, double Physical)> { Strength(t, useHistory) }
            : t.Where(p => !p.Player.IsGoalkeeper).Select(p => Strength(t.Where(x => x != p).ToList(), useHistory)).ToList()).ToList();
        for (int k = 0; k < teams.Count; k++)
            if (variations[k].Count == 0) variations[k].Add(Strength(teams[k], useHistory));
        double total = 0;
        for (int i = 0; i < teams.Count; i++)
        for (int j = i + 1; j < teams.Count; j++)
        {
            var scores = new List<double>();
            foreach (var a in variations[i])
            foreach (var b in variations[j])
            {
            double attack = Math.Abs(a.Attack - b.Attack);
            double defense = Math.Abs(a.Defense - b.Defense);
            double physical = Math.Abs(a.Physical - b.Physical);
            // Penalize the worst imbalance too, so opposite imbalances cannot cancel.
            scores.Add(attack + defense + Math.Max(attack, defense) + 0.35 * physical);
            }
            total += 0.5 * scores.Average() + 0.5 * scores.Max();
            if (!useHistory)
            {
                int offensiveA = teams[i].Count(p => !p.Player.IsGoalkeeper && (p.Stats.AttackRatingNorm ?? 0.5) > (p.Stats.DefenseRatingNorm ?? 0.5));
                int offensiveB = teams[j].Count(p => !p.Player.IsGoalkeeper && (p.Stats.AttackRatingNorm ?? 0.5) > (p.Stats.DefenseRatingNorm ?? 0.5));
                int defensiveA = teams[i].Count(p => !p.Player.IsGoalkeeper && (p.Stats.DefenseRatingNorm ?? 0.5) > (p.Stats.AttackRatingNorm ?? 0.5));
                int defensiveB = teams[j].Count(p => !p.Player.IsGoalkeeper && (p.Stats.DefenseRatingNorm ?? 0.5) > (p.Stats.AttackRatingNorm ?? 0.5));
                total += 100.0 * (Math.Max(0, Math.Abs(offensiveA - offensiveB) - 1) + Math.Max(0, Math.Abs(defensiveA - defensiveB) - 1));
            }
        }
        return total;
    }

    private static (double Attack, double Defense, double Physical) Strength(List<BalanceCandidate> team, bool useHistory)
    {
        double attack = 0, defense = 0, physical = 0;
        foreach (var p in team)
        {
            var s = p.Stats;
            int scoredGames = StrategyHelpers.TotalMatches(s);
            bool hasHistory = useHistory && s.RoleMatchesPlayed >= 3;
            double history = hasHistory ? Math.Clamp(s.WinRate, 0, 1) : 0.5;
            double results = hasHistory ? (s.Wins + 0.5 * s.Ties + 1.5) / (scoredGames + 3.0) : 0.5;
            // A guest estimate only applies in the player's usual role, when specific ratings are absent.
            bool hasRating = p.Player.IsGoalkeeper
                ? s.FootworkRatingNorm.HasValue || s.ReflexRatingNorm.HasValue || s.PositioningRatingNorm.HasValue
                : s.AttackRatingNorm.HasValue || s.DefenseRatingNorm.HasValue || s.PhysicalRatingNorm.HasValue;
            double estimate = useHistory && !hasRating && !s.IsPlayingAlternateRole && s.RoleMatchesPlayed < 3
                ? s.NeutralOverride ?? 0.5 : 0.5;
            if (p.Player.IsGoalkeeper)
            {
                attack += 0.35 * (0.85 * (s.FootworkRatingNorm ?? estimate) + 0.15 * history);
                defense += 0.65 * (0.85 * (0.55 * (s.ReflexRatingNorm ?? estimate) + 0.45 * (s.PositioningRatingNorm ?? estimate)) + 0.15 * results);
            }
            else
            {
                attack += 0.8 * (s.AttackRatingNorm ?? estimate) + 0.2 * history;
                defense += 0.8 * (s.DefenseRatingNorm ?? estimate) + 0.2 * results;
                physical += s.PhysicalRatingNorm ?? estimate;
            }
        }
        return (attack, defense, physical);
    }
}
