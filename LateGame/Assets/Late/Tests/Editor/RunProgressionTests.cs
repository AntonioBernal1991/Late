using Late.Game;
using NUnit.Framework;

namespace Late.Tests
{
    /// <summary>R02F03T01P01: ganar a la música en un nivel desbloquea el siguiente.</summary>
    public class RunProgressionTests
    {
        [Test]
        public void AlEmpezar_SoloElPrimerNivel()
        {
            Assert.IsTrue(RunProgression.IsUnlocked(0, 0));
            Assert.IsFalse(RunProgression.IsUnlocked(0, 1));
            Assert.IsFalse(RunProgression.IsUnlocked(0, -1));
        }

        [Test]
        public void GanarALaMusica_DesbloqueaElSiguiente()
        {
            int unlocked = RunProgression.HighestUnlockedAfter(0, new RunResult(0, 52.3f, true));
            Assert.AreEqual(1, unlocked);
        }

        [Test]
        public void PerderContraLaMusica_NoDesbloquea()
        {
            int unlocked = RunProgression.HighestUnlockedAfter(0, new RunResult(0, 71.0f, false));
            Assert.AreEqual(0, unlocked);
        }

        [Test]
        public void GanarUnNivelAnterior_NoQuitaLoDesbloqueado()
        {
            int unlocked = RunProgression.HighestUnlockedAfter(3, new RunResult(0, 40f, true));
            Assert.AreEqual(3, unlocked);
        }

        [Test]
        public void ResultadoSinNivel_SeIgnora()
        {
            int unlocked = RunProgression.HighestUnlockedAfter(1, new RunResult(-1, 10f, true));
            Assert.AreEqual(1, unlocked);
        }

        [Test]
        public void NivelDesbloqueado_SeJuegaEseMismo()
        {
            Assert.AreEqual(1, RunProgression.PlayableRun(2, 1));
            Assert.AreEqual(2, RunProgression.PlayableRun(2, 2));
        }

        [Test]
        public void NivelBloqueado_SeJuegaElUltimoDesbloqueado()
        {
            // Cuenta nueva (solo el primero) con el nivel 2 cargado por la cuenta anterior.
            Assert.AreEqual(0, RunProgression.PlayableRun(0, 1));
            Assert.AreEqual(1, RunProgression.PlayableRun(1, 4));
            Assert.AreEqual(0, RunProgression.PlayableRun(0, -1));
        }

        [Test]
        public void AlVolverAlJuego_SeSiguePorElUltimoDesbloqueadoQueExiste()
        {
            bool Exists(int run) => run <= 1; // Run0 y Run1

            Assert.AreEqual(0, RunProgression.LastPlayableRun(0, Exists));
            Assert.AreEqual(1, RunProgression.LastPlayableRun(1, Exists));
            Assert.AreEqual(1, RunProgression.LastPlayableRun(2, Exists)); // Run1 ganado; Run2 no existe
        }

        [Test]
        public void AlmacenEnMemoria_GuardaProgresoYResultados()
        {
            var store = new InMemoryProgressStore();
            Assert.AreEqual(0, store.LoadHighestUnlockedRun());

            store.SaveHighestUnlockedRun(2);
            store.SaveRunResult(new RunResult(1, 48.5f, true));

            Assert.AreEqual(2, store.LoadHighestUnlockedRun());
            Assert.AreEqual(1, store.Results.Count);
            Assert.AreEqual(1, store.Results[0].RunIndex);
            Assert.IsTrue(store.Results[0].BeatTheMusic);
        }
    }
}
