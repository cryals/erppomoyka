using System.Linq;
using System.Numerics;
using Content.Shared.Fax;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkFaxWindow : SwkWindow
{
    private FaxUiState? _state;
    private string? _requested;

    public bool OfficePaper { get; private set; }

    public event Action? File;
    public event Action? Send;
    public event Action? Copy;
    public event Action? Refresh;
    public event Action<string>? SelectPeer;

    public SwkFaxWindow() : base("fax", new Vector2(448, 288), new Vector2(340, 230))
    {
        Title = Loc.GetString("fax-machine-ui-window");
    }

    public void UpdateFax(FaxUiState state)
    {
        _state = state;
        var address = state.DestinationAddress;
        if (string.IsNullOrEmpty(address) && state.AvailablePeers.Count > 0)
        {
            var first = state.AvailablePeers.First().Key;
            if (_requested != first)
            {
                _requested = first;
                SelectPeer?.Invoke(first);
            }
        }
        else
            _requested = null;

        Publish();
    }

    private void Publish()
    {
        if (_state is not { } state)
            return;
        var w = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "fax")
            .Property("data").StartObject()
            .Prop("device", state.DeviceName)
            .Prop("from", Loc.GetString("fax-machine-ui-from"))
            .Prop("to", Loc.GetString("fax-machine-ui-to"))
            .Prop("refresh", Loc.GetString("fax-machine-ui-refresh-button"))
            .Prop("office", OfficePaper)
            .Prop("stock", Loc.GetString(OfficePaper ? "fax-machine-ui-paper-button-office" : "fax-machine-ui-paper-button-normal"))
            .Prop("file", Loc.GetString("fax-machine-ui-file-button"))
            .Prop("copy", Loc.GetString("fax-machine-ui-copy-button"))
            .Prop("send", Loc.GetString("fax-machine-ui-send-button"))
            .Prop("canSend", state.CanSend)
            .Prop("canCopy", state.CanCopy)
            .Prop("paper", state.IsPaperInserted)
            .Prop("status", Loc.GetString(state.IsPaperInserted ? "fax-machine-ui-paper-inserted" : "fax-machine-ui-paper-not-inserted"))
            .Prop("empty", Loc.GetString("fax-machine-ui-no-peers"))
            .Prop("address", _requested ?? state.DestinationAddress ?? "")
            .Property("peers").StartArray();
        foreach (var (address, name) in state.AvailablePeers)
            w.StartObject().Prop("label", name).Prop("value", address).EndObject();
        PushStateJson(w.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _state is not { } state)
            return;
        switch (action)
        {
            case "file":
                OfficePaper = payload.GetBool("office");
                File?.Invoke();
                break;
            case "stock":
                OfficePaper = payload.GetBool("office");
                Publish();
                break;
            case "send" when state.CanSend && state.DestinationAddress == payload.GetString("address"):
                Send?.Invoke();
                break;
            case "copy" when state.CanCopy:
                Copy?.Invoke();
                break;
            case "refresh":
                _requested = null;
                Refresh?.Invoke();
                break;
            case "peer":
                var address = payload.GetString("address");
                if (state.AvailablePeers.ContainsKey(address))
                    SelectPeer?.Invoke(address);
                break;
        }
    }
}
