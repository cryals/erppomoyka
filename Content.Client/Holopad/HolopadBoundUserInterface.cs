using Content.Shared.Holopad;
using Content.Shared.Silicons.StationAi;
using Robust.Client.UserInterface;
using Robust.Shared.Player;
using System.Numerics;
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

namespace Content.Client.Holopad;

public sealed partial class HolopadBoundUserInterface : BoundUserInterface
{
    [Dependency] private ISharedPlayerManager _playerManager = default!;

    [ViewVariables]
    private HolopadWindow? _window;

    public HolopadBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    // Arcane-Start
    private SwkHolopadWindow? _swk;
    private Dictionary<NetEntity, string> _contacts = [];
    // Arcane-End

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (UiKey is HolopadUiKey key && SwkWebUiSupport.IsSwkEnabled())
        {
            if (key == HolopadUiKey.InteractionWindow && EntMan.HasComponent<StationAiHeldComponent>(_playerManager.LocalEntity))
                key = HolopadUiKey.InteractionWindowForAi;

            _swk = this.OpenSwk<SwkHolopadWindow>(() => OpenLegacy(true));
            _swk.Call += SendHolopadStartNewCallMessage;
            _swk.Answer += SendHolopadAnswerCallMessage;
            _swk.EndCall += SendHolopadEndCallMessage;
            _swk.Broadcast += SendHolopadStartBroadcastMessage;
            _swk.Project += SendHolopadActivateProjectorMessage;
            _swk.RequestAi += SendHolopadRequestStationAiMessage;
            _swk.Initialize(Owner, key, _contacts);
            _swk.OpenCenteredAt(key == HolopadUiKey.AiRequestWindow ? Vector2.One : new Vector2(0.3333f, 0.5f));
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        // Arcane-End
        _window = fallback ? this.CreateFallbackWindow<HolopadWindow>() : this.CreateWindow<HolopadWindow>(); // Arcane-Edit: CreateWindow > fallback-aware creation
        _window.Title = Loc.GetString("holopad-window-title", ("title", EntMan.GetComponent<MetaDataComponent>(Owner).EntityName));

        if (this.UiKey is not HolopadUiKey)
        {
            Close();
            return;
        }

        var uiKey = (HolopadUiKey)this.UiKey;

        // AIs will see a different holopad interface to crew when interacting with them in the world
        if (uiKey == HolopadUiKey.InteractionWindow && EntMan.HasComponent<StationAiHeldComponent>(_playerManager.LocalEntity))
            uiKey = HolopadUiKey.InteractionWindowForAi;

        _window.SetState(Owner, uiKey);
        _window.UpdateState(_contacts); // Arcane-Edit: empty list > cached contacts

        // Set message actions
        _window.SendHolopadStartNewCallMessageAction += SendHolopadStartNewCallMessage;
        _window.SendHolopadAnswerCallMessageAction += SendHolopadAnswerCallMessage;
        _window.SendHolopadEndCallMessageAction += SendHolopadEndCallMessage;
        _window.SendHolopadStartBroadcastMessageAction += SendHolopadStartBroadcastMessage;
        _window.SendHolopadActivateProjectorMessageAction += SendHolopadActivateProjectorMessage;
        _window.SendHolopadRequestStationAiMessageAction += SendHolopadRequestStationAiMessage;

        // If this call is addressed to an AI, open the window in the bottom right hand corner of the screen
        if (uiKey == HolopadUiKey.AiRequestWindow)
            _window.OpenCenteredAt(new Vector2(1f, 1f));

        // Otherwise offset to the left so the holopad can still be seen
        else
            _window.OpenCenteredAt(new Vector2(0.3333f, 0.50f));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        var castState = (HolopadBoundInterfaceState)state;
        EntMan.TryGetComponent<TransformComponent>(Owner, out var xform);

        // Arcane-Start
        _contacts = castState.Holopads;
        _swk?.SetContacts(_contacts);
        // Arcane-End
        _window?.UpdateState(castState.Holopads);
    }

    public void SendHolopadStartNewCallMessage(NetEntity receiver)
    {
        SendMessage(new HolopadStartNewCallMessage(receiver));
    }

    public void SendHolopadAnswerCallMessage()
    {
        SendMessage(new HolopadAnswerCallMessage());
    }

    public void SendHolopadEndCallMessage()
    {
        SendMessage(new HolopadEndCallMessage());
    }

    public void SendHolopadStartBroadcastMessage()
    {
        SendMessage(new HolopadStartBroadcastMessage());
    }

    public void SendHolopadActivateProjectorMessage()
    {
        SendMessage(new HolopadActivateProjectorMessage());
    }

    public void SendHolopadRequestStationAiMessage()
    {
        SendMessage(new HolopadStationAiRequestMessage());
    }
}
