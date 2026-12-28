using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

/// <summary>Serialize only user-formattable tags and explicitly registered paper fields.</summary>
internal static class SwkDocumentMarkup
{
    internal static void Write(SwkJsonWriter writer, FormattedMessage text,
        Func<MarkupNode, Action<string, string>?>? field = null, List<Action<string, string>>? fields = null)
    {
        foreach (var node in text)
        {
            writer.StartObject();
            if (node.IsPlainText)
                writer.Prop("text", node.Value.StringValue);
            else if (node.Name is "form" or "check" or "signature" && field != null)
            {
                writer.Prop("kind", node.Name);
                if (field(node) is { } submit && fields != null)
                {
                    writer.Prop("field", fields.Count);
                    fields.Add(submit);
                }
            }
            else if (node.Name is "head" or "bold" or "italic" or "bolditalic" or "mono" or "bullet" or "color")
            {
                writer.Prop("kind", node.Name).Prop("closing", node.Closing);
                if (node.Value.ColorValue is { } color)
                    writer.PropColor("color", color);
                if (node.Value.LongValue is { } level)
                    writer.Prop("level", level);
            }
            else
                writer.Prop("text", node.ToString());
            writer.EndObject();
        }
    }
}
