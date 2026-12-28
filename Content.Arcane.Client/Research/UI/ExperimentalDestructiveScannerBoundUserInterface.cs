using Content.Arcane.Shared.Research.Components;
using Content.Shared.Research.Components;
using Content.Client._Arcane.SwkWebUI;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Research.UI;

[UsedImplicitly]
public sealed partial class ExperimentalDestructiveScannerBoundUserInterface : BoundUserInterface
{
    private ExperimentalDestructiveScannerMenu? _menu;
    private SwkResearchWindow? _web;
    private ExperimentalDestructiveScannerBoundInterfaceState? _latest;

    public ExperimentalDestructiveScannerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();

        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkResearchWindow>(() => OpenLegacy(true));
            _web.Title = Loc.GetString("research-machine-experimental-destructive-scanner-window-title");
            _web.OnServerButtonPressed += () => SendMessage(new OpenResearchServerMenuMessage());
            _web.OnPerformPressed += () => SendMessage(new ExperimentalDestructiveScannerPerformMessage());
            if (_latest != null)
                _web.Refresh(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        _menu = fallback ? this.CreateFallbackWindow<ExperimentalDestructiveScannerMenu>() : this.CreateWindow<ExperimentalDestructiveScannerMenu>();
        _menu.OnServerButtonPressed += () => SendMessage(new OpenResearchServerMenuMessage());
        _menu.OnPerformPressed += () => SendMessage(new ExperimentalDestructiveScannerPerformMessage());
        if (_latest != null)
            _menu.UpdateState(_latest);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ExperimentalDestructiveScannerBoundInterfaceState cast)
        {
            _latest = cast;
            _web?.Refresh(cast);
            _menu?.UpdateState(cast);
        }
    }
}
