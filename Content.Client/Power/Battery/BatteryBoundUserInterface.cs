using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.UserInterface;
using Content.Shared.Power;
using JetBrains.Annotations;
using Robust.Client.Timing;
using Robust.Client.UserInterface;

namespace Content.Client.Power.Battery;

/// <summary>
/// BUI for <see cref="BatteryUiKey.Key"/>.
/// </summary>
/// <seealso cref="BoundUserInterfaceState"/>
/// <seealso cref="BatteryMenu"/>
[UsedImplicitly]
public sealed partial class BatteryBoundUserInterface : BoundUserInterface, IBuiPreTickUpdate
{
    [Dependency] private IClientGameTiming _gameTiming = null!;

    [ViewVariables]
    private BatteryMenu? _menu;

    // Arcane-Start
    [ViewVariables]
    private SwkBatteryWindow? _swkMenu;
    private BatteryBuiState? _lastState;
    // Arcane-End

    private BuiPredictionState? _pred;
    private InputCoalescer<float> _chargeRateCoalescer;
    private InputCoalescer<float> _dischargeRateCoalescer;

    public BatteryBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();

        _pred = new BuiPredictionState(this, _gameTiming);

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkMenu = this.CreateWindow<SwkBatteryWindow>();
            _swkMenu.SetEntity(Owner);

            _swkMenu.OnInBreaker += val => _pred!.SendMessage(new BatterySetInputBreakerMessage(val));
            _swkMenu.OnOutBreaker += val => _pred!.SendMessage(new BatterySetOutputBreakerMessage(val));
            _swkMenu.OnChargeRate += val => _chargeRateCoalescer.Set(val);
            _swkMenu.OnDischargeRate += val => _dischargeRateCoalescer.Set(val);
            _swkMenu.OnFallbackToLegacy += SwitchToLegacy;
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _menu = isFallback ? this.CreateFallbackWindow<BatteryMenu>() : this.CreateWindow<BatteryMenu>();
        _menu.SetEntity(Owner);

        _menu.OnInBreaker += val => _pred!.SendMessage(new BatterySetInputBreakerMessage(val));
        _menu.OnOutBreaker += val => _pred!.SendMessage(new BatterySetOutputBreakerMessage(val));

        _menu.OnChargeRate += val => _chargeRateCoalescer.Set(val);
        _menu.OnDischargeRate += val => _dischargeRateCoalescer.Set(val);
    }

    private void SwitchToLegacy()
    {
        if (_swkMenu != null)
        {
            _swkMenu.OnClose -= Close;
            _swkMenu.Close();
            _swkMenu.Dispose();
            _swkMenu = null;
        }

        if (_menu == null)
        {
            OpenLegacy(isFallback: true);
            if (_lastState != null)
                _menu?.Update(_lastState);
        }
    }
    // Arcane-End

    void IBuiPreTickUpdate.PreTickUpdate()
    {
        if (_chargeRateCoalescer.CheckIsModified(out var chargeRateValue))
            _pred!.SendMessage(new BatterySetChargeRateMessage(chargeRateValue));

        if (_dischargeRateCoalescer.CheckIsModified(out var dischargeRateValue))
            _pred!.SendMessage(new BatterySetDischargeRateMessage(dischargeRateValue));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not BatteryBuiState batteryState)
            return;

        foreach (var replayMsg in _pred!.MessagesToReplay())
        {
            switch (replayMsg)
            {
                case BatterySetInputBreakerMessage setInputBreaker:
                    batteryState.CanCharge = setInputBreaker.On;
                    break;

                case BatterySetOutputBreakerMessage setOutputBreaker:
                    batteryState.CanDischarge = setOutputBreaker.On;
                    break;

                case BatterySetChargeRateMessage setChargeRate:
                    batteryState.MaxChargeRate = setChargeRate.Rate;
                    break;

                case BatterySetDischargeRateMessage setDischargeRate:
                    batteryState.MaxSupply = setDischargeRate.Rate;
                    break;
            }
        }

        // Arcane-Start
        _lastState = batteryState;
        if (_swkMenu != null)
        {
            _swkMenu.Update(batteryState);
            return;
        }
        // Arcane-End

        _menu?.Update(batteryState);
    }
}
