using Content.Arcane.Client.Recruitment.UI;
using Content.Arcane.Shared.Recruitment;
using Content.Client._Arcane.SwkWebUI;

namespace Content.Arcane.Client.Recruitment;

public sealed class RecruitmentMemberListBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private RecruitmentMemberListWindow? _window;
    private SwkRecruitmentMemberListWindow? _swk;
    private RecruitmentMemberListBuiState? _latest;

    public RecruitmentMemberListBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey) { }

    protected override void Open()
    {
        base.Open();

        if (SwkWebUiSupport.IsSwkEnabled())
        {
            _swk = this.OpenSwk<SwkRecruitmentMemberListWindow>(() => OpenLegacy(true));
            if (_latest != null)
                _swk.UpdateState(_latest);
            return;
        }

        OpenLegacy();
    }

    private void OpenLegacy(bool fallback = false)
    {
        _swk = null;
        _window = fallback
            ? this.CreateFallbackWindow<RecruitmentMemberListWindow>()
            : this.CreateWindow<RecruitmentMemberListWindow>();
        if (_latest != null)
            _window.UpdateState(_latest);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is RecruitmentMemberListBuiState buiState)
        {
            _latest = buiState;
            _swk?.UpdateState(buiState);
            _window?.UpdateState(buiState);
        }
    }
}
