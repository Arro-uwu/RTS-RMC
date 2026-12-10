using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.AI.Events;
using Content.Shared._CM14RTS.Observer;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._CM14RTS.AI;

/// <summary>
/// Order-dispatch helpers — partial of <see cref="RTSAICommanderSystem"/>.
/// Provides typed helpers for assigning <see cref="RTSAIUnitOrderComponent"/> to units
/// with cooldown enforcement and structured events.
/// </summary>
public sealed partial class RTSAICommanderSystem
{
    // ── Init ──────────────────────────────────────────────────────────────

    private void InitializeOrders()
    {
        // Nothing extra to subscribe — helpers are called by faction systems.
    }

    // ── Public Order API ──────────────────────────────────────────────────

    /// <summary>
    /// Assigns an order to a unit, replacing any existing order with lower priority.
    /// Fires <see cref="RTSAIOrderAssignedEvent"/> on the unit.
    /// </summary>
    public void SetUnitOrder(
        Entity<RTSAIUnitOrderComponent> unit,
        RTSAIOrder order,
        EntityUid? targetEntity,
        MapCoordinates targetPosition,
        int priority,
        TimeSpan expiresAt)
    {
        var comp = unit.Comp;

        // Never downgrade an active higher-priority order
        if (comp.CurrentOrder != RTSAIOrder.None &&
            comp.CurrentOrder != order &&
            comp.Priority > priority)
        {
            return;
        }

        var old = comp.CurrentOrder;
        comp.CurrentOrder = order;
        comp.TargetEntity = targetEntity;
        comp.TargetPosition = targetPosition;
        comp.Priority = priority;
        comp.ExpiresAt = expiresAt;
        Dirty(unit);

        var ev = new RTSAIOrderAssignedEvent(old, order, targetEntity, targetPosition);
        RaiseLocalEvent(unit, ref ev);
    }

    /// <summary>
    /// Issues an AttackTarget order to <paramref name="unit"/> if not on cooldown.
    /// </summary>
    public bool TryOrderAttack(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        EntityUid target,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.AttackTarget,
            target,
            default,
            priority,
            now + TimeSpan.FromSeconds(commander.Comp.OrderCooldownSeconds * 3));

        SetCooldown(commander, unit, now);
        return true;
    }

    /// <summary>
    /// Issues an Advance order (move to map position) to <paramref name="unit"/>.
    /// </summary>
    public bool TryOrderAdvance(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        MapCoordinates targetPos,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.Advance,
            null,
            targetPos,
            priority,
            now + TimeSpan.FromSeconds(20));

        SetCooldown(commander, unit, now);
        return true;
    }

    /// <summary>
    /// Issues a DefendPosition order to <paramref name="unit"/>.
    /// </summary>
    public bool TryOrderDefend(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        MapCoordinates position,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.DefendPosition,
            null,
            position,
            priority,
            now + TimeSpan.FromSeconds(30));

        SetCooldown(commander, unit, now);
        return true;
    }

    /// <summary>
    /// Issues a Retreat order to <paramref name="unit"/>.
    /// </summary>
    public bool TryOrderRetreat(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        MapCoordinates rallyPoint,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.Retreat,
            null,
            rallyPoint,
            priority,
            now + TimeSpan.FromSeconds(25));

        SetCooldown(commander, unit, now);
        return true;
    }

    /// <summary>
    /// Issues a Build order to a builder unit (Hivelord / Engineer).
    /// </summary>
    public bool TryOrderBuild(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        MapCoordinates buildPosition,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.Build,
            null,
            buildPosition,
            priority,
            now + TimeSpan.FromSeconds(60));

        SetCooldown(commander, unit, now);
        return true;
    }

    /// <summary>
    /// Issues a Resupply order to a unit (go fetch ammo / plasma).
    /// </summary>
    public bool TryOrderResupply(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        EntityUid? supplyEntity,
        MapCoordinates supplyPos,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.Resupply,
            supplyEntity,
            supplyPos,
            priority,
            now + TimeSpan.FromSeconds(45));

        SetCooldown(commander, unit, now);
        return true;
    }

    /// <summary>
    /// Issues a FormUp order — unit converges on a leader position.
    /// </summary>
    public bool TryOrderFormUp(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        EntityUid leader,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.FormUp,
            leader,
            default,
            priority,
            now + TimeSpan.FromSeconds(20));

        SetCooldown(commander, unit, now);
        return true;
    }

    /// <summary>
    /// Issues an Overwatch order — unit takes a defensive firing position.
    /// </summary>
    public bool TryOrderOverwatch(
        Entity<RTSAICommanderComponent> commander,
        EntityUid unit,
        MapCoordinates position,
        int priority,
        TimeSpan now)
    {
        if (IsOnCooldown(commander, unit, now))
            return false;

        var order = EnsureComp<RTSAIUnitOrderComponent>(unit);
        SetUnitOrder(
            (unit, order),
            RTSAIOrder.Overwatch,
            null,
            position,
            priority,
            now + TimeSpan.FromSeconds(40));

        SetCooldown(commander, unit, now);
        return true;
    }

    // ── Cooldown Helpers ──────────────────────────────────────────────────

    private bool IsOnCooldown(Entity<RTSAICommanderComponent> commander, EntityUid unit, TimeSpan now)
    {
        if (commander.Comp.UnitOrderCooldowns.TryGetValue(unit, out var until))
            return now < until;
        return false;
    }

    private void SetCooldown(Entity<RTSAICommanderComponent> commander, EntityUid unit, TimeSpan now)
    {
        commander.Comp.UnitOrderCooldowns[unit] =
            now + TimeSpan.FromSeconds(commander.Comp.OrderCooldownSeconds);
    }

    // ── Expiry Tick ───────────────────────────────────────────────────────

    /// <summary>Called from Update to expire stale orders.</summary>
    private void TickOrderExpiry(TimeSpan now)
    {
        var query = EntityQueryEnumerator<RTSAIUnitOrderComponent>();
        while (query.MoveNext(out var uid, out var order))
        {
            if (order.CurrentOrder == RTSAIOrder.None)
                continue;
            if (now < order.ExpiresAt)
                continue;

            // Order expired — revert to None so HTN resumes default behaviour
            SetUnitOrder(
                (uid, order),
                RTSAIOrder.None,
                null,
                default,
                0,
                TimeSpan.MaxValue);
        }
    }
}
