using Robust.Shared.Map;

namespace Content.Shared._CM14RTS.AI.Events;

/// <summary>
/// Raised on the AI Commander entity whenever the active strategy changes.
/// </summary>
[ByRefEvent]
public record struct RTSAIStrategyChangedEvent(RTSAIStrategyState OldStrategy, RTSAIStrategyState NewStrategy);

/// <summary>
/// Raised on an AI unit entity when the Commander assigns it a new order.
/// Systems that handle specific orders (Xeno/Marine) subscribe to this.
/// </summary>
[ByRefEvent]
public record struct RTSAIOrderAssignedEvent(RTSAIOrder OldOrder, RTSAIOrder NewOrder, EntityUid? TargetEntity, MapCoordinates TargetPosition);

/// <summary>
/// Raised (broadcast) when the AI Commander detects a significant threat surge
/// above the configured threshold on the tactical map.
/// </summary>
public sealed class RTSAIThreatSurgeEvent : EntityEventArgs
{
    public EntityUid Commander;
    public MapCoordinates ThreatEpicentre;
    public float ThreatScore;

    public RTSAIThreatSurgeEvent(EntityUid commander, MapCoordinates epicentre, float score)
    {
        Commander = commander;
        ThreatEpicentre = epicentre;
        ThreatScore = score;
    }
}
