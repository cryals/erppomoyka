using Content.Arcane.Shared.Radio;
using JetBrains.Annotations;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Radio;

[UsedImplicitly]
public sealed class HeadsetChannelBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private HeadsetChannelWindow? _window;
    private SwkHeadsetChannelWindow? _swk;
    private HeadsetChannelUiUpdateMessage? _latest;

    public HeadsetChannelBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        if (IsOpened)
            return;

        base.Open();
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkHeadsetChannelWindow>(() => OpenLegacy(true));
            _swk.ChannelMuteToggled += ToggleChannel;
        }
        else
            OpenLegacy();

        SendMessage(new HeadsetChannelUiRequestMessage());
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        _window = fallback
            ? this.CreateFallbackWindow<HeadsetChannelWindow>()
            : this.CreateWindow<HeadsetChannelWindow>();
        _window.ChannelMuteToggled += ToggleChannel;
        if (_latest != null)
            _window.UpdateState(_latest.Channels, _latest.MutedFrequencies);
    }

    private void ToggleChannel(int frequency, bool muted)
    {
        SendMessage(new HeadsetChannelMuteMessage(frequency, muted));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is not HeadsetChannelUiUpdateMessage update)
            return;

        _latest = update;
        _swk?.UpdateState(update);
        _window?.UpdateState(update.Channels, update.MutedFrequencies);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _swk?.Close();
        _swk = null;
        _window?.Close();
        _window = null;
    }
}
