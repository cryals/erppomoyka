using Content.Client.Cargo.UI;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Events;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Cargo.BUI;

public sealed class CargoPalletConsoleBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private CargoPalletMenu? _menu;

    public CargoPalletConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkDeviceWindow>(() => OpenLegacy(true));
            Refresh();
            return;
        }

        OpenLegacy();
    }

    private SwkDeviceWindow? _swk;
    private CargoPalletConsoleInterfaceState? _latest;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<CargoPalletMenu>() : this.CreateWindow<CargoPalletMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        Refresh(); // Arcane
        _menu.AppraiseRequested += OnAppraisal;
        _menu.SellRequested += OnSell;
    }

    private void OnAppraisal()
    {
        SendMessage(new CargoPalletAppraiseMessage());
    }

    private void OnSell()
    {
        SendMessage(new CargoPalletSellMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not CargoPalletConsoleInterfaceState palletState)
            return;

        // Arcane-Start
        _latest = palletState;
        Refresh();
    }

    private void Refresh()
    {
        if (_latest is not { } palletState)
            return;
        if (_swk != null)
        {
            _swk.ShowRows(Loc.GetString("cargo-pallet-console-menu-title"),
            [
                new(Loc.GetString("cargo-pallet-menu-appraisal-label"),
                    Loc.GetString("cargo-console-menu-points-amount", ("amount", palletState.Appraisal.ToString()))),
                new(Loc.GetString("cargo-pallet-menu-count-label"), palletState.Count.ToString(),
                    new("appraise", Loc.GetString("cargo-pallet-appraise-button"), OnAppraisal, !palletState.Enabled),
                    new("sell", Loc.GetString("cargo-pallet-sell-button"), OnSell, !palletState.Enabled)),
            ]);
            return;
        }
        // Arcane-End
        _menu?.SetEnabled(palletState.Enabled);
        _menu?.SetAppraisal(palletState.Appraisal);
        _menu?.SetCount(palletState.Count);
    }
}
