using Content.Shared.CMU14.Lobby;

namespace Content.Client.CMU14.Lobby;

/// <summary>Holds the tutorial videos between visits to the lobby.</summary>
public sealed partial class CMUTutorialVideoSystem : EntitySystem
{
    public event Action? Updated;

    public IReadOnlyList<CMUTutorialVideo> Videos { get; private set; } = Array.Empty<CMUTutorialVideo>();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUTutorialVideosEvent>(OnVideos);
    }

    private void OnVideos(CMUTutorialVideosEvent ev)
    {
        Videos = ev.Videos;
        Updated?.Invoke();
    }
}
