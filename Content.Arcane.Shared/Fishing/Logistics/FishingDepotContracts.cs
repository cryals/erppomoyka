namespace Content.Arcane.Shared.Fishing.Logistics;

[Serializable]
public enum FishingDepotKind : byte
{
    Rod,
    Part,
    Bait,
    Ingredient,
}

[Serializable]
public enum FishingDepotAvailability : byte
{
    Free,
    OwnDraft,
    ReservedElsewhere,
}

[Serializable]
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
[Serializable]
public readonly record struct FishingDepotEntry(
    NetEntity Item, string? Prototype, string Name, FishingDepotKind Kind, int Count,
    FishingRigSlot? FitSlot, FishingDepotAvailability Availability, FishingDepotResult StageResult);

[Serializable]
public readonly record struct FishingDepotPartPreview(NetEntity Item, string? Prototype, string Name);

[Serializable]
public readonly record struct FishingDepotSlotPreview(
    FishingRigSlot Slot, FishingDepotPartPreview? Installed, FishingDepotPartPreview? Proposed);

/// <summary>Server-visible inventory and plan for one authorised actor. This does not grant edit permission.</summary>
[Serializable]
public sealed record FishingDepotSnapshot(
    FishingDepotResult Status, NetEntity? Depot, ulong InventoryGeneration, ulong DraftId, uint Revision,
    NetEntity? SelectedRig, FishingDepotEntry[] Inventory, FishingDepotSlotPreview[] Slots, NetEntity? ReadyOutput);
