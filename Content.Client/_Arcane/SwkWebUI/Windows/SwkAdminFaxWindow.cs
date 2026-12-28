using System.Numerics;
using Content.Shared.Eui;
using Content.Shared.Fax;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkAdminFaxWindow : SwkWindow
{
    private readonly List<string> _stamps = [];
    private readonly Dictionary<string, NetEntity> _targets = new();

    public event Action<EuiMessageBase>? Command;

    public SwkAdminFaxWindow() : base("admin_fax", new Vector2(560, 610), new Vector2(380, 330))
    {
        Title = Loc.GetString("admin-fax-title");
        var cache = IoCManager.Resolve<IResourceCache>();
        var rsi = cache.GetResource<RSIResource>("/Textures/Objects/Misc/bureaucracy.rsi").RSI;
        using var states = rsi.GetEnumerator();
        while (states.MoveNext())
        {
            if (states.Current.StateId.Name is { } name && name.StartsWith("paper_stamp-", StringComparison.Ordinal))
                _stamps.Add(name);
        }
    }

    public void SetFaxes(AdminFaxEuiState state)
    {
        _targets.Clear();
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "admin_fax")
            .Property("data").StartObject()
            .Property("labels").StartObject();
        foreach (var key in new[] { "fax", "follow", "title-placeholder", "from-placeholder", "message-placeholder",
                     "stamp", "stamp-color", "send", "lock-page", "lock-page-tooltip" })
            writer.Prop(key, Loc.GetString($"admin-fax-{key}"));
        writer.EndObject().Property("targets").StartArray();
        foreach (var entry in state.Entries)
        {
            var id = entry.Uid.Id.ToString();
            _targets[id] = entry.Uid;
            writer.StartObject().Prop("value", id).Prop("label", $"{entry.Name} ({entry.Address})").EndObject();
        }
        writer.EndArray().Property("stamps").StartArray();
        foreach (var stamp in _stamps)
            writer.StartObject().Prop("value", stamp).Prop("label", stamp["paper_stamp-".Length..]).EndObject();
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || !_targets.TryGetValue(payload.GetString("target"), out var target))
            return;
        if (action == "follow")
        {
            Command?.Invoke(new AdminFaxEuiMsg.Follow(target));
            return;
        }
        if (action != "send")
            return;

        var title = payload.GetString("title");
        var content = payload.GetString("content");
        var stamp = payload.GetString("stamp");
        var red = payload.GetInt("red", -1);
        var green = payload.GetInt("green", -1);
        var blue = payload.GetInt("blue", -1);
        if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(content) || !_stamps.Contains(stamp) ||
            (uint) red > 255 || (uint) green > 255 || (uint) blue > 255)
            return;

        var color = new Color((byte) red, (byte) green, (byte) blue);
        Command?.Invoke(new AdminFaxEuiMsg.Send(target, title, payload.GetString("from"), content, stamp,
            color, payload.GetBool("locked")));
    }
}
