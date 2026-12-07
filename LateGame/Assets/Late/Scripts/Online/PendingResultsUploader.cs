using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Late.Data;
using Late.Shared;

namespace Late.Online
{
    public enum SyncStatus
    {
        /// <summary>No había nada pendiente o se envió todo.</summary>
        Done,
        NotLoggedIn,
        Offline,
        SessionExpired,
        ServerError,
    }

    public readonly struct SyncOutcome
    {
        public SyncStatus Status { get; }

        /// <summary>Partidas que el servidor guardó (o ya tenía) y se borraron de pendientes.</summary>
        public int Sent { get; }

        /// <summary>Partidas que el servidor rechazó: pasan a RECHAZADAS con su motivo.</summary>
        public int Rejected { get; }

        public SyncOutcome(SyncStatus status, int sent, int rejected = 0)
        {
            Status = status;
            Sent = sent;
            Rejected = rejected;
        }
    }

    /// <summary>
    /// Envía al servidor las partidas guardadas en SQLite (R06F01: «enviar los pendientes al recuperar
    /// la conexión»). Solo salen de pendientes cuando el servidor responde bien; si se corta la
    /// conexión a mitad, se reenvían y el servidor descarta las repetidas. Las que el servidor
    /// rechaza no se borran: pasan a RECHAZADAS con el motivo para avisar al jugador. Si la respuesta
    /// no cuadra con lo enviado, no se toca nada.
    /// </summary>
    public class PendingResultsUploader
    {
        /// <summary>Máximo que acepta la API por petición.</summary>
        public const int BatchSize = 100;

        private readonly IPendingResultsStore _store;
        private readonly IRunsApi _api;

        public PendingResultsUploader(IPendingResultsStore store, IRunsApi api)
        {
            _store = store;
            _api = api;
        }

        public async Task<SyncOutcome> SyncAsync(string token)
        {
            if (string.IsNullOrEmpty(token)) return new SyncOutcome(SyncStatus.NotLoggedIn, 0);

            int sent = 0, rejected = 0;
            var removed = new HashSet<int>();
            while (true)
            {
                List<PendingResult> batch = _store.LoadPendingResults().Take(BatchSize).ToList();
                if (batch.Count == 0) return new SyncOutcome(SyncStatus.Done, sent, rejected);

                // Si algo ya enviado sigue ahí, el borrado no funcionó: parar en vez de reenviar sin fin.
                if (batch.Any(p => removed.Contains(p.Id))) return new SyncOutcome(SyncStatus.ServerError, sent, rejected);

                var request = new SubmitRunsRequest { Runs = batch.Select(ToSubmission).ToList() };
                ApiResult<SubmitRunsResponse> result = await _api.SubmitRunsAsync(token, request);

                if (!result.Ok)
                {
                    SyncStatus status = result.IsNetworkError ? SyncStatus.Offline
                        : result.Status == 401 ? SyncStatus.SessionExpired
                        : SyncStatus.ServerError;
                    return new SyncOutcome(status, sent, rejected);
                }

                // Cada partida rechazada viene con su posición en el envío y el motivo.
                SubmitRunsResponse response = result.Data;
                var reasons = new Dictionary<int, string>();
                foreach (RejectedRun r in response?.RejectedRuns ?? new List<RejectedRun>())
                {
                    if (r != null && r.Index >= 0 && r.Index < batch.Count) reasons[batch[r.Index].Id] = r.Reason;
                }
                bool consistent = response != null
                                  && reasons.Count == response.Rejected
                                  && response.Accepted + response.AlreadyStored + response.Rejected == batch.Count;
                if (!consistent) return new SyncOutcome(SyncStatus.ServerError, sent, rejected);

                _store.RejectPendingResults(reasons);
                _store.RemovePendingResults(batch.Select(p => p.Id).Where(id => !reasons.ContainsKey(id)));
                removed.UnionWith(batch.Select(p => p.Id));
                sent += batch.Count - reasons.Count;
                rejected += reasons.Count;
            }
        }

        public static RunSubmission ToSubmission(PendingResult pending) => new RunSubmission
        {
            LevelOrder = pending.Result.RunIndex,
            ElapsedSeconds = pending.Result.ElapsedSeconds,
            BeatTheMusic = pending.Result.BeatTheMusic,
            PlayedAtUtc = pending.DateUtc,
        };
    }
}
