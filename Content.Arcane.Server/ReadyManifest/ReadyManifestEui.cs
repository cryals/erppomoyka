using Content.Arcane.Shared.ReadyManifest;
using Content.Server.EUI;
using Content.Shared.Eui;

namespace Content.Arcane.Server.ReadyManifest;

public sealed class ReadyManifestEui(ReadyManifestSystem system, RoundstartJobsSystem jobs) : BaseEui
{
    private ReadyManifestEuiState? _lastState;

    public void RefreshIfChanged()
    {
        if (_lastState == null || _lastState.JobCharacters != system.CurrentManifest
            || _lastState.OwnJob != jobs.OwnJob(Player.UserId) || _lastState.CanManage != jobs.CanManage(Player))
            StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        return _lastState = new ReadyManifestEuiState(system.CurrentManifest, jobs.OwnJob(Player.UserId), jobs.CanManage(Player));
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is OpenRoundstartJobsMessage)
            jobs.TryOpen(Player);
        else
            base.HandleMessage(msg);
    }

    public override void Closed()
    {
        base.Closed();

        system.OnEuiClosed(Player);
    }
}
