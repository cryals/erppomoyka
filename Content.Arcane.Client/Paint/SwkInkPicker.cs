using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Paint;

internal static class SwkInkPicker
{
    public static void Write(SwkJsonWriter writer, Color color, Color reference)
    {
        writer.Property("ink").StartObject().PropColor("color", color).PropColor("reference", reference);
        foreach (var key in new[] { "current", "revert", "plane", "hue", "hex" })
            writer.Prop(key, Loc.GetString($"arcane-hsv-picker-{key}"));
        writer.EndObject();
    }

    public static bool TryGetColor(SwkJsonNode payload, out Color color)
    {
        color = default;
        var hex = payload.GetString("color");
        return hex.Length == 7 && hex[0] == '#' && Color.TryFromHex(hex, out color);
    }
}
