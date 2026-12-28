// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Wizard.Teleport;
using JetBrains.Annotations;
// Arcane-Start
using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Trauma.Client.Wizard.Teleport;

[UsedImplicitly]
public sealed partial class WizardTeleportBoundUserInterface : BoundUserInterface
{
    private WizardTeleportTargetWindow? _menu;

    public WizardTeleportBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkChoiceWindow>(() => OpenLegacy(true));
            _swk.Title = Loc.GetString("wizard-teleport-target-window-title");
            _swk.OnChoice += value =>
            {
                if (_latest?.Warps.FirstOrDefault(warp => warp.Entity.Id.ToString() == value) is { } warp &&
                    warp.Entity.Id.ToString() == value)
                {
                    SendWizardTeleportSystemMessage(warp.Entity, warp.DisplayName);
                    Close();
                }
            };
            Refresh();
            return;
        }

        OpenLegacy();
    }

    private SwkChoiceWindow? _swk;
    private WizardTeleportState? _latest;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _menu = fallback ? this.CreateFallbackWindow<WizardTeleportTargetWindow>() : this.CreateWindow<WizardTeleportTargetWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _menu.OpenCentered();
        _menu.WarpClicked += SendWizardTeleportSystemMessage;
        Refresh(); // Arcane-Edit: Populate > refresh cached warps
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not WizardTeleportState teleportState)
            return;

        // Arcane-Edit-Start
        _latest = teleportState;
        Refresh();
    }

    private void Refresh()
    {
        if (_latest is not { } current)
            return;
        if (_swk != null)
        {
            _swk.SetEntries(current.Warps.OrderBy(warp => warp.DisplayName, StringComparer.Ordinal)
                .Select(warp => new SwkChoiceWindow.Entry(warp.Entity.Id.ToString(), warp.DisplayName)));
            return;
        }

        _menu?.UpdateWarps(current.Warps);
        _menu?.Populate();
        // Arcane-Edit-End
    }

    public void SendWizardTeleportSystemMessage(NetEntity warpUid, string name)
    {
        SendMessage(new WizardTeleportLocationSelectedMessage(warpUid));
    }
}
