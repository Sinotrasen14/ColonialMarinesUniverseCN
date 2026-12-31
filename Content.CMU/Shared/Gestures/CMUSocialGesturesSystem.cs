using Content.Shared.CMU14.Verbs;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Smoking;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared.CMU14.Gestures;

/// <summary>
/// Adds the spank, slap, kiss, push, pat and cigarette burn verbs next to the fistbump, high five, hug and handshake.
/// </summary>
public sealed partial class CMUSocialGesturesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly SpriteSpecifier SlapIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/Emotes/clap.png"));

    private static readonly SpriteSpecifier KissIcon =
        new SpriteSpecifier.Rsi(new ResPath("Effects/hearts.rsi"), "hearts");

    private static readonly SpriteSpecifier PushIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/Actions/disarm.png"));

    private static readonly SpriteSpecifier PatIcon =
        new SpriteSpecifier.Rsi(new ResPath("_RMC14/Effects/emotes.rsi"), "emote_highfive");

    private static readonly SpriteSpecifier BurnIcon =
        new SpriteSpecifier.Rsi(new ResPath("Objects/Consumable/Smokeables/Cigarettes/cigarette.rsi"), "lit-icon");

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUSocialGesturesComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<CMUSocialGesturesComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands is null || args.User == ent.Owner)
            return;

        if (!TryComp(args.User, out CMUSocialGesturesComponent? userComp) || !_mobState.IsAlive(ent.Owner))
            return;

        var user = new Entity<CMUSocialGesturesComponent>(args.User, userComp);

        // The existing gestures use priorities -25 to -29.
        AddVerb(ref args, user, "spank", userComp.SlapSound, SlapIcon, -30);
        AddVerb(ref args, user, "slap", userComp.SlapSound, SlapIcon, -31);
        AddVerb(ref args, user, "kiss", userComp.KissSound, KissIcon, -32);
        AddVerb(ref args, user, "push", userComp.PushSound, PushIcon, -33);
        AddVerb(ref args, user, "pat", userComp.PatSound, PatIcon, -34);

        // Only with a lit smoke in the active hand.
        if (HasComp<SmokableComponent>(args.Using) && HasComp<BurningComponent>(args.Using))
            AddVerb(ref args, user, "burn", userComp.BurnSound, BurnIcon, -35);
    }

    private void AddVerb(
        ref GetVerbsEvent<InteractionVerb> args,
        Entity<CMUSocialGesturesComponent> user,
        string gesture,
        SoundSpecifier sound,
        SpriteSpecifier icon,
        int priority)
    {
        var target = args.Target;
        args.Verbs.Add(new InteractionVerb
        {
            Act = () => PerformGesture(user, target, gesture, sound),
            Text = Loc.GetString($"cmu-gesture-{gesture}-perform"),
            Category = CMUVerbCategories.Gestures,
            Priority = priority,
            Icon = icon,
        });
    }

    private void PerformGesture(
        Entity<CMUSocialGesturesComponent> user,
        EntityUid target,
        string gesture,
        SoundSpecifier sound)
    {
        // The server picks the random sound and sends the messages to everyone, the user included.
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        if (time < user.Comp.NextGesture)
            return;

        user.Comp.NextGesture = time + user.Comp.Cooldown;

        var userName = Identity.Entity(user.Owner, EntityManager);
        var targetName = Identity.Entity(target, EntityManager);

        _popup.PopupEntity(
            Loc.GetString($"cmu-gesture-{gesture}-self", ("target", targetName)),
            user.Owner,
            user.Owner,
            PopupType.Medium);

        _popup.PopupEntity(
            Loc.GetString($"cmu-gesture-{gesture}-target", ("user", userName)),
            user.Owner,
            target,
            PopupType.Medium);

        _popup.PopupEntity(
            Loc.GetString($"cmu-gesture-{gesture}-others", ("user", userName), ("target", targetName)),
            user.Owner,
            Filter.PvsExcept(user.Owner).RemovePlayerByAttachedEntity(target),
            true);

        _audio.PlayPvs(sound, target);
    }
}
