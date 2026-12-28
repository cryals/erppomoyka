using System.Linq;
using Content.Shared.BarSign;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.BarSign.Ui;

[UsedImplicitly]
public sealed partial class BarSignBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IPrototypeManager _prototype = default!;

    private BarSignMenu? _menu;
    // Arcane-Start
    private SwkChoiceWindow? _swk;
    private Dictionary<string, string>? _signs;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        var allSigns = BarSignSystem.GetAllBarSigns(_prototype)
            .OrderBy(p => Loc.GetString(p.Name))
            .ToList();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _signs = allSigns.ToDictionary(sign => sign.ID, sign => Loc.GetString(sign.Name));
            _swk = this.OpenSwk<SwkChoiceWindow>(() => OpenLegacy(allSigns, true));
            _swk.Title = Loc.GetString("barsign-ui-menu");
            _swk.OnChoice += id => SendPredictedMessage(new SetBarSignMessage(id));
            _swk.SetChoices(_signs, info: Loc.GetString("barsign-ui-set-label"));
            _swk.OpenToLeft();
            Update();
            return;
        }

        OpenLegacy(allSigns);
    }

    private void OpenLegacy(List<BarSignPrototype> allSigns, bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<BarSignMenu>() : this.CreateWindow<BarSignMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _menu.LoadSigns(allSigns);

        _menu.OnSignSelected += id =>
        {
            SendPredictedMessage(new SetBarSignMessage(id));
        };

        _menu.OnClose += Close;
        _menu.OpenToLeft();
        Update(); // Arcane
    }

    public override void Update()
    {
        if (!EntMan.TryGetComponent<BarSignComponent>(Owner, out var signComp)
            || !_prototype.Resolve(signComp.Current, out var signPrototype))
            return;

        // Arcane-Start
        if (_signs != null)
            _swk?.SetChoices(_signs, signPrototype.ID, Loc.GetString("barsign-ui-set-label"));
        // Arcane-End
        _menu?.UpdateState(signPrototype);
    }

}
