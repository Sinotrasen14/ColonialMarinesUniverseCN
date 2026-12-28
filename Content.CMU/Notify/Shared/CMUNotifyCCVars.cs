using Robust.Shared.Configuration;

namespace Content.Shared.CMU14.Notify;

[CVarDefs]
public sealed class CMUNotifyCCVars
{
    /// <summary>The id of the message this player asked not to see again.</summary>
    public static readonly CVarDef<string> Hidden =
        CVarDef.Create("cmu.notify_hidden", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);
}
