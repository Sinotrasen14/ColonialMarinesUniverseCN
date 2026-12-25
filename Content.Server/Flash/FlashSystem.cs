using Robust.Shared.GameObjects.Components;
using Robust.Shared.Timing;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Timing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Server.Flash;

public sealed partial class FlashSystem : SharedFlashSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    [SubscribeLocalEvent(after: [typeof(UseDelayOnMeleeHitSystem)])]
    private void OnCMFlashMeleeHitClearDelay(Entity<FlashComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || !args.HitEntities.Any())
            return;

        if (!TryComp<MetaDataComponent>(ent, out var meta) || meta.EntityPrototype?.ID != "CMFlash")
            return;

        if (!TryComp<UseDelayComponent>(ent, out var useDelay))
            return;

        if (!useDelay.Delays.TryGetValue(_useDelay.DefaultId, out var info))
            return;

        useDelay.Delays[_useDelay.DefaultId] = new UseDelayInfo(
            info.Length,
            _timing.CurTime,
            TimeSpan.Zero);

        Dirty(ent.Owner, useDelay);
    }
}
