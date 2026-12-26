using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CMU14.Threats.Mobs.Xeno.Caste.Shrike;

/// <summary>On a hive whose Shrike died: when it can have the next one. Server only.</summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(CMUXenoShrikeSystem))]
public sealed partial class CMUShrikeHiveComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextShrikeAt;
}
