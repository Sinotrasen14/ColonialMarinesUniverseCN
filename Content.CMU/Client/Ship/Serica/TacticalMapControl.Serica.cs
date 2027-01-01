using System.Numerics;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Client.Graphics;

namespace Content.Client._RMC14.TacticalMap;

public sealed partial class TacticalMapControl
{
    internal CMUSericaState? Landing { private get; set; }

    internal Vector2i? LandingPreview { private get; set; }

    private void DrawLanding(DrawingHandleScreen handle, Vector2 topLeft, float scale)
    {
        if (Landing == null || Landing.Phase is CMUSericaPhase.Orbit or CMUSericaPhase.Withdrawn)
            return;

        var tile = MapScale * scale;
        if (Landing.Phase == CMUSericaPhase.Selecting)
        {
            var size = new Vector2((2 * CMUSericaState.ZoneRadius + 1) * tile);
            foreach (var zone in Landing.Zones)
            {
                var center = topLeft + IndicesToPosition(zone) * scale;
                var box = UIBox2.FromDimensions(center - size / 2, size);
                handle.DrawRect(box, Color.Cyan.WithAlpha(0.22f));
                handle.DrawRect(box, Color.Cyan, false);
            }
        }
        if ((LandingPreview ?? Landing.Site) is not { } target)
            return;

        var color = LandingPreview == null ? Color.Orange : Color.Yellow;
        var aim = topLeft + IndicesToPosition(target) * scale;
        var hull = new Vector2(2 * CMUSericaState.HalfWidth + 1, 2 * CMUSericaState.HalfHeight + 1) * tile;
        var rect = UIBox2.FromDimensions(aim - hull / 2, hull);
        // Only the well deck and the short ramp aprons receive clearance fire.
        foreach (var row in Landing.ClearanceRows)
        {
            var start = topLeft + IndicesToPosition(target + row.BottomLeft) * scale - new Vector2(tile / 2);
            handle.DrawRect(UIBox2.FromDimensions(start, new Vector2(row.Width * tile, tile)),
                color.WithAlpha(0.38f));
        }
        handle.DrawRect(rect, color, false);
        handle.DrawCircle(aim, 4 * UIScale, Color.White);
    }
}
