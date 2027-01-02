using System.Diagnostics.CodeAnalysis;
using Content.Server.CMU14.NuclearWar;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.GameTicking.Components;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>What admins change in the AI hive panel. All but the progress lasts until the server restarts.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    private readonly Dictionary<CMUAiHiveSetting, float> _changed = new();

    /// <summary>How many times as fast as usual AI xenos build.</summary>
    private float _buildSpeed = 1;

    /// <summary>AI xenos melt guns, ammunition and medical supplies that lie on the ground.</summary>
    private bool _meltItems = true;

    /// <summary>AI xenos with less than this share of their health fall back to heal.</summary>
    private float _retreatHealth = 0.5f;

    /// <summary>Humans this close to a weed node keep hurt xenos from it.</summary>
    private const float RefugeDistance = 12;

    /// <summary>Boilers wait at a weed node this close, and otherwise only back off.</summary>
    private const float RechargeRefugeRange = 20;

    protected override void Started(EntityUid uid, CMUAiHiveRuleComponent rule, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, rule, gameRule, args);
        foreach (var (setting, value) in _changed)
            rule.Set(setting, value);
    }

    public CMUAiHiveState PanelState()
    {
        var query = QueryActiveRules();
        var active = query.MoveNext(out _, out _, out var rule, out _);
        var wave = active ? NextWave(rule!) : null;
        // Between rounds it shows what the next one starts with.
        rule ??= new CMUAiHiveRuleComponent();
        var values = new float[CMUAiHiveSettings.All.Length];
        foreach (var setting in CMUAiHiveSettings.All)
        {
            values[(int) setting] = setting switch
            {
                CMUAiHiveSetting.BuildSpeed => _buildSpeed,
                CMUAiHiveSetting.MeltItems => _meltItems ? 1 : 0,
                CMUAiHiveSetting.RetreatHealth => _retreatHealth,
                CMUAiHiveSetting.DeathCost => _swarm.DeathCost,
                _ => active ? rule.Get(setting) : _changed.GetValueOrDefault(setting, rule.Get(setting)),
            };
        }

        return new CMUAiHiveState(active, active && rule.Growing, FallenHive(out _, out _), wave, values);
    }

    /// <summary>The hive that has lost its core, or never found a place for one.</summary>
    private bool FallenHive([NotNullWhen(true)] out CMUAiHiveRuleComponent? rule, [NotNullWhen(true)] out CMUNuclearWarRuleComponent? war)
    {
        war = null;
        var query = QueryActiveRules();
        if (!query.MoveNext(out _, out _, out rule, out _) || !rule.Failed && !CoreGone(rule))
            return false;

        var wars = EntityQueryEnumerator<CMUNuclearWarRuleComponent, ActiveGameRuleComponent>();
        return wars.MoveNext(out war, out _) && war.Target != null;
    }

    /// <summary>
    ///     Grows a new core in place of the destroyed one, with the progress kept. A war that has been decided goes on
    ///     for as long as the round lasts.
    /// </summary>
    public bool TryRegrow()
    {
        if (!FallenHive(out var rule, out var war))
            return false;

        var failed = rule.Failed;
        if (!GrowCore(rule, war))
        {
            // Without a new core the xenos left still get their orders.
            rule.Failed = failed;
            return false;
        }

        rule.Failed = false;
        rule.CoreLost = false;
        rule.NextWave = TimeSpan.Zero;
        // The round led past the old core.
        rule.PatrolOrder = null;
        rule.PatrolLegs.Clear();
        war.Finished = false;
        ChatManager.DispatchServerAnnouncement(Loc.GetString("cmu-ai-nw-core-regrown"));
        return true;
    }

    /// <returns>False when the value is out of range, or there is no AI hive to change the progress of.</returns>
    public bool TryChange(CMUAiHiveSetting setting, float value)
    {
        if (!CMUAiHiveSettings.IsValid(setting, value))
            return false;

        if (setting == CMUAiHiveSetting.BuildSpeed)
        {
            _buildSpeed = value;
            return true;
        }

        if (setting == CMUAiHiveSetting.RetreatHealth)
        {
            _retreatHealth = value;
            return true;
        }

        if (setting == CMUAiHiveSetting.DeathCost)
        {
            _swarm.DeathCost = value;
            return true;
        }

        if (setting == CMUAiHiveSetting.MeltItems)
        {
            _meltItems = value >= 0.5f;
            return true;
        }

        var query = QueryActiveRules();
        var active = query.MoveNext(out _, out _, out var rule, out _);
        if (active)
            rule!.Set(setting, value);
        if (setting == CMUAiHiveSetting.Progress)
            return active;

        _changed[setting] = value;
        return true;
    }

    /// <summary>What a role melts with acid. Builders need their plasma for the hive, so they only clear their way.</summary>
    private CMUMeltTargets MeltTargets(CMUAiHiveRole role)
    {
        var targets = role switch
        {
            CMUAiHiveRole.Raider => CMUMeltTargets.Barricades | CMUMeltTargets.Weapons | CMUMeltTargets.Climbed | CMUMeltTargets.Blocking,
            CMUAiHiveRole.Patrol => CMUMeltTargets.All,
            CMUAiHiveRole.Guard => CMUMeltTargets.Barricades | CMUMeltTargets.Items | CMUMeltTargets.Climbed | CMUMeltTargets.Blocking,
            CMUAiHiveRole.Builder => CMUMeltTargets.Climbed | CMUMeltTargets.Blocking,
            _ => CMUMeltTargets.None,
        };
        return _meltItems ? targets : targets & ~CMUMeltTargets.Items;
    }

    /// <summary>The time between two looks at what a builder does. Fast ones would mostly wait for the next order.</summary>
    private TimeSpan BuildInterval(TimeSpan normal) => normal / Math.Max(1, _buildSpeed);
}
