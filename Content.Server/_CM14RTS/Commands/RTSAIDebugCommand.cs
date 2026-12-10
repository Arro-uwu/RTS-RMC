using System.Text;
using Content.Server.Administration;
using Content.Shared._CM14RTS.AI;
using Content.Shared._CM14RTS.Observer;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Timing;

namespace Content.Server._CM14RTS.Commands;

/// <summary>
/// Admin command that dumps the current state of every active
/// <see cref="RTSAICommanderComponent"/> to the console.
/// Useful for debugging AI strategy transitions, force ratios,
/// threat scores, and resource levels mid-round.
/// </summary>
[AdminCommand(AdminFlags.Debug)]
public sealed class RTSAIDebugCommand : LocalizedCommands
{
    [Dependency] private readonly IEntityManager _entManager = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override string Command => "rtsaidebug";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var query = _entManager.EntityQueryEnumerator<RTSAICommanderComponent>();
        var found = false;

        while (query.MoveNext(out var uid, out var cmd))
        {
            found = true;
            var now = _timing.CurTime;
            var nextIn = cmd.NextUpdateAt > now
                ? $"{(cmd.NextUpdateAt - now).TotalSeconds:F1}s"
                : "now";

            var sb = new StringBuilder();
            sb.AppendLine("────────────────────────────────────────────────");
            sb.AppendLine($"  AI Commander  {_entManager.ToPrettyString(uid)}");
            sb.AppendLine($"  Faction:      {cmd.Faction}");
            sb.AppendLine($"  Strategy:     {cmd.Strategy}  (prev: {cmd.PreviousStrategy})");
            sb.AppendLine($"  Next update:  {nextIn}");
            sb.AppendLine();
            sb.AppendLine("  ── Forces ──");
            sb.AppendLine($"  Friendly:     {cmd.FriendlyCount}  (starting: {cmd.StartingFriendlyCount})");
            sb.AppendLine($"  Enemy:        {cmd.EnemyCount}");
            sb.AppendLine($"  Force ratio:  {cmd.ForceRatio:F2}");
            sb.AppendLine();
            sb.AppendLine("  ── Threat ──");
            sb.AppendLine($"  Global score: {cmd.GlobalThreatScore:F3}  (surge threshold: {cmd.ThreatSurgeThreshold:F2})");
            sb.AppendLine($"  Epicentre:    {cmd.ThreatEpicentre}");
            sb.AppendLine();
            sb.AppendLine("  ── Thresholds ──");
            sb.AppendLine($"  Attack ratio: ≥{cmd.AttackForceRatioThreshold:F2}  Defend ratio: ≤{cmd.DefendForceRatioThreshold:F2}");
            sb.AppendLine($"  AllIn below:  {cmd.AllInThreshold:F0}% of starting");

            // Faction-specific resources
            var faction = RTSFactionHelper.Normalize(cmd.Faction);
            if (faction == "hive")
            {
                sb.AppendLine();
                sb.AppendLine("  ── Xeno Resources ──");
                sb.AppendLine($"  Plasma:       {cmd.PlasmaFraction:P0}  (low: {cmd.LowPlasmaThreshold:P0})");
                sb.AppendLine($"  Weed cover:   {cmd.WeedCoverage:P0}  (low: {cmd.LowWeedCoverageThreshold:P0})");
            }
            else if (faction == "marine")
            {
                sb.AppendLine();
                sb.AppendLine("  ── Marine Resources ──");
                sb.AppendLine($"  Low ammo %:   {cmd.LowAmmoFraction:P0}  (resupply: {cmd.MarineResupplyThreshold:P0})");
            }

            sb.AppendLine();
            sb.AppendLine($"  Cooldowns:    {cmd.UnitOrderCooldowns.Count} active");
            sb.AppendLine("────────────────────────────────────────────────");

            shell.WriteLine(sb.ToString());
        }

        if (!found)
            shell.WriteLine("No active RTS AI Commanders found.");

        // Optionally dump unit order summary
        if (args.Length > 0 && args[0] == "units")
        {
            DumpUnitOrders(shell);
        }
    }

    private void DumpUnitOrders(IConsoleShell shell)
    {
        shell.WriteLine("\n── Unit Orders ──────────────────────────────────");

        var now = _timing.CurTime;
        var query = _entManager.EntityQueryEnumerator<RTSAIUnitOrderComponent, RTSControllableComponent>();
        var count = 0;

        while (query.MoveNext(out var uid, out var order, out var ctrl))
        {
            if (order.CurrentOrder == RTSAIOrder.None)
                continue;

            var expiresIn = order.ExpiresAt > now
                ? $"{(order.ExpiresAt - now).TotalSeconds:F0}s"
                : "expired";

            shell.WriteLine($"  [{ctrl.Faction}] {_entManager.ToPrettyString(uid)}: " +
                            $"{order.CurrentOrder} P{order.Priority} " +
                            $"target={order.TargetEntity?.ToString() ?? "—"} " +
                            $"expires={expiresIn}");
            count++;
        }

        if (count == 0)
            shell.WriteLine("  No units with active orders.");
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
        {
            return CompletionResult.FromHintOptions(
                new[] { new CompletionOption("units", "Also list all active unit orders") },
                "Optional: show unit orders");
        }

        return CompletionResult.Empty;
    }
}
