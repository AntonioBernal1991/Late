namespace Late.Game
{
    /// <summary>
    /// Regla de desbloqueo de niveles, separada de <see cref="LevelManager"/> para poder probarla sin escena.
    /// </summary>
    public static class RunProgression
    {
        /// <summary>
        /// Último nivel desbloqueado después de una partida. Ganar a la música desbloquea el siguiente;
        /// perder, o ganar un nivel anterior, no cambia nada. Nunca se pierde un nivel ya desbloqueado.
        /// </summary>
        public static int HighestUnlockedAfter(int highestUnlocked, RunResult result)
        {
            if (result.RunIndex < 0 || !result.BeatTheMusic) return highestUnlocked;
            return System.Math.Max(highestUnlocked, result.RunIndex + 1);
        }

        public static bool IsUnlocked(int highestUnlocked, int runIndex) => runIndex >= 0 && runIndex <= highestUnlocked;

        /// <summary>
        /// Nivel que se juega al pedir <paramref name="requested"/>: él mismo si está desbloqueado; si no, el
        /// más alto desbloqueado. Evita empezar un nivel bloqueado (p. ej. el que dejó cargado otra cuenta).
        /// </summary>
        public static int PlayableRun(int highestUnlocked, int requested) =>
            System.Math.Clamp(requested, 0, System.Math.Max(0, highestUnlocked));

        /// <summary>
        /// Nivel por el que se sigue al volver al juego: el último desbloqueado que existe. Ganar el último
        /// nivel desbloquea el siguiente aunque todavía no esté hecho; en ese caso se juega el anterior.
        /// </summary>
        public static int LastPlayableRun(int highestUnlocked, System.Func<int, bool> exists)
        {
            int run = System.Math.Max(0, highestUnlocked);
            while (run > 0 && !exists(run)) run--;
            return run;
        }
    }
}
