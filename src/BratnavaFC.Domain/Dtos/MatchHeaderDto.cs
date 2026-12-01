using System;

namespace BratnavaFC.Domain.Dtos
{
    public sealed class MatchHeaderDto
    {
        public Guid MatchId { get; init; }
        public Guid GroupId { get; init; }
        public DateTime PlayedAt { get; init; }
        public string PlaceName { get; init; } = string.Empty;
        public string? PlaceAddress { get; init; }
        public double? PlaceLatitude { get; init; }
        public double? PlaceLongitude { get; init; }

        public short Status { get; init; }
        public string StatusName { get; init; } = string.Empty;

        /// <summary>Chave de etapa para o frontend: create | accept | teams | playing | ended | post | done</summary>
        public string StepKey { get; init; } = "create";

        /// <summary>Verdadeiro quando é possível voltar uma etapa (status > Created).</summary>
        public bool CanRewind { get; init; }

        public int? TeamAGoals { get; init; }
        public int? TeamBGoals { get; init; }

        /// <summary>Id da votação/evento vinculado a esta partida, se houver.</summary>
        public Guid? LinkedPollId { get; init; }

        /// <summary>
        /// Momento real (UTC) em que o admin clicou em "Iniciar Partida".
        /// Null para partidas antigas. Usar para timeline de gols no frontend.
        /// </summary>
        public DateTime? ActualStartTime { get; init; }
        public int GameClockDurationSeconds { get; init; }
        public int GameClockElapsedSeconds { get; init; }
        public DateTime? GameClockRunningSinceUtc { get; init; }
    }
}
