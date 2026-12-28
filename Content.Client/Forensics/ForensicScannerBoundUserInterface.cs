using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Forensics;

public sealed partial class ForensicScannerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private ForensicScannerMenu? _window;

    protected override void Open()
    {
        base.Open();
        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkForensicScannerWindow>(() => OpenLegacy(true));
            _web.Print += Print;
            _web.Clear += Clear;
            Update();
            return;
        }

        OpenLegacy();
    }

    private SwkForensicScannerWindow? _web;

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<ForensicScannerMenu>() : this.CreateWindow<ForensicScannerMenu>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.Print.OnPressed += _ => Print();
        _window.Clear.OnPressed += _ => Clear();

        Update();
    }

    private void Print()
    {
        SendPredictedMessage(new ForensicScannerPrintMessage());
    }

    private void Clear()
    {
        SendPredictedMessage(new ForensicScannerClearMessage());
    }

    public override void Update()
    {
        base.Update();

        if (_window == null && _web == null) // Arcane-Edit: native > both modes
            return;

        if (!EntMan.TryGetComponent(Owner, out ForensicScannerComponent? scanner))
            return;

        _web?.Refresh(scanner); // Arcane
        _window?.Update(scanner); // Arcane-Edit: Update > null-safe Update
    }
}
