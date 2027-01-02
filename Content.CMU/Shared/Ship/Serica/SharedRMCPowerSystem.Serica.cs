namespace Content.Shared._RMC14.Power;

public abstract partial class SharedRMCPowerSystem
{
    public bool IsDriveReactorWorking(Entity<RMCFusionReactorComponent> reactor)
        => reactor.Comp.State == RMCFusionReactorState.Working &&
           _container.TryGetContainer(reactor, reactor.Comp.CellContainerSlot, out var slot) &&
           slot.ContainedEntities.Count > 0;
}
