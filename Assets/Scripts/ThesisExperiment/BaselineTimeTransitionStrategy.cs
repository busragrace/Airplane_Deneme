using System;
using System.Collections;
using System.Diagnostics;
using UnityEngine;

namespace ThesisExperiment
{
    /// <summary>
    /// Baseline (v0) implementation preserving the exact transition logic of the original TimeMachine.cs
    /// while conforming to ITimeTransitionStrategy for fair A/B benchmarking.
    /// </summary>
    public class BaselineTimeTransitionStrategy : MonoBehaviour, ITimeTransitionStrategy
    {
        public string StrategyName => "Baseline";
        public TimeEra CurrentEra => _gecmisteMi ? TimeEra.Past : TimeEra.Present;
        public bool IsTransitioning => _gecisYapiliyor;

        public event Action<TransitionResult> OnTransitionStarted;
        public event Action<TransitionResult> OnTransitionCompleted;

        private TimeTransitionContext _context;
        private bool _gecmisteMi;
        private bool _gecisYapiliyor;

        public void Initialize(TimeTransitionContext context)
        {
            _context = context;
            ResetToInitialState();
        }

        public void ResetToInitialState()
        {
            StopAllCoroutines();
            _gecisYapiliyor = false;
            _gecmisteMi = false;

            if (_context == null) return;

            if (_context.guncelDonemUcak != null) _context.guncelDonemUcak.SetActive(true);
            if (_context.gecmisDonemUcak != null) _context.gecmisDonemUcak.SetActive(false);
            if (_context.gunesGuncel != null) _context.gunesGuncel.SetActive(true);
            if (_context.gunesGecmis != null) _context.gunesGecmis.SetActive(false);

            if (_context.skyboxGuncel != null)
            {
                RenderSettings.skybox = _context.skyboxGuncel;
            }
        }

        public void TriggerTransition()
        {
            if (_context == null || _gecisYapiliyor) return;
            StartCoroutine(ZamansalDalgalanmaKareografisi());
        }

        private IEnumerator ZamansalDalgalanmaKareografisi()
        {
            _gecisYapiliyor = true;
            TimeEra fromEra = CurrentEra;
            TimeEra toEra = _gecmisteMi ? TimeEra.Present : TimeEra.Past;

            Stopwatch stopwatch = Stopwatch.StartNew();
            OnTransitionStarted?.Invoke(new TransitionResult(
                StrategyName, fromEra, toEra, 0d, DateTime.UtcNow, true));

            if (_context.glitchSesi != null) _context.glitchSesi.Play();
            if (_context.gecisEfekti != null) _context.gecisEfekti.Play();

            const float fadeSuresi = 0.4f;
            float sayac = 0f;
            while (sayac < fadeSuresi)
            {
                sayac += Time.deltaTime;
                if (_context.siyahEkranGecisi != null)
                {
                    _context.siyahEkranGecisi.alpha = Mathf.Lerp(0f, 1f, sayac / fadeSuresi);
                }
                yield return null;
            }

            _gecmisteMi = !_gecmisteMi;

            if (_context.guncelDonemUcak != null) _context.guncelDonemUcak.SetActive(!_gecmisteMi);
            if (_context.gecmisDonemUcak != null) _context.gecmisDonemUcak.SetActive(_gecmisteMi);

            if (_context.gunesGuncel != null) _context.gunesGuncel.SetActive(!_gecmisteMi);
            if (_context.gunesGecmis != null) _context.gunesGecmis.SetActive(_gecmisteMi);

            Material yeniGokyuzu = _gecmisteMi ? _context.skyboxGecmis : _context.skyboxGuncel;
            if (yeniGokyuzu != null)
            {
                RenderSettings.skybox = yeniGokyuzu;
            }

            yield return new WaitForSeconds(0.2f);

            sayac = 0f;
            while (sayac < fadeSuresi)
            {
                sayac += Time.deltaTime;
                if (_context.siyahEkranGecisi != null)
                {
                    _context.siyahEkranGecisi.alpha = Mathf.Lerp(1f, 0f, sayac / fadeSuresi);
                }
                yield return null;
            }

            stopwatch.Stop();
            _gecisYapiliyor = false;

            OnTransitionCompleted?.Invoke(new TransitionResult(
                StrategyName, fromEra, toEra, stopwatch.Elapsed.TotalMilliseconds, DateTime.UtcNow, true));
        }
    }
}
