using System.Numerics;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkChoiceWindow : SwkWindow
{
    private IReadOnlyDictionary<string, string>? _choices;

    public event Action<string>? OnChoice;
    public event Action? Approved;
    private bool _canApprove;
    private int _revision;
    private readonly Dictionary<string, SpriteSpecifier> _icons = new();

    public sealed record Entry(string Value, string Label, string? Detail = null,
        SpriteSpecifier? Sprite = null, bool Selected = false, string? Button = null);

    public void SetEntries(IEnumerable<Entry> entries, string? info = null, string? empty = null,
        string? count = null, string? approve = null, bool canApprove = false)
    {
        var choices = new Dictionary<string, string>();
        _choices = choices;
        _canApprove = approve != null && canApprove;
        var state = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "choice")
            .Property("data").StartObject()
            .Prop("revision", ++_revision)
            .Prop("info", info).Prop("empty", empty)
            .Prop("count", count).Prop("approve", approve).Prop("canApprove", _canApprove)
            .Property("options").StartArray();
        foreach (var item in entries)
        {
            choices[item.Value] = item.Label;
            state.StartObject().Prop("value", item.Value).Prop("label", item.Label)
                .Prop("detail", item.Detail).Prop("selected", item.Selected).Prop("button", item.Button);
            if (item.Sprite != null)
            {
                var key = $"choice-{item.Value}";
                if (!_icons.TryGetValue(key, out var previous) || !Equals(previous, item.Sprite))
                {
                    _icons[key] = item.Sprite;
                    Host.RequestIcon(key, item.Sprite);
                }

                state.Prop("sprite", key);
            }

            state.EndObject();
        }
        PushStateJson(state.EndArray().EndObject().EndObject().ToString());
    }

    public SwkChoiceWindow() : base("choice", new Vector2(410, 400), new Vector2(330, 210))
    {
    }

    public void SetChoices(IReadOnlyDictionary<string, string> choices, string? selected = null,
        string? info = null, string? label = null)
    {
        _choices = choices;
        _canApprove = false;
        _revision = 0;
        var state = new SwkJsonWriter(512).StartObject()
            .Prop("type", "state")
            .Prop("view", "choice")
            .Property("data").StartObject()
            .Prop("info", info)
            .Prop("label", label)
            .Prop("selected", selected)
            .Property("options").StartArray();

        foreach (var (value, text) in choices)
            state.StartObject().Prop("value", value).Prop("label", text).EndObject();

        PushStateJson(state.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || payload.GetInt("revision", 0) != _revision)
            return;

        if (action == "approve" && _canApprove)
        {
            _canApprove = false;
            Approved?.Invoke();
        }

        if (action == "choose" && payload.Get("value")?.StringValue is { } value &&
            _choices?.ContainsKey(value) == true)
            OnChoice?.Invoke(value);
    }
}
