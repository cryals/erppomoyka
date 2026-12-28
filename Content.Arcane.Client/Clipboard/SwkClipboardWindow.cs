using System.Globalization;
using Content.Arcane.Shared.Clipboard;
using Content.Client._Arcane.SwkWebUI;
using Content.Client.Localizations;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Clipboard;

public sealed class SwkClipboardWindow : SwkWindow
{
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly ILocalizationManager _loc = IoCManager.Resolve<ILocalizationManager>();
    private readonly IGameTiming _timing = IoCManager.Resolve<IGameTiming>();
    private PaperClipboardState? _state;
    private PaperClipboardRow? _selected;
    private PaperClipboardRenameRequest _request;
    private string? _error;
    private int _session;

    public event Action<PaperClipboardMessage>? Command;

    public SwkClipboardWindow() : base("clipboard", new(640, 420), new(420, 290))
    {
        HelpGuidebookIds = new() { new("ArcanePaperClipboard") };
        Title = Loc.GetString("paper-clipboard-title");
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += RefreshLocale;
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= RefreshLocale;
        base.ExitedTree();
    }

    private void RefreshLocale(CultureInfo before, CultureInfo after) => Publish();

    public void SetState(PaperClipboardState state)
    {
        _state = state;
        if (_selected is { } selected && !Array.Exists(state.Papers, row => row.Entity == selected.Entity && row.IsPaper))
            ClearSelection();
        Publish();
    }

    private void ClearSelection()
    {
        _selected = null;
        _request = default;
        _error = null;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_request.TryExpire(_timing.RealTime))
            return;

        _error = "paper-clipboard-rename-timeout";
        Publish();
    }

    public void ApplyRenameResult(PaperClipboardRenameResult result)
    {
        if (_selected is not { } target || !_request.TryComplete(result.RequestId))
            return;

        if (result.Accepted)
            ClearSelection();
        else
        {
            if (result.CurrentName is { } name)
                _selected = target with { Name = name };
            _error = "paper-clipboard-rename-rejected";
        }
        Publish();
    }

    private string Display(PaperClipboardName name) =>
        name.Literal ?? (name.PrototypeId is { } id ? _loc.GetEntityData(id).Name : string.Empty);

    private void Publish()
    {
        Title = Loc.GetString("paper-clipboard-title");
        if (_state is not { } state)
            return;

        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "clipboard")
            .Property("data").StartObject()
            .Prop("pen", state.Pen is { } pen
                ? Loc.GetString("paper-clipboard-pen", ("name", Display(pen)))
                : Loc.GetString("paper-clipboard-no-pen"))
            .Prop("editable", state.Pen != null)
            .Property("labels").StartObject();
        foreach (var key in new[] { "documents", "empty", "eject-pen", "read", "write", "sign", "rename",
                     "eject", "new-title", "save", "cancel", "attach-first" })
            writer.Prop(key, Loc.GetString($"paper-clipboard-{key}"));
        writer.EndObject().Property("papers").StartArray();
        foreach (var row in state.Papers)
        {
            writer.StartObject().Prop("id", row.Entity.Id).Prop("paper", row.IsPaper)
                .Prop("name", Display(row.Name)).EndObject();
        }
        writer.EndArray();

        if (_selected is { } target)
        {
            writer.Property("editor").StartObject()
                .Prop("session", _session).Prop("id", target.Entity.Id).Prop("title", Display(target.Name))
                .Prop("limit", PaperClipboardComponent.TitleLimit).Prop("pending", _request.Pending)
                .Prop("hint", _request.Pending ? Loc.GetString("paper-clipboard-rename-pending")
                    : _error != null ? Loc.GetString(_error)
                    : Loc.GetString("paper-clipboard-rename-hint", ("limit", PaperClipboardComponent.TitleLimit)))
                .EndObject();
        }
        PushStateJson(writer.EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen || _state is not { } state)
            return;
        if (action == "ejectPen" && state.Pen != null)
        {
            Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.EjectPen));
            return;
        }
        if (action == "cancel")
        {
            ClearSelection();
            Publish();
            return;
        }

        var id = payload.GetInt("id", -1);
        var index = Array.FindIndex(state.Papers, row => row.Entity.Id == id);
        if (index < 0)
            return;
        var row = state.Papers[index];
        if (action == "eject")
            Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.Eject, row.Entity));
        if (!row.IsPaper)
            return;
        if (action == "read")
            Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.Read, row.Entity));
        if (state.Pen == null)
            return;

        switch (action)
        {
            case "write":
                Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.Write, row.Entity));
                break;
            case "sign":
                Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.Sign, row.Entity));
                break;
            case "rename" when !_request.Pending && _selected?.Entity != row.Entity:
                ClearSelection();
                _selected = row;
                _session++;
                Publish();
                break;
            case "save" when _selected is { } target && target.Entity == row.Entity &&
                                  payload.GetInt("session") == _session && !_request.Pending:
                var draft = payload.GetString("title");
                if (!PaperClipboardComponent.TryNormalizeTitle(draft, out var title))
                    return;

                if (target.Name == row.Name && title == Display(target.Name).Trim())
                    ClearSelection();
                else if (_request.TryStart(_timing.RealTime, out var requestId))
                {
                    _error = null;
                    Command?.Invoke(new PaperClipboardMessage(PaperClipboardAction.Rename,
                        target.Entity, draft, target.Name, requestId));
                }
                Publish();
                break;
        }
    }
}
