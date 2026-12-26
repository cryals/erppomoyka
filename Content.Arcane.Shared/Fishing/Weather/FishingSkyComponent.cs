namespace Content.Arcane.Shared.Fishing.Weather;

/// <summary>
/// Public presentation of this live fishing map only. Weather is not a cast result or a catch chance.
/// Server fishing resolves its model independently of this replicated view.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FishingSkyComponent : Component
{
    [AutoNetworkedField] public FishingWeather Weather;
    [AutoNetworkedField] public bool Daylight;
    // No default clock for a foreign/unowned presentation or an uninitialized map.
    [AutoNetworkedField] public ushort LocalMinute = ushort.MaxValue;
}
