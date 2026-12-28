// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.TapeRecorder;
using Robust.Shared.Timing;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client.UserInterface.Controls;
using Content.Goobstation.Client._Arcane.SwkWebUI;
// Arcane-End

namespace Content.Goobstation.Client.TapeRecorder.UI;

public sealed class TapeRecorderBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private TapeRecorderWindow? _window;

    [ViewVariables]
    private TimeSpan _printCooldown;

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkTapeRecorderWindow>(() => OpenLegacy(true));
            _swk.SetGuidebookFromEntity(EntMan, Owner);
            _swk.ChangeMode += mode => SendMessage(new ChangeModeTapeRecorderMessage(mode));
            _swk.Print += PrintTranscript;
            if (_latest != null)
                _swk.UpdateTape(Owner, _latest);
            return;
        }

        OpenLegacy();
    }

    private SwkTapeRecorderWindow? _swk;
    private TapeRecorderState? _latest;
    private bool _printing;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<TapeRecorderWindow>() : this.CreateWindow<TapeRecorderWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.Owner = Owner;
        _window.SetGuidebookFromEntity(EntMan, Owner); // Arcane
        _window.OnModeChanged += mode => SendMessage(new ChangeModeTapeRecorderMessage(mode));
        _window.OnPrintTranscript += PrintTranscript;
        // Arcane-Start
        if (_latest != null)
            _window.UpdateState(_latest);
        if (_printing)
            _window.UpdatePrint(true);
        // Arcane-End
    }

    private void PrintTranscript()
    {
        SendMessage(new PrintTapeRecorderMessage());

        // Arcane-Start
        _printing = true;
        _swk?.UpdatePrint(true);
        // Arcane-End
        _window?.UpdatePrint(true);

        Timer.Spawn(_printCooldown, () =>
        {
            // Arcane-Start
            _printing = false;
            _swk?.UpdatePrint(false);
            // Arcane-End
            _window?.UpdatePrint(false);
        });
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not TapeRecorderState cast)
            return;

        _printCooldown = cast.PrintCooldown;
        // Arcane-Start
        _latest = cast;
        _swk?.UpdateTape(Owner, cast);
        // Arcane-End

        _window?.UpdateState(cast);
    }
}
