using System;
using System.Diagnostics;
using System.IO;
using ThesisExperiment.Telemetry;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace ThesisExperiment.Editor
{
    /// <summary>
    /// One-click Unity Editor tool for wiring SampleScene to ExperimentHarnessController,
    /// VrPerformanceTelemetryCollector, and QuestBenchmarkRunner, and syncing logs to SQLite.
    /// </summary>
    public static class ThesisSceneSetupTool
    {
        private const string RigObjectName = "ThesisExperimentRig";
        private const string DbToolProjectPath = @"C:\Busra\Bitirme_Deney\Tools\ThesisDbTool\ThesisDbTool.csproj";
        private const string ReportOutputDir = @"C:\Busra\Bitirme_Deney\Reports";

        [MenuItem("Tools/Bitirme Deneyi/1. Sahneyi Deney Altyapisina Bagla")]
        public static void SetupExperimentRigInActiveScene()
        {
            TimeMachine[] existingMachines = UnityEngine.Object.FindObjectsByType<TimeMachine>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            TimeMachine primary = SelectPrimaryTimeMachine(existingMachines);
            if (primary == null)
            {
                EditorUtility.DisplayDialog(
                    "Bitirme Deneyi",
                    "Sahnede referans alinacak bir TimeMachine bileseni bulunamadi.",
                    "Tamam");
                return;
            }

            GameObject rigObj = GameObject.Find(RigObjectName);
            if (rigObj == null)
            {
                rigObj = new GameObject(RigObjectName);
                Undo.RegisterCreatedObjectUndo(rigObj, "Create ThesisExperimentRig");
            }

            var baseline = GetOrAdd<BaselineTimeTransitionStrategy>(rigObj);
            var antigravity = GetOrAdd<AntigravityTimeTransitionStrategy>(rigObj);
            var harness = GetOrAdd<ExperimentHarnessController>(rigObj);
            var telemetry = GetOrAdd<VrPerformanceTelemetryCollector>(rigObj);
            var benchmark = GetOrAdd<QuestBenchmarkRunner>(rigObj);

            MonoBehaviour claudeComponent = FindComponentByTypeName(rigObj, "ClaudeTimeTransitionStrategy");

            // Wire ExperimentHarnessController via SerializedObject
            var harnessSo = new SerializedObject(harness);
            SerializedProperty ctxProp = harnessSo.FindProperty("transitionContext");
            if (ctxProp != null)
            {
                ctxProp.FindPropertyRelative("guncelDonemUcak").objectReferenceValue = primary.guncelDonemUcak;
                ctxProp.FindPropertyRelative("gecmisDonemUcak").objectReferenceValue = primary.gecmisDonemUcak;
                ctxProp.FindPropertyRelative("gunesGuncel").objectReferenceValue = primary.gunesGuncel;
                ctxProp.FindPropertyRelative("gunesGecmis").objectReferenceValue = primary.gunesGecmis;
                ctxProp.FindPropertyRelative("skyboxGuncel").objectReferenceValue = primary.skyboxGuncel;
                ctxProp.FindPropertyRelative("skyboxGecmis").objectReferenceValue = primary.skyboxGecmis;
                ctxProp.FindPropertyRelative("glitchSesi").objectReferenceValue = primary.glitchSesi;
                ctxProp.FindPropertyRelative("gecisEfekti").objectReferenceValue = primary.gecisEfekti;
                ctxProp.FindPropertyRelative("siyahEkranGecisi").objectReferenceValue = primary.siyahEkranGecisi;
            }

            harnessSo.FindProperty("zamanTusu").objectReferenceValue = primary.zamanTusu;
            harnessSo.FindProperty("baselineStrategyComponent").objectReferenceValue = baseline;
            harnessSo.FindProperty("antigravityStrategyComponent").objectReferenceValue = antigravity;
            if (claudeComponent != null)
            {
                harnessSo.FindProperty("claudeStrategyComponent").objectReferenceValue = claudeComponent;
            }
            harnessSo.ApplyModifiedPropertiesWithoutUndo();

            // Wire Telemetry & Benchmark
            var telemetrySo = new SerializedObject(telemetry);
            telemetrySo.FindProperty("harnessController").objectReferenceValue = harness;
            telemetrySo.ApplyModifiedPropertiesWithoutUndo();

            var benchmarkSo = new SerializedObject(benchmark);
            benchmarkSo.FindProperty("harnessController").objectReferenceValue = harness;
            benchmarkSo.ApplyModifiedPropertiesWithoutUndo();

            // Disable legacy TimeMachine components so they do not double-trigger Space/VR input
            int disabledCount = 0;
            foreach (TimeMachine tm in existingMachines)
            {
                if (tm != null && tm.enabled)
                {
                    Undo.RecordObject(tm, "Disable legacy TimeMachine");
                    tm.enabled = false;
                    disabledCount++;
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = rigObj;

            Debug.Log($"[ThesisSetup] '{RigObjectName}' sahneye baglandi. Devre disi birakilan eski TimeMachine sayisi: {disabledCount}. Kaydetmek icin Ctrl+S yapin.");
        }

        [MenuItem("Tools/Bitirme Deneyi/2. Stratejiyi Sec - Baseline")]
        public static void SelectBaseline() => SetActiveVariant(AiStrategyVariant.Baseline);

        [MenuItem("Tools/Bitirme Deneyi/2. Stratejiyi Sec - Antigravity")]
        public static void SelectAntigravity() => SetActiveVariant(AiStrategyVariant.Antigravity);

        [MenuItem("Tools/Bitirme Deneyi/2. Stratejiyi Sec - Claude")]
        public static void SelectClaude() => SetActiveVariant(AiStrategyVariant.Claude);

        [MenuItem("Tools/Bitirme Deneyi/3. Yerel Telemetri Klasorunu Ac")]
        public static void OpenTelemetryFolder()
        {
            string dir = Path.Combine(Application.persistentDataPath, "ThesisTelemetry");
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }

        [MenuItem("Tools/Bitirme Deneyi/4. Editor Verilerini SQLite Veritabanina Aktar ve Raporla")]
        public static void ImportEditorTelemetryToSqlite()
        {
            string dir = Path.Combine(Application.persistentDataPath, "ThesisTelemetry");
            if (!Directory.Exists(dir) || Directory.GetFiles(dir, "*.jsonl").Length == 0)
            {
                EditorUtility.DisplayDialog(
                    "Bitirme Deneyi",
                    $"Henuz telemetri dosyasi bulunamadi:\n{dir}\nOnce Play modunda 'B' veya 'Space' ile bir test calistirin.",
                    "Tamam");
                return;
            }

            if (!File.Exists(DbToolProjectPath))
            {
                EditorUtility.DisplayDialog("Bitirme Deneyi", $"ThesisDbTool bulunamadi:\n{DbToolProjectPath}", "Tamam");
                return;
            }

            string importOutput = RunDotnetCommand($"run --project \"{DbToolProjectPath}\" -- import \"{dir}\"");
            string reportOutput = RunDotnetCommand($"run --project \"{DbToolProjectPath}\" -- report \"{ReportOutputDir}\"");

            Debug.Log($"[ThesisDB Import]\n{importOutput}\n[ThesisDB Report]\n{reportOutput}");
            EditorUtility.DisplayDialog(
                "SQLite Aktarimi Tamamlandi",
                $"Veriler SQLite veritabanina islendi ve CSV raporlari olusturuldu:\n{ReportOutputDir}\n\nDetayli tablo icin Console'a bakabilirsiniz.",
                "Tamam");
        }

        private static void SetActiveVariant(AiStrategyVariant variant)
        {
            var harness = UnityEngine.Object.FindFirstObjectByType<ExperimentHarnessController>();
            if (harness == null)
            {
                EditorUtility.DisplayDialog("Bitirme Deneyi", "Once '1. Sahneyi Deney Altyapisina Bagla' secenegini calistirin.", "Tamam");
                return;
            }

            if (variant == AiStrategyVariant.Claude)
            {
                MonoBehaviour claude = FindComponentByTypeName(harness.gameObject, "ClaudeTimeTransitionStrategy");
                if (claude == null)
                {
                    EditorUtility.DisplayDialog(
                        "Claude Stratejisi Eksik",
                        "Henuz 'ClaudeTimeTransitionStrategy.cs' projeye eklenmemis. Arkadasindan dosya geldiginde ThesisExperiment klasorune ekleyip tekrar dene.",
                        "Tamam");
                    return;
                }

                var hSo = new SerializedObject(harness);
                hSo.FindProperty("claudeStrategyComponent").objectReferenceValue = claude;
                hSo.ApplyModifiedPropertiesWithoutUndo();
            }

            var so = new SerializedObject(harness);
            so.FindProperty("activeVariant").enumValueIndex = (int)variant;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (Application.isPlaying)
            {
                harness.SelectVariant(variant);
            }
            else
            {
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            }

            Debug.Log($"[ThesisSetup] Aktif strateji '{variant}' olarak ayarlandi.");
        }

        private static TimeMachine SelectPrimaryTimeMachine(TimeMachine[] machines)
        {
            TimeMachine best = null;
            int bestScore = -1;

            foreach (TimeMachine tm in machines)
            {
                if (tm == null) continue;
                int score = 0;
                if (tm.zamanTusu != null) score += 10;
                if (tm.siyahEkranGecisi != null) score += 5;
                if (tm.skyboxGuncel != null) score += 3;
                if (tm.gunesGuncel != null) score += 2;
                if (tm.guncelDonemUcak != null) score += 1;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = tm;
                }
            }

            return best;
        }

        private static T GetOrAdd<T>(GameObject obj) where T : Component
        {
            T comp = obj.GetComponent<T>();
            return comp != null ? comp : obj.AddComponent<T>();
        }

        private static MonoBehaviour FindComponentByTypeName(GameObject obj, string typeName)
        {
            MonoBehaviour[] components = obj.GetComponents<MonoBehaviour>();
            foreach (MonoBehaviour c in components)
            {
                if (c != null && c.GetType().Name == typeName)
                {
                    return c;
                }
            }

            Type foundType = FindTypeByName(typeName);
            if (foundType != null && typeof(MonoBehaviour).IsAssignableFrom(foundType))
            {
                return Undo.AddComponent(obj, foundType) as MonoBehaviour;
            }

            return null;
        }

        private static Type FindTypeByName(string typeName)
        {
            Type direct = Type.GetType($"ThesisExperiment.{typeName}, Assembly-CSharp");
            if (direct != null) return direct;

            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = asm.GetTypes();
                }
                catch (System.Reflection.ReflectionTypeLoadException ex)
                {
                    types = ex.Types;
                }

                if (types == null) continue;
                foreach (var t in types)
                {
                    if (t != null && t.Name == typeName) return t;
                }
            }
            return null;
        }

        private static string RunDotnetCommand(string arguments)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using Process proc = Process.Start(psi);
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            return string.IsNullOrWhiteSpace(stderr) ? stdout : $"{stdout}\n[STDERR]\n{stderr}";
        }
    }
}
