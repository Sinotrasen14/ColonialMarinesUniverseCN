#if TOOLS && !FULL_RELEASE && !RELEASE
using Robust.Shared.Console;
using Robust.Shared.Utility;

namespace Content.Server.Maps;

public sealed partial class ResaveCommand
{
    internal static bool CanExportMaps(IConsoleShell shell, string[] args) =>
        shell.IsServer && shell.IsLocal && shell.Player == null && args is ["--confirm"];

    // Joining a rooted resource path directly would discard the export directory.
    internal static ResPath ExportPath(ResPath export, ResPath source) =>
        export / source.ToRootedPath().Clean().ToRelativePath();
}
#endif
