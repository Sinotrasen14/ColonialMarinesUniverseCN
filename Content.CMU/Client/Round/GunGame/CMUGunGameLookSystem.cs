using Content.Shared.CMU14.Round.GunGame;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.Round.GunGame;

public sealed partial class CMUGunGameLookSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CMUGunGameOutfitComponent, AfterAutoHandleStateEvent>(OnOutfit);
    }

    public void SelectLook(CMUGunGameLook look) => RaiseNetworkEvent(new CMUGunGameLookRequest(look));

    public void ApplyTints(EntityUid uid, CMUGunGameLook look)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        Tint("CMUGunGame-jumpsuit", look.Uniform);
        Tint("CMUGunGame-outerClothing", look.Jacket);
        Tint("CMUGunGame-head", look.Head);
        Tint("CMUGunGame-mask", look.Mask);
        Tint("CMUGunGame-eyes", look.Eyes);
        Tint("CMUGunGame-shoes", look.Shoes);
        Tint("CMUGunGame-gloves", look.Gloves);

        void Tint(string key, CMUGunGameGarment garment)
        {
            if (_sprites.LayerMapTryGet((uid, sprite), key, out var index, false))
                _sprites.LayerSetColor((uid, sprite), index, garment.Color);
        }
    }

    private void OnOutfit(Entity<CMUGunGameOutfitComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Apply(ent, ent.Comp.Look);
    }

    // Draw at the usual clothing layer positions, leaving inventory slots and item effects untouched.
    public void Apply(EntityUid uid, CMUGunGameLook look)
    {
        if (!look.IsValid || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        Draw("jumpsuit", "equipped-INNERCLOTHING", look.Uniform, CMUGunGameStyles.Uniform);
        Draw("outerClothing", "equipped-OUTERCLOTHING", look.Jacket, CMUGunGameStyles.Jacket);
        Draw("head", "equipped-HELMET", look.Head, CMUGunGameStyles.Head);
        Draw("mask", "equipped-MASK", look.Mask, CMUGunGameStyles.Mask);
        Draw("eyes", "equipped-EYES", look.Eyes, CMUGunGameStyles.Eyes);
        Draw("shoes", "equipped-FEET", look.Shoes, CMUGunGameStyles.Shoes);
        Draw("gloves", "equipped-HAND", look.Gloves, CMUGunGameStyles.Gloves);

        void Draw(string slot, string state, CMUGunGameGarment garment, (string Name, string? Sprite)[] choices)
        {
            var path = choices[garment.Style].Sprite;
            var key = $"CMUGunGame-{slot}";
            _sprites.RemoveLayer((uid, sprite), key, false);
            if (path == null)
                return;

            var spec = new SpriteSpecifier.Rsi(new ResPath($"{path}.rsi"), state);
            int? index = _sprites.LayerMapTryGet((uid, sprite), slot, out var anchor, false) ? anchor + 1 : null;
            var layer = _sprites.AddLayer((uid, sprite), spec, index);
            _sprites.LayerMapSet((uid, sprite), key, layer);
            _sprites.LayerSetColor((uid, sprite), key, garment.Color);
        }
    }
}
