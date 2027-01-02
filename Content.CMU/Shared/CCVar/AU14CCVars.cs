using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Shared.CMU14.CCVar;

[CVarDefs]
public sealed partial class AU14CCVars : CVars
{
    /// <summary>
    /// TODO: Whether the AU14 entity fire spreading system is enabled.
    /// </summary>
    public static readonly CVarDef<bool> FireSpreading =
        CVarDef.Create("au14.fire_spreading", false, CVar.SERVERONLY);

    public static readonly CVarDef<bool> SellCargoRewards =
        CVarDef.Create("au14.sell_cargo_rewards", true, CVar.SERVERONLY);

    // master switch for the AU14 comms overhaul, off = stock radio behavior
    public static readonly CVarDef<bool> NewCommsSystem =
        CVarDef.Create("au14.new_comms_system", true, CVar.SERVERONLY);

    // same switch scoped to the CLF/INSFOR nets. off = their channels fall back to stock
    // radio (no anchor gating, distance garble, COMSEC static or callsign masking) while
    // GOVFOR and OPFOR keep the system. flip it with the clfcomms command, not cvar - the
    // cvar command is host-only and admins need this mid-round
    public static readonly CVarDef<bool> NewCommsSystemClf =
        CVarDef.Create("au14.new_comms_system_clf", true, CVar.SERVERONLY);


    /// <summary>
    /// With the "Separated" HUD layout the chat panel sits to the right of the viewport, which pushes the
    /// game view left of the monitor centre. When on, the viewport pane is padded so the game view sits in
    /// the middle of the window (at the cost of a slightly narrower viewport).
    /// </summary>
    // the AN/PRC-117G panel's first-open briefing has been read and dismissed
    public static readonly CVarDef<bool> AnprcIntroSeen =
        CVarDef.Create("au14.anprc_intro_seen", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    // expert view on the AN/PRC-117G panel: hides the explanations under each control and
    // prints the set's own shorthand. every control works the same either way
    public static readonly CVarDef<bool> AnprcExpertView =
        CVarDef.Create("au14.anprc_expert_view", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> CenterSeparatedViewport =
        CVarDef.Create("au14.center_separated_viewport", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<string> SeparatedHudStatusSide =
        CVarDef.Create("au14.separated_hud_status_side", "right", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Hide this player's username from the round-end summary, so other players can't tie it to the character.
    /// Client-side preference, replicated so the server can read it at round end.
    /// </summary>
    public static readonly CVarDef<bool> HideRoundEndUsername =
        CVarDef.Create("cmu.hide_round_end_username", false, CVar.ARCHIVE | CVar.REPLICATED | CVar.CLIENT);

    /// <summary>Whether players who died may go back to the lobby and join the round again.</summary>
    public static readonly CVarDef<bool> RespawnEnabled =
        CVarDef.Create("cmu.respawn_enabled", true, CVar.SERVERONLY);

    /// <summary>Minutes from death until a player may join again. Read on every attempt, so it applies to the already dead.</summary>
    public static readonly CVarDef<int> RespawnMinutes =
        CVarDef.Create("cmu.respawn_minutes", 10, CVar.SERVERONLY);

    /// <summary>Living govfor per tier 3 slot in Nuclear War and Crash, at least one slot. 0 goes back to the hive's fraction.</summary>
    public static readonly CVarDef<int> GovforPerTierThreeSlot =
        CVarDef.Create("cmu.govfor_per_tier_three_slot", 15, CVar.SERVERONLY);

    /// <summary>Living govfor per xeno that may be alive in Nuclear War and Crash before joining closes. 0 for no limit.</summary>
    public static readonly CVarDef<int> GovforPerXenoSlot =
        CVarDef.Create("cmu.govfor_per_xeno_slot", 5, CVar.SERVERONLY);

    /// <summary>A hive in Nuclear War and Crash can have a Queen once more than this many govfor were alive at once. 0 for always.</summary>
    public static readonly CVarDef<int> GovforForQueen =
        CVarDef.Create("cmu.govfor_for_queen", 18, CVar.SERVERONLY);

    /// <summary>Percent chance that a Queen's melee hit takes off an arm or a leg, whatever its damage.</summary>
    public static readonly CVarDef<int> QueenSeverChance =
        CVarDef.Create("cmu.queen_sever_chance", 0, CVar.SERVERONLY);

    /// <summary>Whether Nuclear War and Crash shift the xeno multipliers against the side that is ahead.</summary>
    public static readonly CVarDef<bool> AutoBalance =
        CVarDef.Create("cmu.auto_balance", true, CVar.SERVERONLY);

    /// <summary>The shift now applied, from 1, weakening xenos, to -1, strengthening them. Set by the game mode, not by hand.</summary>
    public static readonly CVarDef<float> XenoBalanceShift =
        CVarDef.Create("cmu.xeno_balance_shift", 0f, CVar.REPLICATED | CVar.SERVER);

    /// <summary>The furthest automatic balance moves the shift at one check, a minute apart.</summary>
    public static readonly CVarDef<float> BalanceShiftStep =
        CVarDef.Create("cmu.balance_shift_step", 0.2f, CVar.SERVERONLY);

    /// <summary>Armor a full shift takes from xenos, or adds to them, when their damage is worked out. 0 for none.</summary>
    public static readonly CVarDef<int> XenoBalanceArmor =
        CVarDef.Create("cmu.xeno_balance_armor", 5, CVar.REPLICATED | CVar.SERVER);

    // What a living govfor on the planet or elsewhere, and a living xeno of each tier, adds to its side of the balance score.
    public static readonly CVarDef<int> BalancePointsGround =
        CVarDef.Create("cmu.balance_points_ground", 40, CVar.SERVERONLY);

    public static readonly CVarDef<int> BalancePointsShip =
        CVarDef.Create("cmu.balance_points_ship", 16, CVar.SERVERONLY);

    public static readonly CVarDef<int> BalancePointsTierOne =
        CVarDef.Create("cmu.balance_points_tier_one", 180, CVar.SERVERONLY);

    public static readonly CVarDef<int> BalancePointsTierTwo =
        CVarDef.Create("cmu.balance_points_tier_two", 220, CVar.SERVERONLY);

    public static readonly CVarDef<int> BalancePointsTierThree =
        CVarDef.Create("cmu.balance_points_tier_three", 240, CVar.SERVERONLY);

    public static readonly CVarDef<int> BalancePointsTierFour =
        CVarDef.Create("cmu.balance_points_tier_four", 260, CVar.SERVERONLY);

    /// <summary>For each mutation a living xeno has bought, every tier counted.</summary>
    public static readonly CVarDef<int> BalancePointsMutation =
        CVarDef.Create("cmu.balance_points_mutation", 3, CVar.SERVERONLY);

    // Hours in a role needed for each playtime medal on non-xeno jobs. Platinum is the highest medal.
    // Xeno rank icons in the playtime stats window keep using the rmc.playtime_*_medal_time_hours cvars.
    public static readonly CVarDef<int> PlaytimeMedalBronzeHours =
        CVarDef.Create("cmu.playtime_medal_bronze_hours", 8, CVar.REPLICATED | CVar.SERVER);

    public static readonly CVarDef<int> PlaytimeMedalSilverHours =
        CVarDef.Create("cmu.playtime_medal_silver_hours", 20, CVar.REPLICATED | CVar.SERVER);

    public static readonly CVarDef<int> PlaytimeMedalGoldHours =
        CVarDef.Create("cmu.playtime_medal_gold_hours", 30, CVar.REPLICATED | CVar.SERVER);

    public static readonly CVarDef<int> PlaytimeMedalPlatinumHours =
        CVarDef.Create("cmu.playtime_medal_platinum_hours", 40, CVar.REPLICATED | CVar.SERVER);
}
