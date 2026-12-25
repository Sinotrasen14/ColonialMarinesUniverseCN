using Content.Shared._RMC14.Marines.Skills.Pamphlets;
using Content.Shared.CMU14.ArmoredWarfare;
using Content.Shared.Interaction.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.ArmoredWarfare;

public sealed partial class ArmoredCommanderPamphletSystem : EntitySystem
{
    private static readonly EntProtoId FirstAidKit = "CMFirstAidKitFilled";

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCommanderPamphletRewardComponent, UseInHandEvent>(OnUse,
            after: [typeof(SkillPamphletSystem)]);
    }

    private void OnUse(Entity<CMUCommanderPamphletRewardComponent> ent, ref UseInHandEvent args)
    {
        // Only a successful skill pamphlet use queues the item for deletion.
        if (ent.Comp.Granted || !args.Handled || !EntityManager.IsQueuedForDeletion(ent.Owner))
            return;

        ent.Comp.Granted = true;
        SpawnAtPosition(FirstAidKit, Transform(args.User).Coordinates);
    }
}
