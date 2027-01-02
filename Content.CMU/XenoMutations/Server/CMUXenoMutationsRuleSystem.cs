using System.Linq;
using Content.Server.CMU14.NuclearWar;
using Content.Server.GameTicking.Rules;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Actions;
using Content.Shared.CMU14.XenoMutations;
using Content.Shared.CMU14.Xenomorphs.Hive;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.XenoMutations;

/// <summary>
///     Biomass and mutations. A host mode mounts the rule through its preset's rules; admins can start it with
///     <c>addgamerule CMUXenoMutationsRule</c>. Without it xenos are untouched.
/// </summary>
public sealed partial class CMUXenoMutationsRuleSystem : GameRuleSystem<CMUXenoMutationsRuleComponent>
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private const string ShopAction = "CMUActionXenoMutations";
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CMUBiomassComponent, CMUMutationsActionEvent>(OnShopAction);
        Subs.BuiEvents<CMUBiomassComponent>(CMUMutationShopUi.Key, subs => subs.Event<CMUMutationBuyMsg>(OnBuy));
        SubscribeLocalEvent<NewXenoEvolvedEvent>(OnNewXenoEvolved);
        SubscribeLocalEvent<CMUHostNestedEvent>(OnHostNested);
        SubscribeLocalEvent<CMULarvaBurstEvent>(OnLarvaBurst);
    }

    private CMUXenoMutationsRuleComponent? ActiveRule()
    {
        var rules = QueryActiveRules();
        return rules.MoveNext(out _, out _, out var rule, out _) ? rule : null;
    }

    protected override void Ended(EntityUid uid, CMUXenoMutationsRuleComponent component, GameRuleComponent gameRule,
        GameRuleEndedEvent args)
    {
        base.Ended(uid, component, gameRule, args);

        // Ending the rule mid-round takes the shop and every bought effect away again.
        var xenos = EntityQueryEnumerator<CMUBiomassComponent>();
        while (xenos.MoveNext(out var xeno, out var biomass))
        {
            if (biomass.Action is { } action)
                _actions.RemoveAction(action);

            foreach (var id in biomass.Mutations)
            {
                if (_protos.TryIndex(id, out var mutation))
                    EntityManager.RemoveComponents(xeno, mutation.Components);
            }

            _ui.CloseUi(xeno, CMUMutationShopUi.Key);
            RemCompDeferred<CMUBiomassComponent>(xeno);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (ActiveRule() is not { } rule || Timing.CurTime < rule.NextUpdate)
            return;

        rule.NextUpdate = Timing.CurTime + UpdateInterval;
        var minutes = (float) UpdateInterval.TotalMinutes;
        var reactorIncome = ReactorIncome(rule);
        var towerIncome = TowerIncome();
        var stages = Math.Min(CompletedStages(), rule.MaxStages);

        var xenos = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        while (xenos.MoveNext(out var uid, out var xeno, out var member))
        {
            if (rule.Excluded.Contains(xeno.Role) || _mobState.IsDead(uid) || member.Hive is not { } hive)
                continue;

            var biomass = EnsureBiomass(uid);
            if (biomass.Stages < stages)
            {
                biomass.Biomass += (stages - biomass.Stages) * rule.BiomassPerStage;
                biomass.Stages = stages;
            }

            if (_ui.IsUiOpen(uid, CMUMutationShopUi.Key))
                UpdateShop((uid, biomass), rule);
            if (biomass.Biomass >= rule.MaxBiomass)
                continue;

            var income = reactorIncome + rule.HiveHostIncome.GetValueOrDefault(hive) +
                         towerIncome.GetValueOrDefault(hive);
            if (CompOrNull<HiveComponent>(hive)?.CurrentQueen is { } queen && !_mobState.IsDead(queen))
                income += rule.QueenIncome;

            biomass.Biomass = Math.Min(rule.MaxBiomass, biomass.Biomass + income * minutes);
        }
    }

    /// <summary>The stages the marines have completed on all disk printers. Modes without printers have none.</summary>
    private int CompletedStages()
    {
        var stages = 0;
        var printers = EntityQueryEnumerator<CMUNuclearPrinterComponent>();
        while (printers.MoveNext(out var printer))
        {
            stages += printer.Completed;
        }

        return stages;
    }

    /// <summary>Nuclear War's corrupted reactors. Other modes have none and earn nothing here.</summary>
    private float ReactorIncome(CMUXenoMutationsRuleComponent rule)
    {
        var total = 0;
        var corrupted = 0;
        var reactors = EntityQueryEnumerator<CMUCorruptibleReactorComponent>();
        while (reactors.MoveNext(out var reactor))
        {
            total++;
            if (reactor.Corrupted)
                corrupted++;
        }

        return total == 0 ? 0 : rule.ReactorIncome * corrupted / total;
    }

    /// <summary>Each hive's mutation tower income.</summary>
    private Dictionary<EntityUid, float> TowerIncome()
    {
        var income = new Dictionary<EntityUid, float>();
        var towers = EntityQueryEnumerator<CMUMutationTowerComponent, HiveMemberComponent>();
        while (towers.MoveNext(out var tower, out var member))
        {
            if (member.Hive is { } hive)
                income[hive] = income.GetValueOrDefault(hive) + tower.Income;
        }

        return income;
    }

    /// <summary>Sets a xeno's biomass outright, for admins and tests.</summary>
    public void SetBiomass(Entity<CMUBiomassComponent> xeno, float biomass)
    {
        xeno.Comp.Biomass = Math.Max(0, biomass);
    }

    private CMUBiomassComponent EnsureBiomass(EntityUid xeno)
    {
        if (TryComp(xeno, out CMUBiomassComponent? biomass))
            return biomass;

        biomass = AddComp<CMUBiomassComponent>(xeno);
        biomass.Action = _actions.AddAction(xeno, ShopAction);
        _ui.SetUi(xeno, CMUMutationShopUi.Key, new InterfaceData("CMUMutationShopBui"));
        return biomass;
    }

    private void OnShopAction(Entity<CMUBiomassComponent> ent, ref CMUMutationsActionEvent args)
    {
        if (args.Handled || ActiveRule() is not { } rule)
            return;

        args.Handled = true;
        UpdateShop(ent, rule);
        _ui.TryOpenUi(ent.Owner, CMUMutationShopUi.Key, ent.Owner);
    }

    private void UpdateShop(Entity<CMUBiomassComponent> ent, CMUXenoMutationsRuleComponent rule)
    {
        _ui.SetUiState(ent.Owner, CMUMutationShopUi.Key, new CMUMutationShopState((int) ent.Comp.Biomass,
            (int) rule.MaxBiomass, rule.CostPerMutation, new List<ProtoId<CMUXenoMutationPrototype>>(ent.Comp.Mutations)));
    }

    private void OnBuy(Entity<CMUBiomassComponent> ent, ref CMUMutationBuyMsg args)
    {
        if (args.Actor != ent.Owner || ActiveRule() is not { } rule || _mobState.IsDead(ent) ||
            !_protos.TryIndex(args.Mutation, out var mutation) ||
            !CMUMutationShop.CanBuy(_protos, ent.Comp.Mutations, mutation, Prototype(ent)?.ID))
            return;

        var price = CMUMutationShop.Price(mutation, rule.CostPerMutation, ent.Comp.Mutations.Count);
        if (ent.Comp.Biomass < price)
        {
            _popup.PopupEntity(Loc.GetString("cmu-mutation-too-poor",
                ("cost", price), ("biomass", (int) ent.Comp.Biomass)), ent, ent, PopupType.SmallCaution);
            return;
        }

        ent.Comp.Biomass -= price;
        ent.Comp.Spent += price;
        if (mutation.Upgrades is { } below && _protos.TryIndex(below, out var replaced))
            EntityManager.RemoveComponents(ent, replaced.Components);

        EntityManager.AddComponents(ent, mutation.Components);
        ent.Comp.Mutations.Add(mutation.ID);
        _popup.PopupEntity(Loc.GetString("cmu-mutation-bought", ("name", Loc.GetString(mutation.Name))), ent, ent);
        UpdateShop(ent, rule);
    }

    /// <summary>Evolving sheds every mutation and refunds what it cost; the biomass carries over, past the cap.</summary>
    private void OnNewXenoEvolved(ref NewXenoEvolvedEvent args)
    {
        if (ActiveRule() is not { } rule || !TryComp(args.OldXeno, out CMUBiomassComponent? old) ||
            !TryComp(args.NewXeno, out XenoComponent? xeno) || rule.Excluded.Contains(xeno.Role))
            return;

        var refund = old.Spent;
        var biomass = EnsureBiomass(args.NewXeno);
        biomass.Biomass = old.Biomass + refund;
        biomass.Stages = old.Stages;
        if (refund > 0)
        {
            _popup.PopupEntity(Loc.GetString("cmu-mutation-refunded", ("refund", refund)), args.NewXeno,
                args.NewXeno, PopupType.Medium);
        }
    }

    private void OnHostNested(ref CMUHostNestedEvent args)
    {
        if (ActiveRule() is not { } rule || HasComp<CMUBiomassHostComponent>(args.Victim))
            return;

        AddComp<CMUBiomassHostComponent>(args.Victim);
        if (CompOrNull<HiveMemberComponent>(args.Xeno)?.Hive is { } hive)
            AddHostIncome(rule, hive);

        if (TryComp(args.Xeno, out CMUBiomassComponent? biomass) && biomass.Biomass < rule.NestBiomassCap)
            biomass.Biomass = Math.Min(rule.NestBiomassCap, biomass.Biomass + rule.NestBiomass);
    }

    private void OnLarvaBurst(ref CMULarvaBurstEvent args)
    {
        if (ActiveRule() is { } rule && args.Hive is { } hive)
            AddHostIncome(rule, hive);
    }

    private static void AddHostIncome(CMUXenoMutationsRuleComponent rule, EntityUid hive)
    {
        rule.HiveHostIncome[hive] = Math.Min(rule.MaxHostIncome,
            rule.HiveHostIncome.GetValueOrDefault(hive) + rule.HostIncome);
    }
}
