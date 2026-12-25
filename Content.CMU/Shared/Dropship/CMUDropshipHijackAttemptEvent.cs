namespace Content.Shared.CMU14.Dropship;

/// <summary>
///     Raised broadcast before a hijacker may lock out or hijack a dropship, after the stock checks pass.
///     Game rules set <see cref="Reason"/> to refuse, and the reason is shown to the hijacker.
/// </summary>
[ByRefEvent]
public record struct CMUDropshipHijackAttemptEvent(EntityUid Computer, EntityUid User)
{
    public string? Reason;
}
