using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids.CriticalGrace;
using Content.Shared.CMU14.Yautja;
using Content.Shared.Humanoid;

namespace Content.Shared.CMU14.Medical.Core;

public sealed partial class CMUHumanCriticalGraceSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<CMUHumanGraceComponent, MapInitEvent>(OnInit);
    }

    private void OnInit(Entity<CMUHumanGraceComponent> ent, ref MapInitEvent args)
    {
        if (TryComp<HumanoidProfileComponent>(ent, out var profile) && profile.Species == "Human" &&
            !HasComp<SynthComponent>(ent) && !HasComp<YautjaComponent>(ent))
            EnsureComp<CriticalGraceTimeComponent>(ent);
    }
}

[RegisterComponent]
public sealed partial class CMUHumanGraceComponent : Component;
