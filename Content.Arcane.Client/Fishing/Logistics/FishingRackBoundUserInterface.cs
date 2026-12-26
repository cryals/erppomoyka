using Content.Arcane.Shared.Fishing.Logistics;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Fishing.Logistics;

[UsedImplicitly]
public sealed class FishingRackBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private FishingRackWindow? _window;
    private ulong _binding;

    protected override void Open()
    {
        if (IsOpened)
            return;

        base.Open();
        _window = this.CreateWindow<FishingRackWindow>();
        // CreateWindow may restore saved geometry after Opened has constrained it.
        _window.FitWindow();
        _window.TakeRequested += OnTake;
        _window.DepositRequested += OnDeposit;
        SendMessage(new FishingRackRequestMessage());
    }

    private void OnTake(NetEntity item, ulong generation)
    {
        if (_binding != 0)
            SendMessage(new FishingRackTakeMessage(_binding, item, generation));
    }

    private void OnDeposit(NetEntity item)
    {
        if (_binding != 0)
            SendMessage(new FishingRackDepositMessage(_binding, item));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        switch (message)
        {
            case FishingRackSnapshotMessage snapshot when snapshot.Binding != 0 && snapshot.Binding >= _binding:
                // Native may keep this adapter across a close/reopen. New binding
                // retires prior view state; old delayed snapshot may never regress it.
                _binding = snapshot.Binding;
                _window?.SetSnapshot(snapshot);
                break;
            case FishingRackFeedbackMessage feedback when _binding != 0 && feedback.Binding == _binding:
                _window?.SetFeedback(feedback.Feedback);
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (_window is { } window)
        {
            window.TakeRequested -= OnTake;
            window.DepositRequested -= OnDeposit;
            _window = null;
        }

        base.Dispose(disposing);
    }
}
