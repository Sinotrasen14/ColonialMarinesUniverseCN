using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._RMC14.Stamina;
using Content.Shared.CMU14.XenoMutations;
using Robust.Shared.Map;

// What the caste mutations change in the Warlock's abilities.
// ReSharper disable CheckNamespace
namespace Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Warlock;

public sealed partial class CMUXenoWarlockSystem
{
    [Dependency] private RMCStaminaSystem _cmuStamina = default!;

    /// <summary>Ends a shield that something disrupted while it was still intact.</summary>
    private void CMUDisruptShield(Entity<CMUXenoWarlockComponent> warlock)
    {
        // Leaving the map also counts as moving.
        if (HasComp<CMUMutationCautiousMindComponent>(warlock) && !TerminatingOrDeleted(warlock) &&
            Transform(warlock).MapID != MapId.Nullspace)
            DetonatePsychicShield(warlock);
        else
            EndPsychicShield(warlock, false, false);
    }

    /// <summary>The Warlock pressed the button with the shield up. A shield that can move only fades.</summary>
    private void CMUPressShield(Entity<CMUXenoWarlockComponent> warlock)
    {
        if (HasComp<CMUMutationMobileMindComponent>(warlock))
            EndPsychicShield(warlock, false, false);
        else
            DetonatePsychicShield(warlock);
    }

    /// <summary>Takes the shield along with a Warlock that has the mutation, unless there is no room for it.</summary>
    private bool CMUTryMoveShield(Entity<CMUXenoWarlockComponent> warlock, ref MoveEvent args)
    {
        if (!HasComp<CMUMutationMobileMindComponent>(warlock) || args.ParentChanged ||
            Vector2.Distance(args.OldPosition.Position, args.NewPosition.Position) > 1 ||
            !CanStartPsychicShield(warlock, warlock.Comp.PsychicShieldDirection))
            return false;

        var coords = _transform.GetMoverCoordinates(warlock)
            .Offset(GetPsychicShieldCenterOffset(warlock.Comp.PsychicShieldDirection));
        foreach (var segment in warlock.Comp.PsychicShieldSegments)
        {
            if (!TerminatingOrDeleted(segment))
                _transform.SetCoordinates(segment, coords);
        }

        return true;
    }

    private float CMUShieldSpeed(EntityUid warlock)
    {
        return TryComp(warlock, out CMUMutationMobileMindComponent? mobile)
            ? mobile.SpeedMultiplier
            : GetPsychicShieldOwnerMoveSpeedMultiplier();
    }

    private bool CMUDrains(EntityUid? shooter, EntityUid target, [NotNullWhen(true)] out CMUMutationDrainingBlastComponent? drain)
    {
        drain = null;
        return shooter is { } warlock && HasComp<RMCStaminaComponent>(target) && TryComp(warlock, out drain);
    }
}
