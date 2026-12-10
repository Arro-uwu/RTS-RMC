using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._CM14RTS.AI;

/// <summary>
/// Placed on invisible marker entities spawned by the AI Commander to mark
/// areas of detected threat on the tactical map.
/// The Commander aggregates these into a threat heat-map used during the
/// Evaluation phase to decide strategy transitions.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RTSAIThreatZoneComponent : Component
{
    /// <summary>
    /// Threat intensity score in this zone [0..1].
    /// Raised by enemy presence, lowered by decay over time.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Score;

    /// <summary>
    /// Faction that considers this location threatening.
    /// ("marine" | "hive")
    /// </summary>
    [DataField, AutoNetworkedField]
    public string Faction = string.Empty;

    /// <summary>When this threat zone was last updated (for decay calculations).</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan LastUpdated;

    /// <summary>How many seconds before this zone's score decays to zero if no enemies remain.</summary>
    [DataField]
    public float DecaySeconds = 30f;
}
