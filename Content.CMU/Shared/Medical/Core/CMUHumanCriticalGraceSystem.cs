using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids.CriticalGrace;
using Content.Shared.CMU14.Yautja;

namespace Content.Shared.CMU14.Medical.Core;

public sealed partial class CMUHumanCriticalGraceSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<CMUHumanGraceComponent, MapInitEvent>(OnInit);
    }

    private void OnInit(Entity<CMUHumanGraceComponent> ent, ref MapInitEvent args)
    {
        if (!HasComp<SynthComponent>(ent) && !HasComp<YautjaComponent>(ent))
            EnsureComp<CriticalGraceTimeComponent>(ent);
    }
}

[RegisterComponent]
public sealed partial class CMUHumanGraceComponent : Component;
