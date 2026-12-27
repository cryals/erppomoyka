namespace Content.Arcane.Shared.Fishing.Logistics;

/// <summary>
/// Marks a real station loading rack whose ordinary inventory must not accept domain-owned stock.
/// It does not create ownership, override custody, or make the output bin accessible.
/// </summary>
[RegisterComponent]
public sealed partial class FishingStationRackComponent : Component;

[Serializable, NetSerializable]
public enum FishingRackUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum FishingRackUiCategory : byte
{
    Rod,
    Part,
    Bait,
    Ingredient,
}

[Serializable, NetSerializable]
public enum FishingRackUiFeedback : byte
{
    Taken,
    Deposited,
    Unavailable,
    Stale,
    Reserved,
    NoFreeHand,
    InvalidItem,
    Full,
    TransferFailed,
}

[Serializable, NetSerializable]
public readonly record struct FishingRackUiRow(
    NetEntity Item, string? PrototypeId, string? LiteralName, FishingRackUiCategory Category, int Count, bool Reserved);

/// <summary>Requests a snapshot only for the viewer with this rack UI open.</summary>
[Serializable, NetSerializable]
public sealed class FishingRackRequestMessage : BoundUserInterfaceMessage;

/// <summary>Viewer-targeted snapshot, not replicated as a public PVS component state.</summary>
[Serializable, NetSerializable]
public sealed class FishingRackSnapshotMessage(ulong binding, ulong generation, int capacity, int used, FishingRackUiRow[] rows) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly ulong Generation = generation;
    public readonly int Capacity = capacity;
    public readonly int Used = used;
    public readonly FishingRackUiRow[] Rows = rows;
}

[Serializable, NetSerializable]
public sealed class FishingRackTakeMessage(ulong binding, NetEntity item, ulong generation) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly NetEntity Item = item;
    public readonly ulong Generation = generation;
}

/// <summary>The exact item displayed in the sender's active hand. Server validates native hand ownership.</summary>
[Serializable, NetSerializable]
public sealed class FishingRackDepositMessage(ulong binding, NetEntity item) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly NetEntity Item = item;
}

/// <summary>Destination confirmed at the end of the actual native pickup, not current client selection.</summary>
[Serializable, NetSerializable]
public enum FishingRackHandDestination : byte
{
    Unknown,
    Active,
    Other,
}

[Serializable, NetSerializable]
public sealed class FishingRackFeedbackMessage(ulong binding, FishingRackUiFeedback feedback,
    NetEntity? takenItem = null, FishingRackHandDestination destination = FishingRackHandDestination.Unknown) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly FishingRackUiFeedback Feedback = feedback;
    public readonly NetEntity? TakenItem = takenItem;
    public readonly FishingRackHandDestination Destination = destination;
}
