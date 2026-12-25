using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Robust.Client.UserInterface;
using Content.Shared.Atmos.Components;

namespace Content.Client.Atmos.UI;

public sealed class GasAnalyzerBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private GasAnalyzerWindow? _window;
    // Arcane-Start
    [ViewVariables]
    private SwkGasAnalyzerWindow? _swkWindow;
    private GasAnalyzerUserMessage? _lastMessage;
    // Arcane-End

    public GasAnalyzerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindowCenteredLeft<SwkGasAnalyzerWindow>();
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<GasAnalyzerWindow>() : this.CreateWindowCenteredLeft<GasAnalyzerWindow>();
        if (!isFallback)
            _window.OnClose += Close;
    }

    private void SwitchToLegacy()
    {
        if (_swkWindow != null)
        {
            _swkWindow.OnClose -= Close;
            _swkWindow.Close();
            _swkWindow.Dispose();
            _swkWindow = null;
        }

        if (_window == null)
        {
            OpenLegacy(isFallback: true);
            if (_lastMessage != null)
                _window?.Populate(_lastMessage);
        }
    }
    // Arcane-End

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is not GasAnalyzerUserMessage cast)
            return;

        // Arcane-Start
        _lastMessage = cast;
        if (_swkWindow != null)
        {
            _swkWindow.Populate(cast);
            return;
        }
        // Arcane-End

        if (_window == null)
            return;

        _window.Populate(cast);
    }
}
