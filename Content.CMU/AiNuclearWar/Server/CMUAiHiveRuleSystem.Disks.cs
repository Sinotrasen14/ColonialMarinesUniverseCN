using System.Linq;
using Content.Server.CMU14.NuclearWar;
using Content.Server.CMU14.Xenomorphs.Swarm;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>Has some builders fortify the disk printers instead of the core.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    /// <summary>Nodes this close to a printer belong to its builders, who plant none beyond that.</summary>
    private const float DiskArea = 24;

    /// <summary>With no node this close to a printer, its builders plant one next to it first.</summary>
    private const float DiskStartArea = 14;

    /// <summary>Nodes around a printer at which its builders stop to expand.</summary>
    private const int DiskNodes = 15;

    /// <summary>Close enough to a printer to plant the first node, inside the wall that goes up around it.</summary>
    private const float DiskPlantDistance = 4.4f;

    /// <summary>Close enough to give up when that fails.</summary>
    private const float DiskReachedDistance = 3.5f;

    private void AssignDiskBuilders(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war)
    {
        // Humans do not come back to those whose disk they have.
        var printers = war.Printers.FindAll(printer => !TerminatingOrDeleted(printer) && !rule.Unweedable.Contains(printer) &&
                                                       TryComp(printer, out CMUNuclearPrinterComponent? disk) && !disk.Submitted);
        var each = CoreGone(rule) ? 0 : rule.BuildersPerDisk;
        foreach (var (xeno, printer) in rule.DiskBuilders.ToArray())
        {
            if (!rule.Xenos.TryGetValue(xeno, out var role) || role != CMUAiHiveRole.Builder || !printers.Contains(printer) ||
                rule.DiskBuilders.Values.Count(other => other == printer) > each)
                rule.DiskBuilders.Remove(xeno);
        }

        // One for each printer before any gets a second one.
        for (var count = 1; count <= each; count++)
        {
            foreach (var printer in printers)
            {
                if (rule.DiskBuilders.Values.Count(other => other == printer) >= count)
                    continue;

                var free = rule.Xenos.Where(pair => pair.Value == CMUAiHiveRole.Builder && !rule.DiskBuilders.ContainsKey(pair.Key))
                    .Select(pair => pair.Key).ToList();
                if (Nearest(printer, free) is not { } builder)
                    return;

                rule.DiskBuilders[builder] = printer;
            }
        }
    }

    /// <returns>False when it cannot build there and should help at the core.</returns>
    private bool OrderDiskBuilder(CMUAiHiveRuleComponent rule, CMUNuclearWarRuleComponent war, EntityUid xeno, EntityUid printer)
    {
        if (TerminatingOrDeleted(printer) || rule.Unweedable.Contains(printer))
            return false;

        if (_swarm.IsFleeing(xeno))
            return true;

        var place = _xforms.GetMapCoordinates(printer);
        if (!rule.Nodes.Exists(node => IsAt(node, place, DiskStartArea)))
            return StartDiskNode(rule, xeno, printer);

        // It grows around the closest one.
        var nodes = rule.Nodes.Where(node => IsAt(node, place, DiskArea))
            .OrderBy(node => (_xforms.GetMapCoordinates(node).Position - place.Position).LengthSquared()).ToList();

        // It may still be at the core.
        if (!IsAt(xeno, place, DiskArea * 2))
            return Send(rule, xeno, printer, true);

        var result = _swarm.Build(_distress.TheHive, xeno, nodes, KeepClear(war), rule.Buildings,
            BlockLimit ?? rule.MaxBlocks, TrapLimit ?? rule.MaxTraps, around: place);
        if (result == CMUBuildResult.Busy)
            return true;

        if (result == CMUBuildResult.Idle && nodes.Count < DiskNodes && rule.Nodes.Count < (NodeLimit ?? rule.MaxNodes) &&
            _swarm.Expand(_distress.TheHive, xeno, nodes, new List<EntityUid>(), rule.Buildings, out var planted,
                (place, DiskArea)))
        {
            if (planted is { } node)
                rule.Nodes.Add(node);
            return true;
        }

        // It stays to build again what humans break.
        if (_swarm.OnOwnWeeds(xeno))
            _swarm.HoldStill(xeno, rule.OrderInterval * 2);
        else
            _swarm.HuntOnly(xeno, nodes[0]);
        return true;
    }

    private bool StartDiskNode(CMUAiHiveRuleComponent rule, EntityUid xeno, EntityUid printer)
    {
        if (rule.Nodes.Count >= (NodeLimit ?? rule.MaxNodes))
            return false;

        if (!_swarm.HasNodePlasma(xeno))
        {
            // Plasma only comes back on weeds.
            if (!_swarm.OnOwnWeeds(xeno))
                return Send(rule, xeno, rule.Grown!.Value, true);

            _swarm.HoldStill(xeno, rule.OrderInterval * 2);
            return true;
        }

        var place = _xforms.GetMapCoordinates(printer);
        if (IsAt(xeno, place, DiskPlantDistance))
        {
            if (_swarm.PlantNode(_distress.TheHive, xeno, rule.NodeSpacing) is { } node)
            {
                rule.Nodes.Add(node);
                return true;
            }

            if (IsAt(xeno, place, DiskReachedDistance))
            {
                rule.Unweedable.Add(printer);
                return false;
            }
        }

        if (Send(rule, xeno, printer, true))
            return true;

        rule.Unweedable.Add(printer);
        return false;
    }

    /// <summary>The core and the nodes that no builders of a printer look after.</summary>
    private List<EntityUid> CoreAnchors(CMUAiHiveRuleComponent rule)
    {
        var places = rule.DiskBuilders.Values.Distinct().Where(printer => !TerminatingOrDeleted(printer))
            .Select(printer => _xforms.GetMapCoordinates(printer)).ToList();
        var anchors = new List<EntityUid> { rule.Grown!.Value };
        anchors.AddRange(rule.Nodes.Where(node => !places.Exists(place => IsAt(node, place, DiskArea))));
        return anchors;
    }
}
