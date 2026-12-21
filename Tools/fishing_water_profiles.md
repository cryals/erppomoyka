# Fishing profiles on a saved grid

Texas has the named water prototypes **Texas · Brushy Cove** and
**Texas · Earthen Dam**. The inspector's `FishingWaterProfile` component
exposes the region and sector keys. With `showmarkers` on, the regular client
draws one FISH badge on each profiled cell and none on dry or unprofiled cells.
The standalone map renderer does not draw this client overlay.

For editing a saved Texas grid, use the converter instead of the editor's
generic Replace action. Replace can place new water on a dry cell; the converter
changes only the prototype of an existing designated water entity and preserves
the entity ID and location. The mapper must supply grid-local cell indices, not
world coordinates or cell centers.

```json
{
  "ArcaneLoneStarCoveFishingWater": [[7, 12], [7, 15]],
  "ArcaneLoneStarDamFishingWater": [[26, 13]],
  "ArcaneFishingZoneWater": [[15, 3]]
}
```

```sh
python3 Tools/fishing_water_profiles.py path/to/saved-grid.yml path/to/edits.json
```

Assigning plain designated water clears a profile without removing water or
restoring older fishing behavior. The whole update is rejected before writing if
any requested cell is missing designated water, is duplicated, or the map does
not match the supported one-grid serialization. Check the diff, reload the map,
and inspect the edited area with `showmarkers`. This is not a continuous
in-game brush.
