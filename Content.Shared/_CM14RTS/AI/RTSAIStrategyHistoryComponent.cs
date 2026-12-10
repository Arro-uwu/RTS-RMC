using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._CM14RTS.AI;

/// <summary>
/// Attached to an <see cref="RTSAICommanderComponent"/> entity to record
/// a rolling history of strategy transitions for post-round analysis
/// and in-round debugging.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RTSAIStrategyHistoryComponent : Component
{
    /// <summary>Maximum entries retained before oldest entries are discarded.</summary>
    [DataField]
    public int MaxEntries = 100;

    /// <summary>Chronologically ordered list of strategy transitions.</summary>
    [DataField, AutoNetworkedField]
    public List<RTSAIStrategyEntry> Entries = new();
}

/// <summary>
/// A single strategy transition record.
/// </summary>
[DataRecord]
public record struct RTSAIStrategyEntry(
    /// <summary>Game time when the transition occurred.</summary>
    TimeSpan Timestamp,
    /// <summary>Strategy the commander was in before the transition.</summary>
    RTSAIStrategyState OldStrategy,
    /// <summary>Strategy the commander transitioned to.</summary>
    RTSAIStrategyState NewStrategy,
    /// <summary>Force ratio at the time of transition.</summary>
    float ForceRatio,
    /// <summary>Global threat score at the time of transition.</summary>
    float ThreatScore,
    /// <summary>Number of friendly units at the time of transition.</summary>
    int FriendlyCount,
    /// <summary>Number of enemy units at the time of transition.</summary>
    int EnemyCount,
    /// <summary>Location of the highest-threat zone when this transition happened.</summary>
    MapCoordinates ThreatEpicentre
);
