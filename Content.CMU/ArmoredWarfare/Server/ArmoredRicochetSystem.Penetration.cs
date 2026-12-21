using Content.Shared._RMC14.Vehicle;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;

namespace Content.Server.CMU14.ArmoredWarfare;

public sealed partial class ArmoredRicochetSystem
{
    private void OnArmoredHullDamage(Entity<TankCookOffComponent> ent, ref DamageModifyEvent args)
    {
        if (_rules.ActiveRule() is not { } rule)
            return;

        float? hullFraction = null;
        if (args.Tool is { } shell)
        {
            if (TryComp(shell, out MetaDataComponent? meta) && meta.EntityPrototype?.ID is { } id &&
                rule.HullDamageFractions.TryGetValue(id, out var fraction))
                hullFraction = fraction;

            if (TryComp(shell, out CMUArmoredRicochetRollComponent? rolls) &&
                rolls.MarginalPenetrations.Contains(ent.Owner) &&
                TryComp(shell, out TankCookOffProjectileComponent? round))
            {
                hullFraction = (hullFraction ?? round.HullFraction) * rule.MarginalPenetrationDamage;
            }
        }

        _hardpoints.ApplyArmoredImpactHullDamage(ent.Owner, args, hullFraction);
    }

    /// <summary>
    ///     Just before a tank shell lands on a tank, weighs its penetration against the struck face's effective
    ///     thickness. A round the armor stops keeps only a fraction of its damage, and the impact it records spares the
    ///     tank the hull chunk and the cook-off roll a penetrating hit would bring.
    /// </summary>
    private void OnBeforeShellHit(Entity<TankCookOffProjectileComponent> ent, ref BeforeProjectileHitEvent args)
    {
        var tank = args.Target;
        if (_rules.ActiveRule() is not { } rule || !HasComp<TankCookOffComponent>(tank) ||
            MetaData(ent).EntityPrototype?.ID is not { } id || !rule.Penetration.TryGetValue(id, out var penetration) ||
            TryComp(ent, out ProjectileComponent? projectile) && FiringVehicle(projectile) == tank ||
            !TryStrike(tank, ent, rule, false, out var strike))
            return;

        var (thickness, slope) = _rules.FaceArmor(rule, tank, strike.Zone, strike.FaceNormal);
        var incidence = ArmoredBallistics.Incidence(strike.FaceVelocity, strike.FaceNormal);
        var angle = ArmoredBallistics.EffectiveAngle(slope, incidence);
        var effective = ArmoredBallistics.EffectiveThickness(thickness, angle);
        var stopped = penetration < effective;
        var marginal = !stopped && effective * rule.MarginalPenetrationThreshold > penetration;

        var rolls = EnsureComp<CMUArmoredRicochetRollComponent>(ent);
        if (marginal)
            rolls.MarginalPenetrations.Add(tank);
        else
            rolls.MarginalPenetrations.Remove(tank);

        var impact = EnsureComp<CMUVehicleImpactComponent>(ent);
        impact.Vehicle = tank;
        impact.LocalNormal = strike.HullNormal;
        impact.Zone = strike.Zone;
        impact.Stopped = stopped;
        if (stopped)
        {
            args.Damage = args.Damage * rule.NonPenetrationDamage;
            // Installed plates cover the hull band only. Charge wear once per round on each vehicle.
            if (strike.Zone == VehicleHitZone.Middle && rule.NonPenetrationArmorDamageFraction > 0f &&
                _hardpoints.CMUTryGetIntactArmor(tank, out var armor) &&
                TryComp(armor, out HardpointIntegrityComponent? armorIntegrity) &&
                rolls.ArmorWearApplied.Add(tank))
            {
                var wear = armorIntegrity.MaxIntegrity * Math.Clamp(rule.NonPenetrationArmorDamageFraction, 0f, 1f);
                _hardpoints.DamageHardpoint(tank, armor, wear, armorIntegrity);
            }
        }
        else if (marginal)
            args.Damage = args.Damage * rule.MarginalPenetrationDamage;

        Log.Info($"Penetration check on {ToPrettyString(tank)}: {strike.Zone} {FaceName(strike.FaceNormal)} " +
                 $"{thickness:0} mm at {slope:0}°, " +
                 $"{incidence:0}° incidence, {effective:0} mm effective against {penetration:0} mm: " +
                 $"{(stopped ? "stopped" : marginal ? "marginal penetration" : "penetrated")}.");
    }
}
