using Content.Shared._CM14RTS.AI.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._CM14RTS.AI;

/// <summary>
/// The "brain" component attached to an invisible AI Commander entity.
/// One is spawned per faction (Xeno Hive / Marine Command) at round start.
/// The <see cref="RTSAICommanderSystem"/> drives updates.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RTSAICommanderComponent : Component
{
    // ── Identity ──────────────────────────────────────────────────────────

    /// <summary>Faction this commander controls. Matches RTSFactionHelper values ("marine" | "hive").</summary>
    [DataField(required: true), AutoNetworkedField]
    public string Faction = string.Empty;

    // ── Strategy ──────────────────────────────────────────────────────────

    /// <summary>Current high-level strategy.</summary>
    [DataField, AutoNetworkedField]
    public RTSAIStrategyState Strategy = RTSAIStrategyState.Idle;

    /// <summary>Previous strategy (used for transition logic).</summary>
    [DataField, AutoNetworkedField]
    public RTSAIStrategyState PreviousStrategy = RTSAIStrategyState.Idle;

    // ── Update Timing ─────────────────────────────────────────────────────

    /// <summary>How many seconds between full AI update cycles.</summary>
    [DataField]
    public float UpdateIntervalSeconds = 3f;

    /// <summary>When the next update cycle is scheduled.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField]
    public TimeSpan NextUpdateAt;

    // ── Tactical State ────────────────────────────────────────────────────

    /// <summary>Cached count of living friendly units from the last Sensing phase.</summary>
    [DataField, AutoNetworkedField]
    public int FriendlyCount;

    /// <summary>Cached count of living enemy units from the last Sensing phase.</summary>
    [DataField, AutoNetworkedField]
    public int EnemyCount;

    /// <summary>
    /// Ratio of friendly to enemy forces (friendly / enemy).
    /// Values &gt; 1 mean we have more units; &lt; 1 means we are outnumbered.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float ForceRatio = 1f;

    /// <summary>
    /// Combined threat score across all ThreatZones associated with our faction [0..1].
    /// </summary>
    [DataField, AutoNetworkedField]
    public float GlobalThreatScore;

    /// <summary>
    /// Position of the highest-threat zone on the map.
    /// Used as the focus point for Attack orders.
    /// </summary>
    [DataField, AutoNetworkedField]
    public MapCoordinates ThreatEpicentre;

    // ── Resource State (Xeno) ─────────────────────────────────────────────

    /// <summary>
    /// Fraction of total hive plasma available [0..1].
    /// 0 = completely empty; 1 = all units at full plasma.
    /// Only meaningful when Faction == "hive".
    /// </summary>
    [DataField, AutoNetworkedField]
    public float PlasmaFraction;

    /// <summary>
    /// Fraction of tiles in combat zones covered by weed [0..1].
    /// Only meaningful when Faction == "hive".
    /// </summary>
    [DataField, AutoNetworkedField]
    public float WeedCoverage;

    // ── Resource State (Marine) ───────────────────────────────────────────

    /// <summary>
    /// Fraction of marines that are critically low on ammo [0..1].
    /// Only meaningful when Faction == "marine".
    /// </summary>
    [DataField, AutoNetworkedField]
    public float LowAmmoFraction;

    // ── Order Cooldowns ───────────────────────────────────────────────────

    /// <summary>Minimum seconds between issuing the same order type to the same unit.</summary>
    [DataField]
    public float OrderCooldownSeconds = 10f;

    /// <summary>Tracks when each unit last received an order (unit EntityUid → TimeSpan).</summary>
    [DataField]
    public Dictionary<EntityUid, TimeSpan> UnitOrderCooldowns = new();

    // ── Strategy Thresholds ───────────────────────────────────────────────

    /// <summary>ForceRatio above which we consider attacking.</summary>
    [DataField]
    public float AttackForceRatioThreshold = 1.3f;

    /// <summary>ForceRatio below which we fall back to Defend.</summary>
    [DataField]
    public float DefendForceRatioThreshold = 0.8f;

    /// <summary>GlobalThreatScore above which a ThreatSurge event fires.</summary>
    [DataField]
    public float ThreatSurgeThreshold = 0.7f;

    /// <summary>PlasmaFraction below which Xeno Commander prioritises plasma regen.</summary>
    [DataField]
    public float LowPlasmaThreshold = 0.3f;

    /// <summary>WeedCoverage below which Hivelords are ordered to build weed nodes.</summary>
    [DataField]
    public float LowWeedCoverageThreshold = 0.4f;

    /// <summary>LowAmmoFraction above which marines are ordered to resupply before attacking.</summary>
    [DataField]
    public float MarineResupplyThreshold = 0.4f;

    // ── AllIn trigger ─────────────────────────────────────────────────────

    /// <summary>
    /// Fraction of starting friendly count below which the AI enters AllIn panic mode.
    /// </summary>
    [DataField]
    public float AllInThreshold = 0.2f;

    /// <summary>Friendly count recorded at the moment the round started (set on MapInit).</summary>
    [DataField, AutoNetworkedField]
    public int StartingFriendlyCount;
}
