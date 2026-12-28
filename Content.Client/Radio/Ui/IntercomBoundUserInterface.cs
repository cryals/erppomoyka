using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Radio.Ui;

[UsedImplicitly]
public sealed class IntercomBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private IntercomMenu? _menu;
    private SwkIntercomWindow? _swk; // Arcane

    public IntercomBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {

    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled() && EntMan.TryGetComponent<IntercomComponent>(Owner, out var component))
        {
            _swk = this.OpenSwk<SwkIntercomWindow>(() => OpenLegacy(true));
            _swk.OnMic += enabled => SendMessage(new ToggleIntercomMicMessage(enabled));
            _swk.OnSpeaker += enabled => SendMessage(new ToggleIntercomSpeakerMessage(enabled));
            _swk.OnChannel += channel => SendMessage(new SelectIntercomChannelMessage(channel));
            _swk.SetState(component);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<IntercomMenu>() : this.CreateWindow<IntercomMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation

        if (EntMan.TryGetComponent(Owner, out IntercomComponent? intercom))
        {
            _menu.Update((Owner, intercom));
        }

        _menu.OnMicPressed += enabled =>
        {
            SendMessage(new ToggleIntercomMicMessage(enabled));
        };
        _menu.OnSpeakerPressed += enabled =>
        {
            SendMessage(new ToggleIntercomSpeakerMessage(enabled));
        };
        _menu.OnChannelSelected += channel =>
        {
            SendMessage(new SelectIntercomChannelMessage(channel));
        };
    }

    public void Update(Entity<IntercomComponent> ent)
    {
        _swk?.SetState(ent.Comp); // Arcane
        _menu?.Update(ent);
    }
}
