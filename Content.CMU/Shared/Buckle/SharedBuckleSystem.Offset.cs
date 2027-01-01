using System.Numerics;
using Content.Shared.Buckle.Components;

namespace Content.Shared.Buckle;

public abstract partial class SharedBuckleSystem
{
    public Vector2 GetOperatorOffset(EntityUid strap, EntityUid user)
    {
        return Comp<StrapComponent>(strap).BuckleOffset + _rmcBuckle.GetOffset(user);
    }
}
