using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.NuclearWar;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Server.CMU14.NuclearWar;

/// <summary>
///     Mining drills, like TGMC's: they start broken, and once repaired pay govfor's requisitions every minute until
///     a xeno wrecks them. Every drill marker on the surface gets one, an advanced one in caves.
/// </summary>
public sealed partial class NuclearWarSystem
{
    private const int DrillSabotageSeconds = 8;
    private static readonly ResPath DrillBlips = new("/Textures/CMU14/NuclearWar/drill_blips.rsi");

    private void InitializeDrills()
    {
        SubscribeLocalEvent<CMUNuclearDrillComponent, InteractUsingEvent>(OnDrillRepair);
        SubscribeLocalEvent<CMUNuclearDrillComponent, InteractHandEvent>(OnDrillHand);
        SubscribeLocalEvent<CMUNuclearDrillComponent, NuclearWorkEvent>(OnDrillWork);
        SubscribeLocalEvent<CMUNuclearDrillComponent, AttackedEvent>(OnDrillAttacked);
        SubscribeLocalEvent<CMUNuclearDrillComponent, ExaminedEvent>(OnDrillExamined);
    }

    private void SpawnDrills(EntityUid grid)
    {
        var sites = new HashSet<EntityCoordinates>();
        var query = EntityQueryEnumerator<CMUNuclearDrillSpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var transform))
        {
            if (transform.ParentUid == grid)
                sites.Add(transform.Coordinates);
        }

        foreach (var site in sites)
        {
            var level = _areaInfo.CMUGetProtectionLevel(site);
            Spawn(level >= CaveLevel ? "CMUNuclearDrillAdvanced" : "CMUNuclearDrill", site);
            Log.Info($"Nuclear War drill {site.Position} has area protection level {level}.");
        }

        if (sites.Count > 0)
            ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-nw-drill-start", ("count", sites.Count)));
    }

    private void OnDrillRepair(Entity<CMUNuclearDrillComponent> ent, ref InteractUsingEvent args)
    {
        var repair = ent.Comp.Repair;
        if (args.Handled || !repair.Broken || Active() is not { Hijacked: false, BombDetonated: false })
            return;

        args.Handled = true;
        var quality = repair.RequiredTool;
        if (!_tools.HasQuality(args.Used, quality))
        {
            _popup.PopupEntity(Loc.GetString(repair.Hint), ent, args.User);
            return;
        }

        _tools.UseTool(args.Used, args.User, ent.Owner, 10f, quality,
            new NuclearWorkEvent { Revision = ent.Comp.Revision },
            fuel: quality.Id == "Welding" ? 1f : 0f, duplicateCondition: DuplicateConditions.All);
    }

    private void OnDrillHand(Entity<CMUNuclearDrillComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || Active() == null)
            return;

        if (!HasComp<XenoComponent>(args.User))
        {
            args.Handled = true;
            _popup.PopupEntity(Loc.GetString(DrillStatus(ent.Comp)), ent, args.User);
            return;
        }

        if (!ent.Comp.Running)
            return;

        args.Handled = true;
        _work.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(DrillSabotageSeconds),
            new NuclearWorkEvent { Revision = ent.Comp.Revision }, ent.Owner, ent.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            BlockDuplicate = true,
            NeedHand = false,
        });
    }

    private void OnDrillWork(Entity<CMUNuclearDrillComponent> ent, ref NuclearWorkEvent args)
    {
        var drill = ent.Comp;
        if (args.Cancelled || args.Handled || args.Revision != drill.Revision ||
            Active() is not { Hijacked: false, BombDetonated: false })
            return;

        if (args.Used is { } tool)
        {
            if (!drill.Repair.Broken || !_tools.HasQuality(tool, drill.Repair.RequiredTool))
                return;

            args.Handled = true;
            drill.CompleteRepairStep(Timing.CurTime);
            _popup.PopupEntity(Loc.GetString(DrillStatus(drill)), ent, args.User);
            UpdateDrillVisuals(ent);
            return;
        }

        if (!drill.Running || !HasComp<XenoComponent>(args.User))
            return;

        args.Handled = true;
        WreckDrill(ent);
    }

    /// <summary>In combat mode a xeno's click slashes instead of starting the bare-handed work above.</summary>
    private void OnDrillAttacked(Entity<CMUNuclearDrillComponent> ent, ref AttackedEvent args)
    {
        if (HasComp<XenoComponent>(args.User) && Active() != null && ent.Comp.Slash())
            WreckDrill(ent);
    }

    private void WreckDrill(Entity<CMUNuclearDrillComponent> ent)
    {
        BreakDrill(ent);
        _popup.PopupEntity(Loc.GetString("cmu-nw-drill-broken"), ent);
    }

    private void OnDrillExamined(Entity<CMUNuclearDrillComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("cmu-nw-drill-examine", ("income", ent.Comp.Income)));
        args.PushText(Loc.GetString(DrillStatus(ent.Comp)));
    }

    private static string DrillStatus(CMUNuclearDrillComponent drill) =>
        drill.Running ? "cmu-nw-drill-running" : drill.Repair.Hint;

    /// <summary>Runs once a second with the rule's update. A hijack or the blast shuts every drill down for good.</summary>
    private void UpdateDrills(CMUNuclearWarRuleComponent rule)
    {
        var over = rule.Hijacked || rule.BombDetonated;
        var query = EntityQueryEnumerator<CMUNuclearDrillComponent>();
        while (query.MoveNext(out var uid, out var drill))
        {
            if (!drill.Running)
                continue;

            if (over)
            {
                BreakDrill((uid, drill));
                continue;
            }

            var income = drill.CollectIncome(Timing.CurTime);
            if (income <= 0)
                continue;

            // ChangeBudget only updates existing accounts. GetFunds creates one if needed.
            _requisitions.GetFunds("govfor");
            _requisitions.ChangeBudget(income, "govfor", "drill");
            _popup.PopupEntity(Loc.GetString("cmu-nw-drill-paid", ("amount", income)), uid, ProgressViewers(uid), true);
        }
    }

    private void BreakDrill(Entity<CMUNuclearDrillComponent> ent)
    {
        ent.Comp.Break();
        UpdateDrillVisuals(ent);
    }

    private void UpdateDrillVisuals(Entity<CMUNuclearDrillComponent> ent)
    {
        var running = ent.Comp.Running;
        _appearance.SetData(ent, CMUNuclearDrillVisuals.Running, running);
        // The "on" states blink by themselves. The nuclear marker shows them to both sides.
        _tacticalMap.SetIcon(ent, new SpriteSpecifier.Rsi(DrillBlips, ent.Comp.MapState + (running ? "_on" : "_off")));
        _tacticalMap.EnsureTracked(ent, false);
        _tacticalMap.RefreshTracked(ent);
    }
}
