// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Research.Components;
using Content.Trauma.Shared.Genetics.Console;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Trauma.Client._Arcane.Scanners;
// Arcane-End

namespace Content.Trauma.Client.Genetics.UI;

public sealed partial class GeneticsScannerBUI(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    private GeneticsScannerWindow? _window;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkGeneticsScannerWindow>(() => OpenLegacy(true));
            _web.Scan += () => SendPredictedMessage(new GeneticsConsoleScanMessage());
            _web.Print += index => SendPredictedMessage(new GeneticsPrintScanMessage(index));
            _web.SetOwner(Owner, State as GeneticsConsoleState);
            return;
        }

        OpenLegacy();
    }

    private SwkGeneticsScannerWindow? _web;

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<GeneticsScannerWindow>() : this.CreateWindow<GeneticsScannerWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.SetEntity(Owner);
        // Arcane-Start
        if (State is GeneticsConsoleState current)
            _window.UpdateState(current);
        // Arcane-End
        _window.OnScan += () => SendPredictedMessage(new GeneticsConsoleScanMessage());
        _window.OnPrint += i => SendPredictedMessage(new GeneticsPrintScanMessage(i));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        // Arcane-Start
        if (_web != null && state is GeneticsConsoleState current)
            _web.Refresh(current);
        // Arcane-End
        if (_window is not {} window || state is not GeneticsConsoleState cast)
            return;

        window.UpdateState(cast);
        if (!window.IsOpen)
            window.OpenCentered();
    }
}
