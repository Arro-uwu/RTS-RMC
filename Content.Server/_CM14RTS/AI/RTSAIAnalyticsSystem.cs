using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.AI.Events;
using Robust.Shared.Timing;

namespace Content.Server._CM14RTS.AI;

/// <summary>
/// Tracks AI strategy transitions in <see cref="RTSAIStrategyHistoryComponent"/>
/// and updates aggregate <see cref="RTSAIStatsComponent"/> metrics every cycle.
/// Both components are auto-added to any <see cref="RTSAICommanderComponent"/> entity.
/// </summary>
public sealed class RTSAIAnalyticsSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RTSAICommanderComponent, MapInitEvent>(OnCommanderMapInit);
        SubscribeLocalEvent<RTSAICommanderComponent, RTSAIStrategyChangedEvent>(OnStrategyChanged);
        SubscribeLocalEvent<RTSAIUnitOrderComponent, RTSAIOrderAssignedEvent>(OnOrderAssigned);
    }

    // ── MapInit: ensure analytics components exist ─────────────────────────

    private void OnCommanderMapInit(Entity<RTSAICommanderComponent> ent, ref MapInitEvent args)
    {
        EnsureComp<RTSAIStrategyHistoryComponent>(ent);
        var stats = EnsureComp<RTSAIStatsComponent>(ent);
        stats.CurrentStrategyStartedAt = _timing.CurTime;
        stats.PreviousFriendlyCount = ent.Comp.StartingFriendlyCount;
    }

    // ── Strategy Transition Recording ─────────────────────────────────────

    private void OnStrategyChanged(Entity<RTSAICommanderComponent> ent, ref RTSAIStrategyChangedEvent ev)
    {
        var now = _timing.CurTime;
        var cmd = ent.Comp;

        // ── History ──
        if (TryComp<RTSAIStrategyHistoryComponent>(ent, out var history))
        {
            var entry = new RTSAIStrategyEntry(
                Timestamp: now,
                OldStrategy: ev.OldStrategy,
                NewStrategy: ev.NewStrategy,
                ForceRatio: cmd.ForceRatio,
                ThreatScore: cmd.GlobalThreatScore,
                FriendlyCount: cmd.FriendlyCount,
                EnemyCount: cmd.EnemyCount,
                ThreatEpicentre: cmd.ThreatEpicentre
            );

            history.Entries.Add(entry);

            // Trim oldest entries if over limit
            while (history.Entries.Count > history.MaxEntries)
                history.Entries.RemoveAt(0);

            Dirty(ent, history);
        }

        // ── Stats — accumulate time in old strategy ──
        if (TryComp<RTSAIStatsComponent>(ent, out var stats))
        {
            var elapsed = (float)(now - stats.CurrentStrategyStartedAt).TotalSeconds;
            if (!stats.TimePerStrategy.ContainsKey(ev.OldStrategy))
                stats.TimePerStrategy[ev.OldStrategy] = 0f;
            stats.TimePerStrategy[ev.OldStrategy] += elapsed;

            stats.CurrentStrategyStartedAt = now;
            stats.TotalStrategyTransitions++;

            Dirty(ent, stats);
        }
    }

    // ── Update: track peaks and losses every cycle ─────────────────────────

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<RTSAICommanderComponent, RTSAIStatsComponent>();
        while (query.MoveNext(out _, out var cmd, out var stats))
        {
            stats.TotalCycles++;

            // Peak tracking
            if (cmd.ForceRatio > stats.PeakForceRatio)
                stats.PeakForceRatio = cmd.ForceRatio;

            if (cmd.GlobalThreatScore > stats.PeakThreatScore)
                stats.PeakThreatScore = cmd.GlobalThreatScore;

            if (cmd.FriendlyCount > stats.PeakFriendlyCount)
                stats.PeakFriendlyCount = cmd.FriendlyCount;

            if (cmd.EnemyCount > stats.PeakEnemyCount)
                stats.PeakEnemyCount = cmd.EnemyCount;

            // Loss tracking: if friendly count dropped since last cycle, count the difference
            if (cmd.FriendlyCount < stats.PreviousFriendlyCount)
                stats.TotalFriendlyLosses += stats.PreviousFriendlyCount - cmd.FriendlyCount;

            stats.PreviousFriendlyCount = cmd.FriendlyCount;
        }
    }
}
