using System.Linq;
using Content.Server.CMU14.NuclearWar;
using Content.Server.GameTicking.Rules;
using Content.Shared._RMC14.Dialog;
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
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _protos = default!;

    private const string ShopAction = "CMUActionXenoMutations";
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CMUBiomassComponent, CMUMutationsActionEvent>(OnShopAction);
        SubscribeLocalEvent<CMUBiomassComponent, CMUMutationChosenEvent>(OnMutationChosen);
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

        var xenos = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        while (xenos.MoveNext(out var uid, out var xeno, out var member))
        {
            if (rule.Excluded.Contains(xeno.Role) || _mobState.IsDead(uid) || member.Hive is not { } hive)
                continue;

            var biomass = EnsureBiomass(uid);
            if (biomass.Biomass >= rule.MaxBiomass)
                continue;

            var income = reactorIncome + rule.HiveHostIncome.GetValueOrDefault(hive) +
                         towerIncome.GetValueOrDefault(hive);
            if (CompOrNull<HiveComponent>(hive)?.CurrentQueen is { } queen && !_mobState.IsDead(queen))
                income += rule.QueenIncome;

            biomass.Biomass = Math.Min(rule.MaxBiomass, biomass.Biomass + income * minutes);
        }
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
        return biomass;
    }

    private void OnShopAction(Entity<CMUBiomassComponent> ent, ref CMUMutationsActionEvent args)
    {
        if (args.Handled || ActiveRule() is not { } rule)
            return;

        args.Handled = true;
        OpenShop(ent, rule);
    }

    private void OpenShop(Entity<CMUBiomassComponent> ent, CMUXenoMutationsRuleComponent rule)
    {
        var options = _protos.EnumeratePrototypes<CMUXenoMutationPrototype>()
            .Where(m => CanBuy(ent.Comp, m))
            .OrderBy(m => m.Category)
            .ThenBy(m => m.Cost)
            .ThenBy(m => m.ID)
            .Select(m => new DialogOption(
                Loc.GetString("cmu-mutation-option",
                    ("category", Loc.GetString($"cmu-mutation-category-{m.Category}")),
                    ("name", Loc.GetString(m.Name)),
                    ("cost", Price(rule, ent.Comp, m))),
                new CMUMutationChosenEvent(m.ID),
                tooltip: Loc.GetString(m.Description)))
            .ToList();

        var owned = ActiveMutations(ent.Comp).Select(m => Loc.GetString(m.Name)).ToList();
        var message = Loc.GetString("cmu-mutation-shop-message",
            ("biomass", (int) ent.Comp.Biomass),
            ("max", (int) rule.MaxBiomass),
            ("step", rule.CostPerMutation),
            ("owned", owned.Count == 0 ? Loc.GetString("cmu-mutation-none") : string.Join("、", owned)));
        _dialog.OpenOptions(ent, Loc.GetString("cmu-mutation-shop-title"), options, message);
    }

    /// <summary>
    ///     Not yet bought, and either the next tier of a bought mutation or the first of its category: like TGMC, a xeno
    ///     has one mutation of each category.
    /// </summary>
    private bool CanBuy(CMUBiomassComponent biomass, CMUXenoMutationPrototype mutation)
    {
        if (biomass.Mutations.Contains(mutation.ID))
            return false;

        if (mutation.Upgrades is { } below)
            return biomass.Mutations.Contains(below);

        return !biomass.Mutations.Any(id => _protos.TryIndex(id, out var owned) && owned.Category == mutation.Category);
    }

    private static int Price(CMUXenoMutationsRuleComponent rule, CMUBiomassComponent biomass, CMUXenoMutationPrototype mutation)
    {
        return mutation.Cost + rule.CostPerMutation * biomass.Mutations.Count;
    }

    /// <summary>The bought mutations not replaced by a higher tier.</summary>
    private IEnumerable<CMUXenoMutationPrototype> ActiveMutations(CMUBiomassComponent biomass)
    {
        var upgraded = new HashSet<string>();
        var bought = new List<CMUXenoMutationPrototype>();
        foreach (var id in biomass.Mutations)
        {
            if (!_protos.TryIndex(id, out var mutation))
                continue;

            bought.Add(mutation);
            if (mutation.Upgrades is { } below)
                upgraded.Add(below);
        }

        return bought.Where(m => !upgraded.Contains(m.ID));
    }

    private void OnMutationChosen(Entity<CMUBiomassComponent> ent, ref CMUMutationChosenEvent args)
    {
        if (ActiveRule() is not { } rule || _mobState.IsDead(ent) ||
            !_protos.TryIndex(args.Mutation, out var mutation) || !CanBuy(ent.Comp, mutation))
            return;

        var price = Price(rule, ent.Comp, mutation);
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
        OpenShop(ent, rule);
    }

    /// <summary>Evolving sheds every mutation and refunds what it cost; the biomass carries over, past the cap.</summary>
    private void OnNewXenoEvolved(ref NewXenoEvolvedEvent args)
    {
        if (ActiveRule() is not { } rule || !TryComp(args.OldXeno, out CMUBiomassComponent? old) ||
            !TryComp(args.NewXeno, out XenoComponent? xeno) || rule.Excluded.Contains(xeno.Role))
            return;

        var refund = old.Spent;
        EnsureBiomass(args.NewXeno).Biomass = old.Biomass + refund;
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
