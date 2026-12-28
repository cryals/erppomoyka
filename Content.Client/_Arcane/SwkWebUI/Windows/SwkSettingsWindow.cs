using System.Globalization;
using System.Numerics;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkSettingsWindow : SwkWindow
{
    public sealed record Field(string Key, string Label, string Value,
        IReadOnlyDictionary<string, string>? Options = null, bool Disabled = false,
        bool Required = false, int Limit = 0, bool NonNegative = false);

    private Field[] _fields = [];
    private string? _submit;
    private int _revision;

    public event Action<string, string>? Changed;
    public event Action<Dictionary<string, string>>? Submitted;
    public Func<string, bool>? Validate;

    public SwkSettingsWindow() : base("settings", new Vector2(394, 310), new Vector2(320, 170))
    {
    }

    public void Configure(string title, Field[] fields, string? submit = null)
    {
        Title = title;
        _fields = fields;
        _submit = submit;
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state")
            .Prop("view", "settings")
            .Property("data").StartObject()
            .Prop("revision", ++_revision)
            .Prop("submit", submit)
            .Property("fields").StartArray();
        foreach (var field in fields)
        {
            writer.StartObject()
                .Prop("label", field.Label)
                .Prop("value", field.Value)
                .Prop("disabled", field.Disabled)
                .Prop("required", field.Required)
                .Prop("limit", field.Limit)
                .Prop("nonNegative", field.NonNegative);
            if (field.Options != null)
            {
                writer.Property("options").StartArray();
                foreach (var (key, text) in field.Options)
                    writer.StartObject().Prop("value", key).Prop("label", text).EndObject();
                writer.EndArray();
            }

            writer.EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || payload.GetInt("revision", -1) != _revision)
            return;

        if (action == "change" && _submit == null)
        {
            var index = payload.GetInt("index", -1);
            if (index < 0 || index >= _fields.Length || payload.Get("value")?.StringValue is not { } value)
                return;

            var field = _fields[index];
            if (!field.Disabled && field.Options?.ContainsKey(value) != false)
                Changed?.Invoke(field.Key, value);
            return;
        }

        if (action != "submit" || _submit == null || payload.Get("values")?.ArrayValue is not { } values ||
            values.Count != _fields.Length)
            return;

        var result = new Dictionary<string, string>();
        for (var i = 0; i < _fields.Length; i++)
        {
            var field = _fields[i];
            if (values[i].StringValue is not { } value || field.Disabled || field.Options?.ContainsKey(value) == false ||
                value != field.Value && Validate?.Invoke(value) == false)
                return;

            if (field.Required && string.IsNullOrWhiteSpace(value) || field.Limit > 0 && value.Length > field.Limit)
                return;
            if (field.NonNegative)
            {
                value = value.Replace(',', '.');
                if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
                    !float.IsFinite(number) || number < 0)
                    return;
            }

            result.Add(field.Key, value);
        }

        Submitted?.Invoke(result);
    }
}
