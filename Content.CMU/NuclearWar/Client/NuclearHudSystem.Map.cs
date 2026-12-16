using System.Numerics;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.NuclearWar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client.CMU14.NuclearWar;

public sealed partial class NuclearHudSystem
{
    private static readonly ResPath BlipSheet = new("/Textures/CMU14/NuclearWar/map_blips.rsi");
    // TGMC swaps each objective marker between an idle and an animated state while its timer runs.
    private static readonly Dictionary<string, SpriteSpecifier.Rsi> Running = new()
    {
        ["nuke_off"] = new(BlipSheet, "nuke_on"),
        ["red_disk_off"] = new(BlipSheet, "red_disk_on"),
        ["green_disk_off"] = new(BlipSheet, "green_disk_on"),
        ["blue_disk_off"] = new(BlipSheet, "blue_disk_on"),
    };
    private static readonly Color Outline = Color.FromHex("#101721");
    private static readonly Color Empty = Color.FromHex("#354354");
    private IReadOnlyDictionary<Color, float>? _progress;
    private IReadOnlyDictionary<Color, int>? _printStages;
    private IReadOnlySet<Color>? _activePrinters;
    private TimeSpan _mapStatusExpires;
    private bool _nukeArmed;

    internal bool DrawMapBlip(DrawingHandleScreen handle, SpriteSystem sprites, TacticalMapBlip blip,
        Vector2 center, float size, float scale, TimeSpan time)
    {
        if (blip.Image is not { } icon || icon.RsiPath != BlipSheet)
            return false;

        var printer = icon.RsiState != "nuke_off";

        var fresh = _timing.CurTime < _mapStatusExpires;
        // Recheck the current body in case the player switched sides between updates.
        var canSeeProgress = _players.LocalEntity is { } owner && !HasComp<XenoComponent>(owner);
        var unit = MathF.Max(size / 12f, 1.6f * scale);
        var origin = center - new Vector2(6 * unit);
        void Box(float x, float y, float width, float height, Color color)
        {
            var topLeft = origin + new Vector2(x, y) * unit;
            handle.DrawRect(UIBox2.FromDimensions(topLeft, new Vector2(width, height) * unit), color);
        }

        // Everyone sees the armed nuke. Only non-xenos receive print progress.
        var running = fresh && (printer
            ? canSeeProgress && _activePrinters?.Contains(blip.Color) == true
            : _nukeArmed);
        var sprite = running && Running.TryGetValue(icon.RsiState, out var animated) ? animated : icon;
        handle.DrawTextureRect(sprites.GetFrame(sprite, time), UIBox2.FromDimensions(origin, new Vector2(12 * unit)));
        if (!printer || !fresh || !canSeeProgress || _progress == null)
            return true;

        // Printed disks remain full. Only the active segment rolls back on interruption.
        var progress = _progress.TryGetValue(blip.Color, out var value) ? value : 1f;
        // One box per stage, centred over the 12-unit icon however many stages an admin has set.
        var stages = _printStages?.TryGetValue(blip.Color, out var count) == true ? count : NuclearRules.Stages;
        var width = stages * 4 + 1;
        var left = 6 - width / 2f;
        Box(left, -6, width, 5, Outline);
        for (var i = 0; i < stages; i++)
        {
            var x = left + 1 + i * 4;
            var fill = Math.Clamp(progress * stages - i, 0f, 1f);
            Box(x, -5, 3, 3, Empty);
            if (fill > 0)
                Box(x, -5, 3 * fill, 3, blip.Color);
        }
        return true;
    }
}
