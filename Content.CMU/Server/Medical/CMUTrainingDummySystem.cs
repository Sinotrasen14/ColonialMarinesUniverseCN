using Content.Shared._RMC14.TrainingDummy;
using Content.Shared.Body;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Robust.Shared.Containers;

namespace Content.Server.CMU14.Medical;

[RegisterComponent]
public sealed partial class CMUTrainingPartComponent : Component;

public sealed partial class CMUTrainingDummySystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private DamageableSystem _damageable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RMCTrainingDummyComponent, MapInitEvent>(OnMapInit, after: [typeof(InitialBodySystem)]);
        SubscribeLocalEvent<RMCTrainingDummyComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<CMUTrainingPartComponent, ContainerGettingInsertedAttemptEvent>(OnPartInsert);
        SubscribeLocalEvent<CMUTrainingPartComponent, ExaminedEvent>(OnPartExamined);
    }

    private void OnMapInit(Entity<RMCTrainingDummyComponent> ent, ref MapInitEvent args)
    {
        // Only mark the factory parts. Operating on a dummy must not turn a donor organ into a training prop.
        foreach (var organ in _body.EnumerateOrgans<OrganComponent>(ent.Owner))
            EnsureComp<CMUTrainingPartComponent>(organ.Owner);
    }

    private void OnPartInsert(Entity<CMUTrainingPartComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        // Detached limbs use their own body container on the way to the operating table.
        if (args.Container.ID == BodyComponent.ContainerID
            && HasComp<MobStateComponent>(args.Container.Owner)
            && !HasComp<RMCTrainingDummyComponent>(args.Container.Owner))
            args.Cancel();
    }

    private void OnPartExamined(Entity<CMUTrainingPartComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushText(Loc.GetString("cmu-training-dummy-part"));
    }

    private void OnExamined(Entity<RMCTrainingDummyComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var damage = _damageable.GetAllDamage(ent.Owner);
        using (args.PushGroup(nameof(CMUTrainingDummySystem)))
        {
            args.PushMarkup(Loc.GetString("cmu-training-dummy-damage", ("total", damage.GetTotal().ToString())));
            foreach (var (type, amount) in damage.DamageDict)
            {
                if (amount <= 0)
                    continue;

                args.PushText(Loc.GetString("cmu-training-dummy-damage-type",
                    ("type", ProtoMan.Index(type).LocalizedName),
                    ("amount", amount.ToString())));
            }
        }
    }
}
