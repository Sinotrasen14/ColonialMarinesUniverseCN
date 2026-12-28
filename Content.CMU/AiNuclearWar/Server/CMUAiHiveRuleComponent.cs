using System.Linq;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>What an AI xeno does for as long as it lives, or until the core falls.</summary>
public enum CMUAiHiveRole : byte
{
    Weeder,
    Raider,
    Guard,
    Patrol,
}

/// <summary>
///     Runs the hive of Nuclear War without players: grows a core at the xenos' spawn point, sends out waves of AI
///     xenos sized by the humans on the planet, and stops for good once the core is destroyed.
/// </summary>
[RegisterComponent]
public sealed partial class CMUAiHiveRuleComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Core;

    [DataField(required: true)]
    public List<EntProtoId> TierOne = new();

    [DataField(required: true)]
    public List<EntProtoId> TierTwo = new();

    [DataField(required: true)]
    public List<EntProtoId> TierThree = new();

    /// <summary>Round time from which each tier joins the waves.</summary>
    [DataField]
    public TimeSpan TierTwoAfter = TimeSpan.FromMinutes(12);

    [DataField]
    public TimeSpan TierThreeAfter = TimeSpan.FromMinutes(30);

    /// <summary>Chance of each xeno in a wave to be of that tier, once it joined.</summary>
    [DataField]
    public float TierTwoChance = 0.4f;

    [DataField]
    public float TierThreeChance = 0.2f;

    [DataField]
    public TimeSpan WaveInterval = TimeSpan.FromSeconds(60);

    /// <summary>Living xenos of each kind the hive grows towards, for each living human player on the planet.</summary>
    [DataField]
    public float RaidersPerHuman = 0.75f;

    /// <summary>These stay around the core.</summary>
    [DataField]
    public float GuardsPerHuman = 0.25f;

    /// <summary>These walk between the core, the disk printers and the bomb.</summary>
    [DataField]
    public float PatrolsPerHuman = 0.25f;

    /// <summary>Humans past this many do not add xenos.</summary>
    [DataField]
    public int MaxHumans = 40;

    /// <summary>Damage the hive's xenos take before falling and dying, as a share of what their caste takes.</summary>
    [DataField]
    public float Health = 0.3f;

    /// <summary>Most xenos of one wave, as a share of what the hive grows towards.</summary>
    [DataField]
    public float WaveShare = 0.3f;

    /// <summary>Grows a line of weed nodes from the core to the disk printers and the bomb.</summary>
    [DataField(required: true)]
    public EntProtoId Weeder;

    /// <summary>How many weeders the hive keeps alive. They come on top of the xenos above.</summary>
    [DataField]
    public int Weeders = 2;

    /// <summary>Tiles between weed nodes.</summary>
    [DataField]
    public float NodeSpacing = 7;

    /// <summary>Living nodes at which the weeders stop planting.</summary>
    [DataField]
    public int MaxNodes = 60;

    [DataField]
    public TimeSpan OrderInterval = TimeSpan.FromSeconds(3);

    /// <summary>A patrol that takes longer than this to reach its next stop skips it.</summary>
    [DataField]
    public TimeSpan PatrolTimeout = TimeSpan.FromMinutes(3);

    /// <summary>How often each xeno may use an ability or plant a node.</summary>
    [DataField]
    public TimeSpan AbilityInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>The core once it has grown, and still after it was destroyed.</summary>
    public EntityUid? Grown;

    /// <summary>No place for the core was found.</summary>
    public bool Failed;

    /// <summary>The destroyed core has been announced.</summary>
    public bool CoreLost;

    public TimeSpan NextWave;
    public TimeSpan NextOrders;
    public TimeSpan NextAbilities;
    public readonly List<EntityUid> Nodes = new();

    /// <summary>Objectives a weeder reached without being able to plant there.</summary>
    public readonly HashSet<EntityUid> Unweedable = new();
    public readonly Dictionary<EntityUid, CMUAiHiveRole> Xenos = new();

    /// <summary>The round every patrol walks. They set out from different stops.</summary>
    public CMUSwarmOrder? PatrolOrder;
    public int NextPatrolStop;

    /// <summary>The stop each patrol is heading to, and since when.</summary>
    public readonly Dictionary<EntityUid, (int Stop, TimeSpan Since)> PatrolLegs = new();

    /// <summary>The shared order of everyone sent after the same target.</summary>
    public readonly Dictionary<EntityUid, CMUSwarmOrder> Hunts = new();

    /// <summary>How many xenos the hive wants alive with so many human players on the planet.</summary>
    public int WantedXenos(int humans) => Enum.GetValues<CMUAiHiveRole>().Sum(role => Wanted(role, humans));

    public int Wanted(CMUAiHiveRole role, int humans)
    {
        var perHuman = role switch
        {
            CMUAiHiveRole.Weeder => 0,
            CMUAiHiveRole.Raider => RaidersPerHuman,
            CMUAiHiveRole.Guard => GuardsPerHuman,
            _ => PatrolsPerHuman,
        };
        return role == CMUAiHiveRole.Weeder
            ? Weeders
            : (int) MathF.Round(Math.Min(humans, MaxHumans) * perHuman, MidpointRounding.AwayFromZero);
    }

    /// <summary>The role that lacks the largest share of its xenos, weeders first. Null when none lacks any.</summary>
    public CMUAiHiveRole? NextRole(int humans)
    {
        CMUAiHiveRole? next = null;
        var lowest = 1f;
        foreach (var role in Enum.GetValues<CMUAiHiveRole>())
        {
            var wanted = Wanted(role, humans);
            var living = Xenos.Values.Count(other => other == role);
            if (living >= wanted)
                continue;
            if (role == CMUAiHiveRole.Weeder)
                return role;
            if ((float) living / wanted >= lowest)
                continue;

            next = role;
            lowest = (float) living / wanted;
        }

        return next;
    }

    public int WaveSize(int wanted, int living) =>
        Math.Clamp(wanted - living, 0, Math.Max(1, (int) MathF.Ceiling(wanted * WaveShare)));

    /// <summary>The castes one xeno is picked from, for a <paramref name="roll"/> from 0 to 1.</summary>
    public List<EntProtoId> Castes(TimeSpan round, float roll)
    {
        if (round >= TierThreeAfter)
        {
            if (roll < TierThreeChance)
                return TierThree;
            roll -= TierThreeChance;
        }

        return round >= TierTwoAfter && roll < TierTwoChance ? TierTwo : TierOne;
    }
}
