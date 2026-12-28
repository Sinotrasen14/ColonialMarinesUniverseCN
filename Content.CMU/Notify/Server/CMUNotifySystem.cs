using Content.Server.GameTicking;
using Content.Shared.CMU14.Notify;
using Content.Shared.GameTicking;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.CMU14.Notify;

/// <summary>Raised broadcast when a player readies up in the lobby.</summary>
public sealed class CMUPlayerReadiedEvent(ICommonSession player) : EntityEventArgs
{
    public readonly ICommonSession Player = player;
}

/// <summary>
///     Shows every player the message admins set, once a round, when they ready up or join. It is kept in the server's
///     data folder, so it outlasts restarts.
/// </summary>
public sealed partial class CMUNotifySystem : EntitySystem
{
    [Dependency] private IResourceManager _resources = default!;

    public const int MaxLength = 4000;

    private static readonly ResPath SaveFile = new("/cmu_notify.txt");

    /// <summary>Who saw the message this round.</summary>
    private readonly HashSet<NetUserId> _shown = new();

    /// <summary>What players are shown, or empty for nothing.</summary>
    public string Message { get; private set; } = string.Empty;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CMUPlayerReadiedEvent>(OnReadied);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        try
        {
            if (_resources.UserData.TryReadAllText(SaveFile, out var saved))
                Message = saved.Trim();
        }
        catch (Exception e)
        {
            Log.Error($"Could not read {SaveFile}: {e}");
        }
    }

    /// <returns>False if the message is in use now but could not be saved for after a restart.</returns>
    public bool SetMessage(string message)
    {
        Message = message.Trim();
        _shown.Clear();
        try
        {
            _resources.UserData.WriteAllText(SaveFile, Message);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Could not write {SaveFile}: {e}");
            return false;
        }
    }

    public void Preview(ICommonSession player)
    {
        if (Message.Length > 0)
            RaiseNetworkEvent(new CMUNotifyShowEvent(Message, true), player);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev) => _shown.Clear();
    private void OnReadied(CMUPlayerReadiedEvent ev) => Show(ev.Player);
    private void OnSpawned(PlayerSpawnCompleteEvent ev) => Show(ev.Player);

    private void Show(ICommonSession player)
    {
        if (Message.Length > 0 && _shown.Add(player.UserId))
            RaiseNetworkEvent(new CMUNotifyShowEvent(Message, false), player);
    }
}
