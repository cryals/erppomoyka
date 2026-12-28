using Content.Arcane.Shared.Research.Components;
using Content.Shared.Research.Components;
using Content.Client._Arcane.SwkWebUI;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Research.UI;

[UsedImplicitly]
public sealed partial class DestructiveAnalyzerBoundUserInterface : BoundUserInterface
{
    private DestructiveAnalyzerMenu? _menu;
    private SwkResearchWindow? _web;
    private DestructiveAnalyzerBoundInterfaceState? _latest;

    public DestructiveAnalyzerBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();

        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkResearchWindow>(() => OpenLegacy(true));
            _web.Title = Loc.GetString("research-machine-destructive-window-title");
            _web.OnServerButtonPressed += () => SendMessage(new OpenResearchServerMenuMessage());
            _web.OnAnalyzePressed += () => SendMessage(new DestructiveAnalyzerRunMessage());
            _web.OnMethodSelected += method => SendMessage(new DestructiveAnalyzerSelectMethodMessage(method));
            _web.OnEjectPressed += () => SendMessage(new DestructiveAnalyzerEjectMessage());
            if (_latest != null)
                _web.Refresh(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        _menu = fallback ? this.CreateFallbackWindow<DestructiveAnalyzerMenu>() : this.CreateWindow<DestructiveAnalyzerMenu>();
        _menu.OnClose += () => _menu = null;
        _menu.OnServerButtonPressed += () => SendMessage(new OpenResearchServerMenuMessage());
        _menu.OnAnalyzePressed += () => SendMessage(new DestructiveAnalyzerRunMessage());
        _menu.OnMethodSelected += method => SendMessage(new DestructiveAnalyzerSelectMethodMessage(method));
        _menu.OnEjectPressed += () => SendMessage(new DestructiveAnalyzerEjectMessage());
        if (_latest != null)
            _menu.UpdateState(_latest);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is DestructiveAnalyzerBoundInterfaceState cast)
        {
            _latest = cast;
            _web?.Refresh(cast);
            _menu?.UpdateState(cast);
        }
    }
}
