using Content.Arcane.Client.Recruitment.UI;
using Content.Arcane.Shared.Recruitment;
using Content.Arcane.Shared.Recruitment.Events;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Recruitment;

public sealed class RecruitmentConfirmationSystem : EntitySystem
{
    private RecruitmentConfirmationWindow? _window;
    private SwkRecruitmentConfirmationWindow? _swk;
    private EntityUid? _scanner;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<RecruitmentOpenConfirmationEvent>(OnOpenConfirmation);
        SubscribeNetworkEvent<RecruitmentCloseConfirmationEvent>(OnCloseConfirmation);
    }

    public override void Shutdown()
    {
        CloseWindow();
        base.Shutdown();
    }

    private void OnOpenConfirmation(RecruitmentOpenConfirmationEvent ev, EntitySessionEventArgs args)
    {
        if (!TryGetEntity(ev.Scanner, out var scanner))
            return;

        CloseWindow();

        _scanner = scanner.Value;
        var state = new RecruitmentConfirmationBuiState
        {
            OrganizationName = ev.OrganizationName,
            ImplantName = ev.ImplantName,
        };

        if (!SwkWebUiSupport.IsSwkEnabled())
        {
            OpenLegacy(state);
            return;
        }

        var window = new SwkRecruitmentConfirmationWindow();
        _swk = window;
        window.OnResponse += SendResponse;
        window.OnClose += OnWindowClosed;
        window.OnFallbackToLegacy += () =>
        {
            if (_swk != window)
                return;

            CloseSwk();
            OpenLegacy(state);
        };
        window.OpenCentered();
        window.UpdateState(state);
    }

    private void OpenLegacy(RecruitmentConfirmationBuiState state)
    {
        _window = new RecruitmentConfirmationWindow();
        _window.UpdateState(state);
        _window.OnAcceptPressed += OnAcceptPressed;
        _window.OnDeclinePressed += OnDeclinePressed;
        _window.OnClose += OnWindowClosed;
        _window.OpenCentered();
    }

    private void OnCloseConfirmation(RecruitmentCloseConfirmationEvent ev, EntitySessionEventArgs args)
    {
        if (_scanner != null && GetNetEntity(_scanner.Value) == ev.Scanner)
            CloseWindow();
    }

    private void OnAcceptPressed()
    {
        SendResponse(true);
    }

    private void OnDeclinePressed()
    {
        SendResponse(false);
    }

    private void SendResponse(bool accepted)
    {
        if (_scanner == null)
            return;

        RaiseNetworkEvent(new RecruitmentRespondConfirmationEvent
        {
            Scanner = GetNetEntity(_scanner.Value),
            Accepted = accepted,
        });

        CloseWindow();
    }

    private void OnWindowClosed()
    {
        CloseWindow();
    }

    private void CloseSwk()
    {
        if (_swk == null)
            return;

        _swk.OnResponse -= SendResponse;
        _swk.OnClose -= OnWindowClosed;
        _swk.Close();
        _swk = null;
    }

    private void CloseWindow()
    {
        CloseSwk();
        _scanner = null;
        if (_window == null)
            return;

        _window.OnAcceptPressed -= OnAcceptPressed;
        _window.OnDeclinePressed -= OnDeclinePressed;
        _window.OnClose -= OnWindowClosed;
        _window.Dispose();
        _window = null;
    }
}
