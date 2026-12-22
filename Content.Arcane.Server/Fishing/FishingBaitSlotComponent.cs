namespace Content.Arcane.Server.Fishing;

/// <summary>
/// Opts one server-owned modular rig into the pilot bait-slot policy.
/// A private fixture must already provide the native bait and terminal slots.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(FishingBaitSlotSystem))]
public sealed partial class FishingBaitSlotComponent : Component
{
    internal ulong BaitGeneration;
    internal ulong TerminalGeneration;
}
