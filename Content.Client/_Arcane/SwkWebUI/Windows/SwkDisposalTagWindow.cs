using System.Numerics;

namespace Content.Client._Arcane.SwkWebUI.Windows;

/// <summary>
/// Shared SWK tag editor window for DisposalRouter (comma-separated tags, max 150)
/// and DisposalTagger (single tag, max 30).
/// </summary>
public abstract class SwkDisposalTagWindowBase : SwkWindow
{
    private readonly string _mode;
    private readonly int _maxLength;
    private string _tagsText = string.Empty;
    private bool _editable = true;

    public event Action<string>? OnSubmitTag;

    protected SwkDisposalTagWindowBase(string mode, int maxLength, string title)
        : base("disposal_tag", new Vector2(430, 225), new Vector2(370, 205))
    {
        _mode = mode;
        _maxLength = maxLength;
        Title = title;
    }

    public void UpdateTag(string tagsText, bool editable = true)
    {
        _tagsText = tagsText ?? string.Empty;
        _editable = editable;
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(320);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "disposal_tag")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("mode", _mode)
                .Prop("maxLength", _maxLength)
                .Prop("tagsText", _tagsText)
                .Prop("editable", _editable)
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (action == "submit")
        {
            var tag = payload.GetString("tag", string.Empty);
            if (tag.Length > _maxLength)
                tag = tag[.._maxLength];
            OnSubmitTag?.Invoke(tag);
        }
    }
}

public sealed class SwkDisposalRouterWindow : SwkDisposalTagWindowBase
{
    public SwkDisposalRouterWindow()
        : base("router", 150, Loc.GetString("disposal-router-window-title"))
    {
    }
}

public sealed class SwkDisposalTaggerWindow : SwkDisposalTagWindowBase
{
    public SwkDisposalTaggerWindow()
        : base("tagger", 30, Loc.GetString("disposal-tagger-window-title"))
    {
    }
}
