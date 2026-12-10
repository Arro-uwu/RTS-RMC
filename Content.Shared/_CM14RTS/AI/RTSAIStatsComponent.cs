using Robust.Shared.GameStates;

namespace Content.Shared._CM14RTS.AI;

/// <summary>
/// Aggregated per-round AI performance statistics for an
/// <see cref="RTSAICommanderComponent"/> entity.
/// Updated every AI cycle to give a snapshot of how the commander performed.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RTSAIStatsComponent : Component
{
    // ── Totals ────────────────────────────────────────────────────────────

    /// <summary>Total AI update cycles executed this round.</summary>
    [DataField, AutoNetworkedField]
    public int TotalCycles;

    /// <summary>Total orders issued to units across all cycles.</summary>
    [DataField, AutoNetworkedField]
    public int TotalOrdersIssued;

    /// <summary>Total strategy transitions this round.</summary>
    [DataField, AutoNetworkedField]
    public int TotalStrategyTransitions;

    // ── Time Spent Per Strategy ───────────────────────────────────────────

    /// <summary>
    /// Cumulative seconds spent in each strategy state.
    /// Key: <see cref="RTSAIStrategyState"/>, Value: seconds.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<RTSAIStrategyState, float> TimePerStrategy = new();

    /// <summary>When the current strategy started (for accumulation on next transition).</summary>
    [DataField]
    public TimeSpan CurrentStrategyStartedAt;

    // ── Peaks ─────────────────────────────────────────────────────────────

    /// <summary>Peak force ratio achieved this round.</summary>
    [DataField, AutoNetworkedField]
    public float PeakForceRatio;

    /// <summary>Peak threat score observed this round.</summary>
    [DataField, AutoNetworkedField]
    public float PeakThreatScore;

    /// <summary>Peak friendly unit count this round.</summary>
    [DataField, AutoNetworkedField]
    public int PeakFriendlyCount;

    /// <summary>Peak enemy count observed this round.</summary>
    [DataField, AutoNetworkedField]
    public int PeakEnemyCount;

    // ── Losses ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Previous cycle's friendly count — used to track unit losses between cycles.
    /// </summary>
    [DataField]
    public int PreviousFriendlyCount;

    /// <summary>Cumulative friendly units lost (killed) across all cycles.</summary>
    [DataField, AutoNetworkedField]
    public int TotalFriendlyLosses;
}
