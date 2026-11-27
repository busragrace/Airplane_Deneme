using System;

namespace ThesisExperiment.Telemetry
{
    [Serializable]
    public class SessionStartPayload
    {
        public string recordType = "session_start";
        public string sessionId;
        public string strategyName;
        public string deviceModel;
        public string deviceName;
        public string graphicsDeviceName;
        public string operatingSystem;
        public string unityVersion;
        public string appVersion;
        public double startupTimeMs;
        public int targetRefreshRateHz;
        public string startedAtUtc;
        public string notes;
    }

    [Serializable]
    public class FrameSamplePayload
    {
        public string recordType = "frame_sample";
        public string sessionId;
        public double elapsedSec;
        public float fps;
        public float frameTimeMs;
        public float mainThreadMs;
        public long drawCalls;
        public long setPassCalls;
        public float trianglesK;
        public float totalAllocatedMb;
        public float gcUsedMb;
        public float systemUsedMb;
        public int gcGen0Delta;
        public bool isDuringTransition;
    }

    [Serializable]
    public class TransitionEventPayload
    {
        public string recordType = "transition_event";
        public string sessionId;
        public string strategyName;
        public string fromEra;
        public string toEra;
        public double durationMs;
        public float peakFrameTimeMs;
        public float minFpsDuringTransition;
        public float memoryBeforeMb;
        public float memoryAfterMb;
        public string timestampUtc;
    }

    [Serializable]
    public class SessionEndPayload
    {
        public string recordType = "session_end";
        public string sessionId;
        public string endedAtUtc;
        public int totalSamples;
        public int totalTransitions;
    }
}
