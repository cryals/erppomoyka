using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Shared.Access;
using Content.Shared.Doors.Electronics;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client.Doors.Electronics;

public sealed partial class DoorElectronicsBoundUserInterface : BoundUserInterface
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    private DoorElectronicsConfigurationMenu? _window;
    // Arcane-Start
    private SwkDoorElectronicsWindow? _swkWindow;
    private List<ProtoId<AccessLevelPrototype>> _allLevels = new();
    private DoorElectronicsConfigurationState? _lastState;
    // Arcane-End

    public DoorElectronicsBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindow<SwkDoorElectronicsWindow>();
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnSubmitAccess += UpdateConfiguration;
            Reset();
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        Reset();
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _window = isFallback ? this.CreateFallbackWindow<DoorElectronicsConfigurationMenu>() : this.CreateWindow<DoorElectronicsConfigurationMenu>();
        _window.OnAccessChanged += UpdateConfiguration;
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
            Reset();
            if (_lastState != null)
                _window?.UpdateState(_lastState);
        }
    }
    // Arcane-End

    public override void OnProtoReload(PrototypesReloadedEventArgs args)
    {
        base.OnProtoReload(args);

        if (!args.WasModified<AccessLevelPrototype>())
            return;

        Reset();
    }

    private void Reset()
    {
        List<ProtoId<AccessLevelPrototype>> accessLevels = new();

        foreach (var accessLevel in _prototypeManager.EnumeratePrototypes<AccessLevelPrototype>())
        {
            if (accessLevel.Name != null)
            {
                accessLevels.Add(accessLevel.ID);
            }
        }

        accessLevels.Sort();
        // Arcane-Start
        _allLevels = accessLevels;
        if (_swkWindow != null)
        {
            _swkWindow.UpdateDoor(_prototypeManager, _allLevels, _lastState?.AccessList ?? new List<ProtoId<AccessLevelPrototype>>());
            return;
        }
        // Arcane-End
        _window?.Reset(_prototypeManager, accessLevels);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        var castState = (DoorElectronicsConfigurationState) state;
        // Arcane-Start
        _lastState = castState;
        if (_swkWindow != null)
        {
            _swkWindow.UpdateDoor(_prototypeManager, _allLevels, castState.AccessList);
            return;
        }
        // Arcane-End

        _window?.UpdateState(castState);
    }

    public void UpdateConfiguration(List<ProtoId<AccessLevelPrototype>> newAccessList)
    {
        SendMessage(new DoorElectronicsUpdateConfigurationMessage(newAccessList));
    }
}
