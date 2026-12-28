using System.Linq;
using Content.Shared.Materials.OreSilo;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkOreSiloWindow : SwkMaterialWindow
{
    private readonly Dictionary<string, NetEntity> _clients = new();
    private OreSiloBuiState? _state;
    public event Action<NetEntity>? OnToggle;

    public SwkOreSiloWindow() : base("ore_silo")
    {
        Title = Loc.GetString("ore-silo-ui-title");
    }

    public void UpdateClients(OreSiloBuiState state)
    {
        _state = state;
        Refresh(true);
    }

    protected override void WriteDevice(SwkJsonWriter w)
    {
        w
            .Prop("clientsTitle", Loc.GetString("ore-silo-ui-label-clients"))
            .Prop("materialsTitle", Loc.GetString("ore-silo-ui-label-mats"))
            .Property("clients").StartArray();
        _clients.Clear();
        if (_state != null)
        {
            foreach (var (entity, text, _) in _state.Clients.OrderBy(t => t.Item3).ThenBy(t => t.Item1.Id))
            {
                var id = entity.Id.ToString();
                _clients[id] = entity;
                w.StartObject().Prop("id", id).Prop("text", text).EndObject();
            }
        }

        w.EndArray();
    }

    protected override void HandleDeviceAction(string action, SwkJsonNode payload)
    {
        if (action == "toggle" && _clients.TryGetValue(payload.GetString("id"), out var client))
            OnToggle?.Invoke(client);
    }
}
