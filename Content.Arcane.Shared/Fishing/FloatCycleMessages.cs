using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Fishing;

[Serializable, NetSerializable]
public enum FloatPhase : byte
{
    Cast,
    Settled,
    Nibble,
    Strike,
    Fight,
    Ready,
}

[Serializable, NetSerializable]
public enum FloatIntent : byte
{
    Neutral,
    Strike,
    Pull,
    Release,
}

[Serializable, NetSerializable]
public enum FloatOutcome : byte
{
    Cancelled,
    MissedBite,
    Escaped,
    Landed,
}

/// <summary>
/// A directional input lease, not a result or a client-selected fisherman.
/// </summary>
[Serializable, NetSerializable]
public sealed class FloatCycleInputEvent(uint nonce, FloatIntent intent) : EntityEventArgs
{
    public readonly uint Nonce = nonce;
    public readonly FloatIntent Intent = intent;
}

/// <summary>
/// Private presentation state. No species, catch table, or hidden roll is transmitted.
/// </summary>
[Serializable, NetSerializable]
public sealed class FloatCycleViewEvent(uint nonce, NetEntity actor, NetEntity rod, FloatPhase phase,
    byte tensionPercent, ushort distanceTenths) : EntityEventArgs
{
    public readonly uint Nonce = nonce;
    public readonly NetEntity Actor = actor;
    public readonly NetEntity Rod = rod;
    public readonly FloatPhase Phase = phase;
    public readonly byte TensionPercent = tensionPercent;
    public readonly ushort DistanceTenths = distanceTenths;
}

[Serializable, NetSerializable]
public sealed class FloatCycleEndedEvent(uint nonce, FloatOutcome outcome) : EntityEventArgs
{
    public readonly uint Nonce = nonce;
    public readonly FloatOutcome Outcome = outcome;
}
