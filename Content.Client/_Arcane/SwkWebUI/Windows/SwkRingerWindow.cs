using System.Numerics;
using Content.Shared.PDA;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkRingerWindow : SwkWindow
{
    private readonly string[] _notes = { "A", "A", "A", "A", "A", "A" };
    private bool _active;

    public event Action<Note[]>? OnSetRingtone;
    public event Action? OnTestRingtone;

    public SwkRingerWindow() : base("ringer", new Vector2(460, 295), new Vector2(410, 275))
    {
        Title = Loc.GetString("comp-ringer-ui-menu-title");
    }

    public void UpdateRinger(Note[] ringtone, bool active)
    {
        for (var i = 0; i < _notes.Length && i < ringtone.Length; i++)
        {
            _notes[i] = ringtone[i].ToString().Replace("sharp", "#");
        }
        _active = active;
        PushState();
    }

    private void PushState()
    {
        var w = new SwkJsonWriter(320);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "ringer")
            .Property("data").StartObject()
                .Prop("title", Title ?? string.Empty)
                .Prop("active", _active)
                .Property("notes").StartArray();

        foreach (var n in _notes)
            w.String(n);

        w.EndArray()
            .EndObject()
        .EndObject();
        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "test":
                OnTestRingtone?.Invoke();
                break;
            case "set":
            {
                var arr = payload.Get("notes")?.ArrayValue;
                if (arr == null || arr.Count != _notes.Length)
                    return;

                var parsed = new Note[_notes.Length];
                for (var i = 0; i < _notes.Length; i++)
                {
                    var raw = (arr[i].StringValue ?? "A").Replace("#", "sharp");
                    if (!Enum.TryParse<Note>(raw, true, out var note))
                        return;
                    parsed[i] = note;
                }

                OnSetRingtone?.Invoke(parsed);
                break;
            }
        }
    }
}
