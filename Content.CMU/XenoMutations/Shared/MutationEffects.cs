using Content.Shared._RMC14.Armor;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.XenoMutations;

/// <summary>Carapace: flat xeno armor on top of the caste's own.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationCarapaceComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Armor = 3;
}

/// <summary>Celerity: faster walking and running.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationCelerityComponent : Component
{
    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 1.1f;
}

/// <summary>Vampirism and Leech: each attack that lands on a living host heals a share of the xeno's health.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationVampirismComponent : Component
{
    [DataField, AutoNetworkedField]
    public float HealFraction = 0.02f;

    /// <summary>The least an attack heals, so small castes feel it too.</summary>
    [DataField, AutoNetworkedField]
    public float MinHeal = 10;
}

/// <summary>
///     Crush: extra damage on an attack that lands only on objects and structures. TGMC gives penetration against
///     objects, but most RMC structures have no armor to pierce.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CMUMutationCrushComponent : Component
{
    [DataField, AutoNetworkedField]
    public float StructureDamageBonus = 0.2f;
}

/// <summary>Applies the mutation effects both sides predict. Healing, plasma and pheromones run on the server.</summary>
public sealed partial class CMUMutationEffectsSystem : EntitySystem
{
    [Dependency] private CMArmorSystem _armor = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUMutationCarapaceComponent, CMGetArmorEvent>(OnGetArmor);
        SubscribeLocalEvent<CMUMutationConditionalArmorComponent, CMGetArmorEvent>(OnGetConditionalArmor);
        SubscribeLocalEvent<CMUMutationCelerityComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<CMUMutationCelerityComponent, ComponentStartup>(OnCelerityStartup);
        SubscribeLocalEvent<CMUMutationCelerityComponent, ComponentShutdown>(OnCelerityShutdown);
        SubscribeLocalEvent<CMUMutationZoomiesComponent, CMGetArmorEvent>(OnZoomiesGetArmor);
        SubscribeLocalEvent<CMUMutationZoomiesComponent, RefreshMovementSpeedModifiersEvent>(OnZoomiesRefreshSpeed);
        SubscribeLocalEvent<CMUMutationZoomiesComponent, ComponentStartup>(OnZoomiesStartup);
        SubscribeLocalEvent<CMUMutationZoomiesComponent, ComponentShutdown>(OnZoomiesShutdown);
        SubscribeLocalEvent<CMUMutationCrushComponent, MeleeHitEvent>(OnCrushMeleeHit);
    }

    private void OnGetArmor(Entity<CMUMutationCarapaceComponent> ent, ref CMGetArmorEvent args)
    {
        args.XenoArmor += ent.Comp.Armor;
    }

    private void OnGetConditionalArmor(Entity<CMUMutationConditionalArmorComponent> ent, ref CMGetArmorEvent args)
    {
        if (ent.Comp.Active)
            args.XenoArmor += ent.Comp.Armor;
    }

    private void OnRefreshSpeed(Entity<CMUMutationCelerityComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        // Still raised while the component is being removed: the refresh after removal must drop the bonus.
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.ModifySpeed(ent.Comp.SpeedMultiplier, ent.Comp.SpeedMultiplier);
    }

    private void OnCelerityStartup(Entity<CMUMutationCelerityComponent> ent, ref ComponentStartup args)
    {
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnCelerityShutdown(Entity<CMUMutationCelerityComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void OnZoomiesGetArmor(Entity<CMUMutationZoomiesComponent> ent, ref CMGetArmorEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.XenoArmor -= ent.Comp.ArmorLoss;
    }

    private void OnZoomiesRefreshSpeed(Entity<CMUMutationZoomiesComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.ModifySpeed(ent.Comp.SpeedMultiplier, ent.Comp.SpeedMultiplier);
    }

    private void OnZoomiesStartup(Entity<CMUMutationZoomiesComponent> ent, ref ComponentStartup args)
    {
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
        _armor.UpdateArmorValue((ent, null));
    }

    private void OnZoomiesShutdown(Entity<CMUMutationZoomiesComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _movement.RefreshMovementSpeedModifiers(ent.Owner);
        _armor.UpdateArmorValue((ent, null));
    }

    private void OnCrushMeleeHit(Entity<CMUMutationCrushComponent> ent, ref MeleeHitEvent args)
    {
        // The bonus lands on every target of the swing, so a swing that also catches a mob gets none.
        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        foreach (var hit in args.HitEntities)
        {
            if (HasComp<MobStateComponent>(hit))
                return;
        }

        args.BonusDamage += args.BaseDamage * ent.Comp.StructureDamageBonus;
    }
}
