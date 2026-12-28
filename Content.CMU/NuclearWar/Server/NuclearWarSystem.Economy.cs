using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Xenomorphs.Hive;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     The hive's royal resin economy in Nuclear War, in hundredths: a starting grant, a small passive trickle,
///     bursts, hijack, pylons, and colony reactors the hive corrupts until the colonists repair them.
/// </summary>
public sealed partial class NuclearWarSystem
{
    [Dependency] private HiveBoonSystem _boons = default!;
    [Dependency] private SharedRMCPowerSystem _reactors = default!;
    [Dependency] private SharedTacticalMapSystem _tacticalMap = default!;

    private const int StartingResin = 100; // CNCMU
    private const int BurstResin = 50; // CNCMU
    private const int GovforBurstResin = 150; // CNCMU
    private const int HijackResin = 1000;
    private const int PylonResin = 15;
    /// <summary>Paid per minute for the whole round, whatever the hive holds.</summary>
    private const double PassiveResinPerMinute = 5;
    /// <summary>
    ///     Paid per minute when every surface reactor is corrupted; split evenly per reactor. As in TGMC, nothing while
    ///     no more than <see cref="ReactorGroundShare"/> of the living govfor is on the planet.
    /// </summary>
    private const double ReactorResinPerMinute = 30;
    private const double ReactorGroundShare = 0.2;
    private static readonly TimeSpan CorruptDelay = TimeSpan.FromSeconds(15);
    private static readonly ResPath ReactorBlips = new("/Textures/CMU14/NuclearWar/hive_blips.rsi");

    private void InitializeEconomy()
    {
        SubscribeLocalEvent<CMULarvaBurstEvent>(OnLarvaBurst);
        SubscribeLocalEvent<CMUCorruptibleReactorComponent, GetVerbsEvent<AlternativeVerb>>(OnReactorVerbs);
        SubscribeLocalEvent<CMUCorruptibleReactorComponent, CMUReactorCorruptDoAfterEvent>(OnReactorCorrupted);
        SubscribeLocalEvent<CMUCorruptibleReactorComponent, ExaminedEvent>(OnReactorExamined);
    }

    private Entity<HiveComponent>? MainHive() =>
        TryComp(_distress.TheHive, out HiveComponent? hive) ? (_distress.TheHive, hive) : null;

    private void SetupEconomy(CMUNuclearWarRuleComponent rule, EntityUid grid)
    {
        if (MainHive() is { } hive)
        {
            EnsureComp<CMUHiveResinRatesComponent>(hive).PylonGain = PylonResin;
            _boons.CMUAddRoyalResin(hive, StartingResin);
        }

        rule.Reactors = 0;
        var reactors = EntityQueryEnumerator<RMCFusionReactorComponent, TransformComponent>();
        while (reactors.MoveNext(out var uid, out var reactor, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            var corruption = EnsureComp<CMUCorruptibleReactorComponent>(uid);
            rule.Reactors++;
            // Like TGMC, both sides see every generator and whether it runs; the marker routes it to both maps.
            EnsureComp<CMUNuclearMarkerComponent>(uid);
            UpdateReactorBlip((uid, corruption), reactor);
        }
    }

    private void OnLarvaBurst(ref CMULarvaBurstEvent ev)
    {
        if (Active() is not { } rule || MainHive() is not { } hive || ev.Hive is { } owner && owner != hive.Owner)
            return;

        EarnResin(rule, hive, "burst", Marine(ev.Victim) ? GovforBurstResin : BurstResin);
    }

    private void GrantHijackResin(CMUNuclearWarRuleComponent rule)
    {
        if (MainHive() is { } hive)
            EarnResin(rule, hive, "hijack", HijackResin);
    }

    private void OnReactorVerbs(Entity<CMUCorruptibleReactorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Corrupted || Active() == null || !IsHiveFighter(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("cmu-nw-reactor-corrupt-verb"),
            Act = () => _work.TryStartDoAfter(new DoAfterArgs(EntityManager, user, CorruptDelay,
                new CMUReactorCorruptDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                BlockDuplicate = true,
                NeedHand = false,
            }),
        });
    }

    private void OnReactorCorrupted(Entity<CMUCorruptibleReactorComponent> ent, ref CMUReactorCorruptDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Corrupted || Active() == null ||
            !TryComp(ent, out RMCFusionReactorComponent? reactor))
            return;

        args.Handled = true;
        // Break it the whole way so it stops powering the colony; a full repair lifts the corruption.
        while (reactor.State != RMCFusionReactorState.Weld)
            _reactors.DestroyReactor((ent, reactor), args.User);

        ent.Comp.Corrupted = true;
        EnsureComp<CMUCorruptedReactorComponent>(ent);
        _popup.PopupEntity(Loc.GetString("cmu-nw-reactor-corrupted"), ent, PopupType.MediumCaution);
    }

    private void OnReactorExamined(Entity<CMUCorruptibleReactorComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Corrupted)
            args.PushMarkup(Loc.GetString("cmu-nw-reactor-corrupted-examine"));
    }

    /// <summary>Runs once a second with the rule's update.</summary>
    private void UpdateEconomy(CMUNuclearWarRuleComponent rule)
    {
        var corrupted = 0;
        var query = EntityQueryEnumerator<CMUCorruptibleReactorComponent, RMCFusionReactorComponent>();
        while (query.MoveNext(out var uid, out var corruption, out var reactor))
        {
            if (corruption.Corrupted && reactor.State == RMCFusionReactorState.Working)
            {
                corruption.Corrupted = false;
                RemComp<CMUCorruptedReactorComponent>(uid);
                _popup.PopupEntity(Loc.GetString("cmu-nw-reactor-cleansed"), uid, PopupType.Medium);
            }

            UpdateReactorBlip((uid, corruption), reactor);
            if (corruption.Corrupted)
                corrupted++;
        }

        if (MainHive() is not { } hive)
            return;

        rule.PendingResin += PassiveResinPerMinute / 60;
        if (corrupted > 0 && rule.Reactors > 0 && GetBalanceScore() is { } forces &&
            forces.Ground > (forces.Ground + forces.Ship) * ReactorGroundShare)
            rule.PendingReactorResin += ReactorResinPerMinute / 60 * corrupted / rule.Reactors;

        rule.PendingResin = PayResin(rule, hive, "passive", rule.PendingResin);
        rule.PendingReactorResin = PayResin(rule, hive, "reactor", rule.PendingReactorResin);
    }

    /// <summary>Surface reactors the hive holds corrupted; any of them keeps the hive from collapsing.</summary>
    private int CorruptedReactors()
    {
        var count = 0;
        var query = EntityQueryEnumerator<CMUCorruptibleReactorComponent>();
        while (query.MoveNext(out var corruption))
        {
            if (corruption.Corrupted)
                count++;
        }

        return count;
    }

    private void UpdateReactorBlip(Entity<CMUCorruptibleReactorComponent> ent, RMCFusionReactorComponent reactor)
    {
        var state = ent.Comp.Corrupted ? "generator_corrupt"
            : reactor.State == RMCFusionReactorState.Working ? "generator_on"
            : "generator_off";
        if (ent.Comp.MapState == state)
            return;

        ent.Comp.MapState = state;
        _tacticalMap.SetIcon(ent, new SpriteSpecifier.Rsi(ReactorBlips, state));
        _tacticalMap.EnsureTracked(ent, false);
        _tacticalMap.RefreshTracked(ent);
    }
}
