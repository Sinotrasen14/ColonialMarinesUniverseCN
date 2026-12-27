using Content.Client.UserInterface.Systems.Ghost;
using Content.Shared.CMU14.Eord;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;

namespace Content.Client.CMU14.Eord;

/// <summary>Knows whether the ghost toolbar offers the end of round deathmatch.</summary>
public sealed partial class CMUEordSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    public bool Open { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CMUEordStatusEvent>(OnStatus);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => SetOpen(false));
    }

    private void OnStatus(CMUEordStatusEvent ev) => SetOpen(ev.Open);

    private void SetOpen(bool open)
    {
        Open = open;
        _ui.GetUIController<GhostUIController>().UpdateGui();
    }

    public void Join()
    {
        RaiseNetworkEvent(new CMUEordJoinRequest());
    }
}
