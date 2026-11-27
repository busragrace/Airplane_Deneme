using System;
using UnityEngine;

namespace ThesisExperiment
{
    /// <summary>
    /// Shared scene object references passed identically to Baseline, Claude, and Antigravity
    /// transition implementations to guarantee a fair A/B comparison.
    /// </summary>
    [Serializable]
    public class TimeTransitionContext
    {
        [Header("Zaman Katmanlari")]
        public GameObject guncelDonemUcak;
        public GameObject gecmisDonemUcak;

        [Header("Atmosfer (Isik ve Gokyuzu)")]
        public GameObject gunesGuncel;
        public GameObject gunesGecmis;
        public Material skyboxGuncel;
        public Material skyboxGecmis;

        [Header("Isitsel ve Gorsel Efektler")]
        public AudioSource glitchSesi;
        public ParticleSystem gecisEfekti;

        [Header("VR Konforu (Fade)")]
        public CanvasGroup siyahEkranGecisi;
    }
}
