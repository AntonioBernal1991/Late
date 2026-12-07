using System.Collections.Generic;
using Late.Data;
using Late.Shared;

namespace Late.Online
{
    /// <summary>
    /// Aplica en el dispositivo el progreso de la cuenta que devuelve el servidor (GET /api/progress):
    /// niveles desbloqueados y mejores tiempos. Así se recupera el progreso en otro móvil.
    /// </summary>
    public static class AccountProgress
    {
        /// <param name="replace">
        /// Sustituir el progreso local en vez de sumarlo (otra cuenta, o una victoria rechazada). Si aún
        /// quedan partidas sin enviar, solo se suma, para no perder lo que el servidor todavía no tiene.
        /// </param>
        public static void Apply(SqliteProgressStore store, ProgressResponse progress, bool replace)
        {
            var bestTimes = new Dictionary<int, double>();
            foreach (LevelProgress level in progress.Levels ?? new List<LevelProgress>())
            {
                if (level.BestSeconds.HasValue) bestTimes[level.LevelOrder] = level.BestSeconds.Value;
            }
            bool replaceLocal = replace && store.LoadPendingResults().Count == 0;
            store.ApplyAccountProgress(progress.HighestUnlockedLevel, bestTimes, replaceLocal);
        }
    }
}
