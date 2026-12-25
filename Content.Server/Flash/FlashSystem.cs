using System.Linq;
using Robust.Shared.GameObjects.Components;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server.Flash;

public sealed partial class FlashSystem : SharedFlashSystem
{
    [SubscribeLocalEvent(after: [typeof(UseDelayOnMeleeHitSystem)])]
    private void OnCMFlashMeleeHitClearDelay(Entity<FlashComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || !args.HitEntities.Any())
            return;

        if (!TryComp<MetaDataComponent>(ent, out var meta) || meta.EntityPrototype?.ID != "CMFlash")
            return;

        // Remove the inherited UseDelay component so the next melee swing isn't blocked.
        // The parent Flash prototype has UseDelay delay: 4 + UseDelayOnMeleeHit, which
        // re-applies a cooldown after every melee hit. CMFlash should have no cooldown.
        EntityManager.RemoveComponent<UseDelayComponent>(ent.Owner);
    }
}
