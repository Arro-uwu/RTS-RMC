using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.Observer;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;

namespace Content.Server._CM14RTS.AI;

/// <summary>
/// Sensing phase — runs as a partial of <see cref="RTSAICommanderSystem"/>.
/// Scans all living units of both factions, computes the threat heat-map,
/// and updates cached resource values on the commander component.
/// </summary>
public sealed partial class RTSAICommanderSystem
{
    // ── Init ──────────────────────────────────────────────────────────────

    private void InitializeSensing()
    {
        // No events needed here — sensing is driven by the update cycle.
    }

    // ── Sense Phase ───────────────────────────────────────────────────────

    private void SensePhase(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;

        ScanUnits(cmd);
        UpdateThreatMap(commander, now);
        // Resource-specific sensing is delegated to faction systems via partial calls.
    }

    // ── Unit Scanning ─────────────────────────────────────────────────────

    private void ScanUnits(RTSAICommanderComponent cmd)
    {
        var friendlyCount = 0;
        var enemyCount = 0;

        var query = EntityQueryEnumerator<RTSControllableComponent>();
        while (query.MoveNext(out var uid, out var ctrl))
        {
            if (_mobState.IsDead(uid))
                continue;

            if (RTSFactionHelper.AreFactionsCompatible(cmd.Faction, ctrl.Faction))
                friendlyCount++;
            else
                enemyCount++;
        }

        cmd.FriendlyCount = friendlyCount;
        cmd.EnemyCount = enemyCount;
    }

    // ── Threat Map ────────────────────────────────────────────────────────

    /// <summary>
    /// Updates ThreatZone entities: creates new ones near enemy clusters,
    /// decays old ones, and aggregates the global threat score.
    /// </summary>
    private void UpdateThreatMap(Entity<RTSAICommanderComponent> commander, TimeSpan now)
    {
        var cmd = commander.Comp;
        var faction = cmd.Faction;

        // --- Decay existing threat zones --------------------------------
        var zoneQuery = EntityQueryEnumerator<RTSAIThreatZoneComponent>();
        var toDelete = new List<EntityUid>();

        while (zoneQuery.MoveNext(out var zoneUid, out var zone))
        {
            if (zone.Faction != faction)
                continue;

            var age = (float)(now - zone.LastUpdated).TotalSeconds;
            var decayAmount = age / zone.DecaySeconds;
            zone.Score = Math.Max(0f, zone.Score - decayAmount);

            if (zone.Score <= 0f)
                toDelete.Add(zoneUid);
        }

        foreach (var uid in toDelete)
            QueueDel(uid);

        // --- Raise threat near detected enemies -------------------------
        // Collect enemy positions
        var enemyPositions = new List<MapCoordinates>();
        var controllableQ = EntityQueryEnumerator<RTSControllableComponent, TransformComponent>();
        while (controllableQ.MoveNext(out var uid, out var ctrl, out var xform))
        {
            if (_mobState.IsDead(uid))
                continue;
            if (RTSFactionHelper.AreFactionsCompatible(faction, ctrl.Faction))
                continue; // friendly — skip

            var mapPos = _transform.GetMapCoordinates(uid, xform);
            if (mapPos.MapId == MapId.Nullspace)
                continue;

            enemyPositions.Add(mapPos);
        }

        // Raise threat for each enemy position by updating or creating a zone
        foreach (var pos in enemyPositions)
        {
            RaiseThreatAt(pos, 0.3f, faction, now);
        }

        // --- Aggregate global threat score ------------------------------
        var totalScore = 0f;
        var bestScore = 0f;
        MapCoordinates bestPos = default;
        var zoneQuery2 = EntityQueryEnumerator<RTSAIThreatZoneComponent, TransformComponent>();

        while (zoneQuery2.MoveNext(out _, out var zone, out var xform))
        {
            if (zone.Faction != faction)
                continue;

            totalScore += zone.Score;

            if (zone.Score > bestScore)
            {
                bestScore = zone.Score;
                bestPos = _transform.GetMapCoordinates(xform);
            }
        }

        // Normalise: clamp to [0,1] based on a "full threat" = 5 zones at 1.0
        cmd.GlobalThreatScore = Math.Min(1f, totalScore / 5f);
        cmd.ThreatEpicentre = bestPos;
    }

    /// <summary>
    /// Finds an existing ThreatZone entity within <paramref name="mergeRadius"/> of
    /// <paramref name="pos"/> and raises its score, or spawns a fresh one.
    /// </summary>
    private void RaiseThreatAt(MapCoordinates pos, float amount, string faction, TimeSpan now,
        float mergeRadius = 5f)
    {
        // Try to find a nearby zone to merge into
        var zoneQuery = EntityQueryEnumerator<RTSAIThreatZoneComponent, TransformComponent>();
        while (zoneQuery.MoveNext(out _, out var zone, out var xform))
        {
            if (zone.Faction != faction)
                continue;

            var zonePos = _transform.GetMapCoordinates(xform);
            if (zonePos.MapId != pos.MapId)
                continue;

            var dist = (zonePos.Position - pos.Position).Length();
            if (dist > mergeRadius)
                continue;

            zone.Score = Math.Min(1f, zone.Score + amount);
            zone.LastUpdated = now;
            return;
        }

        // Spawn a new threat zone marker
        var zoneEnt = Spawn(null, pos);
        var newZone = AddComp<RTSAIThreatZoneComponent>(zoneEnt);
        newZone.Score = amount;
        newZone.Faction = faction;
        newZone.LastUpdated = now;
    }
}
