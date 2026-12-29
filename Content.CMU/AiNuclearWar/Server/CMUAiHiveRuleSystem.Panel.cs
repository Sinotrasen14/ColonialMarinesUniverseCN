using Content.Shared.CMU14.AiNuclearWar;
using Content.Shared.GameTicking.Components;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>What admins change in the AI hive panel. All but the progress lasts until the server restarts.</summary>
public sealed partial class CMUAiHiveRuleSystem
{
    private readonly Dictionary<CMUAiHiveSetting, float> _changed = new();

    /// <summary>How many times as fast as usual AI xenos build.</summary>
    private float _buildSpeed = 1;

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
        // Between rounds it shows what the next one starts with.
        rule ??= new CMUAiHiveRuleComponent();
        var values = new float[CMUAiHiveSettings.All.Length];
        foreach (var setting in CMUAiHiveSettings.All)
        {
            values[(int) setting] = setting == CMUAiHiveSetting.BuildSpeed
                ? _buildSpeed
                : active ? rule.Get(setting) : _changed.GetValueOrDefault(setting, rule.Get(setting));
        }

        return new CMUAiHiveState(active, active && rule.Growing, values);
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

        var query = QueryActiveRules();
        var active = query.MoveNext(out _, out _, out var rule, out _);
        if (active)
            rule!.Set(setting, value);
        if (setting == CMUAiHiveSetting.Progress)
            return active;

        _changed[setting] = value;
        return true;
    }

    /// <summary>The time between two looks at what a builder does. Fast ones would mostly wait for the next order.</summary>
    private TimeSpan BuildInterval(TimeSpan normal) => normal / Math.Max(1, _buildSpeed);
}
