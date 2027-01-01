using Content.Shared.CMU14.Vendors.Loadouts;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>
///     The loadout list window, with the viewer opened beside it for one loadout.
/// </summary>
[UsedImplicitly]
public sealed class CMULoadoutVendorBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CMULoadoutVendorWindow? _window;
    private CMULoadoutViewerWindow? _viewer;
    private CMULoadoutNameWindow? _nameWindow;
    private CMULoadoutImportWindow? _importWindow;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CMULoadoutVendorWindow>();
        _window.Title = EntMan.GetComponentOrNull<MetaDataComponent>(Owner)?.EntityName ?? Loc.GetString("cmu-loadout-vendor-title");

        if (EntMan.TryGetComponent(Owner, out CMULoadoutVendorComponent? vendor))
            _window.SetVendor(vendor);

        _window.OnSend += SendMessage;
        _window.OnSave += OpenSaveDialog;
        _window.OnImport += OpenImportDialog;
    }

    private void OpenSaveDialog()
    {
        if (_window?.SelectedCategory is not { } category)
            return;

        OpenNameDialog(new CMULoadoutNameWindow(CMULoadoutNameMode.Save), (_, name) => SendMessage(new CMULoadoutVendorSaveMsg(category, name)));
    }

    private void OpenImportDialog()
    {
        OpenNameDialog(new CMULoadoutNameWindow(CMULoadoutNameMode.Import), (_, player) => SendMessage(new CMULoadoutVendorImportMsg(player)));
    }

    /// <summary>Lists the kits a player has saved, those for the open role first. Stays open to import several.</summary>
    private void OpenImportList(CMULoadoutVendorImportListMsg list)
    {
        if (_window is not { } window)
            return;

        _importWindow?.Close();
        _importWindow = new CMULoadoutImportWindow(list.Player, window.ByRole(list.Loadouts));
        _importWindow.OnSend += SendMessage;
        _importWindow.OpenCentered();
    }

    /// <summary>Asks for the new name, the note, or the name and role of a copy of a loadout in the viewer.</summary>
    private void OpenLoadoutDialog(CMULoadoutNameMode mode, CMUSavedLoadout loadout)
    {
        var (category, name) = (loadout.Category, loadout.Name);
        var text = mode == CMULoadoutNameMode.Note ? loadout.Note ?? string.Empty : name;
        var roles = mode == CMULoadoutNameMode.Duplicate ? _window?.Roles() : null;
        OpenNameDialog(new CMULoadoutNameWindow(mode, name, text, roles, category), (role, entered) => SendMessage(mode switch
        {
            CMULoadoutNameMode.Note => new CMULoadoutVendorNoteMsg(category, name, entered),
            CMULoadoutNameMode.Duplicate => new CMULoadoutVendorDuplicateMsg(category, name, role, entered),
            _ => new CMULoadoutVendorRenameMsg(category, name, entered),
        }));
    }

    private void OpenNameDialog(CMULoadoutNameWindow window, Action<string, string> onSubmit)
    {
        _nameWindow?.Close();
        _nameWindow = window;
        _nameWindow.OnSubmit += onSubmit;
        _nameWindow.OpenCentered();
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        switch (message)
        {
            case CMULoadoutVendorListMsg list:
                _window?.SetLoadouts(list);
                if (_viewer is { IsOpen: true, Previewing: false } viewer && list.Loaded)
                {
                    // Close on a loadout that's gone: deleted, or no longer public.
                    var gone = viewer.PublicId is { } id
                        ? !list.Public.Exists(p => p.Id == id)
                        : !list.Loadouts.Exists(viewer.Matches);
                    if (gone)
                        viewer.Close();
                }

                _viewer?.SetNextPrint(list.NextPrint);
                break;
            case CMULoadoutVendorViewMsg view:
                OpenViewer(view);
                break;
            case CMULoadoutVendorPublicViewMsg publicView:
                OpenPublicViewer(publicView);
                break;
            case CMULoadoutVendorImportListMsg imports:
                OpenImportList(imports);
                break;
            case CMULoadoutVendorImportPreviewMsg preview:
                OpenPreview(preview);
                break;
        }
    }

    private void OpenViewer(CMULoadoutVendorViewMsg view)
    {
        var viewer = EnsureViewer();
        viewer.SetLoadout(view.Loadout, view.Public, view.Stock);
        viewer.SetNextPrint(_window?.NextPrint ?? TimeSpan.Zero);
        _window?.SetViewing(view.Loadout.Category, view.Loadout.Name);
        ShowViewer(viewer);
    }

    private void OpenPublicViewer(CMULoadoutVendorPublicViewMsg view)
    {
        var viewer = EnsureViewer();
        viewer.SetPublicLoadout(view.Id, view.Owner, view.Loadout, view.Stock);
        viewer.SetNextPrint(_window?.NextPrint ?? TimeSpan.Zero);
        _window?.SetViewingPublic(view.Id);
        ShowViewer(viewer);
    }

    /// <summary>A kit an import fetched, shown before it is saved.</summary>
    private void OpenPreview(CMULoadoutVendorImportPreviewMsg preview)
    {
        _nameWindow?.Close();
        var viewer = EnsureViewer();
        viewer.SetPreview(preview.Loadout, preview.Player);
        _window?.SetViewing(null, null);
        ShowViewer(viewer);
    }

    private void ShowViewer(CMULoadoutViewerWindow viewer)
    {
        if (!viewer.IsOpen)
            viewer.OpenCenteredRight();
        else
            viewer.MoveToFront();
    }

    private CMULoadoutViewerWindow EnsureViewer()
    {
        if (_viewer == null)
        {
            _viewer = new CMULoadoutViewerWindow();
            _viewer.OnSend += message =>
            {
                SendMessage(message);
                if (message is CMULoadoutVendorDeleteMsg)
                    _viewer?.Close();
            };
            _viewer.OnDialog += OpenLoadoutDialog;
            _viewer.OnClose += () => _window?.SetViewing(null, null);
        }

        if (EntMan.TryGetComponent(Owner, out CMULoadoutVendorComponent? vendor))
            _viewer.SetVendor(vendor);

        return _viewer;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        // The main window is already disposed: drop it first, so closing the viewer doesn't update it.
        _window = null;
        _viewer?.Close();
        _viewer = null;
        _nameWindow?.Close();
        _nameWindow = null;
        _importWindow?.Close();
        _importWindow = null;
    }
}
