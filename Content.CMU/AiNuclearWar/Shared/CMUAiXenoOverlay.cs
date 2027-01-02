using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.AiNuclearWar;

/// <summary>What one AI xeno is doing, and where it is headed on its own map.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUAiXenoStatus(NetEntity Xeno, string Text, bool HasGoal, Vector2 Goal);

/// <summary>Where a squad gathers, and the target it attacks from there.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUAiSquadStatus(int Number, string Text, MapId Map, Vector2 Position, Vector2 Target);

/// <summary>Where AI xenos have lately died, which others go around.</summary>
/// <param name="Share">Deaths there, as a share of the most that count.</param>
[Serializable, NetSerializable]
public readonly record struct CMUAiDeathStatus(string Text, float Share, MapId Map, Vector2 Position);

/// <summary>Colors that no order of a queen has.</summary>
public static class CMUAiSquadColors
{
    private static readonly Color[] Colors =
        [Color.Red, Color.DodgerBlue, Color.Magenta, Color.White, Color.BlueViolet, Color.SaddleBrown];

    /// <param name="number">Squads count from 1.</param>
    public static Color Get(int number) => Colors[(number - 1) % Colors.Length];
}

/// <summary>Sent every second to admins who show the overlay. Not shown, it takes the overlay away.</summary>
[Serializable, NetSerializable]
public sealed class CMUAiXenoOverlayEvent(bool shown, List<CMUAiXenoStatus> xenos, List<CMUAiSquadStatus> squads,
    List<CMUAiDeathStatus> deaths) : EntityEventArgs
{
    public readonly bool Shown = shown;
    public readonly List<CMUAiXenoStatus> Xenos = xenos;
    public readonly List<CMUAiSquadStatus> Squads = squads;
    public readonly List<CMUAiDeathStatus> Deaths = deaths;
}
