using Content.Client.CMU14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared.FixedPoint;

namespace Content.Client._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionBui
{
    /// <summary>Lists what the evolution points come from, as last told by the server.</summary>
    private void CMUShowRate(XenoEvolutionComponent xeno)
    {
        if (_window == null)
            return;

        var rate = xeno.Max > FixedPoint2.Zero ? (State as XenoEvolveBuiState)?.Rate : null;
        _window.RateLabel.Visible = rate != null;
        _window.SourcesContainer.Visible = rate is { Full: false };
        if (rate == null)
            return;

        _window.RateLabel.Text = CMUEvolutionRateDisplay.RateText(rate, xeno);
        CMUEvolutionRateDisplay.FillSources(_window.SourcesContainer, rate, _prototype);
    }
}
