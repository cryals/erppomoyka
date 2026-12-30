using System.Linq;
using Content.Shared.Lathe;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.Timing;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client.Lathe.UI;

/// <summary>One bounded local focus handoff from the exact authorised native fishing catalogue.</summary>
public sealed class FishingCatalogueEntranceFocusController : UIController
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IClientGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    private Entrance? _entrance;

    public override void Initialize()
    {
        // Controller lifetime is the UI manager's lifetime. These observers never handle input.
        UIManager.OnKeyBindDown += OnInput;
        _input.KeyBindStateChanged += OnWorldInput;
    }

    internal void Begin(LatheBoundUserInterface source, LatheMenu window, Control trigger, bool keyboard, long token)
    {
        _entrance = _player.LocalEntity is { } actor && token != 0
            ? new Entrance(source, window, trigger, keyboard, actor, token)
            : null;
    }

    internal void Accept(LatheBoundUserInterface source, LatheMenu window, long token, ulong binding)
    {
        if (_entrance is not { } entry || !Matches(entry, source, window) || token != entry.Token)
            return;
        if (_player.LocalEntity != entry.Actor || binding == 0 ||
            entry.TargetBinding != 0 && entry.TargetBinding != binding)
        {
            _entrance = null;
            return;
        }
        entry.Binding = binding;
    }

    internal void ObserveIntentionalClose(LatheBoundUserInterface source, LatheMenu window)
    {
        if (_entrance is not { } entry || !Matches(entry, source, window))
            return;
        // Forced disposal does not invoke the native window's intentional OnClose.
        if (entry.Binding == 0 || window.IsOpen)
        {
            _entrance = null;
            return;
        }
        entry.IntentionalClose = true;
    }

    /// <summary>A private view may arrive before the grant, but its binding alone never authorises focus.</summary>
    public void ObserveTarget(BoundUserInterface target, ulong binding, Action restore)
    {
        if (_entrance is not { } entry || entry.Source.Owner != target.Owner || _player.LocalEntity != entry.Actor)
            return;
        if (binding == 0 || !target.IsOpened || entry.Binding != 0 && binding != entry.Binding ||
            entry.Target != null && (!ReferenceEquals(entry.Target, target) || binding != entry.TargetBinding))
        {
            _entrance = null;
            return;
        }
        entry.Target = target;
        entry.TargetBinding = binding;
        entry.Restore = restore;
    }

    /// <summary>Server closure must echo both this exact fresh binding and the original local token.</summary>
    public void ConfirmClosed(BoundUserInterface target, ulong binding, long token, GameTick tick)
    {
        if (_entrance is not { } entry || entry.Source.Owner != target.Owner || _player.LocalEntity != entry.Actor ||
            entry.Binding == 0 || binding != entry.Binding || token != entry.Token || tick == GameTick.Zero ||
            entry.ClosedAt != null || !target.IsOpened)
            return;
        if (entry.Target != null && !ReferenceEquals(entry.Target, target))
        {
            _entrance = null;
            return;
        }
        entry.Target = target;
        entry.TargetBinding = binding;
        entry.ClosedAt = tick;
    }

    private static bool Matches(Entrance entry, LatheBoundUserInterface source, LatheMenu window)
        => ReferenceEquals(entry.Source, source) && ReferenceEquals(entry.Window, window);

    private void OnInput(Control source)
    {
        if (_entrance is not { } entry)
            return;
        // Key-down is published after dispatch. Ignore only the action's exact triggering key-down,
        // not everything from the old catalogue. Mouse buttons use the native release callback.
        if (entry.IgnoreTrigger && ReferenceEquals(source, entry.Trigger))
        {
            entry.IgnoreTrigger = false;
            return;
        }
        _entrance = null;
    }

    private void OnWorldInput(ViewportBoundKeyEventArgs args)
    {
        if (args.KeyEventArgs.State == BoundKeyState.Down)
            _entrance = null;
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (_entrance is not { } entry)
            return;
        if ((entry.Wait -= args.DeltaSeconds) <= 0f || _player.LocalEntity != entry.Actor ||
            !entry.IntentionalClose && (entry.Window.Disposed || !entry.Window.IsOpen || !entry.Source.IsOpened))
        {
            _entrance = null;
            return;
        }
        var ui = EntityManager.System<SharedUserInterfaceSystem>();
        if (entry.Target is { } target && (!target.IsOpened ||
            !ui.TryGetOpenUi(target.Owner, target.UiKey, out var current) || !ReferenceEquals(current, target)))
        {
            _entrance = null;
            return;
        }
        // Prediction can replay the previous server state. Wait for the real closure tick and
        // disposal of the exact old window rather than reclaiming focus during that replay.
        if (!entry.IntentionalClose || entry.ClosedAt is not { } tick || _timing.LastRealTick < tick ||
            !entry.Window.Disposed || entry.Restore == null || entry.Target == null)
            return;

        // A later native opening cannot be this request's closing catalogue.
        _entrance = null;
        if (ui.TryGetOpenUi(entry.Source.Owner, LatheUiKey.Key, out _) ||
            UIManager.WindowRoot.Children.OfType<LatheMenu>().Any(window => window.IsOpen && window.Entity == entry.Source.Owner))
            return;
        entry.Restore();
    }

    private sealed class Entrance(LatheBoundUserInterface source, LatheMenu window, Control trigger, bool keyboard,
        EntityUid actor, long token)
    {
        public readonly LatheBoundUserInterface Source = source;
        public readonly LatheMenu Window = window;
        public readonly Control Trigger = trigger;
        public readonly EntityUid Actor = actor;
        public readonly long Token = token;
        public bool IgnoreTrigger = keyboard;
        public float Wait = 8f;
        public ulong Binding;
        public bool IntentionalClose;
        public GameTick? ClosedAt;
        public BoundUserInterface? Target;
        public ulong TargetBinding;
        public Action? Restore;
    }
}
