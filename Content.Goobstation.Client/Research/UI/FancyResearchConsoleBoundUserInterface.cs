// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common.Research;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using JetBrains.Annotations;
using Content.Client._Arcane.SwkWebUI; // Arcane

namespace Content.Goobstation.Client.Research.UI;

[UsedImplicitly]
public sealed class FancyResearchConsoleBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private FancyResearchConsoleMenu? _consoleMenu;  // Goobstation R&D Console rework - ResearchConsoleMenu -> FancyResearchConsoleMenu

    public FancyResearchConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _web = this.OpenSwk<SwkResearchConsoleWindow>(() => OpenLegacy(true));
            _web.ServerList += () => SendMessage(new ConsoleServerSelectionMessage());
            _web.Research += id => SendMessage(new ConsoleUnlockTechnologyMessage(id));
            if (State is ResearchConsoleBoundInterfaceState current)
                _web.Refresh(Owner, current);
            return;
        }

        OpenLegacy();
    }

    private SwkResearchConsoleWindow? _web;

    private void OpenLegacy(bool fallback = false)
    {
        _web = null;
        // Arcane-End
        var owner = Owner;

        // Arcane-Edit-Start
        _consoleMenu = fallback
            ? this.CreateFallbackWindow<FancyResearchConsoleMenu>()
            : this.CreateWindow<FancyResearchConsoleMenu>();
        // Arcane-Edit-End
        _consoleMenu.SetEntity(owner);
        _consoleMenu.OnClose += () => _consoleMenu = null;

        _consoleMenu.OnTechnologyCardPressed += id =>
        {
            SendMessage(new ConsoleUnlockTechnologyMessage(id));
        };

        _consoleMenu.OnServerButtonPressed += () =>
        {
            SendMessage(new ConsoleServerSelectionMessage());
        };

        // Arcane-Start
        if (State is ResearchConsoleBoundInterfaceState current)
        {
            _consoleMenu.UpdatePanels(current.Researches);
            _consoleMenu.UpdateInformationPanel(current);
        }
        // Arcane-End
    }

    public override void OnProtoReload(PrototypesReloadedEventArgs args)
    {
        base.OnProtoReload(args);

        if (!args.WasModified<TechnologyPrototype>())
            return;

        if (State is not ResearchConsoleBoundInterfaceState rState)
            return;

        _web?.Refresh(Owner, rState, true); // Arcane
        _consoleMenu?.UpdatePanels(rState.Researches);
        _consoleMenu?.UpdateInformationPanel(rState); // Arcane-Edit
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not ResearchConsoleBoundInterfaceState castState)
            return;

        _web?.Refresh(Owner, castState); // Arcane

        // Goobstation checks added
        // Thats for avoiding refresh spam when only points are updated
        if (_consoleMenu == null)
            return;
        if (!_consoleMenu.List.SequenceEqual(castState.Researches))
            _consoleMenu.UpdatePanels(castState.Researches);

        _consoleMenu.UpdateInformationPanel(castState); // Arcane-Edit
    }
}
