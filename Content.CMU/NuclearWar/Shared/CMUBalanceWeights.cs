using Content.Shared.CMU14.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.NuclearWar;

/// <summary>What one living govfor or xeno is worth in the <see cref="CMUBalanceScore"/>. Admins can change these.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUBalanceWeights(int Ground, int Ship, int TierOne, int TierTwo, int TierThree, int TierFour,
    int Mutation)
{
    /// <summary>
    ///     Five govfor on the planet make 200, the middle of tier 1 and tier 2, and aboard ship they count for 40%.
    /// </summary>
    public static readonly CMUBalanceWeights Default = new(40, 16, 180, 220, 240, 260, 3);

    /// <summary>A larva that has yet to evolve.</summary>
    public const int TierZero = 80;
    public const int Max = 1000;

    public bool IsValid => InRange(Ground) && InRange(Ship) && InRange(TierOne) && InRange(TierTwo) &&
        InRange(TierThree) && InRange(TierFour) && InRange(Mutation);

    private static bool InRange(int points) => points is >= 0 and <= Max;

    public static CMUBalanceWeights Read(IConfigurationManager config) => new(
        config.GetCVar(AU14CCVars.BalancePointsGround),
        config.GetCVar(AU14CCVars.BalancePointsShip),
        config.GetCVar(AU14CCVars.BalancePointsTierOne),
        config.GetCVar(AU14CCVars.BalancePointsTierTwo),
        config.GetCVar(AU14CCVars.BalancePointsTierThree),
        config.GetCVar(AU14CCVars.BalancePointsTierFour),
        config.GetCVar(AU14CCVars.BalancePointsMutation));

    public void Write(IConfigurationManager config)
    {
        config.SetCVar(AU14CCVars.BalancePointsGround, Ground);
        config.SetCVar(AU14CCVars.BalancePointsShip, Ship);
        config.SetCVar(AU14CCVars.BalancePointsTierOne, TierOne);
        config.SetCVar(AU14CCVars.BalancePointsTierTwo, TierTwo);
        config.SetCVar(AU14CCVars.BalancePointsTierThree, TierThree);
        config.SetCVar(AU14CCVars.BalancePointsTierFour, TierFour);
        config.SetCVar(AU14CCVars.BalancePointsMutation, Mutation);
    }
}

/// <summary>One check of the balance: the shift the score asked for and the one applied, at a minute of the round.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUBalanceSample(float Minute, float Target, float Applied);
