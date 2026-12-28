using Content.Server.Administration.Managers;
using Content.Server.Antag;
using Content.Server.Clothing.Systems;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.Verbs;

namespace Content.Server.Administration.Systems;

public sealed partial class AdminVerbSystem
{
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private OutfitSystem _outfit = default!;

    // Base game antagonists (Traitor, Wizard, Nuke Op, Revolutionary, Changeling, Thief,
    // Ninja, Paradox Clone, Zombie) are completely removed from CMU14 rounds. They cannot
    // be selected by players or forced by admins. Only CMU14 antagonists (Drug Dealer,
    // Fugitive, etc.) are available, and only for Colony Fall and Insurgency.
    private void AddAntagVerbs(GetVerbsEvent<Verb> args)
    {
    }
}
