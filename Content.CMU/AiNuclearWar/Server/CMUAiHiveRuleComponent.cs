using System.Linq;
using Content.Server.CMU14.Xenomorphs.Swarm;
using Content.Shared.CMU14.AiNuclearWar;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.AiNuclearWar;

/// <summary>What an AI xeno does for as long as it lives, or until the core falls.</summary>
public enum CMUAiHiveRole : byte
{
    Weeder,
    Builder,
    Raider,
    Guard,
    Patrol,
}

/// <summary>
///     Runs the hive of Nuclear War without players: grows a core at the xenos' spawn point, sends out waves of AI
///     xenos sized by the humans on the planet, and stops once the core is destroyed, unless an admin
///     has it grow a new one.
/// </summary>
[RegisterComponent]
public sealed partial class CMUAiHiveRuleComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Core;

    /// <summary>Sent before tier one joins.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Starters = new();

    [DataField(required: true)]
    public List<EntProtoId> TierOne = new();

    [DataField(required: true)]
    public List<EntProtoId> TierTwo = new();

    [DataField(required: true)]
    public List<EntProtoId> TierThree = new();

    /// <summary>Strains that come in place of a caste above now and then, and count as it.</summary>
    [DataField]
    public Dictionary<EntProtoId, List<EntProtoId>> Strains = new();

    /// <summary>How often one of its strains comes in place of a caste that has any.</summary>
    [DataField]
    public float StrainChance = 0.4f;

    /// <summary>From 0 to 100. Decides which castes the waves are made of.</summary>
    [DataField]
    public float Progress;

    /// <summary>Progress per minute from the first death of an AI xeno, for as long as the core stands.</summary>
    [DataField]
    public float ProgressRate = 0.5f;

    /// <summary>Progress for each stage a disk printer completes. There are 15 in all.</summary>
    [DataField]
    public float ProgressPerStage = 1;

    /// <summary>One of the hive's xenos has died.</summary>
    public bool Growing;

    /// <summary>The stages of each printer that have added progress.</summary>
    public readonly Dictionary<EntityUid, int> Stages = new();

    /// <summary>The share of that tier among living xenos that fight, once it joined. The rest are of the first one.</summary>
    [DataField]
    public float TierTwoChance = 0.4f;

    [DataField]
    public float TierThreeChance = 0.2f;

    /// <summary>The same in the last stage.</summary>
    [DataField]
    public float LateTierThreeChance = 0.4f;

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

    /// <summary>
    ///     Living raiders, guards and patrols the hive grows towards however many humans there are, in the proportions
    ///     above. Weeders and builders come on top. Zero to go by the humans.
    /// </summary>
    [DataField]
    public int TotalXenos;

    /// <summary>Humans past this many do not add xenos.</summary>
    [DataField]
    public int MaxHumans = 40;

    /// <summary>Damage the hive's xenos take before falling and dying, as a share of what their caste takes.</summary>
    [DataField]
    public float Health = 0.3f;

    /// <summary>Most xenos of one wave, as a share of what the hive grows towards.</summary>
    [DataField]
    public float WaveShare = 0.3f;

    /// <summary>How far waves swing above and below that share over time, as a sine. 0.5 is from half to one and a half times.</summary>
    [DataField]
    public float WaveSwing = 0.5f;

    /// <summary>How long one swing up and down takes.</summary>
    [DataField]
    public TimeSpan WaveSwingPeriod = TimeSpan.FromMinutes(5);

    /// <summary>When the first wave came, at which the swing starts.</summary>
    public TimeSpan? FirstWave;

    /// <summary>Grows a line of weed nodes from the core to the disk printers and the bomb.</summary>
    [DataField(required: true)]
    public EntProtoId Weeder;

    /// <summary>How many weeders the hive keeps alive. They come on top of the xenos above.</summary>
    [DataField]
    public int Weeders = 2;

    /// <summary>Builds walls, doors and traps around the core and the nodes. Weeders help once they are done.</summary>
    [DataField(required: true)]
    public EntProtoId Builder;

    /// <summary>Takes over from the builder when tier two joins.</summary>
    [DataField(required: true)]
    public EntProtoId MasterBuilder;

    [DataField]
    public int Builders = 10;

    /// <summary>Builders that come all at once with the first wave. Those lost are only replaced below <see cref="Builders"/>.</summary>
    [DataField]
    public int StartBuilders = 25;

    /// <summary>The share of the builders that each disk printer gets, but at least one. None for zero.</summary>
    [DataField]
    public float DiskBuilderShare = 0.1f;

    public int BuildersPerDisk => DiskBuilderShare <= 0
        ? 0
        : Math.Max(1, (int) MathF.Round(Builders * DiskBuilderShare, MidpointRounding.AwayFromZero));

    /// <summary>The printer each of those fortifies.</summary>
    public readonly Dictionary<EntityUid, EntityUid> DiskBuilders = new();

    public const int DefaultMaxBlocks = 3000;
    public const int DefaultMaxTraps = 150;
    public const int DefaultMaxNodes = 100;

    /// <summary>Standing walls and doors at which building stops. Admins can change it by command.</summary>
    [DataField]
    public int MaxBlocks = DefaultMaxBlocks;

    /// <summary>The same for sticky resin and spikes.</summary>
    [DataField]
    public int MaxTraps = DefaultMaxTraps;

    /// <summary>Tiles between weed nodes.</summary>
    [DataField]
    public float NodeSpacing = 7;

    /// <summary>Living nodes at which the weeders stop planting.</summary>
    [DataField]
    public int MaxNodes = DefaultMaxNodes;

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
    public TimeSpan NextBuild;
    public TimeSpan NextAbilities;
    public readonly List<EntityUid> Nodes = new();

    public readonly CMUHiveBuildings Buildings = new();

    /// <summary>Objectives a weeder reached without being able to plant there.</summary>
    public readonly HashSet<EntityUid> Unweedable = new();

    /// <summary>Objects nobody can stand next to.</summary>
    public readonly HashSet<EntityUid> Unusable = new();
    public readonly Dictionary<EntityUid, CMUAiHiveRole> Xenos = new();

    /// <summary>The round every patrol walks. They set out from different stops.</summary>
    public CMUSwarmOrder? PatrolOrder;
    public int NextPatrolStop;

    /// <summary>The stop each patrol is heading to, and since when.</summary>
    public readonly Dictionary<EntityUid, (int Stop, TimeSpan Since)> PatrolLegs = new();

    /// <summary>The shared order of everyone sent after the same target.</summary>
    public readonly Dictionary<EntityUid, CMUSwarmOrder> Hunts = new();

    /// <summary>Most squads that gather at a time to attack from different sides. One for no squads at all.</summary>
    [DataField]
    public int MaxSquads = 3;

    /// <summary>Seconds the first squad in place waits for the others.</summary>
    [DataField]
    public float SquadWait = 30;

    public readonly List<CMUAiSquad> Squads = new();

    /// <summary>Raiders that attack on their own, and until when they do so however far they have to go.</summary>
    public readonly Dictionary<EntityUid, TimeSpan> Attacking = new();

    /// <summary>When another pack may be sent after each target.</summary>
    public readonly Dictionary<EntityUid, TimeSpan> NextPacks = new();

    /// <summary>Adds the progress for stages a printer completed since the last time.</summary>
    public void CountStages(EntityUid printer, int completed)
    {
        // Admins can take stages back, which must not make them count twice.
        var counted = Stages.GetValueOrDefault(printer);
        if (completed <= counted)
            return;

        Stages[printer] = completed;
        AddProgress((completed - counted) * ProgressPerStage);
    }

    public void AddProgress(float amount) => Progress = Math.Clamp(Progress + amount, 0, CMUAiHiveProgress.Max);

    /// <summary>What the admin panel shows, except for the building speed, which test xenos share.</summary>
    public float Get(CMUAiHiveSetting setting) => setting switch
    {
        CMUAiHiveSetting.Progress => Progress,
        CMUAiHiveSetting.ProgressRate => ProgressRate,
        CMUAiHiveSetting.ProgressPerStage => ProgressPerStage,
        CMUAiHiveSetting.TierTwoChance => TierTwoChance,
        CMUAiHiveSetting.TierThreeChance => TierThreeChance,
        CMUAiHiveSetting.LateTierThreeChance => LateTierThreeChance,
        CMUAiHiveSetting.TotalXenos => TotalXenos,
        CMUAiHiveSetting.Builders => Builders,
        CMUAiHiveSetting.DiskBuilderShare => DiskBuilderShare,
        CMUAiHiveSetting.RaidersPerHuman => RaidersPerHuman,
        CMUAiHiveSetting.GuardsPerHuman => GuardsPerHuman,
        CMUAiHiveSetting.PatrolsPerHuman => PatrolsPerHuman,
        CMUAiHiveSetting.Health => Health,
        CMUAiHiveSetting.WaveShare => WaveShare,
        CMUAiHiveSetting.WaveSwing => WaveSwing,
        CMUAiHiveSetting.MaxSquads => MaxSquads,
        CMUAiHiveSetting.SquadWait => SquadWait,
        _ => 0,
    };

    public void Set(CMUAiHiveSetting setting, float value)
    {
        switch (setting)
        {
            case CMUAiHiveSetting.Progress:
                Progress = value;
                break;
            case CMUAiHiveSetting.ProgressRate:
                ProgressRate = value;
                break;
            case CMUAiHiveSetting.ProgressPerStage:
                ProgressPerStage = value;
                break;
            case CMUAiHiveSetting.TierTwoChance:
                TierTwoChance = value;
                break;
            case CMUAiHiveSetting.TierThreeChance:
                TierThreeChance = value;
                break;
            case CMUAiHiveSetting.LateTierThreeChance:
                LateTierThreeChance = value;
                break;
            case CMUAiHiveSetting.Builders:
                Builders = (int) MathF.Round(value);
                break;
            case CMUAiHiveSetting.DiskBuilderShare:
                DiskBuilderShare = value;
                break;
            case CMUAiHiveSetting.TotalXenos:
                TotalXenos = (int) MathF.Round(value);
                break;
            case CMUAiHiveSetting.RaidersPerHuman:
                RaidersPerHuman = value;
                break;
            case CMUAiHiveSetting.GuardsPerHuman:
                GuardsPerHuman = value;
                break;
            case CMUAiHiveSetting.PatrolsPerHuman:
                PatrolsPerHuman = value;
                break;
            case CMUAiHiveSetting.Health:
                Health = value;
                break;
            case CMUAiHiveSetting.WaveShare:
                WaveShare = value;
                break;
            case CMUAiHiveSetting.WaveSwing:
                WaveSwing = value;
                break;
            case CMUAiHiveSetting.MaxSquads:
                MaxSquads = (int) MathF.Round(value);
                break;
            case CMUAiHiveSetting.SquadWait:
                SquadWait = value;
                break;
        }
    }

    /// <summary>How many xenos the hive wants alive with so many human players on the planet.</summary>
    public int WantedXenos(int humans) => Enum.GetValues<CMUAiHiveRole>().Sum(role => Wanted(role, humans));

    public int Wanted(CMUAiHiveRole role, int humans)
    {
        if (role == CMUAiHiveRole.Weeder)
            return Weeders;
        if (role == CMUAiHiveRole.Builder)
            return Builders;

        if (TotalXenos > 0)
            return FixedShare(role);

        var perHuman = role switch
        {
            CMUAiHiveRole.Raider => RaidersPerHuman,
            CMUAiHiveRole.Guard => GuardsPerHuman,
            _ => PatrolsPerHuman,
        };
        return (int) MathF.Round(Math.Min(humans, MaxHumans) * perHuman, MidpointRounding.AwayFromZero);
    }

    private int FixedShare(CMUAiHiveRole role)
    {
        var sum = RaidersPerHuman + GuardsPerHuman + PatrolsPerHuman;
        if (sum <= 0)
            return 0;

        var guards = (int) (TotalXenos * GuardsPerHuman / sum);
        var patrols = (int) (TotalXenos * PatrolsPerHuman / sum);
        return role switch
        {
            CMUAiHiveRole.Guard => guards,
            CMUAiHiveRole.Patrol => patrols,
            _ => TotalXenos - guards - patrols,
        };
    }

    /// <summary>The role that lacks the largest share of its xenos, weeders and builders first. Null when none lacks any.</summary>
    public CMUAiHiveRole? NextRole(int humans)
    {
        var living = new int[Enum.GetValues<CMUAiHiveRole>().Length];
        foreach (var role in Xenos.Values)
            living[(int) role]++;
        return NextRole(humans, living);
    }

    /// <param name="alive">Living xenos of each role.</param>
    public CMUAiHiveRole? NextRole(int humans, int[] alive)
    {
        CMUAiHiveRole? next = null;
        var lowest = 1f;
        foreach (var role in Enum.GetValues<CMUAiHiveRole>())
        {
            var wanted = Wanted(role, humans);
            var living = alive[(int) role];
            if (living >= wanted)
                continue;
            if (role is CMUAiHiveRole.Weeder or CMUAiHiveRole.Builder)
                return role;
            if ((float) living / wanted >= lowest)
                continue;

            next = role;
            lowest = (float) living / wanted;
        }

        return next;
    }

    /// <param name="swing">What <see cref="Swing"/> gives for the time of the wave.</param>
    public int WaveSize(int wanted, int living, float swing = 1) =>
        Math.Clamp(wanted - living, 0, Math.Max(1, (int) MathF.Ceiling(wanted * WaveShare * swing)));

    /// <summary>The size of a wave. Builders left from the start beyond those the hive keeps take no one's place.</summary>
    /// <param name="alive">Living xenos of each role.</param>
    public int WaveSize(int humans, int[] alive, float swing)
    {
        var spare = Math.Max(0, alive[(int) CMUAiHiveRole.Builder] - Builders);
        return WaveSize(WantedXenos(humans), alive.Sum() - spare, swing);
    }

    /// <summary>What a wave would be made of.</summary>
    /// <param name="alive">Living xenos of each role.</param>
    /// <param name="ones">Living xenos of each tier that fight.</param>
    public CMUAiHiveWave PlanWave(int seconds, int humans, int[] alive, int ones, int twos, int threes, float swing)
    {
        alive = (int[]) alive.Clone();
        var (oldOnes, oldTwos, oldThrees) = (ones, twos, threes);
        var (builders, weeders) = (0, 0);
        if (FirstWave == null && Builders > 0)
        {
            builders = StartBuilders;
            alive[(int) CMUAiHiveRole.Builder] += StartBuilders;
        }

        var size = WaveSize(humans, alive, swing);
        for (var i = 0; i < size && NextRole(humans, alive) is { } role; i++)
        {
            alive[(int) role]++;
            if (role == CMUAiHiveRole.Builder)
            {
                builders++;
                continue;
            }

            if (role == CMUAiHiveRole.Weeder)
            {
                weeders++;
                continue;
            }

            var castes = Castes(Progress, ones, twos, threes);
            if (castes == TierThree)
                threes++;
            else if (castes == TierTwo)
                twos++;
            else
                ones++;
        }

        return new CMUAiHiveWave(seconds, ones - oldOnes, twos - oldTwos, threes - oldThrees, builders, weeders);
    }

    /// <summary>What a wave so long after the first one is multiplied by.</summary>
    public float Swing(TimeSpan elapsed) => WaveSwingPeriod <= TimeSpan.Zero
        ? 1
        : 1 + WaveSwing * (float) Math.Sin(Math.Tau * (elapsed / WaveSwingPeriod));

    /// <summary>
    ///     The castes the next xeno is picked from: those of the tier that is furthest below its share, so that shares
    ///     hold for the living however long each tier survives.
    /// </summary>
    /// <param name="ones">Living xenos of each tier that fight.</param>
    public List<EntProtoId> Castes(float progress, int ones, int twos, int threes)
    {
        var stage = CMUAiHiveProgress.Stage(progress);
        if (stage == CMUAiHiveStage.Drones)
            return Starters;

        var threeShare = stage switch
        {
            CMUAiHiveStage.TierThree => TierThreeChance,
            CMUAiHiveStage.MoreTierThree => LateTierThreeChance,
            _ => 0,
        };
        var twoShare = stage >= CMUAiHiveStage.TierTwo ? Math.Min(TierTwoChance, 1 - threeShare) : 0;
        var total = ones + twos + threes + 1;
        var one = (1 - twoShare - threeShare) * total - ones;
        var two = twoShare * total - twos;
        var three = threeShare * total - threes;
        if (three > one && three > two)
            return TierThree;

        return two > one ? TierTwo : TierOne;
    }
}
