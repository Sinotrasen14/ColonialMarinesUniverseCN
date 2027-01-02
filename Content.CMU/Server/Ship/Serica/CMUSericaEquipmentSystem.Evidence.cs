using System.Linq;
using Content.Shared.Chemistry;
using Content.Shared.CMU14.Ship.Serica;
using Content.Shared.Examine;
using Content.Shared.Forensics.Components;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Server.CMU14.Ship.Serica;

public sealed partial class CMUSericaEquipmentSystem
{
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private IRobustRandom _random = default!;

    private string? _corporateCodes;
    private static readonly string[] Letters =
    [
        "Alpha", "Beta", "Gamma", "Delta", "Epsilon", "Zeta", "Eta", "Theta", "Iota", "Kappa", "Lambda",
        "Mu", "Nu", "Xi", "Omicron", "Pi", "Rho", "Sigma", "Tau", "Upsilon", "Phi", "Chi", "Psi", "Omega",
    ];

    private void InitEvidence()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _corporateCodes = null);
        SubscribeLocalEvent<CMUSericaCodesComponent, MapInitEvent>(PrintCodes, after: [typeof(PaperSystem)]);
        SubscribeLocalEvent<CMUSericaEvidenceBagComponent, ContainerIsInsertingAttemptEvent>(LimitBag);
        SubscribeLocalEvent<ForensicsComponent, ReactionEntityEvent>(RevealPrints);
        SubscribeLocalEvent<CMUSericaPrintsComponent, ExaminedEvent>(ExaminePrints);
    }

    private void PrintCodes(Entity<CMUSericaCodesComponent> ent, ref MapInitEvent args)
    {
        string Code() => $"{_random.Pick(Letters)}-{_random.Next(100, 1000)}";
        _corporateCodes ??= Loc.GetString("cmu-serica-codes") + "\n" +
            string.Join("\n", Enumerable.Range(0, 10).Select(_ => $"{Code()}     —     {Code()}"));
        _paper.SetContent(ent.Owner, _corporateCodes);
    }

    private void LimitBag(Entity<CMUSericaEvidenceBagComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (TryComp<StorageComponent>(ent, out var storage) && args.Container == storage.Container &&
            storage.Container.ContainedEntities.Count != 0)
            args.Cancel();
    }

    private void RevealPrints(Entity<ForensicsComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch || args.Reagent.ID != "CMUSericaForensic" ||
            ent.Comp.Fingerprints.Count == 0)
            return;
        EnsureComp<CMUSericaPrintsComponent>(ent).VisibleUntil = _time.CurTime + TimeSpan.FromMinutes(1);
    }

    private void ExaminePrints(Entity<CMUSericaPrintsComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || _time.CurTime >= ent.Comp.VisibleUntil ||
            !TryComp<ForensicsComponent>(ent, out var traces) || traces.Fingerprints.Count == 0)
            return;
        args.PushText(Loc.GetString("cmu-serica-fingerprints", ("prints", string.Join(", ", traces.Fingerprints))));
    }
}
