using System.Globalization;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.NuclearWar;

/// <summary>
///     How the living sides of Nuclear War and Crash compare. Five govfor on the planet are worth one xeno halfway
///     between tier 1 and tier 2. Burrowed larvae, buildings and resources are left out.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct CMUBalanceScore(int Ground, int Ship, int Xenos, int XenoPoints)
{
    /// <summary>Five of these make 200, the middle of tier 1 (180) and tier 2 (220).</summary>
    public const int GroundPoints = 40;
    /// <summary>60% of <see cref="GroundPoints"/>: govfor who aren't on the planet.</summary>
    public const int ShipPoints = 24;

    public int GovforPoints => Ground * GroundPoints + Ship * ShipPoints;

    /// <summary>What a living xeno is worth by its displayed tier, 4 being the Queen and the King.</summary>
    public static int TierPoints(int tier) => tier switch
    {
        <= 0 => 80,
        1 => 180,
        2 => 220,
        3 => 240,
        _ => 260,
    };

    /// <summary>Even within a 5:4 lead for either side; beyond 2:1 the lead is large.</summary>
    public CMUBalanceVerdict Verdict
    {
        get
        {
            if (GovforPoints > XenoPoints * 2)
                return CMUBalanceVerdict.GovforFarAhead;
            if (XenoPoints > GovforPoints * 2)
                return CMUBalanceVerdict.XenosFarAhead;
            if (GovforPoints * 4 > XenoPoints * 5)
                return CMUBalanceVerdict.GovforAhead;
            return XenoPoints * 4 > GovforPoints * 5 ? CMUBalanceVerdict.XenosAhead : CMUBalanceVerdict.Even;
        }
    }

    /// <summary>What a full shift adds to the xenos' damage received and takes from their melee damage.</summary>
    public const float DamageShift = 0.3f;
    /// <summary>What a full shift takes from the xenos' speed.</summary>
    public const float SpeedShift = 0.1f; // CNCMU

    /// <summary>
    ///     The lead from -1, govfor 2:1 ahead or more, through 0, even, to 1, xenos 2:1 ahead or more. Positive weakens
    ///     xenos and negative strengthens them. Logarithmic, so the same lead weighs the same for either side.
    /// </summary>
    public float Shift
    {
        get
        {
            if (GovforPoints == XenoPoints)
                return 0;
            if (GovforPoints == 0)
                return 1;
            if (XenoPoints == 0)
                return -1;

            return (float) Math.Clamp(Math.Round(Math.Log2((double) XenoPoints / GovforPoints), 2), -1, 1);
        }
    }

    /// <summary>The furthest the applied shift moves at one check.</summary>
    public const float ShiftStep = 0.2f;

    /// <summary>The shift to apply next: <see cref="Shift"/>, or one step towards it from the current one.</summary>
    public float NextShift(float current) =>
        MathF.Round(Math.Clamp(Shift, current - ShiftStep, current + ShiftStep), 2);

    public string VerdictText => Loc.GetString(Verdict switch
    {
        CMUBalanceVerdict.GovforAhead => "cmu-dynamic-balance-score-govfor",
        CMUBalanceVerdict.GovforFarAhead => "cmu-dynamic-balance-score-govfor-far",
        CMUBalanceVerdict.XenosAhead => "cmu-dynamic-balance-score-xenos",
        CMUBalanceVerdict.XenosFarAhead => "cmu-dynamic-balance-score-xenos-far",
        _ => "cmu-dynamic-balance-score-even",
    });

    /// <summary>A shift and what it does to the xeno multipliers.</summary>
    public static string ShiftText(float shift)
    {
        return Loc.GetString("cmu-dynamic-balance-shift", ("shift", Signed(shift)), ("received", Signed(shift * DamageShift)),
            ("speed", Signed(-shift * SpeedShift)), ("dealt", Signed(-shift * DamageShift)));

        static string Signed(float value) => value.ToString("+0.00;-0.00;0", CultureInfo.InvariantCulture);
    }
}

[Serializable, NetSerializable]
public enum CMUBalanceVerdict : byte
{
    Even,
    GovforAhead,
    GovforFarAhead,
    XenosAhead,
    XenosFarAhead,
}
