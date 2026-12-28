using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Implants.UI;

public sealed partial class DeimplantBoundUserInterface : BoundUserInterface
{
    [Dependency] private IPrototypeManager _proto = default!;

    [ViewVariables]
    private DeimplantChoiceWindow? _window;
    private SwkChoiceWindow? _swk; // Arcane

    public DeimplantBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkChoiceWindow>(() => OpenLegacy(true));
            _swk.Title = Loc.GetString("implanter-set-draw-window");
            _swk.OnChoice += implant => SendPredictedMessage(new DeimplantChangeVerbMessage(implant));
            Update();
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
            ? this.CreateFallbackWindow<DeimplantChoiceWindow>()
            : this.CreateWindow<DeimplantChoiceWindow>();
        // Arcane-Edit-End

        _window.OnImplantChange += implant => SendPredictedMessage(new DeimplantChangeVerbMessage(implant));
        // Arcane-Start
        if (fallback)
            Update();
        // Arcane-End
    }

    public override void Update()
    {
        if (!EntMan.TryGetComponent<ImplanterComponent>(Owner, out var implanterComp))
            return;

        // TODO: Don't use protoId for deimplanting
        // and especially not raw strings!
        Dictionary<string, string> implants = new();
        foreach (var implant in implanterComp.DeimplantWhitelist)
        {
            if (_proto.Resolve(implant, out var proto))
                implants.Add(proto.ID, proto.Name);
        }
        // Arcane-Start
        _swk?.SetChoices(implants, implanterComp.DeimplantChosen,
            Loc.GetString("implanter-set-draw-info"), Loc.GetString("implanter-set-draw-type"));
        // Arcane-End
        if (_window != null)
        {
            _window.UpdateImplantList(implants);
            _window.UpdateState(implanterComp.DeimplantChosen);
        }
    }
}
