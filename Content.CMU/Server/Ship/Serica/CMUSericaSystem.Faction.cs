using System.Linq;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.CMU14;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.CMU14.util;
using Content.Shared._RMC14.Vendors;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Ship.Serica;

[RegisterComponent]
public sealed partial class CMUSericaTabletCabinetComponent : Component;

[RegisterComponent]
public sealed partial class CMUSericaPoliceCabinetComponent : Component;

public sealed partial class CMUSericaSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    // The normal ship swap table handles stock machines. A Serica console inherits its
    // behavior from one of those machines, but has its own screen, footprint and wiring.
    private static readonly string[] FactionComponents =
    [
        "RequisitionsComputer", "IntelConsole", "ObjectivesConsole", "TacticalMapComputer",
        "OverwatchConsole", "AU14CallsignConsole", "IdModificationConsole", "TechControlConsole",
        "AllianceConsole", "FactionRosterConsole", "OrbitalCannon", "ANPRCRelayAnchor",
        "AU14NetSpliceTarget", "IntrinsicRadioTransmitter", "ActiveRadio",
    ];

    internal void ConfigureDeck(EntityUid grid, string faction)
    {
        if (!TryComp<CMUSericaMooringComponent>(grid, out var mooring) ||
            mooring.Configured || faction is not ("govfor" or "opfor"))
            return;

        mooring.Configured = true;
        var swaps = _prototypes.Index<FactionSwapSetPrototype>("OpforShipSwaps").Swaps;
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (faction == "opfor" && MetaData(uid).EntityPrototype is { } prototype &&
                prototype.ID.StartsWith("CMUSerica", StringComparison.Ordinal) &&
                FindCounterpart(prototype) is { } counterpart)
            {
                var components = new ComponentRegistry();
                foreach (var name in FactionComponents)
                {
                    if (prototype.Components.ContainsKey(name) && counterpart.Components.TryGetValue(name, out var entry))
                        components.Add(name, entry);
                }
                EntityManager.AddComponents(uid, components);
            }

            if (TryComp<AccessReaderComponent>(uid, out var reader) &&
                reader.AccessLists.Any(group => group.Any(level => MapAccess(level) != level)))
            {
                // Preserve AND conditions inside each group and OR conditions between groups.
                var groups = reader.AccessLists.Select(group => group.Select(MapAccess).ToHashSet()).ToList();
                _access.TrySetAccesses((uid, reader), groups, updateOriginal: true);
            }

            if (TryComp<CMAutomatedVendorComponent>(uid, out var vendor))
            {
                vendor.Faction = faction;
                vendor.Access = vendor.Access.Select(MapAccess).Distinct().ToList();
                Dirty(uid, vendor);
            }

            if (HasComp<CMUSericaPoliceCabinetComponent>(uid))
            {
                var bug = faction == "opfor" ? "CMUSericaPoliceBugOpfor" : "CMUSericaPoliceBugGovfor";
                for (var i = 0; i < 2; i++)
                {
                    if (!TrySpawnInContainer(bug, uid, "entity_storage", out _))
                        Log.Error($"Unable to stock {ToPrettyString(uid)} for {faction}.");
                }
            }

            if (HasComp<CMUSericaTabletCabinetComponent>(uid) &&
                !TrySpawnInContainer(faction == "opfor" ? "AU14TabletOpfor" : "AU14TabletGovfor",
                    uid, "entity_storage", out _))
                Log.Error($"Unable to stock {ToPrettyString(uid)} for {faction}.");
        }

        ProtoId<AccessLevelPrototype> MapAccess(ProtoId<AccessLevelPrototype> level)
        {
            var id = faction == "opfor"
                ? level.Id.Replace("AccessGovfor", "AccessOpfor", StringComparison.Ordinal)
                : level.Id.Replace("AccessOpfor", "AccessGovfor", StringComparison.Ordinal);
            return id != level.Id && _prototypes.HasIndex<AccessLevelPrototype>(id) ? id : level;
        }

        EntityPrototype? FindCounterpart(EntityPrototype source)
        {
            if (swaps.TryGetValue(source.ID, out var other))
                return _prototypes.Index(other);
            if (source.Parents == null)
                return null;
            foreach (var parent in source.Parents)
            {
                if (_prototypes.TryIndex<EntityPrototype>(parent, out var proto) && FindCounterpart(proto) is { } match)
                    return match;
            }
            return null;
        }
    }

    private string ShipSide(EntityUid grid) =>
        TryComp<ShipFactionComponent>(grid, out var side) && side.Faction == "opfor" ? "opfor" : "govfor";
}
