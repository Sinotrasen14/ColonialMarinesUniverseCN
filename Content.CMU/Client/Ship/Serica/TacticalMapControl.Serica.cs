using System.Numerics;
using Content.Shared.CMU14.Ship.Serica;
using Robust.Client.Graphics;

namespace Content.Client._RMC14.TacticalMap;

public sealed partial class TacticalMapControl
{
    internal CMUSericaState? Landing { private get; set; }

    internal Vector2i? LandingPreview { private get; set; }

    internal Vector2i? LandingBlocker { private get; set; }

    private void DrawLanding(DrawingHandleScreen handle, Vector2 topLeft, float scale)
    {
        if (Landing is not { } flight || flight.Phase is CMUSericaPhase.Orbit or CMUSericaPhase.Withdrawn)
            return;

        var tile = MapScale * scale;
        var selected = LandingPreview ?? flight.Site;
        if (flight.Phase == CMUSericaPhase.Selecting)
        {
            // The pads are reference points for autopilot, not a placement limit.
            foreach (var pad in flight.Zones)
                handle.DrawCircle(Point(pad), Math.Max(4 * UIScale, tile * 2), Color.Cyan, false);

            if (UserInterfaceManager.CurrentlyHovered == this)
            {
                var hover = PositionToIndices(UserInterfaceManager.MousePositionScaled.Position - GlobalPosition);
                if (hover != selected)
                    DrawHull(hover, Color.Cyan, 0.24f);
            }
        }

        if (selected is { } target)
            DrawHull(target, LandingPreview == null ? Color.Orange : Color.Yellow, 0.46f);

        if (LandingBlocker is { } blocked)
        {
            var point = Point(blocked);
            var radius = Math.Max(7 * UIScale, tile);
            handle.DrawCircle(point, radius, Color.Black.WithAlpha(0.85f));
            handle.DrawCircle(point, radius, Color.Red, false);
            var arm = new Vector2(radius * 0.55f);
            handle.DrawLine(point - arm, point + arm, Color.Red);
            arm.Y = -arm.Y;
            handle.DrawLine(point - arm, point + arm, Color.Red);
        }

        Vector2 Point(Vector2i index) => topLeft + IndicesToPosition(index) * scale;

        void DrawHull(Vector2i center, Color color, float opacity)
        {
            foreach (var row in flight.ClearanceRows)
            {
                var start = Point(center + row.BottomLeft) - new Vector2(tile / 2);
                handle.DrawRect(UIBox2.FromDimensions(start, new Vector2(row.Width * tile, tile)),
                    color.WithAlpha(opacity));
            }
            handle.DrawCircle(Point(center), 3 * UIScale, color);
        }
    }
}
