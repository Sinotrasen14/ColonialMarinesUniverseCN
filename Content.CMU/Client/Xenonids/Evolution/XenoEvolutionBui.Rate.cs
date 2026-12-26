using System.Globalization;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared.CMU14.Xenonids.Evolution;
using Content.Shared.FixedPoint;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionBui
{
    /// <summary>Lists what the evolution points come from, as last told by the server.</summary>
    private void CMUShowRate(XenoEvolutionComponent xeno)
    {
        if (_window == null)
            return;

        var rate = (State as XenoEvolveBuiState)?.Rate;
        var visible = rate != null && xeno.Max > FixedPoint2.Zero;
        _window.RateLabel.Visible = visible;
        _window.SourcesContainer.Visible = visible && !rate!.Full;
        _window.SourcesContainer.RemoveAllChildren();
        if (!visible)
            return;

        _window.RateLabel.Text = RateText(xeno, rate!);
        if (rate!.Full)
            return;

        var baseName = rate.BaseKind switch
        {
            CMUEvolutionBase.Early => "cmu-xeno-evolution-source-early",
            CMUEvolutionBase.Surge => "cmu-xeno-evolution-source-surge",
            _ => "cmu-xeno-evolution-source-normal",
        };
        AddSource(Loc.GetString(baseName), $"+{Format(rate.Base)}");

        foreach (var source in rate.Sources)
        {
            var name = _prototype.TryIndex(source.Source, out var prototype)
                ? prototype.Name
                : Loc.GetString("cmu-xeno-evolution-source-unknown");
            if (source.Count > 1)
                name = Loc.GetString("cmu-xeno-evolution-source-count", ("name", name), ("count", source.Count));

            AddSource(name, $"+{Format(source.Amount)}");
        }

        if (rate.LackingOvipositor)
        {
            var reason = "cmu-xeno-evolution-source-no-ovipositor";
            if (rate.Shrike)
                reason = "cmu-xeno-evolution-source-shrike";
            else if (rate.Multiplier > 0)
                reason = "cmu-xeno-evolution-source-no-shrike";

            AddSource(Loc.GetString(reason), $"×{MathF.Round(rate.Multiplier * 100)}%");
        }
    }

    private static string RateText(XenoEvolutionComponent xeno, CMUEvolutionRate rate)
    {
        if (rate.Full)
            return Loc.GetString("cmu-xeno-evolution-rate-full");

        var left = xeno.Max - xeno.Points;
        if (left <= FixedPoint2.Zero || rate.PerSecond <= FixedPoint2.Zero)
            return Loc.GetString("cmu-xeno-evolution-rate", ("rate", Format(rate.PerSecond)));

        var seconds = (int) MathF.Ceiling(left.Float() / rate.PerSecond.Float());
        return Loc.GetString("cmu-xeno-evolution-rate-time",
            ("rate", Format(rate.PerSecond)),
            ("minutes", seconds / 60),
            ("seconds", seconds % 60));
    }

    private void AddSource(string name, string amount)
    {
        _window?.SourcesContainer.AddChild(new Label { Text = name, Margin = new Thickness(0, 0, 16, 0) });
        _window?.SourcesContainer.AddChild(new Label { Text = amount, HorizontalAlignment = Control.HAlignment.Right });
    }

    private static string Format(FixedPoint2 value)
    {
        return value.Float().ToString("0.##", CultureInfo.InvariantCulture);
    }
}
