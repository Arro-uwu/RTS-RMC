using System.Text;
using Content.Server.Administration;
using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.Observer;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Timing;

namespace Content.Server._CM14RTS.Commands;

/// <summary>
/// Admin command that shows the strategy transition history and round statistics
/// for each active <see cref="RTSAICommanderComponent"/>.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed class RTSAIHistoryCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entManager = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override string Command => "rtsaihistory";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        // Parse optional count argument
        var maxEntries = 20;
        if (args.Length > 0 && int.TryParse(args[0], out var parsed) && parsed > 0)
            maxEntries = parsed;

        var showStats = args.Length > 1 && args[1] == "stats"
                        || args.Length > 0 && args[0] == "stats";

        if (showStats)
        {
            DumpStats(shell);
            return;
        }

        DumpHistory(shell, maxEntries);
    }

    private void DumpHistory(IConsoleShell shell, int maxEntries)
    {
        var query = _entManager.EntityQueryEnumerator<RTSAICommanderComponent, RTSAIStrategyHistoryComponent>();
        var found = false;

        while (query.MoveNext(out var uid, out var cmd, out var history))
        {
            found = true;
            var faction = RTSFactionHelper.Normalize(cmd.Faction);
            var entries = history.Entries;

            shell.WriteLine($"\n═══ Strategy History: {cmd.Faction} ({_entManager.ToPrettyString(uid)}) ═══");

            if (entries.Count == 0)
            {
                shell.WriteLine("  No strategy transitions recorded yet.");
                continue;
            }

            // Show last N entries
            var startIdx = Math.Max(0, entries.Count - maxEntries);
            shell.WriteLine($"  Showing {entries.Count - startIdx}/{entries.Count} entries:\n");
            shell.WriteLine("  Time       │ Transition             │ Ratio │ Threat │ Friends │ Enemies");
            shell.WriteLine("  ───────────┼────────────────────────┼───────┼────────┼─────────┼────────");

            for (var i = startIdx; i < entries.Count; i++)
            {
                var e = entries[i];
                var time = $"{e.Timestamp.TotalMinutes:F1}m";
                var transition = $"{e.OldStrategy} → {e.NewStrategy}";
                shell.WriteLine($"  {time,-10} │ {transition,-22} │ {e.ForceRatio,5:F2} │ {e.ThreatScore,6:F3} │ {e.FriendlyCount,7} │ {e.EnemyCount,7}");
            }

            shell.WriteLine();
        }

        if (!found)
            shell.WriteLine("No AI Commanders with strategy history found.");
    }

    private void DumpStats(IConsoleShell shell)
    {
        var query = _entManager.EntityQueryEnumerator<RTSAICommanderComponent, RTSAIStatsComponent>();
        var found = false;
        var now = _timing.CurTime;

        while (query.MoveNext(out var uid, out var cmd, out var stats))
        {
            found = true;

            var sb = new StringBuilder();
            sb.AppendLine($"\n═══ AI Round Stats: {cmd.Faction} ({_entManager.ToPrettyString(uid)}) ═══");
            sb.AppendLine();
            sb.AppendLine($"  Total AI cycles:          {stats.TotalCycles}");
            sb.AppendLine($"  Total orders issued:      {stats.TotalOrdersIssued}");
            sb.AppendLine($"  Strategy transitions:     {stats.TotalStrategyTransitions}");
            sb.AppendLine($"  Total friendly losses:    {stats.TotalFriendlyLosses}");
            sb.AppendLine();
            sb.AppendLine("  ── Peaks ──");
            sb.AppendLine($"  Peak force ratio:         {stats.PeakForceRatio:F2}");
            sb.AppendLine($"  Peak threat score:        {stats.PeakThreatScore:F3}");
            sb.AppendLine($"  Peak friendly count:      {stats.PeakFriendlyCount}");
            sb.AppendLine($"  Peak enemy count:         {stats.PeakEnemyCount}");
            sb.AppendLine();
            sb.AppendLine("  ── Time per Strategy ──");

            // Also account for current strategy time
            var currentElapsed = (float)(now - stats.CurrentStrategyStartedAt).TotalSeconds;
            var allTimes = new Dictionary<RTSAIStrategyState, float>(stats.TimePerStrategy);
            if (!allTimes.ContainsKey(cmd.Strategy))
                allTimes[cmd.Strategy] = 0f;
            allTimes[cmd.Strategy] += currentElapsed;

            var totalTime = 0f;
            foreach (var v in allTimes.Values)
                totalTime += v;

            foreach (var (strategy, seconds) in allTimes)
            {
                var pct = totalTime > 0 ? seconds / totalTime * 100f : 0f;
                sb.AppendLine($"  {strategy,-12} {seconds,7:F0}s  ({pct:F1}%)");
            }

            shell.WriteLine(sb.ToString());
        }

        if (!found)
            shell.WriteLine("No AI Commanders with stats found.");
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
        {
            return CompletionResult.FromHintOptions(
                new[]
                {
                    new CompletionOption("20", "Show last 20 transitions (default)"),
                    new CompletionOption("50", "Show last 50 transitions"),
                    new CompletionOption("stats", "Show round statistics summary"),
                },
                "Count or 'stats'");
        }

        if (args.Length == 2 && int.TryParse(args[0], out _))
        {
            return CompletionResult.FromHintOptions(
                new[] { new CompletionOption("stats", "Also show round stats") },
                "Optional");
        }

        return CompletionResult.Empty;
    }
}
