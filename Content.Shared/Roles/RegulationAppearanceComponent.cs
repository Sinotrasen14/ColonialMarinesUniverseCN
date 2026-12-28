namespace Content.Shared.Roles;

/// <summary>
/// Marker component. Attach to a job (directly via <c>roundComponents</c>/<c>roundForceComponents</c>,
/// or on a shared abstract job so every descendant inherits it - see <c>AU14JobMilitaryBase</c>) to
/// mark a job whose members would keep a UCMJ/SOP-compliant "regulation" appearance.
/// CMU14: it currently has no effect. Everyone keeps the hair of their own character.
/// </summary>
[RegisterComponent]
public sealed partial class RegulationAppearanceComponent : Component;
