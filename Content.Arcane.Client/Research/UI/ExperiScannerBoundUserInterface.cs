using Content.Arcane.Shared.Research.Components;
using Content.Shared.Research.Components;
using Content.Client._Arcane.SwkWebUI;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Research.UI;

[UsedImplicitly]
public sealed partial class ExperiScannerBoundUserInterface : BoundUserInterface
{
    private ExperiScannerMenu? _menu;
    private SwkResearchWindow? _web;
    private ExperiScannerBoundInterfaceState? _latest;

    public ExperiScannerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();

        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkResearchWindow>(() => OpenLegacy(true));
            _web.Title = Loc.GetString("research-experi-scanner-window-title");
            _web.OnServerButtonPressed += () => SendMessage(new OpenResearchServerMenuMessage());
            if (_latest != null)
                _web.Refresh(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        _menu = fallback ? this.CreateFallbackWindow<ExperiScannerMenu>() : this.CreateWindow<ExperiScannerMenu>();
        _menu.OnServerButtonPressed += () => SendMessage(new OpenResearchServerMenuMessage());
        if (_latest != null)
            _menu.UpdateState(_latest);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ExperiScannerBoundInterfaceState cast)
        {
            _latest = cast;
            _web?.Refresh(cast);
            _menu?.UpdateState(cast);
        }
    }
}
