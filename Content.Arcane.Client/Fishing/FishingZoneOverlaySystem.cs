using Content.Client.Markers;

namespace Content.Arcane.Client.Fishing;

public sealed partial class FishingZoneOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private MarkerSystem _markers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new FishingZoneOverlay(EntityManager, _markers, _transform));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<FishingZoneOverlay>();
        base.Shutdown();
    }
}
