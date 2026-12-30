using System.Linq;
using Content.Server._RMC14.Rules;
using Content.Shared._RMC14.Bioscan;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.ManageHive.Boons;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Server.CMU14.AiNuclearWar;
using Content.Server.CMU14.RoundStatistics;
using Content.Server.CMU14.Threats;
using Content.Server.CMU14.Threats.Rules;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.CMU14.Requisitions.Airdrop;
using Content.Shared.CMU14.RoundStatistics;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Components;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server.CMU14.NuclearWar;

public sealed partial class NuclearWarSystem : GameRuleSystem<CMUNuclearWarRuleComponent>
{
    [Dependency] private Content.Server._RMC14.Requisitions.RequisitionsSystem _requisitions = default!;
    [Dependency] private SharedDoAfterSystem _work = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private CMURoundStatisticsSystem _stats = default!;
    [Dependency] private ThreatRuleHelper _threat = default!;
    [Dependency] private CMDistressSignalRuleSystem _distress = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private BioscanSystem _bioscan = default!;
    [Dependency] private RMCPlanetSystem _planet = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private CMUAiHiveRuleSystem _aiHive = default!;
    /// <summary>Game maps whose surface grid hosts the war; markers on it pick the sites.</summary>
    private static readonly HashSet<string> SurfaceMaps = ["SolarisRidgeNuclear", "ChancesClaimNuclear", "FortMcNeilNuclear", "PortNereidNuclear", "LV624Nuclear"];
    private EntityUid? _surface;
    private string? _surfaceMap;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PostGameMapLoad>(OnMap);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _surface = null;
            _surfaceMap = null;
            _crashOmaha = null;
            RestoreTowerTakeover();
            SetBalanceShift(0);
        });
        SubscribeLocalEvent<CMUNuclearPrinterComponent, InteractHandEvent>(OnPrinter);
        SubscribeLocalEvent<CMUNuclearPrinterComponent, NuclearWorkEvent>(OnWork);
        SubscribeLocalEvent<CMUNuclearTargetComponent, InteractUsingEvent>(OnInsert);
        SubscribeLocalEvent<CMUNuclearTargetComponent, InteractHandEvent>(OnActivate);
        SubscribeLocalEvent<CMUNuclearTargetComponent, NuclearWorkEvent>(OnDisrupt);
        SubscribeLocalEvent<CMUAirdropConsoleComponent, MapInitEvent>(OnAirdropConsoleInit);
        InitializeUi();
        InitializeHijack();
        InitializePower();
        InitializeEconomy();
        InitializeDrain();
        InitializeBalance();
        InitializeBuildings();
        InitializeDrills();
        InitializeIncome();
        InitializePersonal();
        InitializeEvolution();
        SubscribeLocalEvent<ThreatLeaderBodyEvent>(OnLeaderBody);
    }

    private void OnMap(PostGameMapLoad ev)
    {
        if (ev.GameMap.ID == NuclearRules.CrashShipMap)
        {
            _crashOmaha = ev.Grids.FirstOrDefault(grid => HasComp<Content.Shared._RMC14.Dropship.DropshipComponent>(grid));
            return;
        }
        if (!SurfaceMaps.Contains(ev.GameMap.ID))
            return;

        _surfaceMap = ev.GameMap.ID;
        _surface = ev.Grids.Where(grid => HasComp<MapGridComponent>(grid))
            .OrderByDescending(grid => Comp<MapGridComponent>(grid).LocalAABB.Size.LengthSquared())
            .Select(grid => (EntityUid?) grid).FirstOrDefault();
    }

    private CMUNuclearWarRuleComponent? Active() => Active(out _);

    private CMUNuclearWarRuleComponent? Active(out EntityUid id)
    {
        var query = QueryActiveRules();
        if (GameTicker.RunLevel == GameRunLevel.InRound && query.MoveNext(out id, out _, out var rule, out _) &&
            !rule.Finished)
            return rule;

        id = default;
        return null;
    }

    private bool Setup(CMUNuclearWarRuleComponent rule, EntityUid grid)
    {
        if (ChooseSites(grid) is not { } chosen)
            return false;

        var (sites, bomb) = chosen;
        rule.Target = Spawn("CMUNuclearTarget", bomb);
        var channels = NuclearRules.Channels;
        for (var i = 0; i < channels.Length; i++)
        {
            rule.Printers.Add(Spawn("CMUNuclearPrinter" + channels[i], sites[i]));
        }
        SpawnDrills(grid);
        if (rule.Crash)
        {
            SetupCrashFunds();
            UnlockCrashAirdrops();
            return true;
        }
        SetupEconomy(rule, grid);
        // Govfor starts lean and earns its requisitions from the printers.
        _requisitions.ChangeBudget(NuclearRules.StartingFunds - _requisitions.GetFunds("govfor"), "govfor");
        ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-start"));
        return true;
    }

    /// <summary>Anyone but a xeno may work the bomb's controls.</summary>
    private bool BombUser(EntityUid uid) => !HasComp<XenoComponent>(uid);

    private bool Marine(EntityUid uid) =>
        !HasComp<XenoComponent>(uid) && TryComp(uid, out NpcFactionMemberComponent? faction) &&
        ThreatRuleHelper.HasFaction(faction, "govfor");

    private void OnPrinter(Entity<CMUNuclearPrinterComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || Objective() is not { Deadline: null } rule || !rule.Printers.Contains(ent.Owner))
            return;

        args.Handled = true;
        var printer = ent.Comp;
        if (!HasComp<XenoComponent>(args.User))
        {
            _ui.OpenUi(ent.Owner, CMUNuclearUi.Printer, args.User);
            UpdatePrinterUi(ent, rule);
            return;
        }

        if (printer.StageEnd == null)
            return;

        StartPrinterWork(ent, args.User, 8);
    }

    private void StartPrinterWork(Entity<CMUNuclearPrinterComponent> ent, EntityUid user, int seconds)
    {
        var printer = ent.Comp;
        var xeno = HasComp<XenoComponent>(user);
        var work = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(seconds),
            new NuclearWorkEvent { Revision = printer.Revision }, ent.Owner, ent.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = !xeno,
            BlockDuplicate = true,
        };
        _work.TryStartDoAfter(work);
    }

    private void OnWork(Entity<CMUNuclearPrinterComponent> ent, ref NuclearWorkEvent args)
    {
        var printer = ent.Comp;
        if (args.Cancelled || args.Handled || args.Revision != printer.Revision ||
            Objective() is not { Deadline: null } rule || !rule.Printers.Contains(ent.Owner))
            return;

        if (HasComp<XenoComponent>(args.User) && printer.StageEnd != null)
        {
            printer.AbortStage();
            args.Handled = true;
            _popup.PopupEntity(Status(printer), ent, ProgressViewers(ent.Owner), true);
            UpdatePrinterUi(ent, rule);
            return;
        }
        else if (!HasComp<XenoComponent>(args.User) && !_power.IsPowered(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("cmu-nw-need-power"), ent, args.User);
            return;
        }
        else if (HasComp<XenoComponent>(args.User) || !printer.CanRun)
            return;
        else if (printer.Completed < printer.Total)
            printer.StageEnd = Timing.CurTime + TimeSpan.FromSeconds(NuclearRules.StageSeconds);
        else
        {
            printer.Disks.Add(Spawn("CMUNuclearDisk" + printer.Channel, Transform(ent).Coordinates));
            printer.Printed = true;
        }

        args.Handled = true;
        printer.Revision++;
        _popup.PopupEntity(Status(printer), ent, ProgressViewers(ent.Owner), true);
        UpdatePrinterUi(ent, rule);
    }

    private void OnInsert(Entity<CMUNuclearTargetComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !BombUser(args.User) || BombRule() is not { Deadline: null } rule || rule.Target != ent.Owner)
            return;

        var slot = DiskSlotOf(args.Used);
        if (slot < 0 || slot >= rule.Printers.Count || Comp<CMUNuclearPrinterComponent>(rule.Printers[slot]).Submitted)
            return;

        args.Handled = true;
        InsertDisk(ent, rule, slot, args.Used);
    }

    private void OnActivate(Entity<CMUNuclearTargetComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || BombRule() is not { } rule || rule.Target != ent.Owner)
            return;

        // During the countdown the hive defuses, while everyone else can still watch the locked panel.
        if (rule.Deadline != null && IsHiveFighter(args.User))
        {
            args.Handled = true;
            _work.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User,
                TimeSpan.FromSeconds(NuclearRules.DisruptSeconds),
                new NuclearWorkEvent { Revision = rule.FinalRevision }, ent.Owner, ent.Owner)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                BlockDuplicate = true,
                NeedHand = false,
            });
            return;
        }

        if (!BombUser(args.User))
            return;

        args.Handled = true;
        _ui.OpenUi(ent.Owner, CMUNuclearUi.Bomb, args.User);
        UpdateBombUi(ent, rule);
    }

    private void OnDisrupt(Entity<CMUNuclearTargetComponent> ent, ref NuclearWorkEvent args)
    {
        if (args.Cancelled || args.Handled || BombRule() is not { } rule || rule.Target != ent.Owner ||
            !IsHiveFighter(args.User) || !rule.TryReverse(Timing.CurTime, args.Revision))
            return;

        // Like TGMC, defusing only stops the timer. Disks, bolts and safety stay as they were.
        args.Handled = true;
        ResetCountdownEffects(rule);
        UpdateBombUi(ent, rule);
        rule.NextUpdate = Timing.CurTime;
        RaiseNetworkEvent(new NuclearStatusEvent([], 0, false));
        ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-reversed"));
    }

    private Filter ProgressViewers(EntityUid? source = null)
    {
        var viewers = source is { } uid ? Filter.Pvs(uid) : Filter.Broadcast();
        return viewers.RemoveWhereAttachedEntity(actor => HasComp<XenoComponent>(actor));
    }

    private string Status(CMUNuclearPrinterComponent printer, bool powered = true)
    {
        var key = printer.Submitted ? "submitted" : !powered ? "no-power" :
            printer.Completed < printer.Total ? "ready" : printer.Printed ? "replace" : "print";
        var state = printer.StageEnd is { } end
            ? (end - Timing.CurTime).ToString(@"mm\:ss")
            : Loc.GetString("cmu-nw-" + key);
        return Loc.GetString("cmu-nw-row", ("color", Loc.GetString("cmu-nw-" + printer.Channel)),
            ("done", printer.Completed), ("total", printer.Total), ("state", state));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (Active(out var id) is not { } rule)
        {
            UpdateDecidedRound();
            return;
        }

        if (Timing.CurTime < rule.NextUpdate)
            return;

        rule.NextUpdate = Timing.CurTime + TimeSpan.FromSeconds(1);
        var crashLanded = !rule.Crash || UpdateCrashRoute(rule);
        if (rule.Finished)
            return;

        if (rule.Target == null)
        {
            if (_surface is not { } grid || !Exists(grid) || !Setup(rule, grid))
            {
                Log.Error($"Nuclear War needs a surface grid with sites on one of: {string.Join(", ", SurfaceMaps)}.");
                Finish(rule, CMURoundStatisticsWinner.Draw, "cmu-nw-map-error");
                return;
            }

            StartIncomeReports(rule);
        }

        var duration = GameTicker.RoundDuration();
        if (rule.Crash)
            CheckCrashPopulation(rule, checkVictory: crashLanded);
        else
            CheckPopulation(rule);
        if (rule.Finished)
            return;

        UpdateQuota(rule);
        UpdateBalance(rule);
        if (!rule.Crash)
            UpdateEconomy(rule);
        UpdateBuildings();

        if (!rule.Crash && rule.Cycle.ScanDue(duration))
        {
            // Attach only for this scan so the stock adaptive scheduler cannot run between scans.
            var scan = EnsureComp<BioscanComponent>(id);
            _bioscan.TryBioscanARES((id, scan), true);
            _bioscan.TryBioscanQueenMother((id, scan), true);
            RemComp<BioscanComponent>(id);
        }

        UpdateDrills(rule);
        UpdateIncomeReports(rule);
        if (rule.Hijacked || rule.BombDetonated)
            return;

        var collapse = rule.Cycle.SecondsLeft(Timing.CurTime);
        if (rule.Deadline != null)
        {
            RunCountdown(rule, collapse, rule.Crash);
            return;
        }

        if (collapse > 0)
            RaiseNetworkEvent(new NuclearStatusEvent([], 0, false) { CollapseSeconds = collapse },
                Filter.Broadcast().RemoveWhereAttachedEntity(actor => !HasComp<XenoComponent>(actor)));
        var status = new NuclearStatusEvent(new string[rule.Printers.Count], 0, false) { CollapseSeconds = collapse };
        for (var i = 0; i < rule.Printers.Count; i++)
        {
            var uid = rule.Printers[i];
            var printer = Comp<CMUNuclearPrinterComponent>(uid);
            var reward = printer.CompleteStageAndGetReward(Timing.CurTime);
            GrantStageReward(uid, printer, reward);
            printer.Disks.RemoveAll(disk =>
            {
                if (!Exists(disk))
                    return true;
                if (Transform(disk).GridUid != null)
                    return false;
                QueueDel(disk);
                return true;
            });
            status.Rows[i] = Status(printer, _power.IsPowered(uid));
            var tint = Comp<CMUNuclearMarkerComponent>(uid).Tint;
            status.PrintProgress[tint] = printer.Progress(Timing.CurTime);
            status.PrintStages[tint] = printer.Total;
            if (printer.StageEnd != null)
                status.ActivePrinters.Add(tint);
        }
        RaiseNetworkEvent(status, ProgressViewers());
        UpdateOpenUis(rule);
    }

    /// <summary>Only the bomb still runs once the round has been decided.</summary>
    private void UpdateDecidedRound()
    {
        if (BombRule() is not { Deadline: not null } rule || Timing.CurTime < rule.NextUpdate)
            return;

        rule.NextUpdate = Timing.CurTime + TimeSpan.FromSeconds(1);
        RunCountdown(rule, 0, false);
    }

    private void RunCountdown(CMUNuclearWarRuleComponent rule, int collapse, bool decidesCrash)
    {
        if (TickCountdown(rule))
        {
            RaiseNetworkEvent(new NuclearStatusEvent([], 0, true));
            if (decidesCrash)
                FinishCrashDetonation(rule);
            else
                DetonateAndContinue(rule);
            return;
        }

        if (rule.Deadline is not { } deadline)
            return;

        var left = (int) Math.Ceiling((deadline - Timing.CurTime).TotalSeconds);
        RaiseNetworkEvent(new NuclearStatusEvent([], Math.Max(left, 1), false) { CollapseSeconds = collapse });
    }

    private void GrantStageReward(EntityUid uid, CMUNuclearPrinterComponent printer, int reward)
    {
        if (reward > 0 && Active() is { } rule)
            PayPersonalAccounts(rule);

        reward = NuclearRules.ScaledReward(reward, _players.PlayerCount);
        if (reward <= 0)
            return;

        // ChangeBudget only updates existing accounts. GetFunds creates one if needed.
        _requisitions.GetFunds("govfor");
        _requisitions.ChangeBudget(reward, "govfor", "printer");
        var viewers = ProgressViewers(uid);
        _audio.PlayEntity(new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg"), viewers, uid, true);
        var message = Loc.GetString("cmu-nw-stage-reward", ("status", Status(printer)), ("amount", reward));
        _popup.PopupEntity(message, uid, viewers, true);
    }

    private bool IsHiveFighter(EntityUid uid) =>
        TryComp(uid, out XenoComponent? xeno) && xeno.Role.Id != "CMXenoLesserDrone" &&
        _hive.IsMember(uid, _distress.TheHive) && !_threat.IsEvacuated(uid) &&
        !(TryComp(uid, out XenoParasiteComponent? parasite) && parasite.InfectedVictim != null);

    private void CheckPopulation(CMUNuclearWarRuleComponent rule)
    {
        var livingXenos = 0;
        var livingMarine = false;
        var activeHumans = 0;
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mob, out var transform))
        {
            if (mob.CurrentState == MobState.Dead)
                continue;
            if (IsHiveFighter(uid))
                livingXenos++;
            else if (Marine(uid) && !_threat.IsEvacuated(uid) && !_threat.IsEliminated(uid, mob))
            {
                livingMarine = true;
                if (HasComp<ActorComponent>(uid) && _planet.IsOnPlanetLevel(transform))
                    activeHumans++;
            }
        }

        var livingXeno = livingXenos > 0 || _aiHive.HoldsOut();
        if (!rule.HadXenos && livingXeno)
            ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-hive"));
        if (rule.CheckElimination(livingMarine, livingXeno) is { } winner)
        {
            Finish(rule, winner, winner switch
            {
                CMURoundStatisticsWinner.Govfor => "cmu-nw-wipe",
                CMURoundStatisticsWinner.Xeno => "cmu-nw-defeat",
                _ => "cmu-nw-draw",
            });
            return;
        }

        // The hijack already destroyed every planet hive structure.
        if (rule.Hijacked || !livingXeno || !TryComp(_distress.TheHive, out HiveComponent? hive))
            return;

        Entity<HiveComponent> main = (_distress.TheHive, hive);
        // Silos count like TGMC's, alongside the core and pylons.
        var structures = (_hive.HasHiveCore(main) ? 1 : 0) + HiveSilos(main.Owner);
        var towers = EntityQueryEnumerator<HivePylonComponent>();
        while (towers.MoveNext(out var tower, out _))
        {
            if (_hive.IsMember(tower, main.Owner))
                structures++;
        }

        var collapsing = rule.Cycle.CollapseAt != null;
        var gained = rule.Cycle.Tick(Timing.CurTime, structures, activeHumans, livingXenos, hive.BurrowedLarva,
            CorruptedReactors(), HumansPerXeno());
        if (gained > 0)
            _hive.ChangeBurrowedLarva(main, gained);

        // The nuclear objective has already been won; the blast must not end the continuing round through collapse.
        if (rule.BombDetonated)
            return;

        if (!collapsing && rule.Cycle.CollapseAt != null)
        {
            _hive.ResetHiveCoreCooldown(main);
            ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-collapse-start"));
        }
        else if (collapsing && rule.Cycle.CollapseAt == null)
        {
            ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-collapse-stop"));
            RaiseNetworkEvent(new NuclearStatusEvent([], 0, false));
        }
        if (rule.Cycle.CollapseAt <= Timing.CurTime)
            Finish(rule, CMURoundStatisticsWinner.Govfor, "cmu-nw-collapse-win");
    }

    private void Detonate(CMUNuclearWarRuleComponent rule)
    {
        if (rule.Target is not { } bomb || !Exists(bomb))
            return;

        _explosion.QueueExplosion(_xforms.GetMapCoordinates(bomb), ExplosionSystem.DefaultExplosionPrototypeId,
            NuclearRules.BlastIntensity, NuclearRules.BlastSlope, NuclearRules.BlastMaxTileIntensity, bomb);
    }

    private void DetonateAndContinue(CMUNuclearWarRuleComponent rule)
    {
        Detonate(rule);
        rule.BombDetonated = true;
        rule.Deadline = null;
        rule.FinalRevision++;
        ResetCountdownEffects(rule);

        if (rule.Target is { } bomb && Exists(bomb))
        {
            _ui.CloseUis(bomb);
            QueueDel(bomb);
        }
        foreach (var printer in rule.Printers)
        {
            if (Exists(printer))
                _ui.CloseUis(printer);
        }

        _stats.RecordNuclearWar(CMURoundStatisticsWinner.Govfor, "cmu-nw-victory");
        ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-detonated-continue"));
    }

    private void Finish(CMUNuclearWarRuleComponent rule, CMURoundStatisticsWinner winner, string message)
    {
        rule.Finished = true;
        // The bomb still works afterwards, but only counts down again if someone starts it again.
        if (rule.Deadline != null)
        {
            rule.Deadline = null;
            rule.FinalRevision++;
            ResetCountdownEffects(rule);
            if (!rule.BombDetonated)
                RaiseNetworkEvent(new NuclearStatusEvent([], 0, false));
        }

        _stats.RecordNuclearWar(winner, message);
        GameTicker.EndRound(Loc.GetString(message));
    }
}
