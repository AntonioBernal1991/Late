using System;
using System.Collections.Generic;

// Contratos de la API: los mismos archivos los compilan el servidor (Late.Shared.csproj) y Unity
// (paquete local con Late.Shared.asmdef). Por eso solo usan C# compatible con .NET Standard 2.1:
// clases simples con propiedades, sin records ni tipos que Unity no tenga.
namespace Late.Shared
{
    /// <summary>POST /api/auth/register</summary>
    public class RegisterRequest
    {
        public string UserName { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }
    }

    /// <summary>POST /api/auth/login. Se puede entrar con el nombre o con el email.</summary>
    public class LoginRequest
    {
        public string UserNameOrEmail { get; set; }
        public string Password { get; set; }
    }

    /// <summary>Respuesta de registro e inicio de sesión.</summary>
    public class AuthResponse
    {
        /// <summary>Token JWT para la cabecera <c>Authorization: Bearer ...</c>.</summary>
        public string Token { get; set; }
        public string UserName { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
    }

    /// <summary>Una partida jugada. Equivale al RunResult del juego más la fecha.</summary>
    public class RunSubmission
    {
        /// <summary>Orden del nivel: Run0 = 0, Run1 = 1...</summary>
        public int LevelOrder { get; set; }
        public double ElapsedSeconds { get; set; }
        public bool BeatTheMusic { get; set; }

        /// <summary>Cuándo se jugó, en UTC. Las partidas sin conexión se envían más tarde con su fecha real.</summary>
        public DateTime PlayedAtUtc { get; set; }
    }

    /// <summary>POST /api/runs: una o varias partidas (las pendientes de enviar).</summary>
    public class SubmitRunsRequest
    {
        public List<RunSubmission> Runs { get; set; } = new List<RunSubmission>();
    }

    public class SubmitRunsResponse
    {
        /// <summary>Partidas nuevas guardadas.</summary>
        public int Accepted { get; set; }

        /// <summary>Partidas que ya estaban guardadas (reenvíos). No es un error: el cliente puede borrarlas.</summary>
        public int AlreadyStored { get; set; }

        /// <summary>Partidas inválidas: no se guardan. El detalle de cada una está en <see cref="RejectedRuns"/>.</summary>
        public int Rejected { get; set; }

        /// <summary>
        /// Qué partidas se han rechazado y por qué. Reenviarlas daría el mismo resultado, así que el
        /// cliente las saca de pendientes, pero las conserva aparte y avisa al jugador.
        /// </summary>
        public List<RejectedRun> RejectedRuns { get; set; } = new List<RejectedRun>();
    }

    /// <summary>Una partida rechazada por el servidor.</summary>
    public class RejectedRun
    {
        /// <summary>Posición de la partida en <see cref="SubmitRunsRequest.Runs"/> (desde 0).</summary>
        public int Index { get; set; }

        /// <summary>Uno de los códigos de <see cref="RejectReasons"/>.</summary>
        public string Reason { get; set; }
    }

    /// <summary>Motivos de rechazo de una partida. Son códigos fijos: el juego los traduce.</summary>
    public static class RejectReasons
    {
        /// <summary>El nivel no existe.</summary>
        public const string UnknownLevel = "unknown_level";

        /// <summary>Tiempo cero, negativo o de más de una hora.</summary>
        public const string InvalidTime = "invalid_time";

        /// <summary>La fecha de la partida es posterior a la del servidor (con 5 minutos de margen).</summary>
        public const string FutureDate = "future_date";

        /// <summary>Más rápido que el mínimo posible del nivel.</summary>
        public const string TooFast = "too_fast";

        /// <summary>Marcada como victoria, pero tarda más de lo que dura la canción.</summary>
        public const string WinAfterMusic = "win_after_music";

        /// <summary>El nivel está bloqueado: la cuenta no ha ganado el anterior.</summary>
        public const string LevelLocked = "level_locked";
    }

    /// <summary>Progreso de un nivel para la cuenta.</summary>
    public class LevelProgress
    {
        public int LevelOrder { get; set; }

        /// <summary>Mejor tiempo ganando a la música; null si no lo ha ganado nunca.</summary>
        public double? BestSeconds { get; set; }
    }

    /// <summary>GET /api/progress: el progreso de la cuenta, para seguir en cualquier dispositivo.</summary>
    public class ProgressResponse
    {
        /// <summary>Último nivel desbloqueado (0 = solo el primero). Ganar un nivel desbloquea el siguiente.</summary>
        public int HighestUnlockedLevel { get; set; }
        public List<LevelProgress> Levels { get; set; } = new List<LevelProgress>();
    }

    /// <summary>GET /api/levels</summary>
    public class LevelDto
    {
        public int Order { get; set; }
        public string Name { get; set; }
    }

    /// <summary>Una fila del ranking: el mejor tiempo de un jugador ganando a la música.</summary>
    public class RankingEntry
    {
        public int Position { get; set; }
        public string UserName { get; set; }
        public double BestSeconds { get; set; }
        public DateTime AchievedAtUtc { get; set; }
    }

    /// <summary>GET /api/levels/{order}/ranking</summary>
    public class RankingResponse
    {
        public int LevelOrder { get; set; }
        public string LevelName { get; set; }
        public List<RankingEntry> Entries { get; set; } = new List<RankingEntry>();
    }
}
