using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ThesisExperiment
{
    public enum AiStrategyVariant
    {
        Baseline = 0,
        Claude = 1,
        Antigravity = 2
    }

    /// <summary>
    /// Coordinates the active time-transition strategy (Baseline, Claude, or Antigravity)
    /// under identical XR input and scene context for controlled graduation thesis benchmarking.
    /// </summary>
    public class ExperimentHarnessController : MonoBehaviour
    {
        [Header("Deney Konfigurasyonu")]
        [SerializeField] private AiStrategyVariant activeVariant = AiStrategyVariant.Baseline;
        [SerializeField] private bool allowKeyboardSpaceInEditor = true;

        [Header("Paylasilan Sahne Bagimliliklari")]
        [SerializeField] private TimeTransitionContext transitionContext = new TimeTransitionContext();

        [Header("VR Kontrol Tusu")]
        [SerializeField] private InputActionReference zamanTusu;

        [Header("Strateji Bilesenleri (ITimeTransitionStrategy)")]
        [SerializeField] private MonoBehaviour baselineStrategyComponent;
        [SerializeField] private MonoBehaviour claudeStrategyComponent;
        [SerializeField] private MonoBehaviour antigravityStrategyComponent;

        private ITimeTransitionStrategy _activeStrategy;

        public AiStrategyVariant ActiveVariant => activeVariant;
        public ITimeTransitionStrategy ActiveStrategy => _activeStrategy;

        public event Action<TransitionResult> OnTransitionStarted;
        public event Action<TransitionResult> OnTransitionCompleted;

        private void Awake()
        {
            SelectVariant(activeVariant);
        }

        private void OnEnable()
        {
            if (zamanTusu != null && zamanTusu.action != null)
            {
                zamanTusu.action.Enable();
                zamanTusu.action.started += OnVrButtonPressed;
            }
        }

        private void OnDisable()
        {
            if (zamanTusu != null && zamanTusu.action != null)
            {
                zamanTusu.action.started -= OnVrButtonPressed;
            }
        }

        private void Update()
        {
            if (!allowKeyboardSpaceInEditor) return;

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                TriggerActiveTransition();
            }
        }

        /// <summary>
        /// Switches the active transition strategy at runtime or before a benchmark run.
        /// </summary>
        public bool SelectVariant(AiStrategyVariant variant)
        {
            UnsubscribeFromActiveStrategy();

            activeVariant = variant;
            _activeStrategy = ResolveStrategy(variant);
            if (_activeStrategy == null)
            {
                Debug.LogWarning($"[ExperimentHarness] '{variant}' stratejisi atanmamis veya ITimeTransitionStrategy uygulamiyor.");
                return false;
            }

            _activeStrategy.OnTransitionStarted += HandleTransitionStarted;
            _activeStrategy.OnTransitionCompleted += HandleTransitionCompleted;
            _activeStrategy.Initialize(transitionContext);
            return true;
        }

        public void TriggerActiveTransition()
        {
            if (_activeStrategy == null)
            {
                Debug.LogWarning("[ExperimentHarness] Aktif strateji bulunamadi.");
                return;
            }

            _activeStrategy.TriggerTransition();
        }

        private ITimeTransitionStrategy ResolveStrategy(AiStrategyVariant variant)
        {
            MonoBehaviour target = variant switch
            {
                AiStrategyVariant.Baseline => baselineStrategyComponent,
                AiStrategyVariant.Claude => claudeStrategyComponent,
                AiStrategyVariant.Antigravity => antigravityStrategyComponent,
                _ => null
            };

            return target as ITimeTransitionStrategy;
        }

        private void OnVrButtonPressed(InputAction.CallbackContext context)
        {
            TriggerActiveTransition();
        }

        private void HandleTransitionStarted(TransitionResult result)
        {
            OnTransitionStarted?.Invoke(result);
        }

        private void HandleTransitionCompleted(TransitionResult result)
        {
            OnTransitionCompleted?.Invoke(result);
        }

        private void UnsubscribeFromActiveStrategy()
        {
            if (_activeStrategy == null) return;
            _activeStrategy.OnTransitionStarted -= HandleTransitionStarted;
            _activeStrategy.OnTransitionCompleted -= HandleTransitionCompleted;
        }

        private void OnDestroy()
        {
            UnsubscribeFromActiveStrategy();
        }
    }
}
