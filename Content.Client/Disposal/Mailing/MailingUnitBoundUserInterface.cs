using Content.Client._Arcane.SwkWebUI; // Arcane
using Content.Client._Arcane.SwkWebUI.Windows; // Arcane
using Content.Client.Disposal.Unit;
using Content.Client.Power.EntitySystems;
using Content.Shared.Disposal.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using System.Linq;

namespace Content.Client.Disposal.Mailing;

public sealed class MailingUnitBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private MailingUnitWindow? _mailingUnitWindow;
    // Arcane-Start
    [ViewVariables]
    private SwkMailingUnitWindow? _swkWindow;
    // Arcane-End

    public MailingUnitBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    private void ButtonPressed(DisposalUnitUiButton button)
    {
        SendPredictedMessage(new DisposalUnitUiButtonPressedMessage(button));
    }

    private void TargetSelected(ItemList.ItemListSelectedEventArgs args)
    {
        var item = args.ItemList[args.ItemIndex];
        SendPredictedMessage(new TargetSelectedMessage(item.Text));
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swkWindow = this.CreateWindowCenteredRight<SwkMailingUnitWindow>();
            _swkWindow.OnFallbackToLegacy += SwitchToLegacy;
            _swkWindow.OnButtonPressed += ButtonPressed;
            _swkWindow.OnTargetSelected += target => SendPredictedMessage(new TargetSelectedMessage(target));

            if (EntMan.TryGetComponent(Owner, out MailingUnitComponent? swkComp))
                Refresh((Owner, swkComp));
            return;
        }
        // Arcane-End

        OpenLegacy(); // Arcane-Edit: extracted legacy window setup for SWK fallback
        if (EntMan.TryGetComponent(Owner, out MailingUnitComponent? component))
        {
            Refresh((Owner, component));
        }
    }

    // Arcane-Start
    private void OpenLegacy(bool isFallback = false)
    {
        _mailingUnitWindow = isFallback ? this.CreateFallbackWindow<MailingUnitWindow>() : this.CreateWindow<MailingUnitWindow>();
        _mailingUnitWindow.OpenCenteredRight();

        _mailingUnitWindow.Eject.OnPressed += _ => ButtonPressed(DisposalUnitUiButton.Eject);
        _mailingUnitWindow.Engage.OnPressed += _ => ButtonPressed(DisposalUnitUiButton.Engage);
        _mailingUnitWindow.Power.OnPressed += _ => ButtonPressed(DisposalUnitUiButton.Power);

        _mailingUnitWindow.TargetListContainer.OnItemSelected += TargetSelected;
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

        if (_mailingUnitWindow == null)
        {
            OpenLegacy(isFallback: true);
            if (EntMan.TryGetComponent(Owner, out MailingUnitComponent? comp))
                Refresh((Owner, comp));
        }
    }
    // Arcane-End

    public override void Update()
    {
        base.Update();

        if (EntMan.TryGetComponent(Owner, out MailingUnitComponent? component))
        {
            Refresh((Owner, component));
        }
    }

    public void Refresh(Entity<MailingUnitComponent> entity)
    {
        if (_mailingUnitWindow == null && _swkWindow == null) // Arcane-Edit
            return;

        var name = EntMan.GetComponent<MetaDataComponent>(entity.Owner).EntityName;

        var title = string.IsNullOrEmpty(entity.Comp.Tag)
            ? Loc.GetString("ui-mailing-unit-window-title", ("name", name))
            : Loc.GetString("ui-mailing-unit-window-title-tagged", ("tag", entity.Comp.Tag));

        // Arcane-Start
        if (_swkWindow != null)
        {
            if (!EntMan.TryGetComponent(entity.Owner, out DisposalUnitComponent? swkDisposals))
                return;

            var swkDisposalSys = EntMan.System<DisposalUnitSystem>();
            _swkWindow.UpdateMailing(
                title,
                entity.Comp.Tag ?? string.Empty,
                entity.Comp.Target ?? string.Empty,
                entity.Comp.TargetList,
                EntMan.System<PowerReceiverSystem>().IsPowered(Owner),
                swkDisposals.Engaged,
                swkDisposalSys.GetState((Owner, swkDisposals)),
                swkDisposalSys.EstimatedFullPressure((Owner, swkDisposals)),
                swkDisposals.PressurePerSecond);
            return;
        }
        // Arcane-End

        _mailingUnitWindow!.Title = title;
        _mailingUnitWindow.Target.Text = entity.Comp.Target;

        var entries = entity.Comp.TargetList.Select(target => new ItemList.Item(_mailingUnitWindow.TargetListContainer)
        {
            Text = target,
            Selected = target == entity.Comp.Target
        }).ToList();
        _mailingUnitWindow.TargetListContainer.SetItems(entries);

        if (!EntMan.TryGetComponent(entity.Owner, out DisposalUnitComponent? disposals))
            return;

        var disposalSystem = EntMan.System<DisposalUnitSystem>();
        var disposalState = disposalSystem.GetState((Owner, disposals));
        var fullPressure = disposalSystem.EstimatedFullPressure((Owner, disposals));
        var pressurePerSecond = disposals.PressurePerSecond;

        _mailingUnitWindow.UnitState.Text = Loc.GetString($"disposal-unit-state-{disposalState}");
        _mailingUnitWindow.FullPressure = fullPressure;
        _mailingUnitWindow.PressurePerSecond = pressurePerSecond;
        _mailingUnitWindow.PressureBar.UpdatePressure(fullPressure, pressurePerSecond);
        _mailingUnitWindow.Power.Pressed = EntMan.System<PowerReceiverSystem>().IsPowered(Owner);
        _mailingUnitWindow.Engage.Pressed = disposals.Engaged;
    }
}
