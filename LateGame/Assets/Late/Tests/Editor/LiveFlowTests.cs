using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Late.Data;
using Late.Game;
using Late.Online;
using Late.Shared;
using NUnit.Framework;

namespace Late.Tests
{
    /// <summary>
    /// Pruebas funcionales de punta a punta con las piezas reales del juego (SQLite, envío de pendientes,
    /// cliente HTTP) contra la API levantada con Docker: cambios de conexión, inicio de sesión y
    /// recuperación del progreso en otro dispositivo. Cada «dispositivo» es una base SQLite distinta.
    /// Si la API no está en marcha, se omiten.
    /// </summary>
    [Category("Online")]
    public class LiveFlowTests
    {
        private const string Url = "http://localhost:5080";

        /// <summary>Un puerto donde no escucha nadie: como estar sin conexión.</summary>
        private const string OfflineUrl = "http://127.0.0.1:9";

        private const string Password = "contraseña-de-prueba";

        private LateApiClient _api;
        private string _dir;

        /// <summary>Cuenta sin partidas (nunca envía nada), compartida para no gastar intentos de login.</summary>
        private AuthResponse _empty;

        private static T Run<T>(Func<Task<T>> call) => Task.Run(call).GetAwaiter().GetResult();

        [OneTimeSetUp]
        public void CheckServer()
        {
            _api = new LateApiClient(Url);
            if (Run(() => _api.GetLevelsAsync()).IsNetworkError)
            {
                Assert.Ignore($"La API no responde en {Url}: arranca docker compose para estas pruebas.");
            }
            _empty = NewAccount();
        }

        [SetUp]
        public void CreateDir()
        {
            _dir = Path.Combine(Path.GetTempPath(), "late-flow-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void DeleteDir()
        {
            try { Directory.Delete(_dir, recursive: true); }
            catch (IOException) { /* SQLite puede tardar en soltar el archivo; es una carpeta temporal */ }
        }

        private SqliteProgressStore Device(string name) => new SqliteProgressStore(Path.Combine(_dir, name + ".db"));

        private AuthResponse NewAccount()
        {
            string name = "flow" + Guid.NewGuid().ToString("N").Substring(0, 8);
            return Auth(() => _api.RegisterAsync(new RegisterRequest { UserName = name, Email = name + "@late.test", Password = Password }));
        }

        private AuthResponse Login(string userNameOrEmail) =>
            Auth(() => _api.LoginAsync(new LoginRequest { UserNameOrEmail = userNameOrEmail, Password = Password }));

        /// <summary>
        /// El servidor limita el registro y el login a 10 intentos por minuto y dirección (contra la fuerza
        /// bruta). Si las pruebas llegan al límite, esperan a la siguiente ventana en vez de fallar.
        /// </summary>
        private static AuthResponse Auth(Func<Task<ApiResult<AuthResponse>>> call)
        {
            ApiResult<AuthResponse> result = Run(call);
            if (result.Status == 429)
            {
                System.Threading.Thread.Sleep(TimeSpan.FromSeconds(61));
                result = Run(call);
            }
            Assert.IsTrue(result.Ok, result.ErrorKey);
            return result.Data;
        }

        private static SyncOutcome Sync(SqliteProgressStore store, LateApiClient api, string token) =>
            Task.Run(() => new PendingResultsUploader(store, api).SyncAsync(token)).GetAwaiter().GetResult();

        // ---------- Cambios de conexión ----------

        [Test]
        public void SinConexion_SeJuegaYSeGuarda_AlVolverLaConexionSeEnviaTodo()
        {
            AuthResponse account = NewAccount();
            using (SqliteProgressStore phone = Device("movil"))
            {
                // Sin red: las partidas se quedan en pendientes y el juego sigue (progreso local).
                phone.SaveRunResult(new RunResult(0, 80.5f, true));
                phone.SaveHighestUnlockedRun(1);
                phone.SaveRunResult(new RunResult(1, 45.25f, false));

                SyncOutcome offline = Sync(phone, new LateApiClient(OfflineUrl), account.Token);
                Assert.AreEqual(SyncStatus.Offline, offline.Status);
                Assert.AreEqual(2, phone.LoadPendingResults().Count);

                // Vuelve la conexión: se envían y salen de pendientes.
                SyncOutcome online = Sync(phone, _api, account.Token);
                Assert.AreEqual(SyncStatus.Done, online.Status);
                Assert.AreEqual(2, online.Sent);
                Assert.AreEqual(0, phone.LoadPendingResults().Count);

                // Se repite (p. ej. se cortó antes de la respuesta): el servidor no duplica nada.
                phone.SaveRunResult(new RunResult(0, 79f, true));
                Assert.AreEqual(SyncStatus.Done, Sync(phone, _api, account.Token).Status);
            }

            ApiResult<ProgressResponse> progress = Run(() => _api.GetProgressAsync(account.Token));
            Assert.AreEqual(1, progress.Data.HighestUnlockedLevel);
            Assert.AreEqual(79.0, progress.Data.Levels.Single(l => l.LevelOrder == 0).BestSeconds.Value, 1e-6);
        }

        [Test]
        public void PartidaRechazadaPorElServidor_SeConservaConSuMotivoYNoSeReenvia()
        {
            AuthResponse account = NewAccount();
            using SqliteProgressStore phone = Device("movil");
            phone.SaveRunResult(new RunResult(0, 70f, true));
            phone.SaveRunResult(new RunResult(0, 2f, true)); // imposible: Run0 no se puede ganar en 2 s

            SyncOutcome outcome = Sync(phone, _api, account.Token);

            Assert.AreEqual(SyncStatus.Done, outcome.Status);
            Assert.AreEqual(1, outcome.Sent);
            Assert.AreEqual(1, outcome.Rejected);
            Assert.AreEqual(0, phone.LoadPendingResults().Count);
            RejectedResult rejected = phone.LoadRejectedResults().Single();
            Assert.AreEqual(RejectReasons.TooFast, rejected.Reason);
            Assert.AreEqual(2f, rejected.Result.ElapsedSeconds, 1e-4f);
        }

        // ---------- Inicio de sesión ----------

        [Test]
        public void SesionCaducadaOTokenFalso_NoSePierdeNada()
        {
            using SqliteProgressStore phone = Device("movil");
            phone.SaveRunResult(new RunResult(0, 70f, true));

            SyncOutcome outcome = Sync(phone, _api, "eyJhbGciOiJIUzI1NiJ9.e30.token-caducado");

            Assert.AreEqual(SyncStatus.SessionExpired, outcome.Status);
            Assert.AreEqual(1, phone.LoadPendingResults().Count);
        }

        [Test]
        public void EntrarConNombreOEmail_DaElMismoUsuario()
        {
            AuthResponse byName = Login(_empty.UserName);
            AuthResponse byEmail = Login(_empty.UserName.ToUpperInvariant() + "@LATE.TEST");

            Assert.AreEqual(_empty.UserName, byName.UserName);
            Assert.AreEqual(_empty.UserName, byEmail.UserName);
        }

        // ---------- Recuperación del progreso ----------

        [Test]
        public void ProgresoDeLaCuenta_SeRecuperaEnOtroMovil()
        {
            AuthResponse account = NewAccount();
            using (SqliteProgressStore first = Device("movil1"))
            {
                first.SaveRunResult(new RunResult(0, 88.8f, true));
                first.SaveRunResult(new RunResult(1, 40.5f, true));
                Assert.AreEqual(SyncStatus.Done, Sync(first, _api, account.Token).Status);
            }

            // Móvil nuevo: solo el primer nivel, sin tiempos. Entra con la misma cuenta.
            AuthResponse login = Login(account.UserName);
            using SqliteProgressStore second = Device("movil2");
            Assert.AreEqual(0, second.LoadHighestUnlockedRun());

            ApiResult<ProgressResponse> progress = Run(() => _api.GetProgressAsync(login.Token));
            AccountProgress.Apply(second, progress.Data, replace: true);

            Assert.AreEqual(2, second.LoadHighestUnlockedRun());
            Assert.AreEqual(88.8, second.LoadBestTime(0).Value, 1e-2);
            Assert.AreEqual(40.5, second.LoadBestTime(1).Value, 1e-2);
        }

        [Test]
        public void OtraCuentaEnElMismoMovil_NoHeredaElProgreso()
        {
            AuthResponse ana = NewAccount();
            AuthResponse bea = _empty;
            using SqliteProgressStore phone = Device("movil");
            phone.SaveRunResult(new RunResult(0, 70f, true));
            phone.SaveHighestUnlockedRun(1);
            Assert.AreEqual(SyncStatus.Done, Sync(phone, _api, ana.Token).Status);

            ApiResult<ProgressResponse> progress = Run(() => _api.GetProgressAsync(bea.Token));
            AccountProgress.Apply(phone, progress.Data, replace: true);

            Assert.AreEqual(0, phone.LoadHighestUnlockedRun());
            Assert.IsNull(phone.LoadBestTime(0));
        }

        [Test]
        public void ConPendientesSinEnviar_ElProgresoSeSumaYNoSeBorra()
        {
            AuthResponse account = _empty;
            using SqliteProgressStore phone = Device("movil");
            phone.SaveRunResult(new RunResult(0, 70f, true));
            phone.SaveHighestUnlockedRun(1);

            // Aún no se ha enviado: aunque se pida sustituir, no se pierde lo jugado sin conexión.
            ApiResult<ProgressResponse> progress = Run(() => _api.GetProgressAsync(account.Token));
            AccountProgress.Apply(phone, progress.Data, replace: true);

            Assert.AreEqual(1, phone.LoadHighestUnlockedRun());
            Assert.AreEqual(70.0, phone.LoadBestTime(0).Value, 1e-4);
        }
    }
}
