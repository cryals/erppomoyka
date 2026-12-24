using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Systems;

namespace Content.Arcane.Server.Fishing;

public sealed partial class FishingZoneSystem
{
    [SubscribeLocalEvent]
    private void OnValidateMixedWater(Entity<FishingLureComponent> lure, ref ValidateMixedFishingWaterEvent args)
    {
        args.Valid = TryGetZone(lure.Owner, out var current) &&
                     ReferenceEquals(current.Comp, args.Expected) &&
                     current.Comp.MixedCatchTable == args.Table;
    }
}
