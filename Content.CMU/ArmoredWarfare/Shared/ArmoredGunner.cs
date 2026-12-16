using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.Input;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared.CMU14.ArmoredWarfare;

/// <summary>
///     A tank gunner under the Armored Warfare rules: whether they are aiming, and the spread their shots take.
///     Spreads are half-angles in degrees.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(ArmoredGunnerSystem))]
public sealed partial class CMUArmoredGunnerComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Aiming;

    /// <summary>When the last switch began, shifted so a switch mid-transition continues from where it was.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan AimChanged;

    [DataField, AutoNetworkedField]
    public float NormalSpread;

    [DataField, AutoNetworkedField]
    public float AimSpread;

    [DataField, AutoNetworkedField]
    public float MovingSpread;

    [DataField, AutoNetworkedField]
    public float MaxSpread;

    /// <summary>The height band the gunner lays the gun on: turret, hull or running gear.</summary>
    [DataField, AutoNetworkedField]
    public VehicleHitZone AimHeight = VehicleHitZone.Middle;
}

/// <summary>
///     Asks to switch aim. The key's handler sends this instead of passing the key on, since a key a local
///     handler consumes never reaches the server, and passing it on would also fire the key's other uses.
/// </summary>
[Serializable, NetSerializable]
public sealed class CMUArmoredToggleAimEvent : EntityEventArgs;

/// <summary>Asks to lay the gun on the next height band, sent the same way as <see cref="CMUArmoredToggleAimEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class CMUArmoredCycleAimHeightEvent : EntityEventArgs;

/// <summary>Names of the height bands a tank gunner can lay the gun on.</summary>
public static class ArmoredHeights
{
    public static string LocId(VehicleHitZone zone) => zone switch
    {
        VehicleHitZone.Upper => "cmu-armored-height-upper",
        VehicleHitZone.Lower => "cmu-armored-height-lower",
        _ => "cmu-armored-height-middle",
    };
}

/// <summary>The height band a tank's shell was fired at, carried to wherever it lands.</summary>
[RegisterComponent]
public sealed partial class CMUArmoredShotHeightComponent : Component
{
    public VehicleHitZone Height = VehicleHitZone.Middle;
}

/// <summary>A tank's main weapon while the rule set scatters its shots by the gunner's spread.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUArmoredCannonComponent : Component
{
    /// <summary>The band the gunner chose for the shot being fired, stamped on its shells as they leave.</summary>
    public VehicleHitZone FiringHeight = VehicleHitZone.Middle;
}

public sealed partial class ArmoredGunnerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VehicleTurretSystem _turrets = default!;

    public static readonly TimeSpan AimTime = TimeSpan.FromSeconds(1);
    private const float MovingSpeed = 0.1f;

    public override void Initialize()
    {
        SubscribeAllEvent<CMUArmoredToggleAimEvent>(OnToggleAimRequest);
        SubscribeAllEvent<CMUArmoredCycleAimHeightEvent>(OnCycleAimHeightRequest);
        SubscribeLocalEvent<CMUArmoredCannonComponent, AmmoShotEvent>(OnCannonAmmoShot);
        SubscribeLocalEvent<CMUArmoredCannonComponent, AttemptShootEvent>(OnCannonAttemptShoot,
            after: [typeof(VehicleTurretSystem), typeof(VehicleTurretMuzzleSystem)]);

        CommandBinds.Builder
            .Bind(CMUKeyFunctions.CMUArmoredToggleAim,
                new GunnerKeyHandler<CMUArmoredToggleAimEvent>(() => new CMUArmoredToggleAimEvent()))
            .Bind(CMUKeyFunctions.CMUArmoredCycleAimHeight,
                new GunnerKeyHandler<CMUArmoredCycleAimHeightEvent>(() => new CMUArmoredCycleAimHeightEvent()))
            .Register<ArmoredGunnerSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<ArmoredGunnerSystem>();
    }

    public void SetSpreads(Entity<CMUArmoredGunnerComponent> ent, float normal, float aim, float moving, float max)
    {
        var comp = ent.Comp;
        if (MathHelper.CloseTo(comp.NormalSpread, normal) && MathHelper.CloseTo(comp.AimSpread, aim) &&
            MathHelper.CloseTo(comp.MovingSpread, moving) && MathHelper.CloseTo(comp.MaxSpread, max))
            return;

        comp.NormalSpread = normal;
        comp.AimSpread = aim;
        comp.MovingSpread = moving;
        comp.MaxSpread = max;
        Dirty(ent);
    }

    /// <summary>How far into aiming the gunner is, from 0 (normal) to 1 (fully aimed).</summary>
    public float AimFraction(CMUArmoredGunnerComponent gunner)
    {
        var progress = Math.Clamp((float) ((_timing.CurTime - gunner.AimChanged) / AimTime), 0f, 1f);
        return gunner.Aiming ? progress : 1f - progress;
    }

    public static bool IsMoving(GridVehicleMoverComponent? mover) =>
        mover != null && MathF.Abs(mover.CurrentSpeed) > MovingSpeed;

    /// <summary>The spread half-angle a shot fired now would take, in degrees.</summary>
    public float Spread(CMUArmoredGunnerComponent gunner, EntityUid vehicle)
    {
        var spread = MathHelper.Lerp(gunner.NormalSpread, gunner.AimSpread, AimFraction(gunner));
        if (IsMoving(CompOrNull<GridVehicleMoverComponent>(vehicle)))
            spread += gunner.MovingSpread;

        return Math.Clamp(spread, 0f, MathF.Max(gunner.MaxSpread, 0f));
    }

    private void OnToggleAimRequest(CMUArmoredToggleAimEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user)
            TryToggleAim(user);
    }

    private void OnCycleAimHeightRequest(CMUArmoredCycleAimHeightEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user || !TryComp(user, out CMUArmoredGunnerComponent? gunner))
            return;

        gunner.AimHeight = gunner.AimHeight switch
        {
            VehicleHitZone.Upper => VehicleHitZone.Middle,
            VehicleHitZone.Middle => VehicleHitZone.Lower,
            _ => VehicleHitZone.Upper,
        };
        Dirty(user, gunner);
    }

    /// <summary>Stamps each shell leaving the gun with the band its gunner chose.</summary>
    private void OnCannonAmmoShot(Entity<CMUArmoredCannonComponent> ent, ref AmmoShotEvent args)
    {
        foreach (var shell in args.FiredProjectiles)
        {
            EnsureComp<CMUArmoredShotHeightComponent>(shell).Height = ent.Comp.FiringHeight;
        }
    }

    private bool TryToggleAim(EntityUid user)
    {
        if (!TryComp(user, out CMUArmoredGunnerComponent? gunner))
            return false;

        // Turning back mid-transition continues from the current point instead of restarting.
        var progress = Math.Clamp((float) ((_timing.CurTime - gunner.AimChanged) / AimTime), 0f, 1f);
        gunner.Aiming = !gunner.Aiming;
        gunner.AimChanged = _timing.CurTime - AimTime * (1f - progress);
        Dirty(user, gunner);
        return true;
    }

    private void OnCannonAttemptShoot(Entity<CMUArmoredCannonComponent> ent, ref AttemptShootEvent args)
    {
        if (args.Cancelled || args.ToCoordinates is not { } to ||
            !TryComp(args.User, out CMUArmoredGunnerComponent? gunner) ||
            !_turrets.TryGetVehicle(ent, out var vehicle))
            return;

        ent.Comp.FiringHeight = gunner.AimHeight;

        var spread = Spread(gunner, vehicle);
        var from = _transform.ToMapCoordinates(args.FromCoordinates);
        var target = _transform.ToMapCoordinates(to);
        if (spread <= 0f || from.MapId != target.MapId)
            return;

        // Seeded by tick and gun so the client predicts the same scatter the server fires.
        var random = new System.Random(HashCode.Combine((int) _timing.CurTick.Value, GetNetEntity(ent).Id));
        var offset = new Angle(MathHelper.DegreesToRadians((float) (random.NextDouble() * 2 - 1) * spread));
        var scattered = new MapCoordinates(from.Position + offset.RotateVec(target.Position - from.Position), from.MapId);
        args = args with { ToCoordinates = _transform.ToCoordinates(ent.Owner, scattered) };
    }

    /// <summary>
    ///     A tank gunner's key: for anyone who is not a tank gunner it passes the key on to its other bindings. For a
    ///     gunner it sends its request as a predicted event instead, since a key a local handler consumes never
    ///     reaches the server.
    /// </summary>
    // A factory rather than new T(): that compiles to Activator, which the client sandbox forbids.
    private sealed class GunnerKeyHandler<T>(Func<T> request) : InputCmdHandler where T : EntityEventArgs
    {
        public override bool HandleCmdMessage(IEntityManager entManager, ICommonSession? session,
            IFullInputCmdMessage message)
        {
            if (message.State != BoundKeyState.Down || session?.AttachedEntity is not { } user ||
                !entManager.HasComponent<CMUArmoredGunnerComponent>(user))
                return false;

            entManager.RaisePredictiveEvent(request());
            return true;
        }
    }
}
