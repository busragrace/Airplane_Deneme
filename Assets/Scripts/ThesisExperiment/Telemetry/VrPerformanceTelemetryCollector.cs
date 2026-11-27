using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;

namespace ThesisExperiment.Telemetry
{
    /// <summary>
    /// Captures Quest VR startup latency, frame times, FPS, draw calls, memory/GC usage,
    /// and transition spikes into offline-first JSONL logs with optional HTTP sync to the PC SQLite server.
    /// </summary>
    public class VrPerformanceTelemetryCollector : MonoBehaviour
    {
        private static readonly Stopwatch AppStartupStopwatch = new Stopwatch();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void OnBeforeSceneLoad()
        {
            if (!AppStartupStopwatch.IsRunning)
            {
                AppStartupStopwatch.Restart();
            }
        }

        [Header("Baglantilar")]
        [SerializeField] private ExperimentHarnessController harnessController;

        [Header("Ornekleme Ayarlari")]
        [SerializeField] private float sampleIntervalSeconds = 0.25f;
        [SerializeField] private int targetRefreshRateHz = 72;
        [SerializeField] private string experimentNotes = "Meta Quest Standalone Run";

        [Header("Opsiyonel Canli PC SQLite Sunucusu")]
        [SerializeField] private bool enableHttpStreaming = false;
        [SerializeField] private string serverIngestUrl = "http://192.168.1.100:5080/api/telemetry";

        private TelemetryLogWriter _writer;
        private string _sessionId;
        private float _sessionStartRealtime;
        private float _nextSampleTime;
        private int _sampleCount;
        private int _transitionCount;
        private int _lastGen0Count;

        // Window accumulators
        private int _framesInWindow;
        private float _frameTimeSumMs;
        private float _worstFrameTimeMs;

        // Active transition tracking
        private bool _trackingTransition;
        private float _transitionPeakFrameTimeMs;
        private float _transitionMinFps;
        private float _transitionMemBeforeMb;

        // ProfilerRecorders (low-overhead native Unity counters)
        private ProfilerRecorder _mainThreadTimeRecorder;
        private ProfilerRecorder _drawCallsRecorder;
        private ProfilerRecorder _setPassCallsRecorder;
        private ProfilerRecorder _trianglesRecorder;
        private ProfilerRecorder _gcUsedMemoryRecorder;
        private ProfilerRecorder _systemUsedMemoryRecorder;

        public string SessionId => _sessionId;
        public string LogFilePath => _writer?.FilePath;
        public float LatestFps { get; private set; }
        public float LatestFrameTimeMs { get; private set; }

        private void Awake()
        {
            _sessionId = $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
            string telemetryDir = Path.Combine(Application.persistentDataPath, "ThesisTelemetry");
            _writer = new TelemetryLogWriter(telemetryDir, _sessionId);

            _mainThreadTimeRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _setPassCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _gcUsedMemoryRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Used Memory");
            _systemUsedMemoryRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory");
        }

        private void OnEnable()
        {
            if (harnessController != null)
            {
                harnessController.OnTransitionStarted += HandleTransitionStarted;
                harnessController.OnTransitionCompleted += HandleTransitionCompleted;
            }
        }

        private void OnDisable()
        {
            if (harnessController != null)
            {
                harnessController.OnTransitionStarted -= HandleTransitionStarted;
                harnessController.OnTransitionCompleted -= HandleTransitionCompleted;
            }
        }

        private IEnumerator Start()
        {
            // Wait for the first rendered frame so startupTimeMs captures true VR ready latency.
            yield return new WaitForEndOfFrame();

            if (AppStartupStopwatch.IsRunning)
            {
                AppStartupStopwatch.Stop();
            }

            double startupMs = AppStartupStopwatch.Elapsed.TotalMilliseconds;
            _sessionStartRealtime = Time.realtimeSinceStartup;
            _nextSampleTime = _sessionStartRealtime + sampleIntervalSeconds;
            _lastGen0Count = GC.CollectionCount(0);

            string strategyName = harnessController != null
                ? harnessController.ActiveVariant.ToString()
                : "Unknown";

            var startPayload = new SessionStartPayload
            {
                sessionId = _sessionId,
                strategyName = strategyName,
                deviceModel = SystemInfo.deviceModel,
                deviceName = SystemInfo.deviceName,
                graphicsDeviceName = SystemInfo.graphicsDeviceName,
                operatingSystem = SystemInfo.operatingSystem,
                unityVersion = Application.unityVersion,
                appVersion = Application.version,
                startupTimeMs = startupMs,
                targetRefreshRateHz = targetRefreshRateHz,
                startedAtUtc = DateTime.UtcNow.ToString("o"),
                notes = experimentNotes
            };

            EmitRecord(JsonUtility.ToJson(startPayload));
            Debug.Log($"[ThesisTelemetry] Oturum basladi: {_sessionId} | Strateji: {strategyName} | Startup: {startupMs:F1} ms | Kayit: {_writer.FilePath}");
        }

        private void Update()
        {
            float dtMs = Time.unscaledDeltaTime * 1000f;
            _framesInWindow++;
            _frameTimeSumMs += dtMs;
            if (dtMs > _worstFrameTimeMs) _worstFrameTimeMs = dtMs;

            if (_trackingTransition)
            {
                if (dtMs > _transitionPeakFrameTimeMs) _transitionPeakFrameTimeMs = dtMs;
                float instFps = dtMs > 0.001f ? 1000f / dtMs : 0f;
                if (instFps < _transitionMinFps) _transitionMinFps = instFps;
            }

            if (Time.realtimeSinceStartup >= _nextSampleTime)
            {
                FlushSampleWindow();
                _nextSampleTime = Time.realtimeSinceStartup + sampleIntervalSeconds;
            }
        }

        private void FlushSampleWindow()
        {
            if (_framesInWindow <= 0) return;

            float avgFrameMs = _frameTimeSumMs / _framesInWindow;
            float avgFps = avgFrameMs > 0.001f ? 1000f / avgFrameMs : 0f;

            LatestFps = avgFps;
            LatestFrameTimeMs = _worstFrameTimeMs;

            int currentGen0 = GC.CollectionCount(0);
            int gen0Delta = currentGen0 - _lastGen0Count;
            _lastGen0Count = currentGen0;

            float mainThreadMs = GetRecorderAverageMs(_mainThreadTimeRecorder);
            long drawCalls = _drawCallsRecorder.Valid ? _drawCallsRecorder.LastValue : 0;
            long setPassCalls = _setPassCallsRecorder.Valid ? _setPassCallsRecorder.LastValue : 0;
            float trianglesK = _trianglesRecorder.Valid ? _trianglesRecorder.LastValue / 1000f : 0f;
            float totalAllocMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
            float gcUsedMb = _gcUsedMemoryRecorder.Valid ? _gcUsedMemoryRecorder.LastValue / (1024f * 1024f) : 0f;
            float systemUsedMb = _systemUsedMemoryRecorder.Valid ? _systemUsedMemoryRecorder.LastValue / (1024f * 1024f) : 0f;

            var sample = new FrameSamplePayload
            {
                sessionId = _sessionId,
                elapsedSec = Math.Round(Time.realtimeSinceStartup - _sessionStartRealtime, 3),
                fps = (float)Math.Round(avgFps, 2),
                frameTimeMs = (float)Math.Round(_worstFrameTimeMs, 3),
                mainThreadMs = (float)Math.Round(mainThreadMs, 3),
                drawCalls = drawCalls,
                setPassCalls = setPassCalls,
                trianglesK = (float)Math.Round(trianglesK, 2),
                totalAllocatedMb = (float)Math.Round(totalAllocMb, 2),
                gcUsedMb = (float)Math.Round(gcUsedMb, 2),
                systemUsedMb = (float)Math.Round(systemUsedMb, 2),
                gcGen0Delta = gen0Delta,
                isDuringTransition = _trackingTransition
            };

            _sampleCount++;
            EmitRecord(JsonUtility.ToJson(sample));

            _framesInWindow = 0;
            _frameTimeSumMs = 0f;
            _worstFrameTimeMs = 0f;
        }

        private void HandleTransitionStarted(TransitionResult result)
        {
            _trackingTransition = true;
            _transitionPeakFrameTimeMs = 0f;
            _transitionMinFps = float.MaxValue;
            _transitionMemBeforeMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
        }

        private void HandleTransitionCompleted(TransitionResult result)
        {
            _trackingTransition = false;
            _transitionCount++;
            float memAfterMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
            float minFps = _transitionMinFps == float.MaxValue ? 0f : _transitionMinFps;

            var evt = new TransitionEventPayload
            {
                sessionId = _sessionId,
                strategyName = result.StrategyName,
                fromEra = result.FromEra.ToString(),
                toEra = result.ToEra.ToString(),
                durationMs = Math.Round(result.DurationMs, 2),
                peakFrameTimeMs = (float)Math.Round(_transitionPeakFrameTimeMs, 3),
                minFpsDuringTransition = (float)Math.Round(minFps, 2),
                memoryBeforeMb = (float)Math.Round(_transitionMemBeforeMb, 2),
                memoryAfterMb = (float)Math.Round(memAfterMb, 2),
                timestampUtc = result.TimestampUtc.ToString("o")
            };

            EmitRecord(JsonUtility.ToJson(evt));
        }

        private void EmitRecord(string jsonLine)
        {
            _writer?.EnqueueLine(jsonLine);

            if (enableHttpStreaming && !string.IsNullOrEmpty(serverIngestUrl))
            {
                StartCoroutine(PostJsonCoroutine(jsonLine));
            }
        }

        private IEnumerator PostJsonCoroutine(string jsonLine)
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonLine);
            using var request = new UnityWebRequest(serverIngestUrl, "POST");
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = 5;
            yield return request.SendWebRequest();
        }

        private static float GetRecorderAverageMs(ProfilerRecorder recorder)
        {
            if (!recorder.Valid || recorder.Count == 0) return 0f;

            double sumNs = 0;
            int count = recorder.Count;
            for (int i = 0; i < count; i++)
            {
                sumNs += recorder.GetSample(i).Value;
            }
            return (float)(sumNs / count * 1e-6);
        }

        private void OnDestroy()
        {
            FlushSampleWindow();

            var endPayload = new SessionEndPayload
            {
                sessionId = _sessionId,
                endedAtUtc = DateTime.UtcNow.ToString("o"),
                totalSamples = _sampleCount,
                totalTransitions = _transitionCount
            };
            _writer?.EnqueueLine(JsonUtility.ToJson(endPayload));
            _writer?.Dispose();

            _mainThreadTimeRecorder.Dispose();
            _drawCallsRecorder.Dispose();
            _setPassCallsRecorder.Dispose();
            _trianglesRecorder.Dispose();
            _gcUsedMemoryRecorder.Dispose();
            _systemUsedMemoryRecorder.Dispose();
        }
    }
}
