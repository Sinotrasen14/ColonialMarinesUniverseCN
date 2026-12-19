using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.Database;
using Robust.Shared.Player;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>Admin-only shortcuts on the bomb and printer panels, for testing and for running events.</summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    private void InitializeAdmin()
    {
        SubscribeLocalEvent<CMUNuclearTargetComponent, CMUNuclearAdminMsg>(OnBombAdmin);
        SubscribeLocalEvent<CMUNuclearPrinterComponent, CMUNuclearAdminMsg>(OnPrinterAdmin);
    }

    private bool IsNuclearAdmin(EntityUid actor) =>
        TryComp(actor, out ActorComponent? player) && _admins.HasAdminFlag(player.PlayerSession, AdminFlags.Admin);

    private void OnBombAdmin(Entity<CMUNuclearTargetComponent> ent, ref CMUNuclearAdminMsg args)
    {
        if (!IsNuclearAdmin(args.Actor) || Objective() is not { } rule || rule.Target != ent.Owner)
            return;

        switch (args.Action)
        {
            case CMUNuclearAdminAction.SpawnDisks:
                if (rule.Deadline != null)
                    return;

                // Every disk not already out or in the bomb, as if its printer had finished and printed it.
                var issued = 0;
                foreach (var uid in rule.Printers)
                {
                    var printer = Comp<CMUNuclearPrinterComponent>(uid);
                    if (printer.Submitted || printer.Disks.Any(disk => Exists(disk)))
                        continue;

                    printer.StageEnd = null;
                    printer.Completed = printer.Total;
                    printer.Disks.Add(Spawn("CMUNuclearDisk" + printer.Channel, Transform(ent).Coordinates));
                    printer.Printed = true;
                    printer.Revision++;
                    issued++;
                }

                AdminLog(args.Actor, $"issued {issued} nuclear disk(s) at {ToPrettyString(ent)}");
                break;
            case CMUNuclearAdminAction.AddMinute:
            case CMUNuclearAdminAction.RemoveMinute:
                if (rule.Deadline is not { } deadline)
                    return;

                var minute = TimeSpan.FromSeconds(NuclearRules.AdminMinuteSeconds);
                // Taking off more than is left detonates on the next update.
                rule.Deadline = args.Action == CMUNuclearAdminAction.AddMinute
                    ? deadline + minute
                    : deadline - minute < Timing.CurTime ? Timing.CurTime : deadline - minute;
                rule.NextUpdate = Timing.CurTime;
                // More time puts the detonation sound off; it starts again when the time left reaches it.
                if (args.Action == CMUNuclearAdminAction.AddMinute && rule.DetonationStarted)
                    ResetCountdownEffects(rule);
                var left = (rule.Deadline.Value - Timing.CurTime).ToString(@"mm\:ss");
                AdminLog(args.Actor, $"set the nuclear countdown to {left}");
                break;
            default:
                return;
        }

        UpdateOpenUis(rule);
    }

    private void OnPrinterAdmin(Entity<CMUNuclearPrinterComponent> ent, ref CMUNuclearAdminMsg args)
    {
        if (!IsNuclearAdmin(args.Actor) || Objective() is not { Deadline: null } rule ||
            !rule.Printers.Contains(ent.Owner))
            return;

        var printer = ent.Comp;
        switch (args.Action)
        {
            case CMUNuclearAdminAction.CompleteStage:
                if (printer.Completed >= printer.Total)
                    return;

                // Finishes the running stage, or the next one if none is running, as if its time had run out.
                printer.StageEnd = Timing.CurTime;
                GrantStageReward(ent, printer, printer.CompleteStageAndGetReward(Timing.CurTime));
                break;
            case CMUNuclearAdminAction.RemoveStage:
                printer.SetTotal(printer.Total - 1);
                break;
            case CMUNuclearAdminAction.AddStage:
                printer.SetTotal(printer.Total + 1);
                break;
            default:
                return;
        }

        AdminLog(args.Actor, $"used {args.Action} on {ToPrettyString(ent)}: {printer.Completed}/{printer.Total} stages");
        rule.NextUpdate = Timing.CurTime;
        UpdateOpenUis(rule);
    }

    private void AdminLog(EntityUid actor, string action)
    {
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(actor):player} {action:action}");
    }
}
