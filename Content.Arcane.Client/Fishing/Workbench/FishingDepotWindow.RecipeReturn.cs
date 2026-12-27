using System.Linq;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Client.Lathe.UI;
using Content.Shared.Lathe;
using Robust.Client.Timing;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Fishing.Workbench;

public sealed partial class FishingDepotWindow
{
    // Only the explicit OpenRecipes portal from this exact BUI can establish
    // a return. Native recipe windows still open, close and dispose normally.
    private readonly IClientGameTiming _recipeReturnTiming = IoCManager.Resolve<IClientGameTiming>();
    private readonly SharedUserInterfaceSystem _recipeReturnUi =
        IoCManager.Resolve<IEntityManager>().System<SharedUserInterfaceSystem>();
    private EntityUid? _recipeReturnBench;
    private uint _recipeReturnSequence;
    private LatheMenu? _recipeReturnWindow;
    private bool _recipeReturnConfirmed;
    private bool _recipeReturnUserClosed;
    private bool _recipeReturnWatchingInput;
    private GameTick? _recipeReturnClosedAt;
    private float _recipeReturnWait;

    internal void BeginRecipeReturn(EntityUid bench, uint sequence)
    {
        CancelRecipeReturn();
        if (!IsOpen || !_showRecipes || sequence == 0 || _snapshot is not { DraftId: 0 } snapshot ||
            snapshot.Status == FishingDepotResult.Unavailable)
            return;

        _recipeReturnBench = bench;
        _recipeReturnSequence = sequence;
        _recipeReturnWait = 8f;
        ObserveRecipeReturn(0);
    }

    internal void ConfirmRecipeReturn(uint sequence, bool success)
    {
        if (_recipeReturnBench == null || sequence != _recipeReturnSequence)
            return;
        if (!success)
        {
            CancelRecipeReturn();
            return;
        }

        _recipeReturnConfirmed = true;
        _recipeReturnWait = 8f;
    }

    internal void ConfirmRecipeClosed(uint sequence, GameTick tick)
    {
        if (_recipeReturnBench == null || sequence != _recipeReturnSequence || tick == GameTick.Zero)
            return;

        _recipeReturnClosedAt = tick;
    }

    private void ObserveRecipeReturn(float elapsed)
    {
        if (_recipeReturnBench is not { } bench)
            return;
        if (!IsOpen || !_showRecipes || _snapshot is not { DraftId: 0 } snapshot ||
            snapshot.Status == FishingDepotResult.Unavailable)
        {
            CancelRecipeReturn();
            return;
        }

        // A user close invokes BaseWindow.OnClose after removing the native
        // window. Server/forced disposal just removes it. Never treat forced
        // removal (power loss, range, shutdown) as an intentional return.
        if (_recipeReturnWindow is { } tracked)
        {
            if (!_recipeReturnUserClosed)
            {
                if (tracked.Disposed || !tracked.IsOpen)
                    CancelRecipeReturn();
                return;
            }

            // Prediction can replay the previous server state after native Close,
            // briefly reopening the same Lathe and grabbing keyboard focus. Wait
            // for the real server closure tick (like Paint's acknowledged strokes)
            // and actual disposal instead of grabbing focus during that replay.
            if ((_recipeReturnWait -= elapsed) <= 0f)
            {
                CancelRecipeReturn();
                return;
            }
            if (!_recipeReturnConfirmed || _recipeReturnClosedAt is not { } tick ||
                _recipeReturnTiming.LastRealTick < tick || !tracked.Disposed)
                return;

            // A new native open after the acknowledged closure is not ours to
            // close or steal focus from. The exact original view is already gone.
            if (_recipeReturnUi.TryGetOpenUi(bench, LatheUiKey.Key, out _) ||
                Parent?.Children.OfType<LatheMenu>().Any(candidate => candidate.IsOpen && candidate.Entity == bench) == true)
            {
                CancelRecipeReturn();
                return;
            }

            CompleteRecipeReturn();
            return;
        }

        // The native BUI may be opened before or after the acknowledged
        // operation. Observe its public Entity only during this bounded handoff.
        var window = Parent?.Children.OfType<LatheMenu>()
            .LastOrDefault(candidate => candidate.IsOpen && candidate.Entity == bench);
        if (window != null)
        {
            _recipeReturnWindow = window;
            window.OnClose += OnRecipeReturnClosed;
            return;
        }

        if ((_recipeReturnWait -= elapsed) <= 0f)
            CancelRecipeReturn();
    }

    private void OnRecipeReturnClosed()
    {
        // If another window already owns the user's input, closing this native
        // window cannot claim a later return. Otherwise wait for server authority.
        if (!IsOpen || !IsAtFront() || UserInterfaceManager.KeyboardFocused != null ||
            UserInterfaceManager.ControlFocused != null)
        {
            CancelRecipeReturn();
            return;
        }

        _recipeReturnUserClosed = true;
        _recipeReturnWait = 8f;
        if (!_recipeReturnWatchingInput)
        {
            // A fresh user-directed UI input while the acknowledgment is pending
            // cancels the handoff, even if it leaves no keyboard focus afterwards.
            UserInterfaceManager.OnKeyBindDown += OnRecipeReturnInput;
            _recipeReturnWatchingInput = true;
        }
    }

    private void OnRecipeReturnInput(Control source)
    {
        // The UI manager publishes the triggering key-down after dispatching it;
        // that very close button still belongs to the old, detached window.
        for (Control? current = source; current != null; current = current.Parent)
        {
            if (ReferenceEquals(current, _recipeReturnWindow))
                return;
        }
        CancelRecipeReturn();
    }

    private void CompleteRecipeReturn()
    {
        // Only restore the still-current, frontmost assembly after the real
        // server closure and client reconciliation. Never raise this window
        // over another active guide/chat/window, or steal later focus.
        var shouldReturn = !Disposed && IsOpen && VisibleInTree && IsAtFront() &&
                           _showRecipes && !_pending && _snapshot is { DraftId: 0 } snapshot &&
                           snapshot.Status != FishingDepotResult.Unavailable &&
                           !CatalogueHasPointerGesture() && CanFocus(_assemblyTab) &&
                           UserInterfaceManager.KeyboardFocused == null &&
                           UserInterfaceManager.ControlFocused == null &&
                           !UserInterfaceManager.ModalRoot.Children.Any(control => control.VisibleInTree);
        CancelRecipeReturn();
        if (shouldReturn)
            SwitchTab(false);
    }

    internal void CancelRecipeReturn()
    {
        if (_recipeReturnWindow is { } window)
            window.OnClose -= OnRecipeReturnClosed;
        if (_recipeReturnWatchingInput)
            UserInterfaceManager.OnKeyBindDown -= OnRecipeReturnInput;
        _recipeReturnWindow = null;
        _recipeReturnBench = null;
        _recipeReturnSequence = 0;
        _recipeReturnConfirmed = false;
        _recipeReturnUserClosed = false;
        _recipeReturnWatchingInput = false;
        _recipeReturnClosedAt = null;
        _recipeReturnWait = 0f;
    }
}
