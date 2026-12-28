using Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;
using Content.Shared.CMU14.Xenomorphs.Hive;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem
{
    [Dependency] private CMUXenoShrikeSystem _shrike = default!;

    /// <summary>Lets this xeno also evolve into <paramref name="caste"/> for free, for castes only some game modes allow.</summary>
    public void CMUAddEvolution(Entity<XenoEvolutionComponent?> xeno, EntProtoId caste)
    {
        if (!Resolve(xeno, ref xeno.Comp, false) || xeno.Comp.EvolvesToWithoutPoints.Contains(caste))
            return;

        xeno.Comp.EvolvesToWithoutPoints.Add(caste);
        Dirty(xeno, xeno.Comp);
    }

    /// <summary>The game mode keeps this hive from having a Queen for now.</summary>
    private bool CMUQueenLocked(EntityUid? hive) => TryComp(hive, out CMUHiveQuotaComponent? quota) && quota.QueenLocked;

    private bool CMUQueenLockedPopup(EntityUid xeno, EntityPrototype caste, EntityUid? hive, bool doPopup)
    {
        if (!caste.HasComp<XenoEvolutionGranterComponent>(_compFactory) || !CMUQueenLocked(hive))
            return true;

        if (doPopup)
            _popup.PopupEntity(Loc.GetString("cmu-xeno-evolution-failed-queen-locked"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    /// <summary>A hive has to wait a while after its Shrike dies.</summary>
    private bool CMUShrikeCooldownPopup(EntityUid xeno, EntityPrototype caste, EntityUid? hive, bool doPopup)
    {
        if (!caste.HasComp<CMUXenoShrikeComponent>(_compFactory))
            return true;

        var left = _shrike.GetRespawnCooldown(hive);
        if (left <= TimeSpan.Zero)
            return true;

        if (doPopup)
        {
            _popup.PopupEntity(
                Loc.GetString("cmu-xeno-shrike-recent-death", ("minutes", left.Minutes), ("seconds", left.Seconds)),
                xeno,
                xeno,
                PopupType.MediumCaution);
        }

        return false;
    }
}
