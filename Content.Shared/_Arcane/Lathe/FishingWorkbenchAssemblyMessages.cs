using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared.Lathe;

/// <summary>Navigate from the subscribed native catalogue. The token is only for matching the reply.</summary>
[Serializable, NetSerializable]
public sealed class FishingAssemblyRequestMessage(long token) : BoundUserInterfaceMessage
{
    public readonly long Token = token;
}

/// <summary>Unicast after the server authorises this actor's assembly, never a shared UI state.</summary>
[Serializable, NetSerializable]
public sealed class FishingAssemblyGrantedMessage(long token, ulong freshBinding = 0) : BoundUserInterfaceMessage
{
    public readonly long Token = token;
    // Zero for an existing accepted Recipes portal; it uses the original recipe-return acknowledgment.
    public readonly ulong FreshBinding = freshBinding;
}

/// <summary>Owner-only confirmation of the native catalogue closure, for a fresh assembly binding.</summary>
[Serializable, NetSerializable]
public sealed class FishingAssemblyCatalogueClosedMessage(ulong binding, long token, GameTick tick) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly long Token = token;
    public readonly GameTick Tick = tick;
}
