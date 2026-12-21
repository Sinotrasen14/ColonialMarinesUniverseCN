using Content.Shared.CMU14.NuclearWar;
using Robust.Client.GameObjects;

namespace Content.Client.CMU14.NuclearWar;

/// <summary>Tints reactors light purple while the hive has them corrupted.</summary>
public sealed class CMUCorruptedReactorVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly Color Tint = Color.FromHex("#D8B4FE");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CMUCorruptedReactorComponent, ComponentStartup>((uid, _, _) => SetTint(uid, Tint));
        SubscribeLocalEvent<CMUCorruptedReactorComponent, ComponentShutdown>((uid, _, _) => SetTint(uid, Color.White));
    }

    private void SetTint(EntityUid uid, Color color)
    {
        if (TryComp(uid, out SpriteComponent? sprite))
            _sprite.SetColor((uid, sprite), color);
    }
}
