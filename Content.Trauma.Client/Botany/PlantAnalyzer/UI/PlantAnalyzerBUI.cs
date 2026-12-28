// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Botany.PlantAnalyzer;
// Arcane-Start
using Content.Arcane.Client.Botany;
using Content.Arcane.Shared.Botany;
using Content.Client._Arcane.SwkWebUI;
using Content.Trauma.Client._Arcane.Scanners;
// Arcane-End

namespace Content.Trauma.Client.Botany.PlantAnalyzer.UI;

public sealed partial class PlantAnalyzerBUI(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    [ViewVariables]
    private PlantAnalyzerWindow? _window;
    // Arcane-Start
    private PlantAnalyzerReportControl? _arcaneReport;
    private SwkPlantAnalyzerWindow? _web;
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkPlantAnalyzerWindow>(() => OpenLegacy(true));
            _web.SetMode += mode => SendPredictedMessage(new PlantAnalyzerSetMode(mode));
            _web.SelectGene += (index, bank) => SendPredictedMessage(new PlantAnalyzerSetGeneIndex(index, bank));
            _web.Delete += () => SendPredictedMessage(new PlantAnalyzerDeleteDatabankEntry());
            _web.Refresh(Owner, State as PlantAnalyzerReportState);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<PlantAnalyzerWindow>() : this.CreateWindow<PlantAnalyzerWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        // Arcane-Start
        _arcaneReport = new PlantAnalyzerReportControl();
        _window.AddScanSummary(_arcaneReport);
        if (State is PlantAnalyzerReportState report)
            _arcaneReport.UpdateState(report);
        // Arcane-End
        _window.OnSetMode += mode => SendPredictedMessage(new PlantAnalyzerSetMode(mode));
        _window.OnSelectGene += i => SendPredictedMessage(new PlantAnalyzerSetGeneIndex(i, false));
        _window.OnSelectEntry += i => SendPredictedMessage(new PlantAnalyzerSetGeneIndex(i, true));
        _window.OnDeleteEntry += () => SendPredictedMessage(new PlantAnalyzerDeleteDatabankEntry());
        _window.SetOwner(Owner);
        _window.OpenCenteredLeft();
    }

    // Arcane-Start: Directed tray observations supplement the native genetic component.
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is PlantAnalyzerReportState report)
        {
            _web?.Refresh(Owner, report);
            _arcaneReport?.UpdateState(report);
        }
    }
    // Arcane-End
}
