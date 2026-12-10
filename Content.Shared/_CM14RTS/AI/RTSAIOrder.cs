using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._CM14RTS.AI;

/// <summary>
/// The current order assigned to a unit by the RTS AI Commander.
/// </summary>
public enum RTSAIOrder
{
    /// <summary>No active order — unit behaves according to its default HTN.</summary>
    None,

    /// <summary>Attack a specific target entity.</summary>
    AttackTarget,

    /// <summary>Hold position within a radius, engage only approaching enemies.</summary>
    DefendPosition,

    /// <summary>Move to target coordinates.</summary>
    Advance,

    /// <summary>Fall back to rally point coordinates.</summary>
    Retreat,

    /// <summary>
    /// Build something at target position (Hivelord: weed node, resin structure;
    /// Engineer: sentry, barricade).
    /// </summary>
    Build,

    /// <summary>Go to nearest resupply point (ammo box, plasma tree, etc.).</summary>
    Resupply,

    /// <summary>
    /// Use a specific ability next opportunity (Xeno: leap, acid spit, pheromone burst;
    /// Marine: grenade, stim, suppressive fire).
    /// </summary>
    UseAbility,

    /// <summary>Converge on Squad Leader / Queen position.</summary>
    FormUp,

    /// <summary>Establish overwatch — take cover and engage at range.</summary>
    Overwatch,
}
