using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Notify;

/// <param name="preview">Shown to the admin who just set it, even if they hid this message before.</param>
[Serializable, NetSerializable]
public sealed class CMUNotifyShowEvent(string message, bool preview) : EntityEventArgs
{
    public readonly string Message = message;
    public readonly bool Preview = preview;
}
