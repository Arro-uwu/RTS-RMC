using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.AI.Events;
using Content.Shared._CM14RTS.Observer;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._CM14RTS.AI;

/// <summary>
/// Xeno-specific AI Commander logic.
/// Handles plasma management, weed coverage, hive construction prioritisation,
/// and ability usage for the AI-controlled Xeno side in RTS mode.
///
/// Works alongside <see cref="RTSAICommanderSystem"/> which drives the main pipeline;
/// this system reacts to strategy changes and supplements the order phase with
/// Xeno-specific intelligence.
/// </summary>
public sealed class RTSAIXenoCommanderSystem : EntitySystem
{
    // ── Dependencies ──────────────────────────────────────────────────────

    [Dependency] private readonly RTSAICommanderSystem _ai = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    // ── Queries ───────────────────────────────────────────────────────────

    private EntityQuery<XenoComponent> _xenoQuery;
    private EntityQuery<XenoPlasmaComponent> _plasmaQuery;
    private EntityQuery<HiveMemberComponent> _hiveMemberQuery;
    private EntityQuery<XenoWeedsComponent> _weedsQuery;
    private EntityQuery<TransformComponent> _xformQuery;

    // ── Constants ─────────────────────────────────────────────────────────

    // HTN blackboard key injected to encourage weed building (hypothetical key)
    private const string BBKeyBuildWeed = "CM14RTSBuildWeedPriority";
    private const string BBKeyUsePlasmaAbility = "CM14RTSUsePlasmaAbility";
    private const string BBKeyDefend = "CM14RTSDefend";
    private const string BBKeyAttackPosition = "CM14RTSAttackPosition";

    // ── Initialize ────────────────────────────────────────────────────────

    public override void Initialize()
    {
        base.Initialize();

        _xenoQuery = GetEntityQuery<XenoComponent>();
        _plasmaQuery = GetEntityQuery<XenoPlasmaComponent>();
        _hiveMemberQuery = GetEntityQuery<HiveMemberComponent>();
        _weedsQuery = GetEntityQuery<XenoWeedsComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<RTSAICommanderComponent, RTSAIStrategyChangedEvent>(OnXenoStrategyChanged);
    }

    // ── Update ────────────────────────────────────────────────────────────

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<RTSAICommanderComponent>();
        while (query.MoveNext(out var uid, out var cmd))
        {
            if (!IsXenoFaction(cmd))
                continue;

            // Sense xeno-specific resources every cycle
            SenseXenoResources(cmd);
        }
    }

    // ── Strategy Changed Handler ──────────────────────────────────────────

    private void OnXenoStrategyChanged(Entity<RTSAICommanderComponent> commander, ref RTSAIStrategyChangedEvent ev)
    {
        if (!IsXenoFaction(commander.Comp))
            return;

        var now = commander.Comp.NextUpdateAt; // approximate — use real time in production
        IssueXenoOrders(commander, ev.NewStrategy, now);
    }

    // ── Xeno Resource Sensing ─────────────────────────────────────────────

    private void SenseXenoResources(RTSAICommanderComponent cmd)
    {
        if (!IsXenoFaction(cmd))
            return;

        // Plasma fraction: average over all living xeno units
        var totalPlasma = 0f;
        var maxPlasma = 0f;
        var unitCount = 0;

        var plasmaQ = EntityQueryEnumerator<XenoComponent, XenoPlasmaComponent>();
        while (plasmaQ.MoveNext(out var uid, out _, out var plasma))
        {
            if (_mobState.IsDead(uid))
                continue;
            totalPlasma += plasma.Plasma.Float();
            maxPlasma += plasma.MaxPlasma;
            unitCount++;
        }

        cmd.PlasmaFraction = maxPlasma > 0f ? totalPlasma / maxPlasma : 1f;

        // Weed coverage: fraction of tiles in threat zones covered by weeds
        // We approximate by counting weed entities near the threat epicentre
        cmd.WeedCoverage = EstimateWeedCoverage(cmd.ThreatEpicentre);
    }

    private float EstimateWeedCoverage(MapCoordinates epicentre)
    {
        if (epicentre.MapId == MapId.Nullspace)
            return 1f; // no threat zone → assume covered

        const float checkRadius = 8f;
        var weedCount = 0;
        var tileCount = 0;

        // Count weed entities in radius as a rough proxy
        var query = EntityQueryEnumerator<XenoWeedsComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            var pos = _transform.GetMapCoordinates(xform);
            if (pos.MapId != epicentre.MapId)
                continue;
            var dist = (pos.Position - epicentre.Position).Length();
            if (dist <= checkRadius)
                weedCount++;
        }

        // Expected tile count in area (rough): π * r² tiles
        tileCount = (int)(MathF.PI * checkRadius * checkRadius);
        if (tileCount <= 0)
            return 0f;

        // One weed entity covers ~3x3 tiles in RMC-14
        return Math.Min(1f, (weedCount * 9f) / tileCount);
    }

    // ── Xeno Order Issuance ───────────────────────────────────────────────

    private void IssueXenoOrders(Entity<RTSAICommanderComponent> commander, RTSAIStrategyState strategy, TimeSpan now)
    {
        var cmd = commander.Comp;

        switch (strategy)
        {
            case RTSAIStrategyState.Idle:
                IssueIdleOrders(commander, now);
                break;

            case RTSAIStrategyState.Defend:
                IssueDefendOrders(commander, now);
                break;

            case RTSAIStrategyState.Probe:
                IssueProbeOrders(commander, now);
                break;

            case RTSAIStrategyState.Attack:
                IssueAttackOrders(commander, now);
                break;

            case RTSAIStrategyState.AllIn:
                IssueAllInOrders(commander, now);
                break;
        }
    }

    /// <summary>
    /// Idle: expand weed coverage, build structures, let Hivelords work.
    /// </summary>
    private void IssueIdleOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;

        var query = EntityQueryEnumerator<XenoComponent, RTSControllableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var xeno, out var ctrl, out var xform))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            // Hivelords → build weed if coverage is low
            if (IsHivelord(uid) && cmd.WeedCoverage < cmd.LowWeedCoverageThreshold)
            {
                var buildPos = FindWeedExpansionTarget(uid);
                if (buildPos != default)
                    _ai.TryOrderBuild(commander, uid, buildPos, priority: 30, now);
                continue;
            }

            // Low plasma → everyone backs off and rests (clear aggressive orders)
            if (cmd.PlasmaFraction < cmd.LowPlasmaThreshold)
            {
                var order = EnsureComp<RTSAIUnitOrderComponent>(uid);
                _ai.SetUnitOrder((uid, order), RTSAIOrder.None, null, default, 0, TimeSpan.MaxValue);
            }
        }
    }

    /// <summary>
    /// Defend: Warriors hold choke points; Burrowers dig in; Spitters take overwatch.
    /// </summary>
    private void IssueDefendOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        var query = EntityQueryEnumerator<XenoComponent, RTSControllableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var xeno, out var ctrl, out var xform))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            if (IsBurrower(uid))
            {
                // Burrowers stay near hive core — FormUp on queen
                if (TryFindQueen(cmd.Faction, out var queen))
                    _ai.TryOrderFormUp(commander, uid, queen, priority: 50, now);
                continue;
            }

            if (IsSpitter(uid) || IsCrusher(uid))
            {
                // Ranged / heavy: overwatch at the threat epicentre approach
                if (epicentre.MapId != MapId.Nullspace)
                    _ai.TryOrderOverwatch(commander, uid, epicentre, priority: 55, now);
                continue;
            }

            // Warriors / Runners → defend at the epicentre
            if (epicentre.MapId != MapId.Nullspace)
                _ai.TryOrderDefend(commander, uid, epicentre, priority: 60, now);
        }
    }

    /// <summary>
    /// Probe: Runners lead harassment; Spitters provide fire support.
    /// </summary>
    private void IssueProbeOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        if (epicentre.MapId == MapId.Nullspace)
            return;

        var query = EntityQueryEnumerator<XenoComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var xeno, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            if (IsRunner(uid))
            {
                // Runners lead — advance toward enemy
                _ai.TryOrderAdvance(commander, uid, epicentre, priority: 65, now);
            }
            else if (IsSpitter(uid) && cmd.PlasmaFraction > 0.5f)
            {
                // Spitters provide ranged harassment if plasma allows
                _ai.TryOrderOverwatch(commander, uid, epicentre, priority: 55, now);
            }
        }
    }

    /// <summary>
    /// Attack: coordinated push — all fighters advance, plasma abilities unlocked.
    /// </summary>
    private void IssueAttackOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        if (epicentre.MapId == MapId.Nullspace)
            return;

        // Find the highest-priority enemy target near the epicentre
        var primaryTarget = FindPriorityTarget(epicentre, cmd.Faction);

        var query = EntityQueryEnumerator<XenoComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var xeno, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            // Hivelords: build weed under advancing troops
            if (IsHivelord(uid))
            {
                var buildPos = FindWeedExpansionTarget(uid);
                if (buildPos != default)
                    _ai.TryOrderBuild(commander, uid, buildPos, priority: 40, now);
                continue;
            }

            // Plasma ability: if plasma is high, unlock ability use for capable xenos
            if (cmd.PlasmaFraction > 0.7f && CanUseAbility(uid))
            {
                var abilityOrder = EnsureComp<RTSAIUnitOrderComponent>(uid);
                _ai.SetUnitOrder((uid, abilityOrder), RTSAIOrder.UseAbility,
                    primaryTarget, epicentre, priority: 80,
                    now + TimeSpan.FromSeconds(15));
                continue;
            }

            // Everyone else: attack primary target or advance on epicentre
            if (primaryTarget.IsValid())
                _ai.TryOrderAttack(commander, uid, primaryTarget, priority: 75, now);
            else
                _ai.TryOrderAdvance(commander, uid, epicentre, priority: 70, now);
        }
    }

    /// <summary>
    /// All-In: ignore costs, everyone rushes. Carrier drops eggs, Queen leads.
    /// </summary>
    private void IssueAllInOrders(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var epicentre = cmd.ThreatEpicentre;

        if (epicentre.MapId == MapId.Nullspace)
            return;

        var primaryTarget = FindPriorityTarget(epicentre, cmd.Faction);

        var query = EntityQueryEnumerator<XenoComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var xeno, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (!RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                continue;

            // Carrier: drop eggs if any, then rush
            if (IsCarrier(uid))
            {
                var abilityOrder = EnsureComp<RTSAIUnitOrderComponent>(uid);
                _ai.SetUnitOrder((uid, abilityOrder), RTSAIOrder.UseAbility,
                    null, epicentre, priority: 95,
                    now + TimeSpan.FromSeconds(10));
                continue;
            }

            // Everyone rush
            if (primaryTarget.IsValid())
                _ai.TryOrderAttack(commander, uid, primaryTarget, priority: 95, now);
            else
                _ai.TryOrderAdvance(commander, uid, epicentre, priority: 90, now);
        }
    }

    // ── Xeno Role Helpers ─────────────────────────────────────────────────

    private bool IsXenoFaction(RTSAICommanderComponent cmd)
        => RTSFactionHelper.Normalize(cmd.Faction) == "hive";

    private bool IsHivelord(EntityUid uid) => HasComp<XenoHivelordComponent>(uid);
    private bool IsRunner(EntityUid uid) => HasComp<XenoRunnerComponent>(uid);
    private bool IsSpitter(EntityUid uid) => HasComp<XenoSpitterComponent>(uid);
    private bool IsBurrower(EntityUid uid) => HasComp<XenoBurrowerComponent>(uid);
    private bool IsCrusher(EntityUid uid) => HasComp<XenoCrusherComponent>(uid);
    private bool IsCarrier(EntityUid uid) => HasComp<XenoCarrierComponent>(uid);

    private bool CanUseAbility(EntityUid uid)
    {
        if (!_plasmaQuery.TryComp(uid, out var plasma))
            return false;
        // At least 40% plasma required to spend on an ability
        var fraction = plasma.MaxPlasma > 0 ? plasma.Plasma.Float() / plasma.MaxPlasma : 0f;
        return fraction >= 0.4f;
    }

    // ── Position Helpers ──────────────────────────────────────────────────

    /// <summary>
    /// Finds a nearby tile without weed where Hivelord should build a weed node.
    /// Returns default if nothing suitable found.
    /// </summary>
    private MapCoordinates FindWeedExpansionTarget(EntityUid hivelord)
    {
        if (!_xformQuery.TryComp(hivelord, out var xform))
            return default;

        var hivelordPos = _transform.GetMapCoordinates(hivelord, xform);

        // Look for a spot ~6 tiles ahead that lacks weeds
        // Simple implementation: return a position slightly offset
        // (a real implementation would scan tile coverage)
        const float expansionOffset = 6f;
        return new MapCoordinates(
            hivelordPos.Position + new System.Numerics.Vector2(expansionOffset, 0f),
            hivelordPos.MapId);
    }

    /// <summary>
    /// Finds the Queen entity for a given faction, if alive.
    /// </summary>
    private bool TryFindQueen(string faction, out EntityUid queen)
    {
        queen = EntityUid.Invalid;
        var query = EntityQueryEnumerator<XenoQueenComponent, RTSControllableComponent>();
        while (query.MoveNext(out var uid, out _, out var ctrl))
        {
            if (!RTSFactionHelper.AreFactionsCompatible(faction, ctrl.Faction))
                continue;
            if (_mobState.IsDead(uid))
                continue;
            queen = uid;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Finds the highest-priority enemy target near the threat epicentre.
    /// Priority: Squad Leader > Engineer > Sniper > Generic.
    /// </summary>
    private EntityUid FindPriorityTarget(MapCoordinates epicentre, string friendlyFaction)
    {
        const float searchRadius = 15f;
        EntityUid best = EntityUid.Invalid;
        var bestPriority = -1;

        var query = EntityQueryEnumerator<RTSControllableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var ctrl, out var xform))
        {
            if (RTSFactionHelper.AreFactionsCompatible(friendlyFaction, ctrl.Faction))
                continue; // friendly — skip
            if (_mobState.IsDead(uid))
                continue;

            var pos = _transform.GetMapCoordinates(uid, xform);
            if (pos.MapId != epicentre.MapId)
                continue;

            var dist = (pos.Position - epicentre.Position).Length();
            if (dist > searchRadius)
                continue;

            // Scoring: closer and higher-value targets score higher
            // Squad leaders / engineers get bonus
            var priority = (int)(searchRadius - dist);
            if (HasComp<MarineSquadLeaderComponent>(uid)) priority += 20;
            if (HasComp<MarineEngineerComponent>(uid)) priority += 10;
            if (HasComp<MarineSniperComponent>(uid)) priority += 15;

            if (priority > bestPriority)
            {
                bestPriority = priority;
                best = uid;
            }
        }

        return best;
    }
}
