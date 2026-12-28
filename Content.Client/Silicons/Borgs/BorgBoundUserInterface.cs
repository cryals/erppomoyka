using Content.Shared.Silicons.Borgs;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Silicons.Borgs;

[UsedImplicitly]
public sealed class BorgBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private BorgMenu? _menu;

    public BorgBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    private SwkBorgWindow? _swk; // Arcane

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkBorgWindow>(() => OpenLegacy(true));
            _swk.EjectBrain += () => SendPredictedMessage(new BorgEjectBrainBuiMessage());
            _swk.EjectBattery += () => SendPredictedMessage(new BorgEjectBatteryBuiMessage());
            _swk.Rename += name => SendPredictedMessage(new BorgSetNameBuiMessage(name));
            _swk.RemoveModule += module => SendPredictedMessage(new BorgRemoveModuleBuiMessage(EntMan.GetNetEntity(module)));
            _swk.SetEntity(Owner);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<BorgMenu>() : this.CreateWindow<BorgMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _menu.SetEntity(Owner);

        _menu.BrainButtonPressed += () =>
        {
            SendPredictedMessage(new BorgEjectBrainBuiMessage());
        };

        _menu.EjectBatteryButtonPressed += () =>
        {
            SendPredictedMessage(new BorgEjectBatteryBuiMessage());
        };

        _menu.NameChanged += name =>
        {
            SendPredictedMessage(new BorgSetNameBuiMessage(name));
        };

        _menu.RemoveModuleButtonPressed += module =>
        {
            SendPredictedMessage(new BorgRemoveModuleBuiMessage(EntMan.GetNetEntity(module)));
        };
    }

    public override void Update()
    {
        _swk?.Refresh(); // Arcane
        _menu?.UpdateBatteryButton();
        _menu?.UpdateBrainButton();
        _menu?.UpdateModulePanel();
    }
}
