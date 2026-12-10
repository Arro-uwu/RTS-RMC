namespace Content.Shared._CM14RTS.AI;

/// <summary>
/// The current macro-level strategy the AI Commander is executing.
/// Transitions are driven by force ratio, threat score, and resource levels.
/// </summary>
public enum RTSAIStrategyState
{
    /// <summary>No threats detected. Expand weeds, build structures, regenerate plasma.</summary>
    Idle,

    /// <summary>Threats nearby. Hold ground, reinforce choke points, conserve resources.</summary>
    Defend,

    /// <summary>Slight advantage. Send scouts, probe enemy lines, harass without committing.</summary>
    Probe,

    /// <summary>Clear advantage. Coordinated push on identified weak points.</summary>
    Attack,

    /// <summary>Critical situation (low numbers or Queen/Commander injured). Desperate all-out assault.</summary>
    AllIn,
}
