using Content.Arcane.Shared.Fishing;
using Content.Client.Markers;
using Robust.Client.ResourceManagement;

namespace Content.Arcane.Client.Fishing;

public sealed partial class FishingZoneOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private MarkerSystem _markers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedFishingWaterSystem _water = default!;
    [Dependency] private IResourceCache _resources = default!;

    public override void Initialize()
    {
        base.Initialize();
        var rsi = _resources.GetResource<RSIResource>("/Textures/_Arcane/Fishing/Mapping/fishing_badge.rsi").RSI;
        if (!rsi.TryGetState("badge", out var badge) || !rsi.TryGetState("badge_rim_mask", out var rim))
            throw new InvalidOperationException("The fishing marker RSI is missing the badge or rim mask.");

        _overlays.AddOverlay(new FishingZoneOverlay(EntityManager, _markers, _transform, _maps, _water,
            badge.Frame0, rim.Frame0));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<FishingZoneOverlay>();
        base.Shutdown();
    }
}
