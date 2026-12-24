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
    Strike, // Reserved old wire value; rod use is the only way to strike.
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
    JunkLanded,
    RetrieveFailed,
}

/// <summary>
/// Owner-only hints for a timing instrument, never an item or species identifier.
/// </summary>
[Serializable, NetSerializable]
public enum FloatLinePresentation : byte
{
    Ordinary,
    NeutralContact,
    PassiveRetrieve,
    PassiveMeasuredLoad,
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
    byte tensionPercent, ushort distanceTenths, TimeSpan nibbleStartedAt,
    TimeSpan nibbleEndsAt, float strikeZoneMin, float strikeZoneMax,
    FloatLinePresentation presentation = FloatLinePresentation.Ordinary) : EntityEventArgs
{
    public readonly uint Nonce = nonce;
    public readonly NetEntity Actor = actor;
    public readonly NetEntity Rod = rod;
    public readonly FloatPhase Phase = phase;
    public readonly byte TensionPercent = tensionPercent;
    public readonly ushort DistanceTenths = distanceTenths;
    public readonly FloatLinePresentation Presentation = presentation;

    // Server simulation time on the same clock as the client's synchronized CurTime.
    // These are all zero outside Nibble.
    public readonly TimeSpan NibbleStartedAt = nibbleStartedAt;
    public readonly TimeSpan NibbleEndsAt = nibbleEndsAt;
    public readonly float StrikeZoneMin = strikeZoneMin;
    public readonly float StrikeZoneMax = strikeZoneMax;
}

/// <summary>
/// One owner-only visual cue for an accepted use of the held rod.
/// </summary>
[Serializable, NetSerializable]
public sealed class FloatCycleStrikeAcceptedEvent(uint nonce) : EntityEventArgs
{
    public readonly uint Nonce = nonce;
}

[Serializable, NetSerializable]
public sealed class FloatCycleEndedEvent(uint nonce, FloatOutcome outcome) : EntityEventArgs
{
    public readonly uint Nonce = nonce;
    public readonly FloatOutcome Outcome = outcome;
}
