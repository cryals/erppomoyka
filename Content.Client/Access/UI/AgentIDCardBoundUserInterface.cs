// <Trauma>
using Content.Trauma.Common.NanoChat;
// </Trauma>
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.StatusIcon;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Access.UI;

/// <summary>
/// Initializes a <see cref="AgentIDCardWindow"/> and updates it when new server messages are received.
/// </summary>
public sealed class AgentIDCardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private AgentIDCardWindow? _window;

    private SwkAgentCardWindow? _swk; // Arcane

    protected override void Open()
    {
        base.Open();

        if (!EntMan.TryGetComponent(Owner, out AgentIDCardComponent? agent))
            return;

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkAgentCardWindow>(() => OpenLegacy(agent, true));
            _swk.OnNameChanged += OnNameChanged;
            _swk.OnJobChanged += OnJobChanged;
            _swk.OnJobIconChanged += OnJobIconChanged;
            _swk.OnSetNumber += n => SendMessage(new AgentIDSetNumberMessage(n));
            _swk.SetOwner(Owner, agent.IconGroups);
            Update();
            return;
        }

        OpenLegacy(agent);
    }

    private void OpenLegacy(AgentIDCardComponent agent, bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<AgentIDCardWindow>() : this.CreateWindow<AgentIDCardWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        // <Trauma>
        _window.OnSetNumber += n => SendMessage(new AgentIDSetNumberMessage(n));
        _window.SetOwner(Owner);
        // </Trauma>
        _window.OnNameChanged += OnNameChanged;
        _window.OnJobChanged += OnJobChanged;
        _window.OnJobIconChanged += OnJobIconChanged;

        ProtoId<JobIconPrototype> currentIcon = default;
        if (EntMan.TryGetComponent<IdCardComponent>(Owner, out var card))
            currentIcon = card.JobIcon;

        _window.SetAllowedIcons(agent.IconGroups, currentIcon);
        Update();
    }

    public override void Update()
    {
        base.Update();

        // Arcane-Start
        if (_swk != null && EntMan.TryGetComponent<IdCardComponent>(Owner, out var current))
            _swk.Refresh(current);
        // Arcane-End
        if (_window == null)
            return;

        if (!EntMan.TryGetComponent<IdCardComponent>(Owner, out var card))
            return;

        _window.Update(card);
    }

    private void OnNameChanged(string newName)
    {
        SendPredictedMessage(new AgentIDCardNameChangedMessage(newName));
    }

    private void OnJobChanged(string newJob)
    {
        SendPredictedMessage(new AgentIDCardJobChangedMessage(newJob));
    }

    private void OnJobIconChanged(ProtoId<JobIconPrototype> newJobIconId)
    {
        SendPredictedMessage(new AgentIDCardJobIconChangedMessage(newJobIconId));
    }
}
