using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ThesisExperiment.Telemetry
{
    /// <summary>
    /// Runs a deterministic, repeatable VR benchmark sequence (idle baseline + N automated transitions)
    /// so Baseline, Claude, and Antigravity strategies are measured under identical conditions.
    /// </summary>
    public class QuestBenchmarkRunner : MonoBehaviour
    {
        [Header("Baglantilar")]
        [SerializeField] private ExperimentHarnessController harnessController;

        [Header("Deney Akisi")]
        [SerializeField] private bool runOnStart = false;
        [SerializeField] private float warmupSeconds = 5f;
        [SerializeField] private int transitionCount = 6;
        [SerializeField] private float dwellBetweenTransitionsSeconds = 6f;

        [Header("Opsiyonel VR/Klavye Tetikleyici")]
        [SerializeField] private InputActionReference benchmarkStartButton;

        public bool IsRunning { get; private set; }

        private void OnEnable()
        {
            if (benchmarkStartButton != null && benchmarkStartButton.action != null)
            {
                benchmarkStartButton.action.Enable();
                benchmarkStartButton.action.started += OnStartButtonPressed;
            }
        }

        private void OnDisable()
        {
            if (benchmarkStartButton != null && benchmarkStartButton.action != null)
            {
                benchmarkStartButton.action.started -= OnStartButtonPressed;
            }
        }

        private void Start()
        {
            if (runOnStart)
            {
                StartBenchmark();
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
            {
                StartBenchmark();
            }
        }

        private void OnStartButtonPressed(InputAction.CallbackContext context)
        {
            StartBenchmark();
        }

        public void StartBenchmark()
        {
            if (IsRunning || harnessController == null) return;
            StartCoroutine(RunBenchmarkSequence());
        }

        private IEnumerator RunBenchmarkSequence()
        {
            IsRunning = true;
            Debug.Log($"[ThesisBenchmark] Basliyor: {harnessController.ActiveVariant} | Isinma: {warmupSeconds}s | Gecis sayisi: {transitionCount}");

            yield return new WaitForSeconds(warmupSeconds);

            for (int i = 0; i < transitionCount; i++)
            {
                harnessController.TriggerActiveTransition();

                while (harnessController.ActiveStrategy != null && harnessController.ActiveStrategy.IsTransitioning)
                {
                    yield return null;
                }

                yield return new WaitForSeconds(dwellBetweenTransitionsSeconds);
            }

            Debug.Log($"[ThesisBenchmark] Tamamlandi: {harnessController.ActiveVariant}");
            IsRunning = false;
        }
    }
}
