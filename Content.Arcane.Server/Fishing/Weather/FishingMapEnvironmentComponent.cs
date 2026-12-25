using Content.Arcane.Shared.Fishing.Weather;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Server.Fishing.Weather;

/// <summary>
/// Server-created runtime ownership for one allocated bitrun map. It is not a map editor or serialized authority.
/// </summary>
[RegisterComponent]
public sealed partial class FishingMapEnvironmentComponent : Component
{
    internal EntityUid Server;
    internal string Domain = string.Empty;
    internal ProtoId<FishingWeatherPrototype> Profile;
    internal MapId Map;
    internal MapLightComponent Light = default!;
    internal bool CreatedLight;
    internal Color OriginalLight;
    internal Color LastLight;
    internal FishingSkyComponent? PublishedSky;
    internal bool Bound;
    internal bool Released;
    internal TimeSpan NextUpdate;
    internal TimeSpan LastSample;
    internal FishingLocalTime LocalTime;
    internal bool Daylight;
    internal FishingWeather ModelWeather;
    internal (EntityUid Entity, EntProtoId Prototype)? ManagedWeather;
}
