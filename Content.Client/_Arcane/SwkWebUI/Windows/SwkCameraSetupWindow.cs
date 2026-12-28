using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Shared.SurveillanceCamera;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkCameraSetupWindow : SwkWindow
{
    private readonly HashSet<int> _indices = [];
    private bool _canName;
    private bool _canSetNetwork;

    public event Action<string>? OnNameConfirm;
    public event Action<int>? OnNetworkConfirm;

    public SwkCameraSetupWindow() : base("camera_setup", new Vector2(430, 250), new Vector2(330, 180))
    {
        Title = Loc.GetString("surveillance-camera-setup");
    }

    public void SetState(SurveillanceCameraSetupBoundUiState current, bool router)
    {
        _canName = !router && !current.NameDisabled;
        _canSetNetwork = !current.NetworkDisabled;
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var state = new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "camera_setup")
            .Property("data").StartObject()
            .Prop("submit", Loc.GetString("surveillance-camera-setup-ui-set"))
            .Prop("name", current.Name)
            .Prop("router", router)
            .Prop("canName", _canName)
            .Prop("canSetNetwork", _canSetNetwork)
            .Property("networks").StartArray();

        _indices.Clear();
        string? selected = null;
        // The server expects the original list index, including any skipped entries.
        foreach (var (id, index) in current.Networks.Select((id, index) => (id, index))
                     .OrderBy(item => item.id.Id, StringComparer.Ordinal))
        {
            if (!prototypes.TryIndex(id, out var network) || network.Name == null)
                continue;

            _indices.Add(index);
            var value = index.ToString(CultureInfo.InvariantCulture);
            if (network.Frequency == current.Network)
                selected = value;

            state.StartObject().Prop("value", value).Prop("label", Loc.GetString(network.Name)).EndObject();
        }

        PushStateJson(state.EndArray().Prop("selected", selected).EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || payload.Get("value")?.StringValue is not { } value)
            return;

        if (action == "name" && _canName)
            OnNameConfirm?.Invoke(value);
        else if (action == "network" && _canSetNetwork && int.TryParse(value, out var index) && _indices.Contains(index))
            OnNetworkConfirm?.Invoke(index);
    }
}
