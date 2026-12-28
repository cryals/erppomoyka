using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.Forensics;
using Content.Client._Arcane.SwkWebUI;
using Content.Client.Localizations;

namespace Content.Arcane.Client.Forensics;

public sealed class SwkForensicSpooferWindow : SwkWindow
{
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private ForensicSpooferState _state = new(false, 0, []);

    public event Action<ForensicSpooferCommand>? Command;

    public SwkForensicSpooferWindow() : base("forensic_slots", new Vector2(554, 410), new Vector2(370, 245))
    {
        Refresh(_state);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += CultureChanged;
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= CultureChanged;
        base.ExitedTree();
    }

    private void CultureChanged(CultureInfo before, CultureInfo after) => Refresh(_state);

    public void Refresh(ForensicSpooferState state)
    {
        _state = state;
        Title = Loc.GetString("arcane-forensic-spoof-title");
        var fibers = state.Slots.Count(slot => slot.Fiber);
        var writer = new SwkJsonWriter().StartObject()
            .Prop("type", "state").Prop("view", "forensic_slots").Property("data").StartObject()
            .Prop("applying", state.Applying).Prop("selected", state.Selected)
            .Prop("limit", ForensicSpooferCommand.MaxNoteLength)
            .Prop("capacity", Loc.GetString("arcane-forensic-spoof-capacity",
                ("prints", state.Slots.Length - fibers), ("fibers", fibers), ("limit", ForensicSpooferState.LimitPerType)))
            .Prop("read", Loc.GetString("arcane-forensic-spoof-read"))
            .Prop("apply", Loc.GetString("arcane-forensic-spoof-apply"))
            .Prop("note", Loc.GetString("arcane-forensic-spoof-note"))
            .Prop("empty", Loc.GetString("arcane-forensic-spoof-empty"))
            .Prop("rename", Loc.GetString("arcane-forensic-spoof-rename"))
            .Prop("save", Loc.GetString("arcane-forensic-spoof-save"))
            .Prop("cancel", Loc.GetString("arcane-forensic-spoof-cancel"))
            .Prop("delete", Loc.GetString("arcane-forensic-spoof-delete"))
            .Property("slots").StartArray();
        foreach (var slot in state.Slots)
        {
            var label = ArcaneForensicSpooferWindow.SlotText(slot);
            writer.StartObject().Prop("id", slot.Id).Prop("label", label).Prop("note", slot.Note)
                .Prop("question", Loc.GetString("arcane-forensic-spoof-confirm-delete", ("slot", label))).EndObject();
        }
        PushStateJson(writer.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;

        if (action == "read" && _state.Applying)
            Command?.Invoke(new ForensicSpooferCommand(ForensicSpooferAction.Read));
        else if (action == "apply" && !_state.Applying)
            Command?.Invoke(new ForensicSpooferCommand(ForensicSpooferAction.Apply));

        var id = payload.GetInt("id", -1);
        if (!Array.Exists(_state.Slots, slot => slot.Id == id))
            return;

        switch (action)
        {
            case "select" when id != _state.Selected:
                Command?.Invoke(new ForensicSpooferCommand(ForensicSpooferAction.Select, id));
                break;
            case "delete":
                Command?.Invoke(new ForensicSpooferCommand(ForensicSpooferAction.Delete, id));
                break;
            case "rename" when payload.Get("note")?.StringValue is { Length: <= ForensicSpooferCommand.MaxNoteLength } note:
                if (!note.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format))
                    Command?.Invoke(new ForensicSpooferCommand(ForensicSpooferAction.Rename, id, note));
                break;
        }
    }
}
