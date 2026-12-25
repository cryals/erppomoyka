using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Trinary.Components;
using Content.Shared.Localizations;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Atmos.UI;

/// <summary>
/// Initializes a <see cref="GasFilterWindow"/> and updates it from the entity's <see cref="GasFilterComponent"/>.
/// </summary>
[UsedImplicitly]
public sealed partial class GasFilterBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;

    [ViewVariables]
    private GasFilterWindow? _window;
    // Arcane-Start
    [ViewVariables]
    private SwkGasFilterWindow? _swkWindow;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkGasFilterWindow>();
            _swkWindow.PopulateGasList(_atmosphere.Gases);
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnToggleStatus += OnToggleStatusButtonPressed;
            _swkWindow.OnRateChanged += OnSwkRateChanged;
            _swkWindow.OnSelectGas += OnSwkSelectGas;
            Update();
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        Update();
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<GasFilterWindow>() : this.CreateWindow<GasFilterWindow>();
        _window.PopulateGasList(_atmosphere.Gases);

        _window.ToggleStatusButtonPressed += OnToggleStatusButtonPressed;
        _window.FilterTransferRateChanged += OnFilterTransferRatePressed;
        _window.SelectGasPressed += OnSelectGasPressed;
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
            Update();
        }
    }

    private void OnSwkRateChanged(float rate)
    {
        SendPredictedMessage(new GasFilterChangeRateMessage(rate));
    }

    private void OnSwkSelectGas(string? gasId)
    {
        if (string.IsNullOrEmpty(gasId))
        {
            SendPredictedMessage(new GasFilterSelectGasMessage(null));
            return;
        }

        if (Enum.TryParse<Gas>(gasId, out var gas))
            SendPredictedMessage(new GasFilterSelectGasMessage(gas));
    }
    // Arcane-End

    public override void Update()
    {
        base.Update();

        // Arcane-Start
        if (_swkWindow != null && EntMan.TryGetComponent(Owner, out GasFilterComponent? swkFilter))
        {
            var title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
            string? gasId = null;
            string gasName;
            if (swkFilter.FilteredGas is { } swkFiltered)
            {
                var gas = _atmosphere.GetGas(swkFiltered);
                gasId = gas.ID;
                gasName = Loc.GetString(gas.Name);
            }
            else
            {
                gasName = Loc.GetString("comp-gas-filter-ui-filter-gas-none");
            }

            _swkWindow.UpdateFilter(title, swkFilter.Enabled, swkFilter.TransferRate, swkFilter.MaxTransferRate, gasId, gasName);
            return;
        }
        // Arcane-End

        if (_window == null || !EntMan.TryGetComponent(Owner, out GasFilterComponent? filter))
            return;

        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.SetFilterStatus(filter.Enabled);
        _window.SetTransferRate(filter.TransferRate);

        if (filter.FilteredGas is { } filtered)
        {
            var gas = _atmosphere.GetGas(filtered);
            _window.SetGasFiltered(gas.ID, Loc.GetString(gas.Name));
        }
        else
        {
            _window.SetGasFiltered(null, Loc.GetString("comp-gas-filter-ui-filter-gas-none"));
        }
    }

    private void OnToggleStatusButtonPressed(bool status)
    {
        SendPredictedMessage(new GasFilterToggleStatusMessage(status));
    }

    private void OnFilterTransferRatePressed(string value)
    {
        var rate = UserInputParser.TryFloat(value, out var parsed) ? parsed : 0f;

        SendPredictedMessage(new GasFilterChangeRateMessage(rate));
    }

    private void OnSelectGasPressed()
    {
        if (_window is null)
            return;

        if (_window.SelectedGas is null)
        {
            SendPredictedMessage(new GasFilterSelectGasMessage(null));
        }
        else
        {
            if (!Enum.TryParse<Gas>(_window.SelectedGas, out var gas))
                return;

            SendPredictedMessage(new GasFilterSelectGasMessage(gas));
        }
    }
}
