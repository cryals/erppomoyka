using System.Numerics;
using Content.Client.Examine;
using Content.Shared.Wires;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkWiresWindow : SwkWindow
{
    private WiresBoundUserInterfaceState? _lastState;

    public event Action<int, WiresAction>? OnWireAction;

    public SwkWiresWindow() : base("wires", new Vector2(490, 380), new Vector2(430, 310))
    {
        Title = Loc.GetString("wires-menu-name-label");
        HelpButton.Visible = true;
        HelpButton.Disabled = false;
        HelpButton.OnPressed += _ =>
        {
            var label = new RichTextLabel { MaxWidth = 400 };
            label.SetMessage(Loc.GetString("wires-menu-help-popup"));
            var popup = new Popup();
            popup.AddChild(new PanelContainer
            {
                StyleClasses = { ExamineSystem.StyleClassEntityTooltip },
                Children = { label },
            });
            popup.OpenAtMouse();
        };
    }

    public void Populate(WiresBoundUserInterfaceState state)
    {
        _lastState = state;
        var name = string.IsNullOrWhiteSpace(state.BoardName)
            ? Loc.GetString("wires-menu-name-label")
            : state.BoardName;
        Title = string.IsNullOrWhiteSpace(state.SerialNumber) ? name : $"{name}  {state.SerialNumber}";
        PushState();
    }

    private void PushState()
    {
        if (_lastState == null)
            return;

        var state = _lastState;
        var w = new SwkJsonWriter(2048);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "wires")
            .Property("data").StartObject()
                .Prop("wireSeed", state.WireSeed)
                .Property("statuses").StartArray();

        foreach (var status in state.Statuses)
        {
            if (status.Value is StatusLightData light)
            {
                var lightState = light.State switch
                {
                    StatusLightState.On => "on",
                    StatusLightState.BlinkingFast => "blinkFast",
                    StatusLightState.BlinkingSlow => "blinkSlow",
                    _ => "off",
                };
                w.StartObject()
                    .Prop("isLight", true)
                    .Prop("text", light.Text ?? string.Empty)
                    .PropColor("color", light.Color)
                    .Prop("state", lightState)
                .EndObject();
            }
            else
            {
                w.StartObject()
                    .Prop("isLight", false)
                    .Prop("text", status.Value?.ToString() ?? string.Empty)
                    .Prop("color", "#8a94a8")
                    .Prop("state", "off")
                .EndObject();
            }
        }

        w.EndArray()
            .Property("wires").StartArray();

        foreach (var wire in state.WiresList)
        {
            w.StartObject()
                .Prop("id", wire.Id)
                .Prop("colorName", wire.Color.Name())
                .PropColor("colorHex", wire.Color.ColorValue())
                .Prop("letter", wire.Letter.Letter().ToString())
                .Prop("letterName", wire.Letter.Name())
                .Prop("isCut", wire.IsCut)
            .EndObject();
        }

        w.EndArray()
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        var id = payload.GetInt("id", -1);
        if (!IsOpen || _lastState == null || !Array.Exists(_lastState.WiresList, wire => wire.Id == id))
            return;

        switch (action)
        {
            case "cut":
                OnWireAction?.Invoke(id, WiresAction.Cut);
                break;
            case "mend":
                OnWireAction?.Invoke(id, WiresAction.Mend);
                break;
            case "pulse":
                OnWireAction?.Invoke(id, WiresAction.Pulse);
                break;
        }
    }
}
