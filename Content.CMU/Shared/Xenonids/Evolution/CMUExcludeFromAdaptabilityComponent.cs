using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.Xenonids.Evolution;

/// <summary>
/// Marks special host-exclusive or boss castes (such as Pathogen Aberration or Yautja Abomination)
/// that must never be offered by or swap via the Boon of Adaptability.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUExcludeFromAdaptabilityComponent : Component;
