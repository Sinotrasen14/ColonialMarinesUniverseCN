using Content.Server.CMU14.Ship.Serica;
using Content.Shared._RMC14.Dropship;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14;

public sealed partial class USSBushGrenadeRestrictionSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> GrenadeTag = "Grenade";
    private static readonly ProtoId<TagPrototype> HandGrenadeTag = "HandGrenade";
    private const string USSBushGridName = "USSBush";
    private const string USSBushDisplayName = "USS George W. Bush";

    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tag = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TimerTriggerComponent, AttemptTriggerEvent>(OnAttemptTimerTrigger);
        SubscribeLocalEvent<DropshipHijackStartEvent>(OnDropshipHijackStart);
    }

    private void OnAttemptTimerTrigger(Entity<TimerTriggerComponent> ent, ref AttemptTriggerEvent args)
    {
        if (args.Key != null && !ent.Comp.KeysIn.Contains(args.Key))
            return;

        if (args.User is not { } user || !IsGrenade(ent) ||
            Transform(user).GridUid is not { } grid || HasComp<USSBushGrenadesUnlockedComponent>(grid))
            return;

        var message = "rmc-grenade-blocked-before-hijack";
        if (TryComp<CMUSericaDeckComponent>(grid, out var deck))
        {
            if (deck.Grounded)
                return;
            message = "cmu-serica-grenade-locked";
        }
        else if (!IsUSSBush(grid))
            return;

        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString(message), user, user, PopupType.SmallCaution);
    }

    private void OnDropshipHijackStart(ref DropshipHijackStartEvent ev)
    {
        // Only a hijack aimed at this Serica unlocks all four of its decks.
        if (TryComp<DropshipComponent>(ev.Dropship, out var shuttle) &&
            TryComp<TransformComponent>(shuttle.Destination, out var marker) &&
            marker.GridUid is { } target && HasComp<CMUSericaDeckComponent>(target))
        {
            var carriers = EntityQueryEnumerator<CMUSericaFlightComponent>();
            while (carriers.MoveNext(out _, out var carrier))
            {
                if (!carrier.Decks.Contains(target))
                    continue;
                foreach (var deck in carrier.Decks)
                    EnsureComp<USSBushGrenadesUnlockedComponent>(deck);
                break;
            }
        }

        var query = EntityQueryEnumerator<MetaDataComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var meta, out _))
        {
            if (IsUSSBush(meta.EntityName))
                EnsureComp<USSBushGrenadesUnlockedComponent>(uid);
        }
    }

    private bool IsGrenade(EntityUid uid)
    {
        return _tag.HasTag(uid, GrenadeTag) || _tag.HasTag(uid, HandGrenadeTag);
    }

    private bool IsUSSBush(EntityUid uid)
    {
        return TryComp(uid, out MetaDataComponent? meta) && IsUSSBush(meta.EntityName);
    }

    private static bool IsUSSBush(string name)
    {
        return string.Equals(name, USSBushGridName, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, USSBushDisplayName, StringComparison.OrdinalIgnoreCase);
    }
}
