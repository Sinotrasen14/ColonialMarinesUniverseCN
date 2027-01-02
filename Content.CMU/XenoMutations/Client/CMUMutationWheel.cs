using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Shared.CMU14.XenoMutations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CMU14.XenoMutations;

/// <summary>A category in the middle with a line to a circle for each of its mutations: two make an I, three a Y, four an X. Up to seven fit.</summary>
public sealed class CMUMutationWheel : Control
{
    private const float HubRadius = 32;
    private const float CircleRadius = 43;
    private const float SpokeLength = 106;
    private const float SpokeWidth = 3;

    private readonly Control _hub;
    private readonly Vector2[] _quad = new Vector2[6];

    public readonly List<CMUMutationCircle> Circles = new();

    public CMUMutationWheel(string category, List<List<CMUXenoMutationPrototype>> lines)
    {
        MinSize = new Vector2((SpokeLength + CircleRadius + 2) * 2);
        _hub = new Hub(category);
        AddChild(_hub);
        foreach (var line in lines)
        {
            var circle = new CMUMutationCircle(line);
            Circles.Add(circle);
            AddChild(circle);
        }
    }

    /// <summary>Where a circle lies from the middle, as a unit vector. Y points down.</summary>
    public static Vector2 Direction(int index, int count)
    {
        // Starting at the upper left makes three a Y and four an X; others start at the top.
        var start = count switch
        {
            3 => -150f,
            4 => -135f,
            _ => -90f,
        };
        var angle = (start + 360f / count * index) * MathF.PI / 180;
        return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        Place(_hub, finalSize / 2, HubRadius);
        for (var i = 0; i < Circles.Count; i++)
            Place(Circles[i], finalSize / 2 + Direction(i, Circles.Count) * SpokeLength, CircleRadius);
        return finalSize;

        static void Place(Control control, Vector2 centre, float radius) =>
            control.Arrange(UIBox2.FromDimensions(centre - new Vector2(radius), new Vector2(radius * 2)));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var centre = (Vector2) PixelSize / 2;
        for (var i = 0; i < Circles.Count; i++)
        {
            var direction = Direction(i, Circles.Count);
            var side = new Vector2(-direction.Y, direction.X) * SpokeWidth / 2 * UIScale;
            var end = centre + direction * SpokeLength * UIScale;
            _quad[0] = centre - side;
            _quad[1] = centre + side;
            _quad[2] = end + side;
            _quad[3] = centre - side;
            _quad[4] = end + side;
            _quad[5] = end - side;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _quad, Circles[i].LineColor);
        }
    }

    private static void DrawDisc(Control control, DrawingHandleScreen handle, Color fill, Color border, float width)
    {
        var centre = (Vector2) control.PixelSize / 2;
        var radius = Math.Min(centre.X, centre.Y);
        handle.DrawCircle(centre, radius, border);
        handle.DrawCircle(centre, radius - width * control.UIScale, fill);
    }

    private sealed class Hub : Control
    {
        public Hub(string category)
        {
            AddChild(new Label
            {
                Text = category,
                FontColorOverride = CrtTerminalPalette.TextBright,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
            });
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            DrawDisc(this, handle, CrtTerminalPalette.Surface3, CrtTerminalPalette.Accent, 2);
        }
    }

    /// <summary>A mutation with its upgrades. Shows the tier that can be bought next, or the last once all are.</summary>
    public sealed class CMUMutationCircle : ContainerButton
    {
        private readonly Label _name = new() { HorizontalAlignment = HAlignment.Center };
        private readonly Label _cost = new() { HorizontalAlignment = HAlignment.Center };
        private readonly Label _tier = new() { HorizontalAlignment = HAlignment.Center };

        public readonly List<CMUXenoMutationPrototype> Line;

        public CMUMutationStatus Status { get; private set; }
        public int OwnedTiers { get; private set; }
        public bool Selected;

        public CMUXenoMutationPrototype Shown => Line[Math.Min(OwnedTiers, Line.Count - 1)];

        public Color LineColor => OwnedTiers > 0 ? CrtTerminalPalette.Accent : CrtTerminalPalette.Line;

        public CMUMutationCircle(List<CMUXenoMutationPrototype> line)
        {
            Line = line;
            StyleBoxOverride = new StyleBoxEmpty();
            AddChild(new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                Children = { _name, _cost, _tier },
            });
        }

        public void Update(CMUMutationStatus status, int ownedTiers, int price)
        {
            Status = status;
            OwnedTiers = ownedTiers;
            ToolTip = Loc.GetString(Shown.Description);
            _name.Text = Loc.GetString(Shown.Name);
            _cost.Text = status == CMUMutationStatus.Complete
                ? Loc.GetString("cmu-mutation-complete")
                : Loc.GetString("cmu-mutation-price", ("cost", price));
            _tier.Text = Shown.Castes.Count > 0 && Line.Count == 1
                ? Loc.GetString("cmu-mutation-caste")
                : Loc.GetString("cmu-mutation-tier", ("owned", ownedTiers), ("total", Line.Count));

            var dim = status == CMUMutationStatus.Locked;
            _name.FontColorOverride = dim ? CrtTerminalPalette.TextDim : CrtTerminalPalette.TextBright;
            _cost.FontColorOverride = status switch
            {
                CMUMutationStatus.Locked => CrtTerminalPalette.TextDim,
                CMUMutationStatus.TooPoor => CrtTerminalPalette.Caution,
                _ => CrtTerminalPalette.Accent,
            };
            _tier.FontColorOverride = dim ? CrtTerminalPalette.TextDim : CrtTerminalPalette.Text;
        }

        /// <summary>Only the circle, not the corners around it.</summary>
        protected override bool HasPoint(Vector2 point) => (point - Size / 2).Length() <= Math.Min(Size.X, Size.Y) / 2;

        protected override void Draw(DrawingHandleScreen handle)
        {
            var fill = IsHovered || Selected ? CrtTerminalPalette.Surface3 :
                OwnedTiers > 0 ? CrtTerminalPalette.Surface2 : CrtTerminalPalette.Surface0;
            var border = Selected ? CrtTerminalPalette.TextBright :
                OwnedTiers > 0 || Status == CMUMutationStatus.Available ? CrtTerminalPalette.Accent : CrtTerminalPalette.Line;
            DrawDisc(this, handle, fill, border, Selected ? 4 : 2);
        }
    }
}

public enum CMUMutationStatus : byte
{
    Available,
    TooPoor,

    /// <summary>Another mutation of the category is owned.</summary>
    Locked,

    /// <summary>Every tier is owned.</summary>
    Complete,
}
