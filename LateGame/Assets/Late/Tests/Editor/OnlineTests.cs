using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Late.Data;
using Late.Game;
using Late.Online;
using Late.Shared;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Late.Tests
{
    /// <summary>R06F01 en el cliente: envío de pendientes, sesión y formato de la API.</summary>
    public class OnlineTests
    {
        // ---------- Dobles de prueba ----------

        private class FakePendingStore : IPendingResultsStore
        {
            public readonly List<PendingResult> Pending = new List<PendingResult>();
            public bool IgnoreRemovals;

            public IReadOnlyList<PendingResult> LoadPendingResults() => Pending.ToList();

            public void RemovePendingResults(IEnumerable<int> ids)
            {
                if (IgnoreRemovals) return;
                var set = new HashSet<int>(ids);
                Pending.RemoveAll(p => set.Contains(p.Id));
            }

            public readonly List<RejectedResult> Rejected = new List<RejectedResult>();

            public void RejectPendingResults(IEnumerable<KeyValuePair<int, string>> idsAndReasons)
            {
                foreach (KeyValuePair<int, string> entry in idsAndReasons.ToList())
                {
                    PendingResult p = Pending.First(x => x.Id == entry.Key);
                    Rejected.Add(new RejectedResult(p.Result, p.DateUtc, entry.Value));
                    Pending.Remove(p);
                }
            }

            public IReadOnlyList<RejectedResult> LoadRejectedResults() => Rejected.ToList();
            public void ClearRejectedResults() => Rejected.Clear();
        }

        /// <summary>Respuesta del servidor cuando las guarda todas.</summary>
        private static ApiResult<SubmitRunsResponse> AcceptAll(SubmitRunsRequest request) =>
            ApiResult<SubmitRunsResponse>.Success(200, new SubmitRunsResponse { Accepted = request.Runs.Count });

        private class FakeRunsApi : IRunsApi
        {
            public readonly List<SubmitRunsRequest> Requests = new List<SubmitRunsRequest>();
            /// <summary>(número de llamada, petición) → respuesta. Por defecto las acepta todas.</summary>
            public Func<int, SubmitRunsRequest, ApiResult<SubmitRunsResponse>> Respond = (_, request) => AcceptAll(request);

            public Task<ApiResult<SubmitRunsResponse>> SubmitRunsAsync(string token, SubmitRunsRequest request)
            {
                Requests.Add(request);
                return Task.FromResult(Respond(Requests.Count, request));
            }
        }

        private class FakeSettings : ISettingsStore
        {
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            public string LoadSetting(string key, string defaultValue = null) => Values.TryGetValue(key, out string v) ? v : defaultValue;
            public void SaveSetting(string key, string value)
            {
                if (value == null) Values.Remove(key);
                else Values[key] = value;
            }
        }

        private static readonly DateTime Day = new DateTime(2026, 11, 16, 10, 0, 0, DateTimeKind.Utc);

        private static FakePendingStore StoreWith(int count)
        {
            var store = new FakePendingStore();
            for (int i = 1; i <= count; i++)
            {
                store.Pending.Add(new PendingResult(i, new RunResult(i % 2, 50f + i, i % 3 == 0), Day.AddSeconds(i)));
            }
            return store;
        }

        private static SyncOutcome Sync(PendingResultsUploader uploader, string token = "token") =>
            uploader.SyncAsync(token).GetAwaiter().GetResult();

        // ---------- Envío de pendientes ----------

        [Test]
        public void SinSesion_NoEnviaNada()
        {
            FakePendingStore store = StoreWith(3);
            var api = new FakeRunsApi();

            SyncOutcome outcome = Sync(new PendingResultsUploader(store, api), token: null);

            Assert.AreEqual(SyncStatus.NotLoggedIn, outcome.Status);
            Assert.AreEqual(0, api.Requests.Count);
            Assert.AreEqual(3, store.Pending.Count);
        }

        [Test]
        public void EnviaTodoEnLotesDe100YLoBorra()
        {
            FakePendingStore store = StoreWith(250);
            var api = new FakeRunsApi();

            SyncOutcome outcome = Sync(new PendingResultsUploader(store, api));

            Assert.AreEqual(SyncStatus.Done, outcome.Status);
            Assert.AreEqual(250, outcome.Sent);
            CollectionAssert.AreEqual(new[] { 100, 100, 50 }, api.Requests.Select(r => r.Runs.Count));
            Assert.AreEqual(0, store.Pending.Count);
        }

        [Test]
        public void SinConexion_LasPendientesSeQuedan()
        {
            FakePendingStore store = StoreWith(150);
            var api = new FakeRunsApi
            {
                // El primer lote llega; en el segundo se corta la conexión.
                Respond = (call, request) => call == 1
                    ? AcceptAll(request)
                    : ApiResult<SubmitRunsResponse>.Failure(0, "error.network")
            };

            SyncOutcome outcome = Sync(new PendingResultsUploader(store, api));

            Assert.AreEqual(SyncStatus.Offline, outcome.Status);
            Assert.AreEqual(100, outcome.Sent);
            Assert.AreEqual(50, store.Pending.Count);
        }

        [Test]
        public void TokenCaducado_SesionCaducadaYNoSeBorraNada()
        {
            FakePendingStore store = StoreWith(5);
            var api = new FakeRunsApi { Respond = (_, __) => ApiResult<SubmitRunsResponse>.Failure(401, "error.sessionExpired") };

            SyncOutcome outcome = Sync(new PendingResultsUploader(store, api));

            Assert.AreEqual(SyncStatus.SessionExpired, outcome.Status);
            Assert.AreEqual(5, store.Pending.Count);
        }

        [Test]
        public void SiElBorradoFalla_NoReenviaSinFin()
        {
            FakePendingStore store = StoreWith(5);
            store.IgnoreRemovals = true;
            var api = new FakeRunsApi();

            SyncOutcome outcome = Sync(new PendingResultsUploader(store, api));

            Assert.AreEqual(SyncStatus.ServerError, outcome.Status);
            Assert.AreEqual(1, api.Requests.Count);
        }

        [Test]
        public void RechazadasPorElServidor_NoSePierden_PasanARechazadasConSuMotivo()
        {
            FakePendingStore store = StoreWith(4);
            var api = new FakeRunsApi
            {
                // El servidor guarda la 1ª y la 3ª; la 2ª es imposible y la 4ª es de un nivel bloqueado.
                Respond = (_, request) => ApiResult<SubmitRunsResponse>.Success(200, new SubmitRunsResponse
                {
                    Accepted = 2,
                    Rejected = 2,
                    RejectedRuns = new List<RejectedRun>
                    {
                        new RejectedRun { Index = 1, Reason = RejectReasons.TooFast },
                        new RejectedRun { Index = 3, Reason = RejectReasons.LevelLocked },
                    }
                })
            };

            SyncOutcome outcome = Sync(new PendingResultsUploader(store, api));

            Assert.AreEqual(SyncStatus.Done, outcome.Status);
            Assert.AreEqual(2, outcome.Sent);
            Assert.AreEqual(2, outcome.Rejected);
            Assert.AreEqual(0, store.Pending.Count);
            CollectionAssert.AreEqual(new[] { 2, 4 }, store.Rejected.Select(r => (int)(r.Result.ElapsedSeconds - 50f)));
            CollectionAssert.AreEqual(new[] { RejectReasons.TooFast, RejectReasons.LevelLocked }, store.Rejected.Select(r => r.Reason));
        }

        [Test]
        public void RespuestaQueNoCuadra_NoSeBorraNiSeRechazaNada()
        {
            FakePendingStore store = StoreWith(3);
            var api = new FakeRunsApi
            {
                // Dice que rechaza una pero no cuál: no se puede saber qué partida descartar.
                Respond = (_, __) => ApiResult<SubmitRunsResponse>.Success(200, new SubmitRunsResponse { Accepted = 2, Rejected = 1 })
            };

            SyncOutcome outcome = Sync(new PendingResultsUploader(store, api));

            Assert.AreEqual(SyncStatus.ServerError, outcome.Status);
            Assert.AreEqual(3, store.Pending.Count);
            Assert.AreEqual(0, store.Rejected.Count);
        }

        [Test]
        public void AvisoDeRechazadas_MotivoTraducidoYLasMasRecientesPrimero()
        {
            Late.Localization.Localization.Load(Late.Localization.Language.Spanish);
            var rejected = new List<RejectedResult>
            {
                new RejectedResult(new RunResult(0, 12f, true), Day, RejectReasons.TooFast),
                new RejectedResult(new RunResult(1, 50f, true), Day, RejectReasons.LevelLocked),
                new RejectedResult(new RunResult(1, 60f, false), Day, "motivo_nuevo"),
                new RejectedResult(new RunResult(0, 70f, false), Day, OnlineService.OtherAccountReason),
            };

            string text = OnlineMenu.FormatRejected(rejected, maxLines: 3);

            Assert.AreEqual(
                "partidas que no entran en el ranking: 4\n" +
                "Run0  70.00s  de otra cuenta\n" +
                "Run1  60.00s  motivo desconocido\n" +
                "Run1  50.00s  nivel bloqueado\n" +
                "y 1 más", text);
            Assert.AreEqual("", OnlineMenu.FormatRejected(new List<RejectedResult>()));
        }

        [Test]
        public void TodosLosMotivosDelServidorTienenTexto()
        {
            foreach (string reason in typeof(RejectReasons).GetFields().Select(f => (string)f.GetValue(null)))
            {
                Assert.IsTrue(Late.Localization.Strings.Keys.Contains("reject." + reason), reason);
            }
        }

        [Test]
        public void LaPartidaSeEnviaConSusDatos()
        {
            var pending = new PendingResult(7, new RunResult(1, 61.25f, true), Day.AddMilliseconds(345));

            RunSubmission submission = PendingResultsUploader.ToSubmission(pending);

            Assert.AreEqual(1, submission.LevelOrder);
            Assert.AreEqual(61.25, submission.ElapsedSeconds, 1e-4);
            Assert.IsTrue(submission.BeatTheMusic);
            Assert.AreEqual(Day.AddMilliseconds(345), submission.PlayedAtUtc);
        }

        // ---------- Sesión ----------

        [Test]
        public void LaSesionSeGuardaYSeRecupera()
        {
            var settings = new FakeSettings();
            DateTime now = Day;
            var session = new AccountSession(settings, () => now);

            session.SignIn(new AuthResponse { Token = "abc", UserName = "ana", ExpiresAtUtc = Day.AddDays(30) });
            var reopened = new AccountSession(settings, () => now);

            Assert.IsTrue(reopened.IsLoggedIn);
            Assert.AreEqual("abc", reopened.Token);
            Assert.AreEqual("ana", reopened.UserName);
            Assert.AreEqual(Day.AddDays(30), reopened.ExpiresAtUtc);
        }

        [Test]
        public void SesionCaducada_ComoSiNoHubieraEntrado()
        {
            var settings = new FakeSettings();
            DateTime now = Day;
            var session = new AccountSession(settings, () => now);
            session.SignIn(new AuthResponse { Token = "abc", UserName = "ana", ExpiresAtUtc = Day.AddDays(30) });

            now = Day.AddDays(31);

            Assert.IsFalse(session.IsLoggedIn);
        }

        [Test]
        public void CerrarSesion_BorraLoGuardado()
        {
            var settings = new FakeSettings();
            var session = new AccountSession(settings, () => Day);
            session.SignIn(new AuthResponse { Token = "abc", UserName = "ana", ExpiresAtUtc = Day.AddDays(30) });

            session.SignOut();

            Assert.IsFalse(session.IsLoggedIn);
            Assert.AreEqual(0, settings.Values.Count);
            Assert.IsFalse(new AccountSession(settings, () => Day).IsLoggedIn);
        }

        // ---------- Formato de la API ----------

        [Test]
        public void ElJsonEnviadoEsElQueEsperaLaApi()
        {
            var request = new SubmitRunsRequest
            {
                Runs = { new RunSubmission { LevelOrder = 0, ElapsedSeconds = 52.3, BeatTheMusic = true, PlayedAtUtc = Day.AddMilliseconds(123) } }
            };

            JObject json = JObject.Parse(JsonConvert.SerializeObject(request, LateApiClient.Json));
            var run = (JObject)json["runs"][0];

            Assert.AreEqual(0, (int)run["levelOrder"]);
            Assert.AreEqual(52.3, (double)run["elapsedSeconds"], 1e-9);
            Assert.AreEqual(true, (bool)run["beatTheMusic"]);
            Assert.AreEqual("2026-11-16T10:00:00.123Z", run["playedAtUtc"].ToString(Formatting.None).Trim('"'));
        }

        [Test]
        public void SeLeeLaRespuestaDeLaApi()
        {
            // Respuesta real del servidor (System.Text.Json, camelCase).
            const string body = "{\"levelOrder\":0,\"levelName\":\"Run0\",\"entries\":[{\"position\":1,\"userName\":\"demo\",\"bestSeconds\":49.87,\"achievedAtUtc\":\"2026-11-16T10:05:00Z\"}]}";

            var ranking = JsonConvert.DeserializeObject<RankingResponse>(body, LateApiClient.Json);

            Assert.AreEqual("Run0", ranking.LevelName);
            Assert.AreEqual("demo", ranking.Entries[0].UserName);
            Assert.AreEqual(49.87, ranking.Entries[0].BestSeconds, 1e-9);
            Assert.AreEqual(new DateTime(2026, 11, 16, 10, 5, 0, DateTimeKind.Utc), ranking.Entries[0].AchievedAtUtc);
            Assert.AreEqual(DateTimeKind.Utc, ranking.Entries[0].AchievedAtUtc.Kind);
        }

        [TestCase(401, "", true, "error.credentials")]
        [TestCase(401, "", false, "error.sessionExpired")]
        [TestCase(409, "", true, "error.taken")]
        [TestCase(429, "", true, "error.tooMany")]
        [TestCase(400, "{\"errors\":{\"Password\":[\"Entre 8 y 128 caracteres.\"]}}", true, "error.password")]
        [TestCase(400, "{\"errors\":{\"UserName\":[\"...\"]}}", true, "error.userName")]
        [TestCase(400, "no es json", true, "error.unknown")]
        [TestCase(500, "", false, "error.unknown")]
        public void ErroresDeLaApi_MensajeParaElJugador(int status, string body, bool isLogin, string expected)
        {
            Assert.AreEqual(expected, LateApiClient.ErrorKeyFor(status, body, isLogin));
        }

        [Test]
        public void ServidorApagado_ErrorDeConexion()
        {
            // Un puerto donde no escucha nadie.
            var client = new LateApiClient("http://127.0.0.1:9");

            ApiResult<RankingResponse> result = Task.Run(() => client.GetRankingAsync(0)).GetAwaiter().GetResult();

            Assert.IsFalse(result.Ok);
            Assert.IsTrue(result.IsNetworkError);
            Assert.AreEqual("error.network", result.ErrorKey);
        }
    }
}
