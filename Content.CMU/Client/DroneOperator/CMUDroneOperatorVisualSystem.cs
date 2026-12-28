using System.Numerics;
using Content.Shared.CMU14.DroneOperator;
using Robust.Client.Animations;
using Robust.Client.GameObjects;

namespace Content.Client.CMU14.DroneOperator;

public sealed partial class CMUDroneOperatorVisualSystem : EntitySystem
{
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string TransferShakeKey = "cmu-drone-transfer-shake";
    private const float ShakeAmplitude = 0.1f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<CMUDroneAndroidShakeEvent>(OnDroneAndroidShake);
        SubscribeLocalEvent<CMUDroneTransferShakeComponent, AnimationCompletedEvent>(OnShakeCompleted);
    }

    private void OnDroneAndroidShake(CMUDroneAndroidShakeEvent ev)
    {
        if (GetEntity(ev.Drone) is { Valid: true } drone)
            PlayShake(drone, ev.Duration);
    }

    internal void PlayShake(EntityUid drone, float duration)
    {
        if (TerminatingOrDeleted(drone) ||
            !TryComp<SpriteComponent>(drone, out var sprite))
        {
            return;
        }

        var player = EnsureComp<AnimationPlayerComponent>(drone);
        if (_animation.HasRunningAnimation(player, TransferShakeKey))
            _animation.Stop((drone, player), TransferShakeKey);

        // A transfer can overlap a fall, water immersion or another whole-sprite animation.
        // Never capture that temporary offset as a combat drone's permanent body position.
        var state = EnsureComp<CMUDroneTransferShakeComponent>(drone);
        state.HullOnly = _sprite.LayerMapTryGet((drone, sprite), "hull", out var layer, false);
        var start = state.OriginalOffset = state.HullOnly ? sprite.LayerData[layer].Offset : sprite.Offset;
        var interval = MathF.Max(0.01f, duration) * 0.25f;
        AnimationTrackProperty track = state.HullOnly
            ? new HullShakeTrack(_sprite)
            : new AnimationTrackComponentProperty
            {
                ComponentType = typeof(SpriteComponent),
                Property = nameof(SpriteComponent.Offset),
            };
        track.KeyFrames.Add(new(start, 0f));
        track.KeyFrames.Add(new(start + new Vector2(ShakeAmplitude, 0f), interval));
        track.KeyFrames.Add(new(start + new Vector2(-ShakeAmplitude, 0f), interval));
        track.KeyFrames.Add(new(start + new Vector2(ShakeAmplitude * 0.5f, 0f), interval));
        track.KeyFrames.Add(new(start, interval));
        var animation = new Animation
        {
            Length = TimeSpan.FromSeconds(interval * 4),
            AnimationTracks = { track },
        };
        _animation.Play((drone, player), animation, TransferShakeKey);
    }

    private void OnShakeCompleted(Entity<CMUDroneTransferShakeComponent> ent, ref AnimationCompletedEvent args)
    {
        if (args.Key != TransferShakeKey)
            return;

        // Stopping an animation does not restore its last keyframe. Restore before a new transfer starts.
        if (TryComp<SpriteComponent>(ent, out var sprite))
        {
            if (ent.Comp.HullOnly)
                _sprite.LayerSetOffset((ent, sprite), "hull", ent.Comp.OriginalOffset);
            else
                _sprite.SetOffset((ent, sprite), ent.Comp.OriginalOffset);
        }

        RemComp<CMUDroneTransferShakeComponent>(ent);
    }

    private sealed class HullShakeTrack(SpriteSystem sprites) : AnimationTrackProperty
    {
        protected override void ApplyProperty(object context, object value)
        {
            sprites.LayerSetOffset((EntityUid) context, "hull", (Vector2) value);
        }
    }
}
