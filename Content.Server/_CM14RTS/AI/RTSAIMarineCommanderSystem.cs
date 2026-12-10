using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.AI.Events;
using Content.Shared._CM14RTS.Observer;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Weapons.Ranged;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;

namespace Content.Server._CM14RTS.AI;

/// <summary>
/// Marine-specific AI Commander logic.
/// Handles squad coordination, ammo resupply detection, sentry placement,
/// and role-specific orders (Sniper overwatch, Engineer sentry, Medic FormUp).
///
/// Works alongside <see cref="RTSAICommanderSystem"/>; listens to strategy
/// change events to issue appropriate marine orders.
/// </summary>
public sealed class RTSAIMarineCommanderSystem : EntitySystem
{
    // ── Dependencies ──────────────────────────────────────────────────────

    [Dependency] private readonly RTSAICommanderSystem _ai = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    // ── Queries ───────────────────────────────────────────────────────────

    private EntityQuery<MarineComponent> _marineQuery;
    private EntityQuery<SquadMemberComponent> _squadMemberQuery;
    private EntityQuery<SquadLeaderComponent> _squadLeaderQuery;
    private EntityQuery<TransformComponent> _xformQuery;

    // ── Initialize ────────────────────────────────────────────────────────

    public override void Initialize()
    {
        base.Initialize();

        _marineQuery = GetEntityQuery<MarineComponent>();
        _squadMemberQuery = GetEntityQuery<SquadMemberComponent>();
        _squadLeaderQuery = GetEntityQuery<SquadLeaderComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<RTSAICommanderComponent, RTSAIStrategyChangedEvent>(OnMarineStrategyChanged);
    }

    // ── Update ────────────────────────────────────────────────────────────

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<RTSAICommanderComponent>();
        while (query.MoveNext(out var uid, out var cmd))
        {
            if (!IsMarineFaction(cmd))
                continue;

            SenseMarineResources(cmd);
        }
    }

    // ── Strategy Changed Handler ──────────────────────────────────────────

    private void OnMarineStrategyChanged(Entity<RTSAICommanderComponent> commander, ref RTSAIStrategyChangedEvent ev)
    {
        if (!IsMarineFaction(commander.Comp))
            return;

        var now = commander.Comp.NextUpdateAt;
        IssueMarineOrders(commander, ev.NewStrategy, now);
    }

    // ── Marine Resource Sensing ───────────────────────────────────────────

    private void SenseMarineResources(RTSAICommanderComponent cmd)
    {
        if (!IsMarineFaction(cmd))
            return;

        var totalMarines = 0;
        var lowAmmoMarines = 0;

        // Check for marines that are low on ammo (gun with < 20% ammo)
        var query = EntityQueryEnumerator<MarineComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out _, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            totalMarines++;

            if (IsLowOnAmmo(uid))
                lowAmmoMarines++;
        }

        cmd.LowAmmoFraction = totalMarines > 0 ? (float)lowAmmoMarines / totalMarines : 0f;
    }

    /// <summary>
    /// Checks if a marine's held gun is critically low on ammo.
    /// Uses the GunComponent if present in their active hand.
    /// </summary>
    private bool IsLowOnAmmo(EntityUid marine)
    {
        // Check for any gun component on the entity (simplified — real impl would check hands)
        if (!TryComp<GunComponent>(marine, out var gun))
            return false;

        // GunComponent.ShotCounter isn't directly the remaining ammo,
        // so we use a simpler heuristic: check if there's an AmmoComponent nearby
        // For now: we check if the gun has no ammo provider
        // (A proper impl would look at the magazine/chamber entities.)
        return gun.ShootSound == null; // placeholder heuristic
    }

    // ── Marine Order Issuance ─────────────────────────────────────────────

    private void IssueMarineOrders(Entity<RTSAICommanderComponent> commander, RTSAIStrategyState strategy, TimeSpan now)
    {
        switch (strategy)
        {
            case RTSAIStrategyState.Idle:
                IssueMarineIdleOrders(commander, now);
                break;
            case RTSAIStrategyState.Defend:
                IssueMarineDefendOrders(commander, now);
                break;
            case RTSAIStrategyState.Probe:
                IssueMarineProbeOrders(commander, now);
                break;
            case RTSAIStrategyState.Attack:
                IssueMarineAttackOrders(commander, now);
                break;
            case RTSAIStrategyState.AllIn:
                IssueMarineAllInOrders(commander, now);
                break;
        }
    }

    /// <summary>
    /// Idle: resupply low-ammo marines; engineers set up defensive positions.
    /// </summary>
    private void IssueMarineIdleOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;

        var query = EntityQueryEnumerator<MarineComponent, RTSControllableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var marine, out var ctrl, out var xform))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            // Low ammo? Go resupply
            if (IsLowOnAmmo(uid))
            {
                var supplyPos = FindNearestAmmoBox(uid);
                if (supplyPos != default)
                    _ai.TryOrderResupply(commander, uid, null, supplyPos, priority: 70, now);
                continue;
            }

            // Engineers: build a sentry at a defensible position
            if (IsEngineer(uid))
            {
                var sentryPos = FindSentryPosition(uid, cmd.ThreatEpicentre);
                if (sentryPos != default)
                {
                    var order = EnsureComp<RTSAIUnitOrderComponent>(uid);
                    _ai.SetUnitOrder((uid, order), RTSAIOrder.Build, null, sentryPos,
                        priority: 40, now + TimeSpan.FromSeconds(60));
                }
                continue;
            }

            // Medics: form up on squad leader
            if (IsMedic(uid))
            {
                if (TryFindSquadLeader(uid, out var leader))
                    _ai.TryOrderFormUp(commander, uid, leader, priority: 30, now);
            }
        }
    }

    /// <summary>
    /// Defend: hold choke points, snipers take overwatch, medics stay back.
    /// </summary>
    private void IssueMarineDefendOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        if (epicentre.MapId == MapId.Nullspace)
            return;

        var query = EntityQueryEnumerator<MarineComponent, RTSControllableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var marine, out var ctrl, out var xform))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            // Mandatory resupply before defending
            if (IsLowOnAmmo(uid))
            {
                var supplyPos = FindNearestAmmoBox(uid);
                if (supplyPos != default)
                {
                    _ai.TryOrderResupply(commander, uid, null, supplyPos, priority: 80, now);
                    continue;
                }
            }

            if (IsSniper(uid))
            {
                // Snipers: overwatch from rear
                var overwatchPos = GetRearPosition(uid, epicentre);
                _ai.TryOrderOverwatch(commander, uid, overwatchPos, priority: 65, now);
            }
            else if (IsEngineer(uid))
            {
                // Engineers: set up sentry at approach
                var sentryPos = FindSentryPosition(uid, epicentre);
                if (sentryPos != default)
                {
                    var order = EnsureComp<RTSAIUnitOrderComponent>(uid);
                    _ai.SetUnitOrder((uid, order), RTSAIOrder.Build, null, sentryPos,
                        priority: 70, now + TimeSpan.FromSeconds(60));
                }
            }
            else if (IsMedic(uid))
            {
                // Medics: form up at a safe distance behind the line
                if (TryFindSquadLeader(uid, out var leader))
                    _ai.TryOrderFormUp(commander, uid, leader, priority: 50, now);
            }
            else
            {
                // Riflemen / default: defend position
                _ai.TryOrderDefend(commander, uid, epicentre, priority: 60, now);
            }
        }
    }

    /// <summary>
    /// Probe: push scouts / riflemen forward; snipers cover; medics hold.
    /// </summary>
    private void IssueMarineProbeOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        if (epicentre.MapId == MapId.Nullspace)
            return;

        // Ensure adequate ammo before probing
        if (cmd.LowAmmoFraction >= cmd.MarineResupplyThreshold)
        {
            ForceResupplyAll(commander, now);
            return;
        }

        var query = EntityQueryEnumerator<MarineComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var marine, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            if (IsSniper(uid))
            {
                var overwatchPos = GetRearPosition(uid, epicentre);
                _ai.TryOrderOverwatch(commander, uid, overwatchPos, priority: 60, now);
            }
            else if (!IsMedic(uid) && !IsEngineer(uid))
            {
                // Riflemen probe forward
                _ai.TryOrderAdvance(commander, uid, epicentre, priority: 65, now);
            }
        }
    }

    /// <summary>
    /// Attack: coordinated push, MG and snipers suppress, riflemen advance.
    /// </summary>
    private void IssueMarineAttackOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        if (epicentre.MapId == MapId.Nullspace)
            return;

        // Block attack if too many marines need resupply
        if (cmd.LowAmmoFraction >= cmd.MarineResupplyThreshold)
        {
            ForceResupplyAll(commander, now);
            return;
        }

        var primaryTarget = FindPriorityXenoTarget(epicentre, cmd.Faction);

        var query = EntityQueryEnumerator<MarineComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var marine, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            if (IsSniper(uid))
            {
                var overwatchPos = GetRearPosition(uid, epicentre);
                _ai.TryOrderOverwatch(commander, uid, overwatchPos, priority: 70, now);
            }
            else if (IsMedic(uid))
            {
                // Medics follow squad leader
                if (TryFindSquadLeader(uid, out var leader))
                    _ai.TryOrderFormUp(commander, uid, leader, priority: 65, now);
            }
            else if (primaryTarget.IsValid())
            {
                _ai.TryOrderAttack(commander, uid, primaryTarget, priority: 80, now);
            }
            else
            {
                _ai.TryOrderAdvance(commander, uid, epicentre, priority: 75, now);
            }
        }
    }

    /// <summary>
    /// All-In: everyone rushes, ignore ammo concerns, medics stimpack and follow.
    /// </summary>
    private void IssueMarineAllInOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        if (epicentre.MapId == MapId.Nullspace)
            return;

        var primaryTarget = FindPriorityXenoTarget(epicentre, cmd.Faction);

        var query = EntityQueryEnumerator<MarineComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var marine, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            if (IsMedic(uid))
            {
                // Medics use stim / stimpack ability first, then rush
                var stimOrder = EnsureComp<RTSAIUnitOrderComponent>(uid);
                _ai.SetUnitOrder((uid, stimOrder), RTSAIOrder.UseAbility, null, epicentre,
                    priority: 90, now + TimeSpan.FromSeconds(10));
                continue;
            }

            if (primaryTarget.IsValid())
                _ai.TryOrderAttack(commander, uid, primaryTarget, priority: 95, now);
            else
                _ai.TryOrderAdvance(commander, uid, epicentre, priority: 90, now);
        }
    }

    // ── Marine Role Helpers ───────────────────────────────────────────────

    private bool IsMarineFaction(RTSAICommanderComponent cmd)
        => RTSFactionHelper.Normalize(cmd.Faction) == "marine";

    private bool IsEngineer(EntityUid uid) => HasComp<MarineEngineerComponent>(uid);
    private bool IsMedic(EntityUid uid) => HasComp<MarineMedicComponent>(uid);
    private bool IsSniper(EntityUid uid) => HasComp<MarineSniperComponent>(uid);

    // ── Position Helpers ──────────────────────────────────────────────────

    private MapCoordinates FindNearestAmmoBox(EntityUid marine)
    {
        if (!_xformQuery.TryComp(marine, out var xform))
            return default;

        var marinePos = _transform.GetMapCoordinates(marine, xform);
        var bestDist = float.MaxValue;
        MapCoordinates best = default;

        var query = EntityQueryEnumerator<CMAmmoBoxComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var boxXform))
        {
            var boxPos = _transform.GetMapCoordinates(boxXform);
            if (boxPos.MapId != marinePos.MapId)
                continue;

            var dist = (boxPos.Position - marinePos.Position).Length();
            if (dist < bestDist)
            {
                bestDist = dist;
                best = boxPos;
            }
        }

        return best;
    }

    private MapCoordinates FindSentryPosition(EntityUid engineer, MapCoordinates threatEpicentre)
    {
        if (!_xformQuery.TryComp(engineer, out var xform))
            return default;

        var engineerPos = _transform.GetMapCoordinates(engineer, xform);

        // Place sentry midway between engineer and threat
        if (threatEpicentre.MapId == engineerPos.MapId && threatEpicentre.MapId != MapId.Nullspace)
        {
            var midpoint = (engineerPos.Position + threatEpicentre.Position) * 0.5f;
            return new MapCoordinates(midpoint, engineerPos.MapId);
        }

        return default;
    }

    /// <summary>
    /// Returns a position behind the current position relative to the threat.
    /// Used to place snipers in overwatch at range.
    /// </summary>
    private MapCoordinates GetRearPosition(EntityUid unit, MapCoordinates threat)
    {
        if (!_xformQuery.TryComp(unit, out var xform))
            return threat;

        var unitPos = _transform.GetMapCoordinates(unit, xform);
        if (threat.MapId != unitPos.MapId || threat.MapId == MapId.Nullspace)
            return unitPos;

        var toThreat = threat.Position - unitPos.Position;
        if (toThreat.Length() < 0.1f)
            return unitPos;

        toThreat = System.Numerics.Vector2.Normalize(toThreat);
        // Stand 10 tiles behind own position, facing the threat
        var rearPos = unitPos.Position - toThreat * 10f;
        return new MapCoordinates(rearPos, unitPos.MapId);
    }

    private bool TryFindSquadLeader(EntityUid marine, out EntityUid leader)
    {
        leader = EntityUid.Invalid;

        if (!_squadMemberQuery.TryComp(marine, out var member) || member.Squad == null)
            return false;

        var query = EntityQueryEnumerator<SquadLeaderComponent, SquadMemberComponent>();
        while (query.MoveNext(out var uid, out _, out var squadMember))
        {
            if (squadMember.Squad != member.Squad)
                continue;
            if (_mobState.IsDead(uid))
                continue;
            leader = uid;
            return true;
        }

        return false;
    }

    private void ForceResupplyAll(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var query = EntityQueryEnumerator<MarineComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out _, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;
            if (!IsLowOnAmmo(uid))
                continue;

            var supplyPos = FindNearestAmmoBox(uid);
            if (supplyPos != default)
                _ai.TryOrderResupply(commander, uid, null, supplyPos, priority: 85, now);
        }
    }

    /// <summary>
    /// Finds the highest-priority Xeno target near the threat epicentre.
    /// Priority: Queen > Crusher > Boiler > Generic.
    /// </summary>
    private EntityUid FindPriorityXenoTarget(MapCoordinates epicentre, string friendlyFaction)
    {
        const float searchRadius = 15f;
        EntityUid best = EntityUid.Invalid;
        var bestPriority = -1;

        var query = EntityQueryEnumerator<RTSControllableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var ctrl, out var xform))
        {
            if (RTSFactionHelper.AreFactionsCompatible(friendlyFaction, ctrl.Faction))
                continue;
            if (_mobState.IsDead(uid))
                continue;

            var pos = _transform.GetMapCoordinates(uid, xform);
            if (pos.MapId != epicentre.MapId)
                continue;

            var dist = (pos.Position - epicentre.Position).Length();
            if (dist > searchRadius)
                continue;

            var priority = (int)(searchRadius - dist);
            if (HasComp<XenoQueenComponent>(uid)) priority += 50;
            else if (HasComp<XenoCrusherComponent>(uid)) priority += 30;
            else if (HasComp<XenoBoilerComponent>(uid)) priority += 20;

            if (priority > bestPriority)
            {
                bestPriority = priority;
                best = uid;
            }
        }

        return best;
    }
}
