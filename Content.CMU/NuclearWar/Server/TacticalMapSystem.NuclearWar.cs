using Content.Shared._RMC14.TacticalMap;
using Content.Shared.CMU14.NuclearWar;

namespace Content.Server._RMC14.TacticalMap;

public sealed partial class TacticalMapSystem
{
    private bool RefreshNuclearObjectiveBlip(EntityUid uid, TacticalMapComponent map,
        Dictionary<int, TacticalMapBlip> blips)
    {
        if (!HasComp<CMUNuclearMarkerComponent>(uid))
            return false;

        // An objective can be moved after a faction publishes its map.
        if (FindBlipInMap(uid.Id, map) is { } blip)
            blips[uid.Id] = blip;
        else
            blips.Remove(uid.Id);

        return true;
    }
}
