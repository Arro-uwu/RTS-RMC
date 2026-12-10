using Content.Server.NPC.Systems;
using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.AI.Events;
using Content.Shared._CM14RTS.Observer;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._CM14RTS.AI;

/// <summary>
/// The top-level AI Commander system for the RTS gamemode.
/// Runs a periodic sense → evaluate → plan → order pipeline for each active
/// <see cref="RTSAICommanderComponent"/>, producing <see cref="RTSAIUnitOrderComponent"/>
/// updates on individual NPC units.
///
/// Faction-specific logic is handled in:
///   <see cref="RTSAIXenoCommanderSystem"/> — Xeno Hive (plasma, weeds, abilities)
///   <see cref="RTSAIMarineCommanderSystem"/> — Marine Command (ammo, squads, sentries)
/// </summary>
public sealed partial class RTSAICommanderSystem : EntitySystem
{
    // ── Dependencies ──────────────────────────────────────────────────────

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly TransformSystem _transform = default!;
    [Dependency] private readonly NPCSystem _npc = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;

    // ── Queries ───────────────────────────────────────────────────────────

    private EntityQuery<RTSAICommanderComponent> _commanderQuery;
    private EntityQuery<RTSAIUnitOrderComponent> _unitOrderQuery;
    private EntityQuery<RTSControllableComponent> _controllableQuery;
    private EntityQuery<TransformComponent> _xformQuery;

    // ── Initialize ────────────────────────────────────────────────────────

    public override void Initialize()
    {
        base.Initialize();

        _commanderQuery = GetEntityQuery<RTSAICommanderComponent>();
        _unitOrderQuery = GetEntityQuery<RTSAIUnitOrderComponent>();
        _controllableQuery = GetEntityQuery<RTSControllableComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<RTSAICommanderComponent, MapInitEvent>(OnCommanderMapInit);
        SubscribeLocalEvent<RTSAIUnitOrderComponent, ComponentStartup>(OnUnitOrderStartup);

        InitializeSensing();
        InitializeOrders();
    }

    // ── MapInit ───────────────────────────────────────────────────────────

    private void OnCommanderMapInit(Entity<RTSAICommanderComponent> ent, ref MapInitEvent args)
    {
        // Schedule first update immediately
        ent.Comp.NextUpdateAt = _timing.CurTime;

        // Bootstrap: count friendly units at round start for AllIn threshold
        ent.Comp.StartingFriendlyCount = CountFriendlyUnits(ent.Comp.Faction);
        if (ent.Comp.StartingFriendlyCount == 0)
            ent.Comp.StartingFriendlyCount = 1; // prevent div-by-zero
    }

    private void OnUnitOrderStartup(Entity<RTSAIUnitOrderComponent> ent, ref ComponentStartup args)
    {
        // Nothing on startup — orders are set externally via SetUnitOrder()
    }

    // ── Update Loop ───────────────────────────────────────────────────────

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        // Expire stale unit orders every frame (cheap — only checks TimeSpan comparison)
        TickOrderExpiry(now);

        var query = EntityQueryEnumerator<RTSAICommanderComponent>();
        while (query.MoveNext(out var uid, out var cmd))
        {
            if (now < cmd.NextUpdateAt)
                continue;

            cmd.NextUpdateAt = now + TimeSpan.FromSeconds(cmd.UpdateIntervalSeconds);

            RunCycle((uid, cmd), now);
        }
    }

    // ── Main Pipeline ─────────────────────────────────────────────────────

    private void RunCycle(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        // 1. SENSE — gather world state
        SensePhase(commander, now);

        // 2. EVALUATE — choose strategy
        EvaluatePhase(commander, now);

        // 3. PLAN + ORDER — dispatch unit orders (faction-specific via events)
        PlanAndOrderPhase(commander, now);

        Dirty(commander);
    }

    // ── Evaluation Phase ──────────────────────────────────────────────────

    private void EvaluatePhase(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var old = cmd.Strategy;

        cmd.ForceRatio = cmd.EnemyCount > 0
            ? (float)cmd.FriendlyCount / cmd.EnemyCount
            : cmd.FriendlyCount > 0 ? 999f : 1f;

        // AllIn: triggered when we have lost most of our units
        var friendlyFraction = cmd.StartingFriendlyCount > 0
            ? (float)cmd.FriendlyCount / cmd.StartingFriendlyCount
            : 1f;

        RTSAIStrategyState next;

        if (friendlyFraction <= cmd.AllInThreshold)
        {
            next = RTSAIStrategyState.AllIn;
        }
        else if (cmd.GlobalThreatScore >= 0.5f && cmd.ForceRatio < cmd.DefendForceRatioThreshold)
        {
            next = RTSAIStrategyState.Defend;
        }
        else if (cmd.ForceRatio >= cmd.AttackForceRatioThreshold && cmd.GlobalThreatScore < 0.6f)
        {
            next = RTSAIStrategyState.Attack;
        }
        else if (cmd.ForceRatio >= 1.1f && cmd.GlobalThreatScore < 0.4f)
        {
            next = RTSAIStrategyState.Probe;
        }
        else if (cmd.GlobalThreatScore >= 0.5f)
        {
            next = RTSAIStrategyState.Defend;
        }
        else
        {
            next = RTSAIStrategyState.Idle;
        }

        if (next != old)
        {
            cmd.PreviousStrategy = old;
            cmd.Strategy = next;
            Log.Debug("AI Commander [{Faction}] strategy {Old} → {New} | ratio={Ratio:F2} threat={Threat:F2}",
                cmd.Faction, old, next, cmd.ForceRatio, cmd.GlobalThreatScore);

            var ev = new RTSAIStrategyChangedEvent(old, next);
            RaiseLocalEvent(commander, ref ev);

            // Fire threat surge if threshold crossed
            if (cmd.GlobalThreatScore >= cmd.ThreatSurgeThreshold)
            {
                var surge = new RTSAIThreatSurgeEvent(commander, cmd.ThreatEpicentre, cmd.GlobalThreatScore);
                RaiseLocalEvent(surge);
            }
        }
    }

    // ── Plan & Order Phase ────────────────────────────────────────────────

    private void PlanAndOrderPhase(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        // Cleanup expired cooldowns
        CleanupOrderCooldowns(commander, now);

        // Actual order generation is done in faction-specific partial files:
        //   RTSAIXenoCommanderSystem.cs    (subscribes RTSAIStrategyChangedEvent for xeno faction)
        //   RTSAIMarineCommanderSystem.cs  (subscribes RTSAIStrategyChangedEvent for marine faction)
        // But we also issue universal orders here based on the current strategy.

        DispatchUniversalOrders(commander, now);
    }

    private void DispatchUniversalOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;

        switch (cmd.Strategy)
        {
            case RTSAIStrategyState.Idle:
                // Units revert to default HTN — clear any leftover orders
                ClearAllUnitOrders(cmd.Faction, now);
                break;

            case RTSAIStrategyState.AllIn:
                // Every unit attacks the threat epicentre
                OrderAllUnitsAttackPosition(cmd.Faction, cmd.ThreatEpicentre, priority: 90, now);
                break;
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    /// <summary>Returns how many living friendly units exist for a given faction.</summary>
    private int CountFriendlyUnits(string faction)
    {
        var count = 0;
        var query = EntityQueryEnumerator<RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var ctrl))
        {
            if (!RTSFactionHelper.AreFactionsCompatible(faction, ctrl.Faction))
                continue;
            if (_mobState.IsDead(uid))
                continue;
            count++;
        }
        return count;
    }

    private void ClearAllUnitOrders(string faction, TimeSpan now)
    {
        var query = EntityQueryEnumerator<RTSAIUnitOrderComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var order, out var ctrl))
        {
            if (!RTSFactionHelper.AreFactionsCompatible(faction, ctrl.Faction))
                continue;
            if (order.CurrentOrder == RTSAIOrder.None)
                continue;
            SetUnitOrder((uid, order), RTSAIOrder.None, null, default, 0, TimeSpan.MaxValue);
        }
    }

    private void OrderAllUnitsAttackPosition(string faction, MapCoordinates target, int priority, TimeSpan now)
    {
        var query = EntityQueryEnumerator<RTSAIUnitOrderComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var order, out var ctrl))
        {
            if (!RTSFactionHelper.AreFactionsCompatible(faction, ctrl.Faction))
                continue;
            if (_mobState.IsDead(uid))
                continue;

            SetUnitOrder((uid, order), RTSAIOrder.Advance, null, target, priority,
                now + TimeSpan.FromSeconds(30));
        }
    }

    private void CleanupOrderCooldowns(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var expired = new List<EntityUid>();
        foreach (var (uid, until) in commander.Comp.UnitOrderCooldowns)
        {
            if (now >= until)
                expired.Add(uid);
        }
        foreach (var uid in expired)
            commander.Comp.UnitOrderCooldowns.Remove(uid);
    }
}
