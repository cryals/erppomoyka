using Content.Shared.Anomaly;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Anomaly.Ui;

[UsedImplicitly]
public sealed class AnomalyGeneratorBoundUserInterface : BoundUserInterface
{
    private AnomalyGeneratorWindow? _window;

    public AnomalyGeneratorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    // Arcane-Start
    private SwkAnomalyGeneratorWindow? _swk;
    private AnomalyGeneratorUserInterfaceState? _latest;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkAnomalyGeneratorWindow>(() => OpenLegacy(true));
            _swk.SetEntity(Owner);
            _swk.Generate += () => SendMessage(new AnomalyGeneratorGenerateButtonPressedEvent());
            if (_latest != null)
                _swk.UpdateState(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<AnomalyGeneratorWindow>() : this.CreateWindow<AnomalyGeneratorWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.SetEntity(Owner);
        // Arcane-Start
        _swk = null;
        if (_latest != null)
            _window.UpdateState(_latest);
        // Arcane-End

        _window.OnGenerateButtonPressed += () =>
        {
            SendMessage(new AnomalyGeneratorGenerateButtonPressedEvent());
        };
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not AnomalyGeneratorUserInterfaceState msg)
            return;
        // Arcane-Start
        _latest = msg;
        _swk?.UpdateState(msg);
        // Arcane-End
        _window?.UpdateState(msg);
    }
}
