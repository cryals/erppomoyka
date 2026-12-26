namespace Content.Arcane.Shared.Fishing.Logistics;

/// <summary>Opt-in physical store; uses native containers, not MaterialStorage.</summary>
[RegisterComponent]
public sealed partial class FishingTackleDepotComponent : Component
{
    [DataField(required: true)]
    public int Capacity;

    // Private fixture only until persistence and the depot construction graph have been validated.
    [DataField]
    public bool OwnerReadyRecovery;

    // Server runtime token, not persisted or sent as component state.
    public ulong InventoryGeneration;
}

/// <summary>Opt-in workbench port and physical output bin; independent of the native OreSiloClient.</summary>
[RegisterComponent]
public sealed partial class FishingDepotBenchComponent : Component
{
    // An assembly already produced remains retrievable to the same account after link loss or reconnect.
    [DataField]
    public Guid? OutputOwner;

    [DataField]
    public EntityUid? OutputItem;
}

/// <summary>Allowlisted physical bait or special recipe ingredient; sheet/mineral stacks remain in the native silo.</summary>
[RegisterComponent]
public sealed partial class FishingDepotIngredientComponent : Component
{
    [DataField(required: true)]
    public FishingDepotKind Kind;
}
