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
    /// <param name="tileCosts">What tiles cost on top. It must not change any more.</param>
    public async Task<PathResultEvent> GetLongPath(EntityUid entity, EntityCoordinates start, EntityCoordinates end,
        PathFlags flags, int maxNodes,
        IReadOnlyDictionary<(EntityUid Grid, Vector2i Tile), float>? tileCosts = null)
    {
        var request = GetRequest(entity, start, end, 1.5f, CancellationToken.None, flags);
        request.MaxNodes = maxNodes;
        request.TileCosts = tileCosts;
        var result = await GetPath(request, true);
        // Costly tiles widen the search. One that gave up over them does not mean that there is no way.
        if (tileCosts == null || result.Result == PathResult.Path || request.Expanded <= maxNodes || TerminatingOrDeleted(entity))
            return result;

        return await GetLongPath(entity, start, end, flags, maxNodes);
    }
}
