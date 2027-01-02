using System.Linq;
using Content.Client.CMU14.Interface;
using Content.Shared.CMU14.XenoMutations;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.XenoMutations;

/// <summary>The mutations of each category as circles around it. Pressing one shows its tiers and lets the xeno buy the next.</summary>
public sealed partial class CMUMutationShopWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _protos = default!;

    public event Action<ProtoId<CMUXenoMutationPrototype>>? OnBuy;

    private readonly Label _biomass = new() { StyleClasses = { "LabelHeading" }, HorizontalAlignment = HAlignment.Center };
    private readonly Label _note = new() { HorizontalAlignment = HAlignment.Center };

    /// <summary>Tall enough for three tiers, so that the window keeps its size.</summary>
    private readonly BoxContainer _details = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, MinHeight = 70 };
    private readonly Button _buy = new() { MinHeight = CmuPanelMetrics.Row, Disabled = true };
    private readonly BoxContainer _wheels = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
    private readonly List<CMUMutationWheel.CMUMutationCircle> _circles = new();

    private CMUMutationWheel.CMUMutationCircle? _selected;
    private CMUMutationShopState? _state;
    private string? _xeno;

    public CMUMutationShopWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("cmu-mutation-shop-title");
        Resizable = false;

        _buy.OnPressed += _ =>
        {
            if (_selected is { Status: CMUMutationStatus.Available } chosen)
                OnBuy?.Invoke(chosen.Shown.ID);
        };

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = CmuPanelMetrics.RowSeparation,
            Margin = new Thickness(8),
            Children = { _biomass, _note, _wheels, _details, _buy },
        });
        ShowDetails();
    }

    /// <summary>Lays out the mutations a xeno can have.</summary>
    /// <param name="xeno">The xeno's entity prototype.</param>
    public void SetXeno(string? xeno)
    {
        _xeno = xeno;
        foreach (var category in Enum.GetValues<CMUMutationCategory>())
        {
            var lines = CMUMutationShop.Lines(_protos, category, xeno);
            if (lines.Count == 0)
                continue;

            var wheel = new CMUMutationWheel(Loc.GetString($"cmu-mutation-category-{category}"), lines);
            _wheels.AddChild(wheel);
            foreach (var circle in wheel.Circles)
            {
                _circles.Add(circle);
                circle.OnPressed += _ => Select(circle);
            }
        }
    }

    public void Update(CMUMutationShopState state)
    {
        _state = state;
        _biomass.Text = Loc.GetString("cmu-mutation-shop-biomass", ("biomass", state.Biomass), ("max", state.MaxBiomass));
        _note.Text = Loc.GetString("cmu-mutation-shop-note", ("step", state.Step));
        foreach (var circle in _circles)
        {
            var owned = circle.Line.Count(tier => state.Owned.Contains(tier.ID));
            var next = circle.Line[Math.Min(owned, circle.Line.Count - 1)];
            var price = Price(next, state);
            var status = owned == circle.Line.Count ? CMUMutationStatus.Complete :
                !CMUMutationShop.CanBuy(_protos, state.Owned, next, _xeno) ? CMUMutationStatus.Locked :
                state.Biomass < price ? CMUMutationStatus.TooPoor : CMUMutationStatus.Available;
            circle.Update(status, owned, price);
        }

        ShowDetails();
    }

    private static int Price(CMUXenoMutationPrototype mutation, CMUMutationShopState state) =>
        CMUMutationShop.Price(mutation, state.Step, state.Owned.Count);

    private void Select(CMUMutationWheel.CMUMutationCircle circle)
    {
        if (_selected != null)
            _selected.Selected = false;
        _selected = circle;
        circle.Selected = true;
        ShowDetails();
    }

    private void ShowDetails()
    {
        _details.RemoveAllChildren();
        if (_selected is not { } circle || _state is not { } state)
        {
            _details.AddChild(new Label { Text = Loc.GetString("cmu-mutation-pick"), FontColorOverride = CrtTerminalPalette.TextDim });
            _buy.Text = Loc.GetString("cmu-mutation-buy-none");
            _buy.Disabled = true;
            return;
        }

        for (var i = 0; i < circle.Line.Count; i++)
        {
            var tier = circle.Line[i];
            var owned = i < circle.OwnedTiers;
            _details.AddChild(new Label
            {
                Text = Loc.GetString(owned ? "cmu-mutation-detail-owned" : "cmu-mutation-detail",
                    ("name", Loc.GetString(tier.Name)), ("description", Loc.GetString(tier.Description))),
                FontColorOverride = owned ? CrtTerminalPalette.Accent :
                    tier == circle.Shown ? CrtTerminalPalette.TextBright : CrtTerminalPalette.TextDim,
            });
        }

        var name = Loc.GetString(circle.Shown.Name);
        var price = Price(circle.Shown, state);
        _buy.Disabled = circle.Status != CMUMutationStatus.Available;
        _buy.Text = circle.Status switch
        {
            CMUMutationStatus.Complete => Loc.GetString("cmu-mutation-buy-complete", ("name", name)),
            CMUMutationStatus.Locked => Loc.GetString("cmu-mutation-buy-locked"),
            CMUMutationStatus.TooPoor => Loc.GetString("cmu-mutation-too-poor", ("cost", price), ("biomass", state.Biomass)),
            _ => Loc.GetString("cmu-mutation-buy", ("name", name), ("cost", price)),
        };
    }
}
