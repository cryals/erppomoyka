using System.Numerics;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public enum SwkFieldKind
{
    Text,
    Percent,
    Boolean,
    Number,
}

/// <summary>
/// A single editable value with either live changes or an explicit submit action.
/// </summary>
public sealed class SwkFieldWindow : SwkWindow
{
    private string? _cancel;
    private int _limit;
    private string? _label;
    private string? _submit;
    private string? _reset;
    private string? _clear;
    private string? _placeholder;
    private int? _maximum;
    private SwkFieldKind _kind;

    public event Action<string>? OnValue;

    public SwkFieldWindow() : base("field", new Vector2(400, 180), new Vector2(310, 160))
    {
    }

    public void Configure(
        string title,
        string value,
        string? label = null,
        string? submit = null,
        int limit = int.MaxValue,
        string? reset = null,
        string? clear = null,
        string? placeholder = null,
        int? maximum = null,
        SwkFieldKind kind = SwkFieldKind.Text,
        string? cancel = null)
    {
        Title = title;
        _label = label;
        _submit = submit;
        _cancel = cancel;
        _limit = limit;
        _reset = reset;
        _clear = clear;
        _placeholder = placeholder;
        _maximum = maximum;
        _kind = kind;
        SetValue(value);
    }

    public void SetValue(string value)
    {
        var state = new SwkJsonWriter(384).StartObject()
            .Prop("type", "state")
            .Prop("view", "field")
            .Property("data").StartObject()
            .Prop("value", value)
            .Prop("limit", _limit)
            .Prop("label", _label)
            .Prop("submit", _submit)
            .Prop("cancel", _cancel)
            .Prop("reset", _reset)
            .Prop("clear", _clear)
            .Prop("placeholder", _placeholder)
            .Prop("kind", _kind.ToString());

        if (_maximum is { } maximum)
            state.Prop("maximum", maximum);

        PushStateJson(state.EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (IsOpen && action == "cancel" && _cancel != null)
            Close();
        if (IsOpen && action == "value" && payload.Get("value")?.StringValue is { } value && value.Length <= _limit)
            OnValue?.Invoke(value);
    }
}
