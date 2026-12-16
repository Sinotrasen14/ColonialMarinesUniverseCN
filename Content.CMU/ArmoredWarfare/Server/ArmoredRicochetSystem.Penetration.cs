using Content.Shared._RMC14.Vehicle;
using Content.Shared.Projectiles;

namespace Content.Server.CMU14.ArmoredWarfare;

public sealed partial class ArmoredRicochetSystem
{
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

        var impact = EnsureComp<CMUVehicleImpactComponent>(ent);
        impact.Vehicle = tank;
        impact.LocalNormal = strike.HullNormal;
        impact.Zone = strike.Zone;
        impact.Stopped = stopped;
        if (stopped)
            args.Damage = args.Damage * rule.NonPenetrationDamage;

        Log.Info($"Penetration check on {ToPrettyString(tank)}: {strike.Zone} {FaceName(strike.FaceNormal)} " +
                 $"{thickness:0} mm at {slope:0}°, " +
                 $"{incidence:0}° incidence, {effective:0} mm effective against {penetration:0} mm: " +
                 $"{(stopped ? "stopped" : "penetrated")}.");
    }
}
