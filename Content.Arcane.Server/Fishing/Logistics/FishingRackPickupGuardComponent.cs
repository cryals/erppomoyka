namespace Content.Arcane.Server.Fishing.Logistics;

/// <summary>
/// Server-only marker on the one item currently leaving the rack through standalone stock pickup.
/// It is added and removed synchronously and never exposes session or ownership data to clients.
/// </summary>
[RegisterComponent]
public sealed partial class FishingRackPickupGuardComponent : Component;
