using System.Numerics;
using Content.Shared.Camera;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Network;

namespace Content.Shared.CMU14.ArmoredWarfare;

public static class ArmoredRules
{
    public const float CrewViewZoom = 3f;
    public const float TurretDegreesPerSecond = 50f;

    /// <summary>Map bearing of a world direction: north 0°, clockwise, so east is 90°.</summary>
    public static float Bearing(Vector2 direction)
    {
        var degrees = MathHelper.RadiansToDegrees(MathF.Atan2(direction.X, direction.Y));
        return degrees < 0 ? degrees + 360f : degrees;
    }
}

/// <summary>
///     Present on a crew member while they look out of a tank under the Armored Warfare rules: the view
///     zooms out to <see cref="Zoom"/> and PVS widens to match.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(ArmoredCrewViewSystem))]
public sealed partial class CMUArmoredCrewViewComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Vehicle;

    [DataField, AutoNetworkedField]
    public float Zoom = ArmoredRules.CrewViewZoom;

    public Vector2 PreviousZoom = Vector2.One;
    public Vector2 PreviousMaxZoom = Vector2.One;
}

public sealed partial class ArmoredCrewViewSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUArmoredCrewViewComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<CMUArmoredCrewViewComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<CMUArmoredCrewViewComponent, GetEyePvsScaleEvent>(OnGetPvsScale);
    }

    /// <summary>Starts or retargets the crew view; the server decides who has it.</summary>
    public void SetVehicle(EntityUid user, EntityUid vehicle, float zoom)
    {
        var view = EnsureComp<CMUArmoredCrewViewComponent>(user);
        if (view.Vehicle == vehicle && MathHelper.CloseTo(view.Zoom, zoom))
            return;

        view.Vehicle = vehicle;
        view.Zoom = zoom;
        Dirty(user, view);
        ApplyZoom((user, view));
    }

    private void OnStartup(Entity<CMUArmoredCrewViewComponent> ent, ref ComponentStartup args)
    {
        if (_net.IsClient || !TryComp(ent, out ContentEyeComponent? eye))
            return;

        ent.Comp.PreviousZoom = eye.TargetZoom;
        ent.Comp.PreviousMaxZoom = eye.MaxZoom;
        ApplyZoom(ent);
    }

    private void OnShutdown(Entity<CMUArmoredCrewViewComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsClient || TerminatingOrDeleted(ent) || !HasComp<ContentEyeComponent>(ent))
            return;

        _contentEye.SetMaxZoom(ent, ent.Comp.PreviousMaxZoom);
        _contentEye.SetZoom(ent, ent.Comp.PreviousZoom);
        _contentEye.UpdatePvsScale(ent);
    }

    private void ApplyZoom(Entity<CMUArmoredCrewViewComponent> ent)
    {
        if (_net.IsClient || !HasComp<ContentEyeComponent>(ent))
            return;

        var zoom = new Vector2(ent.Comp.Zoom);
        _contentEye.SetMaxZoom(ent, zoom);
        _contentEye.SetZoom(ent, zoom);
        _contentEye.UpdatePvsScale(ent);
    }

    private void OnGetPvsScale(Entity<CMUArmoredCrewViewComponent> ent, ref GetEyePvsScaleEvent args)
    {
        // Same estimate as xeno zoom: grow the PVS radius with the view, keeping its ~20% overhead.
        const float pvsOverheadEstimate = 0.2f;
        var scale = (ent.Comp.Zoom + pvsOverheadEstimate) / (1 + pvsOverheadEstimate);
        args.Scale += MathF.Max(0, scale - 1);
    }
}
