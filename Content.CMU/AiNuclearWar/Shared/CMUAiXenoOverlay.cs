using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.AiNuclearWar;

/// <summary>What one AI xeno is doing, and where it is headed on its own map.</summary>
[Serializable, NetSerializable]
public readonly record struct CMUAiXenoStatus(NetEntity Xeno, string Text, bool HasGoal, Vector2 Goal);

/// <summary>Sent every second to admins who show the overlay. Not shown, it takes the overlay away.</summary>
[Serializable, NetSerializable]
public sealed class CMUAiXenoOverlayEvent(bool shown, List<CMUAiXenoStatus> xenos) : EntityEventArgs
{
    public readonly bool Shown = shown;
    public readonly List<CMUAiXenoStatus> Xenos = xenos;
}
