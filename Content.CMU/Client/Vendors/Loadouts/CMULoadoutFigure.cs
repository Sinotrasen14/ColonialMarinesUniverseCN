using System.Numerics;
using Content.Client.CMU14.Interface;
using Content.Client.Lobby;
using Content.Shared._RMC14.UniformAccessories;
using Content.Shared.CMU14.Vendors.Loadouts;
using Content.Shared.Inventory;
using Content.Shared.Lobby;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.CMU14.Vendors.Loadouts;

/// <summary>
///     The player's character wearing a kit, in what the vendors would issue where that differs. The character and
///     its clothes only exist on this client, and only while the figure is on screen.
/// </summary>
public sealed partial class CMULoadoutFigure : BoxContainer
{
    private static readonly Direction[] Turns = { Direction.South, Direction.West, Direction.North, Direction.East };

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly SpriteView _view;
    private CMUSavedLoadout? _loadout;
    private CMULoadoutStock? _stock;
    private bool _outdated;
    private int _turn;

    /// <summary>The character shown, if any.</summary>
    public EntityUid? Dummy { get; private set; }

    /// <param name="scale">Draws it still, this many times its size, without the arrows to turn it.</param>
    public CMULoadoutFigure(CMUVendorTerminal term, float? scale = null)
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        VerticalAlignment = VAlignment.Top;
        SeparationOverride = 6;

        _view = new SpriteView
        {
            SetSize = scale is { } times ? new Vector2(20, 32) * times : new Vector2(150, 190),
            Stretch = scale == null ? SpriteView.StretchMode.Fit : SpriteView.StretchMode.None,
            Scale = scale is { } exact ? new Vector2(exact, exact) : new Vector2(5, 5),
            OverrideDirection = Direction.South,
            MouseFilter = MouseFilterMode.Ignore,
            Modulate = term.IconTint,
        };
        AddChild(_view);
        if (scale != null)
        {
            _view.HorizontalAlignment = HAlignment.Center;
            return;
        }

        var row = CrtConsoleKit.Row(6);
        row.HorizontalAlignment = HAlignment.Center;
        var left = term.Button("◄");
        left.ToolTip = Loc.GetString("cmu-loadout-viewer-turn");
        left.OnPressed += _ => Turn(1);
        row.AddChild(left);
        var right = term.Button("►");
        right.ToolTip = Loc.GetString("cmu-loadout-viewer-turn");
        right.OnPressed += _ => Turn(-1);
        row.AddChild(right);
        AddChild(row);
    }

    public void Show(CMUSavedLoadout? loadout, CMULoadoutStock? stock)
    {
        _loadout = loadout;
        _stock = stock;
        _outdated = true;
    }

    private void Turn(int step)
    {
        _turn = (_turn + step + Turns.Length) % Turns.Length;
        _view.OverrideDirection = Turns[_turn];
    }

    // Several loadouts can be shown in one frame, so dressing waits for it.
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_outdated)
            Dress();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _outdated = true;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        Clear();
    }

    /// <summary>Makes the character anew in the loadout last given.</summary>
    public void Dress()
    {
        _outdated = false;
        Clear();
        if (_loadout == null)
            return;

        var profile = _preferences.Preferences?.SelectedCharacter as HumanoidCharacterProfile;
        var dummy = UserInterfaceManager.GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
        Dummy = dummy;

        var inventory = _entities.System<InventorySystem>();
        var accessories = _entities.System<SharedUniformAccessorySystem>();
        foreach (var slot in CMULoadoutSlots.EquipOrder)
        {
            if (!_loadout.Slots.TryGetValue(slot, out var worn) || Spawn(worn.Proto) is not { } item)
                continue;

            if (!inventory.TryEquip(dummy, item, slot, silent: true, force: true))
            {
                _entities.DeleteEntity(item);
                continue;
            }

            foreach (var child in worn.Contents ?? new List<CMULoadoutItem>())
            {
                if (_prototypes.TryIndex<EntityPrototype>(child.Proto, out var prototype) &&
                    prototype.HasComp<UniformAccessoryComponent>(_entities.ComponentFactory) &&
                    Spawn(child.Proto) is { } accessory &&
                    !accessories.TryInsertToValidSlot(accessory, dummy))
                {
                    _entities.DeleteEntity(accessory);
                }
            }
        }

        _view.SetEntity(dummy);
    }

    private EntityUid? Spawn(string saved)
    {
        var proto = _stock?.Swaps.GetValueOrDefault(saved)?.Issued ?? saved;
        if (!_prototypes.TryIndex<EntityPrototype>(proto, out var prototype) || prototype.Abstract)
            return null;

        var item = _entities.Spawn(proto, MapCoordinates.Nullspace);
        _entities.EnsureComponent<LobbyPreviewEntityComponent>(item);
        return item;
    }

    private void Clear()
    {
        _view.SetEntity(null);
        if (Dummy is { } dummy && _entities.EntityExists(dummy))
            _entities.DeleteEntity(dummy);

        Dummy = null;
    }
}
