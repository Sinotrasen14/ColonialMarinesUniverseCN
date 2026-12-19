using System.Numerics;
using Content.Client.Viewport;
using Content.Shared._RMC14.Vehicle;
using Content.Shared.CMU14.ArmoredWarfare;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client.CMU14.ArmoredWarfare;

/// <summary>Which tank post the local player holds and where it is looking, shared by the crew overlays.</summary>
public sealed partial class ArmoredLookSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VehicleTurretSystem _turrets = default!;

    private EntityUid? _observer;
    private EntityUid? _observerVehicle;
    private Angle _observerAngle;

    public override void FrameUpdate(float frameTime)
    {
        if (_player.LocalEntity is not { } local || !TryComp(local, out CMUArmoredCrewViewComponent? view) ||
            view.Post != ArmoredPost.Commander || view.Vehicle is not { } vehicle || !Exists(vehicle))
        {
            _observer = null;
            _observerVehicle = null;
            return;
        }

        if (_observer != local || _observerVehicle != vehicle)
        {
            _observer = local;
            _observerVehicle = vehicle;
            _observerAngle = _transform.GetWorldRotation(vehicle);
        }

        if (MouseFrom(vehicle) is not { } toMouse)
            return;

        _observerAngle = ArmoredRules.StepObserverAngle(_observerAngle, Angle.FromWorldVec(toMouse), frameTime);
    }

    /// <summary>
    ///     The post <paramref name="user"/> holds in the tank they look out of, and the world direction it looks:
    ///     the gunner along the turret, the driver always along the hull, and the commander's vision block turning
    ///     towards the cursor at a limited speed.
    /// </summary>
    public bool TryGetLook(EntityUid user, out ArmoredPost post, out EntityUid vehicle, out Vector2 direction)
    {
        post = ArmoredPost.Commander;
        vehicle = default;
        direction = default;
        if (!TryComp(user, out CMUArmoredCrewViewComponent? view) || view.Vehicle is not { } tank || !Exists(tank))
            return false;

        vehicle = tank;
        post = view.Post;
        var hull = _transform.GetWorldRotation(tank);
        if (post == ArmoredPost.Driver)
        {
            direction = hull.ToWorldVec();
            return true;
        }

        if (post == ArmoredPost.Gunner && MainTurret(tank) is { } turret)
        {
            direction = (hull + turret.WorldRotation).ToWorldVec();
            return true;
        }

        if (post == ArmoredPost.Commander)
        {
            if (!MouseInGameViewport())
                return false;

            direction = _observer == user && _observerVehicle == tank
                ? _observerAngle.ToWorldVec()
                : hull.ToWorldVec();
            return true;
        }

        if (MouseFrom(tank) is not { } toMouse)
            return false;

        direction = toMouse;
        return true;
    }

    /// <summary>The world offset from the tank to the cursor.</summary>
    public Vector2? MouseFrom(EntityUid vehicle)
    {
        if (!MouseInGameViewport())
            return null;

        var mouse = _eye.ScreenToMap(_input.MouseScreenPosition);
        var origin = _transform.GetMapCoordinates(vehicle);
        if (mouse.MapId != origin.MapId)
            return null;

        var offset = mouse.Position - origin.Position;
        return offset.LengthSquared() > 0.01f ? offset : null;
    }

    private bool MouseInGameViewport()
    {
        var mouse = _input.MouseScreenPosition;
        if (!mouse.IsValid || _ui.MouseGetControl(mouse) is not IViewportControl control ||
            !ReferenceEquals(control, _eye.MainViewport))
            return false;

        if (control is not ScalingViewport viewport)
            return true;

        if (!Matrix3x2.Invert(viewport.GetLocalToScreenMatrix(), out var inverse))
            return false;

        var pixel = Vector2.Transform(mouse.Position, inverse);
        var size = viewport.ViewportSize * viewport.CurrentRenderScale;
        return pixel.X >= 0f && pixel.Y >= 0f && pixel.X < size.X && pixel.Y < size.Y;
    }

    /// <summary>The crew-aimed main turret on the tank.</summary>
    public VehicleTurretComponent? MainTurret(EntityUid vehicle)
    {
        var turrets = EntityQueryEnumerator<VehicleTurretComponent>();
        while (turrets.MoveNext(out var uid, out var turret))
        {
            if (turret.RotateToCursor && _turrets.TryGetVehicle(uid, out var owner) && owner == vehicle)
                return turret;
        }

        return null;
    }
}
