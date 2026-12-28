using System.Threading;
using System.Threading.Tasks;
using Content.Shared.NPC;
using Robust.Shared.Map;

namespace Content.Server.NPC.Pathfinding;

public sealed partial class PathfindingSystem
{
    /// <summary>
    ///     A path across a whole map, which an ordinary request gives up on. It is spread over ticks like any other,
    ///     but expensive, so ask for it rarely.
    /// </summary>
    public async Task<PathResultEvent> GetLongPath(EntityUid entity, EntityCoordinates start, EntityCoordinates end,
        PathFlags flags, int maxNodes)
    {
        var request = GetRequest(entity, start, end, 1.5f, CancellationToken.None, flags);
        request.MaxNodes = maxNodes;
        return await GetPath(request, true);
    }
}
