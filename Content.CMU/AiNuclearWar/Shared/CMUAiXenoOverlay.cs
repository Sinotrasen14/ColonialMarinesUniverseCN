using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.AiNuclearWar;

/// <summary>What one AI xeno is doing, and where it is headed on its own map.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUAiXenoStatus(NetEntity Xeno, string Text, bool HasGoal, Vector2 Goal);

/// <summary>Where AI xenos have lately died, which others go around.</summary>
/// <param name="Share">Deaths there, as a share of the most that count.</param>
[Serializable, NetSerializable]
public readonly record struct CMUAiDeathStatus(string Text, float Share, MapId Map, Vector2 Position);

/// <summary>Sent every second to admins who show the overlay. Not shown, it takes the overlay away.</summary>
[Serializable, NetSerializable]
public sealed class CMUAiXenoOverlayEvent(bool shown, List<CMUAiXenoStatus> xenos, List<CMUAiDeathStatus> deaths) : EntityEventArgs
{
    public readonly bool Shown = shown;
    public readonly List<CMUAiXenoStatus> Xenos = xenos;
    public readonly List<CMUAiDeathStatus> Deaths = deaths;
}
