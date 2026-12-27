using System.Globalization;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared.CMU14.Xenonids.Evolution;
using Content.Shared.FixedPoint;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client.CMU14.Xenonids.Evolution;

/// <summary>Spells out an evolution rate, for the evolution window and the hive information in the watch window.</summary>
public static class CMUEvolutionRateDisplay
{
    /// <param name="xeno">Whose points these are, to tell when they are full. Null for the hive in general.</param>
    public static string RateText(CMUEvolutionRate rate, XenoEvolutionComponent? xeno)
    {
        if (rate.Full)
            return Loc.GetString("cmu-xeno-evolution-rate-full");

        var left = xeno == null ? FixedPoint2.Zero : xeno.Max - xeno.Points;
        if (left <= FixedPoint2.Zero || rate.PerSecond <= FixedPoint2.Zero)
            return Loc.GetString("cmu-xeno-evolution-rate", ("rate", Format(rate.PerSecond)));

        var seconds = (int) MathF.Ceiling(left.Float() / rate.PerSecond.Float());
        return Loc.GetString("cmu-xeno-evolution-rate-time",
            ("rate", Format(rate.PerSecond)),
            ("minutes", seconds / 60),
            ("seconds", seconds % 60));
    }

    /// <summary>Fills a two column grid with each source and what it gives.</summary>
    public static void FillSources(GridContainer grid, CMUEvolutionRate rate, IPrototypeManager prototypes)
    {
        grid.RemoveAllChildren();

        var baseName = rate.BaseKind switch
        {
            CMUEvolutionBase.Early => "cmu-xeno-evolution-source-early",
            CMUEvolutionBase.Surge => "cmu-xeno-evolution-source-surge",
            _ => "cmu-xeno-evolution-source-normal",
        };
        AddSource(grid, Loc.GetString(baseName), $"+{Format(rate.Base)}");

        foreach (var source in rate.Sources)
        {
            var name = prototypes.TryIndex(source.Source, out var prototype)
                ? prototype.Name
                : Loc.GetString("cmu-xeno-evolution-source-unknown");
            if (source.Count > 1)
                name = Loc.GetString("cmu-xeno-evolution-source-count", ("name", name), ("count", source.Count));

            AddSource(grid, name, $"+{Format(source.Amount)}");
        }

        if (!rate.LackingOvipositor)
            return;

        var reason = "cmu-xeno-evolution-source-no-ovipositor";
        if (rate.Shrike)
            reason = "cmu-xeno-evolution-source-shrike";
        else if (rate.Multiplier > 0)
            reason = "cmu-xeno-evolution-source-no-shrike";

        AddSource(grid, Loc.GetString(reason), $"×{MathF.Round(rate.Multiplier * 100)}%");
    }

    private static void AddSource(GridContainer grid, string name, string amount)
    {
        grid.AddChild(new Label { Text = name, Margin = new Thickness(0, 0, 16, 0) });
        grid.AddChild(new Label { Text = amount, HorizontalAlignment = Control.HAlignment.Right });
    }

    private static string Format(FixedPoint2 value)
    {
        return value.Float().ToString("0.##", CultureInfo.InvariantCulture);
    }
}
