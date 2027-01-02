using Content.Shared.CMU14.XenoMutations;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.CMU14.XenoMutations;

[UsedImplicitly]
public sealed class CMUMutationShopBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private CMUMutationShopWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<CMUMutationShopWindow>();
        _window.SetXeno(EntMan.GetComponentOrNull<MetaDataComponent>(Owner)?.EntityPrototype?.ID);
        _window.OnBuy += mutation => SendMessage(new CMUMutationBuyMsg(mutation));
        if (State is CMUMutationShopState state)
            _window.Update(state);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is CMUMutationShopState shop)
            _window?.Update(shop);
    }
}
