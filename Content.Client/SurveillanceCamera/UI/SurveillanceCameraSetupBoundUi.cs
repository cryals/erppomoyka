using Content.Shared.SurveillanceCamera;
using Robust.Client.UserInterface;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.SurveillanceCamera.UI;

public sealed class SurveillanceCameraSetupBoundUi : BoundUserInterface
{
    [ViewVariables]
    private readonly SurveillanceCameraSetupUiKey _type;

    [ViewVariables]
    private SurveillanceCameraSetupWindow? _window;

    // Arcane-Start
    private SwkCameraSetupWindow? _swk;
    private SurveillanceCameraSetupBoundUiState? _latest;
    // Arcane-End

    public SurveillanceCameraSetupBoundUi(EntityUid component, Enum uiKey) : base(component, uiKey)
    {
        if (uiKey is not SurveillanceCameraSetupUiKey key)
            return;

        _type = key;
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkCameraSetupWindow>(() => OpenLegacy(true));
            _swk.OnNameConfirm += SendDeviceName;
            _swk.OnNetworkConfirm += SendSelectedNetwork;
            if (_latest != null)
                ApplyState(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        // Arcane-Edit-Start
        _window = fallback
            ? this.CreateFallbackWindow<SurveillanceCameraSetupWindow>()
            : this.CreateWindow<SurveillanceCameraSetupWindow>();
        // Arcane-Edit-End

        if (_type == SurveillanceCameraSetupUiKey.Router)
            _window.HideNameSelector();

        _window.OnNameConfirm += SendDeviceName;
        _window.OnNetworkConfirm += SendSelectedNetwork;
        // Arcane-Start
        if (_latest != null)
            ApplyState(_latest);
        // Arcane-End
    }

    private void SendSelectedNetwork(int idx)
    {
        SendMessage(new SurveillanceCameraSetupSetNetwork(idx));
    }

    private void SendDeviceName(string name)
    {
        SendMessage(new SurveillanceCameraSetupSetName(name));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        // Arcane-Start
        if (state is SurveillanceCameraSetupBoundUiState current)
            ApplyState(current);
    }

    private void ApplyState(SurveillanceCameraSetupBoundUiState cast)
    {
        _latest = cast;
        _swk?.SetState(cast, _type == SurveillanceCameraSetupUiKey.Router);
        // Arcane-End
        if (_window == null) // Arcane-Edit: combined state and window check > typed state
        {
            return;
        }

        _window.UpdateState(cast.Name, cast.NameDisabled, cast.NetworkDisabled);
        _window.LoadAvailableNetworks(cast.Network, cast.Networks);
    }
}
