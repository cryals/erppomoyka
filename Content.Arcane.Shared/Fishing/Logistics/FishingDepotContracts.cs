namespace Content.Arcane.Shared.Fishing.Logistics;

[Serializable, NetSerializable]
public enum FishingDepotKind : byte
{
    Rod,
    Part,
    Bait,
    Ingredient,
}

[Serializable, NetSerializable]
public enum FishingDepotAvailability : byte
{
    Free,
    OwnDraft,
    ReservedElsewhere,
}

[Serializable, NetSerializable]
public enum FishingDepotResult : byte
{
    Success,
    Unavailable,
    MissingLink,
    AmbiguousLink,
    InvalidItem,
    Reserved,
    Incompatible,
    Stale,
    Full,
    OutputOccupied,
    NoFreeHand,
    TransferFailed,
}

/// <summary>One actual item; stack count is not an aggregate over other entities.</summary>
[Serializable, NetSerializable]
public readonly record struct FishingDepotEntry(
    NetEntity Item, string? Prototype, string Name, FishingDepotKind Kind, int Count,
    FishingRigSlot? FitSlot, FishingDepotAvailability Availability, FishingDepotResult StageResult);

[Serializable, NetSerializable]
public readonly record struct FishingDepotPartPreview(NetEntity Item, string? Prototype, string Name);

[Serializable, NetSerializable]
public readonly record struct FishingDepotSlotPreview(
    FishingRigSlot Slot, FishingDepotPartPreview? Installed, FishingDepotPartPreview? Proposed);

/// <summary>Server-visible inventory and plan for one authorised actor. DraftComplete describes
/// only the compatible parts in the current versioned draft, not permission or guaranteed output.
/// DraftMissingSlot is the first definitely missing required attachment, when known.</summary>
[Serializable, NetSerializable]
public sealed record FishingDepotSnapshot(
    FishingDepotResult Status, NetEntity? Depot, ulong InventoryGeneration, ulong DraftId, uint Revision,
    NetEntity? SelectedRig, FishingDepotEntry[] Inventory, FishingDepotSlotPreview[] Slots, NetEntity? ReadyOutput, ulong ReadyTicket = 0, bool RecoverAtDepot = false,
    string? DepotPrototype = null, string? DepotLiteralName = null, bool DraftComplete = false,
    FishingRigSlot? DraftMissingSlot = null);
