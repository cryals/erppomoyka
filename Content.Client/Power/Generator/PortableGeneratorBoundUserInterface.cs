using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Power.Generator;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Power.Generator;

[UsedImplicitly]
public sealed class PortableGeneratorBoundUserInterface : BoundUserInterface
{
    private GeneratorWindow? _window;
    // Arcane-Start
    private SwkPortableGeneratorWindow? _swkWindow;
    private PortableGeneratorComponentBuiState? _lastState;
    // Arcane-End

    public PortableGeneratorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindowCenteredLeft<SwkPortableGeneratorWindow>();
            _swkWindow.SetEntity(Owner);
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnState += args =>
            {
                if (args)
                    Start();
                else
                    Stop();
            };
            _swkWindow.OnPower += SetTargetPower;
            _swkWindow.OnEjectFuel += EjectFuel;
            _swkWindow.OnSwitchOutput += SwitchOutput;
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<GeneratorWindow>() : this.CreateWindowCenteredLeft<GeneratorWindow>();
        _window.SetEntity(Owner);
        _window.OnState += args =>
        {
            if (args)
            {
                Start();
            }
            else
            {
                Stop();
            }
        };

        _window.OnPower += SetTargetPower;
        _window.OnEjectFuel += EjectFuel;
        _window.OnSwitchOutput += SwitchOutput;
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
            if (_lastState != null)
                _window?.Update(_lastState);
        }
    }
    // Arcane-End

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not PortableGeneratorComponentBuiState msg)
            return;

        // Arcane-Start
        _lastState = msg;
        if (_swkWindow != null)
        {
            _swkWindow.Update(msg);
            return;
        }
        // Arcane-End

        _window?.Update(msg);
    }

    public void SetTargetPower(int target)
    {
        SendMessage(new PortableGeneratorSetTargetPowerMessage(target));
    }

    public void Start()
    {
        SendMessage(new PortableGeneratorStartMessage());
    }

    public void Stop()
    {
        SendMessage(new PortableGeneratorStopMessage());
    }

    public void SwitchOutput()
    {
        SendMessage(new PortableGeneratorSwitchOutputMessage());
    }

    public void EjectFuel()
    {
        SendMessage(new PortableGeneratorEjectFuelMessage());
    }
}
