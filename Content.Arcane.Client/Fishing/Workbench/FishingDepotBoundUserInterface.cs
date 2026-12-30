using Content.Arcane.Shared.Fishing;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.UserInterface.Controls;
using Content.Client.Lathe.UI;
using Content.Shared.Lathe;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Fishing.Workbench;

/// <summary>Owner-specific adapter for a single opening of the depot editor.</summary>
public sealed class FishingDepotBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private FishingDepotWindow? _menu;
    private FishingDepotSnapshot? _snapshot;
    private ulong _binding;
    private uint _sent;
    private uint _acknowledged;
    private FishingDepotCommand? _awaiting;
    private FishingDepotResult? _lastResult;
    private FishingDepotCommand? _completed;

    protected override void Open()
    {
        base.Open();
        _menu = this.CreateWindow<FishingDepotWindow>();
        _menu.SetGuidebookFromEntity(EntMan, Owner);
        // CreateWindow may restore saved coordinates after Opened has constrained the size.
        _menu.FitWindow();
        _menu.Command += Send;
        SendMessage(new FishingDepotCommandMessage(0, 0, FishingDepotCommand.Refresh));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is FishingAssemblyCatalogueClosedMessage catalogueClosed)
        {
            // May precede the first private view. The controller also requires the exact local grant,
            // intentional native close, and matching target view before it can restore focus.
            if (_menu != null && (_binding == 0 || catalogueClosed.Binding == _binding))
                _menu.UserInterfaceManager.GetUIController<FishingCatalogueEntranceFocusController>()
                    .ConfirmClosed(this, catalogueClosed.Binding, catalogueClosed.Token, catalogueClosed.Tick);
            return;
        }
        if (message is FishingDepotRecipeClosedMessage closed)
        {
            if (_menu != null && _binding != 0 && closed.Binding == _binding)
                _menu.ConfirmRecipeClosed(closed.Sequence, closed.Tick);
            return;
        }
        if (message is not FishingDepotViewMessage view || _menu == null || view.Binding == 0)
            return;
        // The server assigns a new monotonically increasing binding on every accepted
        // open. Native close/reopen can coalesce in one state update, leaving this same
        // client adapter alive. Retire its old command counters, not the new server view.
        if (view.Binding < _binding)
            return;
        if (view.Binding != _binding)
        {
            _menu.CancelRecipeReturn();
            _binding = view.Binding;
            _sent = 0;
            _acknowledged = 0;
            _awaiting = null;
            _lastResult = null;
            _completed = null;
            _snapshot = null;
        }
        if (view.Acknowledged < _acknowledged)
            return;

        // The Search field and sorted list belong to the observed catalogue, not this window
        // instance. A coalesced reopen has no previous snapshot, just like a fresh view.
        var resetCatalogue = _snapshot == null || _snapshot.Depot != view.Snapshot.Depot ||
            _snapshot.Status != view.Snapshot.Status || _snapshot.DraftId != view.Snapshot.DraftId ||
            _snapshot.SelectedRig != view.Snapshot.SelectedRig;
        _acknowledged = view.Acknowledged;
        _snapshot = view.Snapshot;
        // A periodic snapshot may carry the same acknowledgement as the command reply.
        // Consume a result exactly once, matched to the outstanding sequence.
        var refreshSettled = _awaiting == FishingDepotCommand.Refresh && _acknowledged == _sent &&
            view.OperationResult == null;
        var completed = view.OperationResult != null && _acknowledged == _sent && _awaiting != null;
        if (refreshSettled)
            _awaiting = null;
        if (completed)
        {
            _lastResult = view.OperationResult;
            _completed = _awaiting;
            _awaiting = null;
            if (_lastResult == FishingDepotResult.Success &&
                _completed is FishingDepotCommand.Commit or FishingDepotCommand.Collect)
                _menu.UserInterfaceManager.ClickSound();
        }
        else if (resetCatalogue)
        {
            // A periodic snapshot can invalidate a previously successful draft or old error.
            // Keep a newly acknowledged operation's result, but never revive an old receipt
            // when the same rack reconnects or a different catalogue becomes available.
            _lastResult = null;
            _completed = null;
        }
        _menu.UpdateState(_snapshot, _awaiting != null, _lastResult, _completed, completed, resetCatalogue);
        _menu.UserInterfaceManager.GetUIController<FishingCatalogueEntranceFocusController>()
            .ObserveTarget(this, _binding, _menu.RestoreCatalogueEntranceFocus);
        if (completed && _completed == FishingDepotCommand.OpenRecipes)
            _menu.ConfirmRecipeReturn(_acknowledged, _lastResult == FishingDepotResult.Success);
    }

    private void Send(FishingDepotCommand kind, NetEntity? item, FishingRigSlot? slot)
    {
        if (_menu == null || _binding == 0 || _snapshot is not { } state || _awaiting != null)
            return;

        if (kind == FishingDepotCommand.Begin && item == null ||
            kind == FishingDepotCommand.Stage && slot == null ||
            kind == FishingDepotCommand.Collect && (item == null || item != state.ReadyOutput || state.ReadyTicket == 0))
            return;

        var send = Math.Max(_acknowledged, _sent) + 1;
        var command = kind switch
        {
            FishingDepotCommand.Begin => new FishingDepotCommandMessage(_binding, send, kind, item,
                inventoryGeneration: state.InventoryGeneration),
            FishingDepotCommand.Stage => new FishingDepotCommandMessage(_binding, send, kind, item, slot,
                draftId: state.DraftId, revision: state.Revision),
            FishingDepotCommand.Cancel or FishingDepotCommand.Commit =>
                new FishingDepotCommandMessage(_binding, send, kind, draftId: state.DraftId, revision: state.Revision),
            FishingDepotCommand.Collect => new FishingDepotCommandMessage(_binding, send, kind, item, readyTicket: state.ReadyTicket),
            _ => new FishingDepotCommandMessage(_binding, send, kind),
        };
        _sent = send;
        _awaiting = kind;
        if (kind == FishingDepotCommand.OpenRecipes)
            _menu.BeginRecipeReturn(Owner, send);
        _menu.UpdateState(state, true, null, null);
        SendMessage(command);
    }
}
