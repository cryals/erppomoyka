using Content.Shared.Research.Components;
using Content.Client._Arcane.SwkWebUI;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Research.UI;

[UsedImplicitly]
public sealed partial class ResearchServerControlBoundUserInterface : BoundUserInterface
{
    private ResearchServerControlMenu? _menu;
    private SwkResearchWindow? _web;
    private ResearchServerControlBoundInterfaceState? _latest;

    public ResearchServerControlBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();

        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkResearchWindow>(() => OpenLegacy(true));
            _web.Title = Loc.GetString("research-server-control-title");
            _web.OnToggleRequested += id => SendMessage(new ToggleServerGenerationMessage(id));
            if (_latest != null)
                _web.Refresh(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        _menu = fallback ? this.CreateFallbackWindow<ResearchServerControlMenu>() : this.CreateWindow<ResearchServerControlMenu>();
        _menu.OnToggleRequested += id => SendMessage(new ToggleServerGenerationMessage(id));
        if (_latest != null)
            _menu.Populate(_latest.Servers);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ResearchServerControlBoundInterfaceState cast)
        {
            _latest = cast;
            _web?.Refresh(cast);
            _menu?.Populate(cast.Servers);
        }
    }
}
