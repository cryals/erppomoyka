// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Heretic.Ui;
using JetBrains.Annotations;
// Arcane-Start
using System.Linq;
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Trauma.Client.Heretic.UI;

[UsedImplicitly]
public sealed partial class GhoulRecallBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private GhoulRecallWindow? _window; // Arcane-Edit: eager > legacy only

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkChoiceWindow>(() => OpenLegacy(true));
            _swk.Title = Loc.GetString("heretic-flesh-grasp-recall-ghoul");
            _swk.OnChoice += value =>
            {
                if (_latest == null)
                    return;
                foreach (var ghoul in _latest.Ghouls)
                {
                    if (ghoul.Ent.Id.ToString() != value)
                        continue;
                    SendMessage(ghoul.Ent);
                    return;
                }
            };
            Refresh();
            return;
        }

        OpenLegacy();
    }

    private SwkChoiceWindow? _swk;
    private HereticGhoulRecallUiState? _latest;

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<GhoulRecallWindow>() : this.CreateWindow<GhoulRecallWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        // Arcane-Edit: OnClose is registered by the window factory.
        _window.OnItemSelected += SendMessage;
        Refresh(); // Arcane-Edit: OpenCentered > refresh cached ghouls
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not HereticGhoulRecallUiState recallState)
            return;

        // Arcane-Edit-Start
        _latest = recallState;
        Refresh();
    }

    private void Refresh()
    {
        if (_latest is not { } current)
            return;
        if (_swk != null)
        {
            _swk.SetEntries(current.Ghouls.OrderByDescending(ghoul => ghoul.Distance).Select(ghoul =>
            {
                var distance = ghoul.Distance is { } dist
                    ? MathF.Round(dist).ToString()
                    : Loc.GetString("heretic-flesh-grasp-recall-distance-far");
                var label = Loc.GetString("heretic-flesh-grasp-recall-distance", ("dist", distance));
                return new SwkChoiceWindow.Entry(ghoul.Ent.Id.ToString(), $"{ghoul.Name}   {label}");
            }), empty: Loc.GetString("heretic-flesh-grasp-recall-no-ghouls"));
            return;
        }

        _window?.Populate(current.Ghouls);
        // Arcane-Edit-End
    }

    private void SendMessage(NetEntity ghoul)
    {
        SendPredictedMessage(new HereticGhoulRecallMessage(ghoul));
    }
}
