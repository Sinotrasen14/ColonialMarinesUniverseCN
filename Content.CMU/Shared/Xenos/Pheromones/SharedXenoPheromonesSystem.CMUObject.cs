// ReSharper disable CheckNamespace
namespace Content.Shared._RMC14.Xenonids.Pheromones;

public abstract partial class SharedXenoPheromonesSystem
{
    /// <summary>Switches what a pheromone-emitting object gives off and restarts it.</summary>
    public void CMUSetObjectPheromones(Entity<XenoPheromonesObjectComponent> ent, XenoPheromones pheromones)
    {
        ent.Comp.Pheromones = pheromones;
        Dirty(ent);
        RemComp<XenoActivePheromonesComponent>(ent);
        TryActivatePheromonesObject((ent, ent.Comp));
    }
}
