using System.Linq;
using System.Numerics;
using Content.Shared.Speech;
using Content.Shared.StatusIcon;
using Content.Shared.VoiceMask;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed class SwkVoiceMaskWindow : SwkWindow
{
    private readonly List<(string Id, string Label)> _verbs = new();
    private readonly List<(string Id, string Label)> _icons = new();

    public event Action<string>? OnNameChange;
    public event Action<string?>? OnVerbChange;
    public event Action<string>? OnJobIconChanged;
    public event Action? OnToggle;
    public event Action? OnAccentToggle;

    public SwkVoiceMaskWindow() : base("voice_mask", new Vector2(490, 530), new Vector2(340, 250))
    {
        Title = Loc.GetString("voice-mask-name-change-window");
    }

    public void LoadOptions(IPrototypeManager manager)
    {
        _verbs.Add(("", Loc.GetString("chat-speech-verb-name-none")));
        _verbs.AddRange(manager.EnumeratePrototypes<SpeechVerbPrototype>()
            .Select(verb => (verb.ID, Label: Loc.GetString(verb.Name)))
            .OrderBy(verb => verb.Label, StringComparer.CurrentCulture));

        foreach (var icon in manager.EnumeratePrototypes<JobIconPrototype>()
                     .OrderBy(icon => icon.LocalizedJobName, StringComparer.CurrentCulture))
        {
            _icons.Add((icon.ID, icon.LocalizedJobName));
            Host.RequestIcon(icon.ID, icon.Icon);
        }
    }

    public void SetState(VoiceMaskBuiState current)
    {
        var state = new SwkJsonWriter(8192).StartObject()
            .Prop("type", "state")
            .Prop("view", "voice_mask")
            .Property("data").StartObject()
            .Prop("name", current.Name)
            .Prop("verb", current.Verb ?? "")
            .Prop("active", current.Active)
            .Prop("accentHide", current.AccentHide)
            .Prop("jobIcon", current.JobIcon?.Id)
            .Prop("info", Loc.GetString("voice-mask-name-change-info"))
            .Prop("submit", Loc.GetString("voice-mask-name-change-set"))
            .Prop("speech", Loc.GetString("voice-mask-name-change-speech-style"))
            .Prop("toggle", Loc.GetString("voice-mask-name-change-toggle"))
            .Prop("accent", Loc.GetString("voice-mask-name-change-accent-toggle"))
            .Prop("job", Loc.GetString("voice-mask-icon-label"))
            .Property("verbs").StartArray();
        foreach (var (id, label) in _verbs)
            state.StartObject().Prop("value", id).Prop("label", label).EndObject();

        state.EndArray().Property("icons").StartArray();
        foreach (var (id, label) in _icons)
            state.StartObject().Prop("value", id).Prop("label", label).EndObject();

        PushStateJson(state.EndArray().EndObject().EndObject().ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        if (!IsOpen)
            return;

        var value = payload.Get("value")?.StringValue;
        switch (action)
        {
            case "name" when value != null:
                OnNameChange?.Invoke(value);
                break;
            case "verb" when value != null && _verbs.Any(item => item.Id == value):
                OnVerbChange?.Invoke(value.Length == 0 ? null : value);
                break;
            case "icon" when value != null && _icons.Any(item => item.Id == value):
                OnJobIconChanged?.Invoke(value);
                break;
            case "toggle":
                OnToggle?.Invoke();
                break;
            case "accent":
                OnAccentToggle?.Invoke();
                break;
        }
    }
}
