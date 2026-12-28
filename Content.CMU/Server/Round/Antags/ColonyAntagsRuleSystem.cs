using System;
using System.Collections.Generic;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.GameTicking.Rules;
using Content.Server.GameTicking.Rules.Components;
using Content.Shared.Antag;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.IoC;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.CMU14.Round.Antags;

public sealed partial class ColonyAntagsRuleSystem : GameRuleSystem<ColonyAntagsRuleComponent>
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    // True per-round coinflip odds for each antag. No demand boost or modifiers affect these.
    // Only used by Colony Fall and Insurgency presets.
    public static readonly Dictionary<string, float> AntagRulePrototypes = new()
    {
        { "Arsonist", 0.33f },
        { "BountyHunter", 0.33f },
        { "Cannibal", 0.20f },
        { "CLFSaboteur", 0.33f },
        { "CLFSleeperAgent", 0.20f },
        { "CLFSleeperAgentCommand", 0.10f },
        { "CLFVeteran", 0.33f },
        { "CorporateSpy", 0.50f },
        { "DrugDealer", 0.50f },
        { EarlyWarning.EWJoeRuleSystem.AntagId, 0.00f },
        { "RunawaySynth", 0.20f },
        { "SerialKiller", 0.20f },
        { "StrikeOrganizer", 0.50f },
        { "Replicant", 0.20f },
        { "Rider", 0.20f },
        { "Vigilante", 0.33f },
        { "Fugitive", 0.50f },
        { "WeylandYutaniAgent", 0.50f },
    };

    public static bool IsColonyAntagRule(string protoId)
        => protoId == EarlyWarning.EWJoeRuleSystem.AntagId
        || AntagRulePrototypes.ContainsKey(protoId);

    protected override void Added(EntityUid uid, ColonyAntagsRuleComponent component, GameRuleComponent gameRule, GameRuleAddedEvent args)
    {
        base.Added(uid, component, gameRule, args);

        var presetId = GameTicker.CurrentPreset?.ID ?? GameTicker.Preset?.ID;
        if (presetId == null
            || (!presetId.Equals("ColonyFall", StringComparison.InvariantCultureIgnoreCase)
                && !presetId.Equals("Insurgency", StringComparison.InvariantCultureIgnoreCase)))
            return;

        foreach (var (antag, chance) in AntagRulePrototypes)
        {
            if (antag == EarlyWarning.EWJoeRuleSystem.AntagId && GameTicker.CurrentPreset?.ID != "ColonyFall")
                continue;

            if (_random.Prob(chance))
                GameTicker.AddGameRule(antag);
        }
    }
}
