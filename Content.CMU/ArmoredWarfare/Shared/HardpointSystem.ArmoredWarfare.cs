using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;

namespace Content.Shared._RMC14.Vehicle;

public sealed partial class HardpointSystem
{
    /// <summary>
    ///     Spends an armored warfare penetration before the ordinary vehicle damage handler runs. The existing
    ///     per-projectile hit record prevents that handler from applying the same hull chunk a second time.
    /// </summary>
    public void ApplyArmoredImpactHullDamage(EntityUid vehicle, DamageModifyEvent args, float? hullFraction)
    {
        if (_net.IsClient || args.Impact.Delivery != DamageImpactDelivery.Projectile ||
            args.Tool is not { } shell || !TryComp(shell, out TankCookOffProjectileComponent? round) ||
            round.HullFraction is not > 0f ||
            !TryComp(vehicle, out TankCookOffComponent? tank) || !tank.Enabled || !IsVehicleFrame(vehicle) ||
            !TryComp(vehicle, out HardpointIntegrityComponent? frame) || frame.DestroyedBeyondRepair ||
            frame.MaxIntegrity <= 0f || !TryComp(vehicle, out HardpointSlotsComponent? hardpoints) ||
            !TryComp(vehicle, out ItemSlotsComponent? itemSlots))
            return;

        if (TryComp(shell, out CMUVehicleImpactComponent? impact) && impact.Vehicle == vehicle)
        {
            if (impact.Stopped)
                return;
        }
        else if (hullFraction == null)
            return;

        var multiplier = GetVehicleIncomingDamageMultiplier(args.Origin, args.Tool);
        var damage = multiplier > 1f ? ScaleDamage(args.Damage, multiplier) : args.Damage;
        var totalDamage = damage.GetTotal().Float();
        if (totalDamage <= 0f)
            return;

        var targets = new List<EntityUid>();
        CollectHullDamageTargets(vehicle, hardpoints, itemSlots, targets, includeWheels: true);
        var preferred = CMUPartsForImpactZone(vehicle, targets, shell);
        var hasPreferred = !ReferenceEquals(preferred, targets);
        if (impact != null && impact.Vehicle == vehicle && impact.Zone != VehicleHitZone.Middle &&
            CMUTryGetIntactArmor(vehicle, out var armor) && targets.Contains(armor))
        {
            if (!hasPreferred)
            {
                preferred = new List<EntityUid>();
                hasPreferred = true;
            }

            if (!preferred.Contains(armor))
                preferred.Add(armor);
        }

        if ((!hasPreferred && hullFraction == null) || !round.ChunkedVehicles.Add(vehicle))
            return;

        var remaining = frame.MaxIntegrity * Math.Clamp(hullFraction ?? round.HullFraction.Value, 0f, 1f);
        if (!hasPreferred)
        {
            ApplyHullChunk(vehicle, frame, remaining);
            TryTriggerVehicleStructuralFailure(vehicle, totalDamage);
            return;
        }

        preferred.Sort((a, b) => Comp<HardpointIntegrityComponent>(a).Integrity.CompareTo(
            Comp<HardpointIntegrityComponent>(b).Integrity));
        for (var i = 0; i < preferred.Count && remaining > 0.01f; i++)
        {
            var part = preferred[i];
            var integrity = Comp<HardpointIntegrityComponent>(part);
            var dealt = MathF.Min(remaining / (preferred.Count - i), integrity.Integrity);
            if (DamageHardpoint(vehicle, part, dealt, integrity))
                remaining -= dealt;
        }

        RefreshVehicleFrameIntegrityFromHardpoints(vehicle, hardpoints, itemSlots);
        if (remaining > 0.01f)
            ApplyHullChunk(vehicle, frame, remaining);

        TryTriggerVehicleStructuralFailure(vehicle, totalDamage);
    }
}
