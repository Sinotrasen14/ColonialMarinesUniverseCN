#if TOOLS && !FULL_RELEASE && !RELEASE // CMU14: never register the bulk map exporter in a packaged or release server.
using System.Linq;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Utility;

namespace Content.Server.Maps;

/// <summary>
/// Loads every map and resaves it into the data folder.
/// </summary>
[AdminCommand(AdminFlags.Host)]
public sealed partial class ResaveCommand : LocalizedCommands
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IResourceManager _res = default!;
    [Dependency] private ILogManager _log = default!;

    public override string Command => "resave";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        // CMU14: require explicit local confirmation before loading any maps.
        if (!CanExportMaps(shell, args))
        {
            shell.WriteError(Loc.GetString("cmu-resave-requires-confirmation"));
            return;
        }

        var export = new ResPath($"/cmu-map-resaves/{Guid.NewGuid():N}");
        var saved = 0;
        // CMU14 end
        var loader = _entManager.System<MapLoaderSystem>();

        var opts = MapLoadOptions.Default with
        {

            DeserializationOptions = DeserializationOptions.Default with
            {
                StoreYamlUids = true,
                LogOrphanedGrids = false
            }
        };

        var log = _log.GetSawmill(Command);
        var files = _res.ContentFindFiles(new ResPath("/Maps/")).ToList();

        for (var i = 0; i < files.Count; i++)
        {
            var fn = files[i];
            log.Info($"Re-saving file {i}/{files.Count} : {fn}");

            if (!loader.TryLoadGeneric(fn, out var result, opts))
                continue;

            if (result.Maps.Count != 1)
            {
                shell.WriteError(
                    $"Multi-map or multi-grid files like {fn} are not yet supported by the {Command} command");
                loader.Delete(result);
                continue;
            }

            // CMU14: writing to /Maps would override packaged maps even if serialization fails.
            try
            {
                var map = result.Maps.First();

                // Process deferred component removals.
                _entManager.CullRemovedComponents();

                var output = ExportPath(export, fn);
                // CMU14: loader.TrySaveMap(map.Comp.MapId, fn);
                // CMU14: loader.TrySaveGrid(result.Grids.First(), fn);
                var success = _entManager.HasComponent<LoadedMapComponent>(map)
                    ? loader.TrySaveMap(map.Comp.MapId, output)
                    : result.Grids.Count == 1 && loader.TrySaveGrid(result.Grids.First(), output);
                if (success)
                    saved++;
                else
                    shell.WriteError($"Failed to resave {fn}");
            }
            finally
            {
                loader.Delete(result);
            }
            // CMU14 end
        }

        // CMU14: shell.WriteLine($"Resaved all maps");
        shell.WriteLine(Loc.GetString("cmu-resave-summary", ("saved", saved), ("total", files.Count), ("path", export.ToString())));
    }
}
#endif // CMU14
