using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace ThesisExperiment
{
    /// <summary>
    /// Data-driven configuration for a single historical era.
    /// Allows adding new eras and customizing transition timings without modifying transition logic.
    /// </summary>
    [Serializable]
    public class EraConfiguration
    {
        public TimeEra era = TimeEra.Present;
        public GameObject aircraftRoot;
        public GameObject directionalLightObject;
        public Material skyboxMaterial;

        [Min(0.05f)]
        public float fadeDurationSeconds = 0.4f;

        [Min(0f)]
        public float blackoutHoldSeconds = 0.2f;
    }

    /// <summary>
    /// Antigravity (Gemini) reference implementation for ITimeTransitionStrategy.
    /// Designed for Standalone Meta Quest VR with zero per-transition GC allocations,
    /// Open-Closed extensibility, unscaled SmoothStep VR comfort fading, and optional DynamicGI sync.
    /// </summary>
    public class AntigravityTimeTransitionStrategy : MonoBehaviour, ITimeTransitionStrategy
    {
        [Header("Donem Yapilandirmalari (Opsiyonel Ozel Ayar)")]
        [SerializeField] private List<EraConfiguration> eraConfigurations = new List<EraConfiguration>();

        [Header("Varsayilan Gecis Ayarlari")]
        [SerializeField, Min(0.05f)] private float defaultFadeDurationSeconds = 0.4f;
        [SerializeField, Min(0f)] private float defaultHoldSeconds = 0.2f;
        [SerializeField] private bool updateDynamicGiOnSkyboxSwap = true;

        public string StrategyName => "Antigravity";
        public TimeEra CurrentEra => _currentEra;
        public bool IsTransitioning => _isTransitioning;

        public event Action<TransitionResult> OnTransitionStarted;
        public event Action<TransitionResult> OnTransitionCompleted;

        private readonly Dictionary<TimeEra, EraConfiguration> _eraLookup = new Dictionary<TimeEra, EraConfiguration>();
        private readonly List<TimeEra> _eraOrder = new List<TimeEra>();
        private readonly Stopwatch _transitionStopwatch = new Stopwatch();

        private TimeTransitionContext _context;
        private TimeEra _currentEra = TimeEra.Present;
        private int _currentEraIndex;
        private bool _isTransitioning;
        private Coroutine _activeRoutine;

        public void Initialize(TimeTransitionContext context)
        {
            _context = context;
            BuildEraLookup();
            ResetToInitialState();
        }

        public void ResetToInitialState()
        {
            StopActiveRoutine();
            _isTransitioning = false;

            if (_eraOrder.Count > 0)
            {
                _currentEraIndex = 0;
                _currentEra = _eraOrder[0];
            }
            else
            {
                _currentEraIndex = 0;
                _currentEra = TimeEra.Present;
            }

            ApplyEraImmediate(_currentEra);

            if (_context != null && _context.siyahEkranGecisi != null)
            {
                _context.siyahEkranGecisi.alpha = 0f;
            }
        }

        public void TriggerTransition()
        {
            if (_isTransitioning || _eraOrder.Count < 2)
            {
                return;
            }

            int nextIndex = (_currentEraIndex + 1) % _eraOrder.Count;
            TimeEra targetEra = _eraOrder[nextIndex];
            _activeRoutine = StartCoroutine(ExecuteTransitionRoutine(targetEra, nextIndex));
        }

        /// <summary>
        /// Allows jumping directly to any configured era (supports 3+ eras cleanly).
        /// </summary>
        public void TriggerTransitionTo(TimeEra targetEra)
        {
            if (_isTransitioning || targetEra == _currentEra)
            {
                return;
            }

            int targetIndex = _eraOrder.IndexOf(targetEra);
            if (targetIndex < 0)
            {
                return;
            }

            _activeRoutine = StartCoroutine(ExecuteTransitionRoutine(targetEra, targetIndex));
        }

        private void BuildEraLookup()
        {
            _eraLookup.Clear();
            _eraOrder.Clear();

            if (eraConfigurations.Count > 0)
            {
                for (int i = 0; i < eraConfigurations.Count; i++)
                {
                    EraConfiguration config = eraConfigurations[i];
                    if (config == null || _eraLookup.ContainsKey(config.era)) continue;

                    _eraLookup.Add(config.era, config);
                    _eraOrder.Add(config.era);
                }
            }

            // Fall back to shared TimeTransitionContext if no custom entries were configured in Inspector.
            if (_eraOrder.Count == 0 && _context != null)
            {
                AddContextEra(TimeEra.Present, _context.guncelDonemUcak, _context.gunesGuncel, _context.skyboxGuncel);
                AddContextEra(TimeEra.Past, _context.gecmisDonemUcak, _context.gunesGecmis, _context.skyboxGecmis);
            }
        }

        private void AddContextEra(TimeEra era, GameObject aircraft, GameObject sunLight, Material skybox)
        {
            var config = new EraConfiguration
            {
                era = era,
                aircraftRoot = aircraft,
                directionalLightObject = sunLight,
                skyboxMaterial = skybox,
                fadeDurationSeconds = defaultFadeDurationSeconds,
                blackoutHoldSeconds = defaultHoldSeconds
            };

            _eraLookup[era] = config;
            _eraOrder.Add(era);
        }

        private IEnumerator ExecuteTransitionRoutine(TimeEra targetEra, int targetIndex)
        {
            _isTransitioning = true;
            TimeEra fromEra = _currentEra;

            _transitionStopwatch.Restart();
            OnTransitionStarted?.Invoke(new TransitionResult(
                StrategyName, fromEra, targetEra, 0d, DateTime.UtcNow, true));

            if (_context != null)
            {
                if (_context.glitchSesi != null) _context.glitchSesi.Play();
                if (_context.gecisEfekti != null) _context.gecisEfekti.Play();
            }

            EraConfiguration targetConfig = _eraLookup[targetEra];
            float fadeDuration = Mathf.Max(0.05f, targetConfig.fadeDurationSeconds);
            float holdDuration = Mathf.Max(0f, targetConfig.blackoutHoldSeconds);

            // Fade-out to black (zero-GC unscaled loop with exact boundary clamping)
            yield return FadeCanvasRoutine(0f, 1f, fadeDuration);

            _currentEra = targetEra;
            _currentEraIndex = targetIndex;
            ApplyEraImmediate(targetEra);

            // Zero-allocation hold timer (avoids "new WaitForSeconds" GC heap allocation)
            float holdElapsed = 0f;
            while (holdElapsed < holdDuration)
            {
                holdElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            // Fade-in from black
            yield return FadeCanvasRoutine(1f, 0f, fadeDuration);

            _transitionStopwatch.Stop();
            _isTransitioning = false;
            _activeRoutine = null;

            OnTransitionCompleted?.Invoke(new TransitionResult(
                StrategyName,
                fromEra,
                targetEra,
                _transitionStopwatch.Elapsed.TotalMilliseconds,
                DateTime.UtcNow,
                true));
        }

        private IEnumerator FadeCanvasRoutine(float startAlpha, float endAlpha, float duration)
        {
            CanvasGroup canvas = _context != null ? _context.siyahEkranGecisi : null;
            if (canvas == null)
            {
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                canvas.alpha = Mathf.SmoothStep(startAlpha, endAlpha, t);
                yield return null;
            }

            canvas.alpha = endAlpha;
        }

        private void ApplyEraImmediate(TimeEra activeEra)
        {
            if (!_eraLookup.TryGetValue(activeEra, out EraConfiguration activeConfig))
            {
                return;
            }

            // Disable inactive eras first, then enable active era to minimize peak overlapping draw calls.
            for (int i = 0; i < _eraOrder.Count; i++)
            {
                TimeEra era = _eraOrder[i];
                if (era == activeEra) continue;

                EraConfiguration cfg = _eraLookup[era];
                if (cfg.aircraftRoot != null && cfg.aircraftRoot.activeSelf)
                {
                    cfg.aircraftRoot.SetActive(false);
                }
                if (cfg.directionalLightObject != null && cfg.directionalLightObject.activeSelf)
                {
                    cfg.directionalLightObject.SetActive(false);
                }
            }

            if (activeConfig.aircraftRoot != null && !activeConfig.aircraftRoot.activeSelf)
            {
                activeConfig.aircraftRoot.SetActive(true);
            }
            if (activeConfig.directionalLightObject != null && !activeConfig.directionalLightObject.activeSelf)
            {
                activeConfig.directionalLightObject.SetActive(true);
            }

            if (activeConfig.skyboxMaterial != null && RenderSettings.skybox != activeConfig.skyboxMaterial)
            {
                RenderSettings.skybox = activeConfig.skyboxMaterial;
                if (updateDynamicGiOnSkyboxSwap)
                {
                    DynamicGI.UpdateEnvironment();
                }
            }
        }

        private void StopActiveRoutine()
        {
            if (_activeRoutine != null)
            {
                StopCoroutine(_activeRoutine);
                _activeRoutine = null;
            }
        }

        private void OnDisable()
        {
            StopActiveRoutine();
            _isTransitioning = false;

            if (_context != null && _context.siyahEkranGecisi != null)
            {
                _context.siyahEkranGecisi.alpha = 0f;
            }
        }
    }
}
