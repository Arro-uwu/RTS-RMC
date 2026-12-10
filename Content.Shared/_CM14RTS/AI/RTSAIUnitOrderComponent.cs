using Content.Shared._CM14RTS.AI.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._CM14RTS.AI;

/// <summary>
/// Placed on a unit by <see cref="RTSAICommanderSystem"/> to carry the current
/// high-level order from the AI Commander.
/// The unit's own HTN / movement system reads this to modify its behaviour.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RTSAIUnitOrderComponent : Component
{
    /// <summary>The currently active order.</summary>
    [DataField, AutoNetworkedField]
    public RTSAIOrder CurrentOrder = RTSAIOrder.None;

    /// <summary>Target entity for AttackTarget / FormUp orders. Null for positional orders.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? TargetEntity;

    /// <summary>Target map position for Advance / Retreat / DefendPosition / Build / Overwatch.</summary>
    [DataField, AutoNetworkedField]
    public MapCoordinates TargetPosition;

    /// <summary>
    /// Priority of the current order (0–100).
    /// Higher priority orders override lower priority ones even mid-execution.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int Priority;

    /// <summary>When this order expires and the unit reverts to default HTN behaviour.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan ExpiresAt = TimeSpan.MaxValue;
}
