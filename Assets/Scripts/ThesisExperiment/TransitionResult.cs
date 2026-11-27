using System;

namespace ThesisExperiment
{
    /// <summary>
    /// Captures the measurable outcome of a single Present/Past transition execution.
    /// Consumed by the telemetry/database layer in Step 2.
    /// </summary>
    [Serializable]
    public readonly struct TransitionResult
    {
        public string StrategyName { get; }
        public TimeEra FromEra { get; }
        public TimeEra ToEra { get; }
        public double DurationMs { get; }
        public DateTime TimestampUtc { get; }
        public bool Succeeded { get; }

        public TransitionResult(
            string strategyName,
            TimeEra fromEra,
            TimeEra toEra,
            double durationMs,
            DateTime timestampUtc,
            bool succeeded)
        {
            StrategyName = strategyName;
            FromEra = fromEra;
            ToEra = toEra;
            DurationMs = durationMs;
            TimestampUtc = timestampUtc;
            Succeeded = succeeded;
        }
    }
}
