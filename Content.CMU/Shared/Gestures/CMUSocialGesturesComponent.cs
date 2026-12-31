using Robust.Shared.Audio;

namespace Content.Shared.CMU14.Gestures;

/// <summary>
/// Lets humans spank, slap, kiss, push, pat and cigarette-burn each other from the gestures submenu.
/// Both sides need this component. The gestures are a message and a sound, nothing else.
/// </summary>
[RegisterComponent]
[Access(typeof(CMUSocialGesturesSystem))]
public sealed partial class CMUSocialGesturesComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(2.5);

    /// <summary>When this entity may gesture again. Only tracked by the server.</summary>
    [ViewVariables]
    public TimeSpan NextGesture;

    [DataField]
    public SoundSpecifier SlapSound = new SoundCollectionSpecifier("CMUSlaps");

    [DataField]
    public SoundSpecifier KissSound = new SoundCollectionSpecifier("CMUKisses");

    [DataField]
    public SoundSpecifier PushSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");

    [DataField]
    public SoundSpecifier PatSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");

    [DataField]
    public SoundSpecifier BurnSound = new SoundPathSpecifier("/Audio/Effects/cig_snuff.ogg");
}
