using System;

namespace ThesisExperiment
{
    /// <summary>
    /// Common contract that Baseline, Claude, and Antigravity time-transition designs must implement
    /// so all variants can be benchmarked under identical VR scene conditions.
    /// </summary>
    public interface ITimeTransitionStrategy
    {
        string StrategyName { get; }
        TimeEra CurrentEra { get; }
        bool IsTransitioning { get; }

        event Action<TransitionResult> OnTransitionStarted;
        event Action<TransitionResult> OnTransitionCompleted;

        void Initialize(TimeTransitionContext context);
        void ResetToInitialState();
        void TriggerTransition();
    }
}
