using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Fishing.Logistics;

[Serializable, NetSerializable]
public enum FishingDepotUiKey : byte
{
    Workbench,
}

[Serializable, NetSerializable]
public enum FishingDepotCommand : byte
{
    Refresh,
    Begin,
    Stage,
    Cancel,
    Commit,
    Collect,
    OpenRecipes,
}

/// <summary>Client intent only. Actor and bench are assigned by the engine's bound UI routing.</summary>
[Serializable, NetSerializable]
public sealed class FishingDepotCommandMessage(
    ulong binding, uint sequence, FishingDepotCommand kind, NetEntity? item = null, FishingRigSlot? slot = null,
    ulong inventoryGeneration = 0, ulong draftId = 0, uint revision = 0, ulong readyTicket = 0) : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly uint Sequence = sequence;
    public readonly FishingDepotCommand Kind = kind;
    public readonly NetEntity? Item = item;
    public readonly FishingRigSlot? Slot = slot;
    public readonly ulong InventoryGeneration = inventoryGeneration;
    public readonly ulong DraftId = draftId;
    public readonly uint Revision = revision;
    public readonly ulong ReadyTicket = readyTicket;
}

/// <summary>One recipient's state; structural output does not certify casting capability.</summary>
[Serializable, NetSerializable]
public sealed class FishingDepotViewMessage(
    ulong binding, uint acknowledged, FishingDepotSnapshot snapshot, FishingDepotResult? operationResult)
    : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly uint Acknowledged = acknowledged;
    public readonly FishingDepotSnapshot Snapshot = snapshot;
    public readonly FishingDepotResult? OperationResult = operationResult;
}

/// <summary>Server-confirmed native recipe closure for one accepted assembly portal.</summary>
[Serializable, NetSerializable]
public sealed class FishingDepotRecipeClosedMessage(ulong binding, uint sequence, GameTick tick)
    : BoundUserInterfaceMessage
{
    public readonly ulong Binding = binding;
    public readonly uint Sequence = sequence;
    public readonly GameTick Tick = tick;
}
