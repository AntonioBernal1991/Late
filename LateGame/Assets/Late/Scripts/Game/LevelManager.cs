using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Late.Game
{
    /// <summary>
    /// Progresión de niveles. Al principio solo está desbloqueado el primero; cada vez que se gana
    /// a la música en un nivel se desbloquea el siguiente. Pinta los botones del menú en verde
    /// (desbloqueado) o rojo (bloqueado, o el nivel todavía no existe).
    /// </summary>
    [DisallowMultipleComponent]
    public class LevelManager : MonoBehaviour
    {
        public static LevelManager Instance { get; private set; }

        [Header("Botones de nivel (índice = nivel)")]
        [SerializeField] private List<Button> runButtons = new List<Button>();

        [Header("Color del texto de los botones")]
        [SerializeField] private Color lockedTextColor = new Color(1f, 0f, 0f, 1f);
        [SerializeField] private Color unlockedTextColor = new Color(0f, 1f, 0f, 1f);

        [Header("Depuración")]
        [SerializeField] private bool log = false;

        /// <summary>
        /// De dónde sale el almacén de progreso. Lo registra el ensamblado de datos al arrancar
        /// (SQLite); si nadie lo registra, el progreso solo dura mientras el juego está abierto.
        /// </summary>
        public static System.Func<IProgressStore> StoreFactory { get; set; }

        private IProgressStore _store;
        private int _unlockedUpToIndex;

        /// <summary>Cambia dónde se guarda el progreso (SQLite, API...). Recarga lo desbloqueado.</summary>
        public void SetProgressStore(IProgressStore store)
        {
            _store = store ?? new InMemoryProgressStore();
            _unlockedUpToIndex = _store.LoadHighestUnlockedRun();
            RefreshButtons();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            _store = StoreFactory?.Invoke() ?? new InMemoryProgressStore();
            _unlockedUpToIndex = _store.LoadHighestUnlockedRun();
        }

        private void OnEnable() => GameManager.RunFinished += OnRunFinished;

        private void OnDisable() => GameManager.RunFinished -= OnRunFinished;

        private void Start() => RefreshButtons();

        private void OnValidate()
        {
            // Mantener los colores al día mientras se edita.
            if (!Application.isPlaying) RefreshButtons();
        }

        /// <summary>Vuelve a leer lo desbloqueado (p. ej. tras cargar el progreso de la cuenta).</summary>
        public void ReloadProgress()
        {
            if (_store == null) return;
            _unlockedUpToIndex = _store.LoadHighestUnlockedRun();
            RefreshButtons();
        }

        public bool IsUnlocked(int runIndex) => RunProgression.IsUnlocked(_unlockedUpToIndex, runIndex);

        /// <summary>Índice del último nivel desbloqueado.</summary>
        public int HighestUnlocked => _unlockedUpToIndex;

        private void OnRunFinished(RunResult result)
        {
            if (result.RunIndex < 0) return;

            _store.SaveRunResult(result);

            int unlocked = RunProgression.HighestUnlockedAfter(_unlockedUpToIndex, result);
            if (unlocked != _unlockedUpToIndex)
            {
                _unlockedUpToIndex = unlocked;
                _store.SaveHighestUnlockedRun(_unlockedUpToIndex);
            }

            if (log) Debug.Log($"[LevelManager] {result}. Desbloqueado hasta Run{_unlockedUpToIndex}.", this);
            RefreshButtons();
        }

        private void RefreshButtons()
        {
            for (int i = 0; i < runButtons.Count; i++)
            {
                Button button = runButtons[i];
                if (button == null) continue;

                // Ganar el último nivel desbloquea el siguiente aunque no exista: ese no se pinta en verde.
                bool exists = !Application.isPlaying || GameManager.Instance == null || GameManager.Instance.RunExists(i);
                bool unlocked = exists && IsUnlocked(i);
                button.interactable = unlocked;

                if (!TrySetButtonTextColor(button, unlocked ? unlockedTextColor : lockedTextColor) && log)
                {
                    Debug.LogWarning($"[LevelManager] El botón '{button.name}' no tiene texto que colorear.", button);
                }
            }
        }

        private static bool TrySetButtonTextColor(Button button, Color color)
        {
            Text legacy = button.GetComponentInChildren<Text>(true);
            if (legacy != null)
            {
                legacy.color = color;
                return true;
            }

            // Cualquier Graphic que no sea el fondo ni una imagen: cubre TextMeshPro sin depender de él.
            foreach (Graphic graphic in button.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic == button.targetGraphic || graphic is Image) continue;
                graphic.color = color;
                return true;
            }
            return false;
        }
    }
}
