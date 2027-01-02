using Content.Arcane.Shared.Fishing.Logistics;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Shared.Lathe;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Fishing.Logistics;

/// <summary>Authorises one viewer per local BUI binding and sends private physical-depot snapshots.</summary>
public sealed partial class FishingDepotUiSystem : EntitySystem
{
    // Match the refresh cadence of the existing local Workbench rod editor.
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(250);
    private static readonly FishingDepotUiKey Key = FishingDepotUiKey.Workbench;
    private readonly Dictionary<EntityUid, View> _viewers = [];
    private readonly HashSet<(EntityUid Bench, EntityUid Actor)> _opening = [];
    // Only during synchronous OpenFor. A close/reopen in an access callback invalidates this exact entry.
    private readonly Dictionary<(EntityUid Bench, EntityUid Actor), object> _catalogueEntrances = [];
    // The existing world verb may replace an editor. The catalogue's initial opening may not.
    private readonly Dictionary<(EntityUid Bench, EntityUid Actor), object> _catalogueFirstOpenings = [];
    private ulong _nextBinding;
    private TimeSpan _nextRefresh;

    [Dependency] private FishingDepotSystem _depot = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ActivatableUISystem _activatable = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<FishingDepotBenchComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<FishingDepotBenchComponent, BoundUserInterfaceMessageAttempt>(OnUiAttempt);
        SubscribeLocalEvent<FishingDepotBenchComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<FishingDepotBenchComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<FishingDepotBenchComponent, FishingDepotCommandMessage>(OnCommand);
        SubscribeLocalEvent<FishingDepotBenchComponent, FishingAssemblyRequestMessage>(OnCatalogueAssembly);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnDetached);
    }

    private void OnCatalogueAssembly(Entity<FishingDepotBenchComponent> bench, ref FishingAssemblyRequestMessage message)
    {
        var actor = message.Actor;
        var entity = bench.Owner;
        if (!Equals(message.UiKey, LatheUiKey.Key) || message.Token == 0 ||
            !HasComp<FishingWorkbenchComponent>(entity) || MetaData(entity).EntityPrototype?.ID != "ArcaneFishingWorkbench" ||
            !TryComp<ActivatableUIComponent>(entity, out var aui) || !Equals(aui.Key, LatheUiKey.Key) ||
            !_ui.IsUiOpen(entity, LatheUiKey.Key, actor))
            return;

        var route = (entity, actor);
        var request = new object();
        if (!_catalogueEntrances.TryAdd(route, request))
            return;
        try
        {
            if (_depot.GetUiActor(actor, entity) is not { } session || !IsCatalogueCurrent(route, request) ||
                _depot.HasActiveDraft(actor))
                return;

            _viewers.TryGetValue(actor, out var existing);
            uint portalSequence = 0;
            if (existing != null)
            {
                // A catalogue request is not permission to retire an editor at any other bench,
                // or to change focus from a same-bench editor outside an accepted Recipes portal.
                if (existing.Bench != entity || existing.RecipePortalSequence == 0 ||
                    !ReferenceEquals(existing.Session, session))
                    return;
                portalSequence = existing.RecipePortalSequence;
            }
            else if (!OpenFor(entity, actor, request))
            {
                // The authorised fresh-only variant rechecks after access callbacks.
                return;
            }

            if (!_viewers.TryGetValue(actor, out var view) || view.Bench != entity ||
                (existing != null && !ReferenceEquals(existing, view)) ||
                !ReferenceEquals(view.Session, session) || !IsCurrentAndValid(actor, view) ||
                !IsCatalogueCurrent(route, request) || _depot.HasActiveDraft(actor) ||
                view.RecipePortalSequence != portalSequence)
                return;

            // The token is only a close/focus correlation for this fresh owner binding.
            // Existing Recipes portals must retain their original return protocol.
            if (existing == null)
                view.FreshCatalogueToken = message.Token;
            _ui.ServerSendUiMessage(entity, LatheUiKey.Key,
                new FishingAssemblyGrantedMessage(message.Token, existing == null ? view.Binding : 0), actor);
        }
        finally
        {
            if (_catalogueEntrances.TryGetValue(route, out var current) && ReferenceEquals(current, request))
                _catalogueEntrances.Remove(route);
        }
    }

    private bool IsCatalogueCurrent((EntityUid Bench, EntityUid Actor) route, object request)
        => _catalogueEntrances.TryGetValue(route, out var entry) && ReferenceEquals(entry, request) &&
           _ui.IsUiOpen(route.Bench, LatheUiKey.Key, route.Actor);

    private bool CanOpenCatalogueFresh((EntityUid Bench, EntityUid Actor) route, object request)
        => IsCatalogueCurrent(route, request) && !_viewers.ContainsKey(route.Actor) &&
           !_depot.HasActiveDraft(route.Actor);

    private void OnGetVerbs(Entity<FishingDepotBenchComponent> bench, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var actor = args.User;
        if (!args.CanAccess || !args.CanInteract || !_ui.HasUi(bench.Owner, Key) ||
            _depot.GetUiActor(actor, bench.Owner) == null)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("fishing-depot-assembly-verb"),
            Act = () => OpenFor(bench.Owner, actor),
        });
    }

    /// <summary>Trusted world verb or a separately authorised Workbench tab switch can enter here.</summary>
    public bool OpenFor(EntityUid bench, EntityUid actor) => OpenFor(bench, actor, null);

    // Non-null is a specific live catalogue opening, never the ordinary replacement verb.
    private bool OpenFor(EntityUid bench, EntityUid actor, object? catalogueRequest)
    {
        if (!_ui.HasUi(bench, Key) || _depot.GetUiActor(actor, bench) == null)
            return false;

        var opening = (bench, actor);
        if (catalogueRequest != null && (!CanOpenCatalogueFresh(opening, catalogueRequest) ||
                                        _ui.IsUiOpen(bench, Key, actor)))
            return false;

        if (_viewers.TryGetValue(actor, out var current))
        {
            if (current.Bench == bench && IsValid(actor, current))
                return true;

            Retire(actor, current, closeUi: true);
        }

        // Do not reuse a native open that did not come from this authorised doorway.
        if (_ui.IsUiOpen(bench, Key, actor))
            _ui.CloseUi(bench, Key, actor);

        if (!_opening.Add(opening))
            return false;
        if (catalogueRequest != null)
            _catalogueFirstOpenings.Add(opening, catalogueRequest);

        try
        {
            return _ui.TryOpenUi(bench, Key, actor) && _viewers.TryGetValue(actor, out var view) &&
                   view.Bench == bench && IsValid(actor, view);
        }
        finally
        {
            _catalogueFirstOpenings.Remove(opening);
            _opening.Remove(opening);
        }
    }

    private void OnUiAttempt(Entity<FishingDepotBenchComponent> bench, ref BoundUserInterfaceMessageAttempt args)
    {
        if (!Equals(args.UiKey, Key))
            return;

        // Native clients opening a named local UI key are not equivalent to the world
        // verb. Commands also require our binding, regardless of UI auto-validation settings.
        if (args.Message is OpenBoundInterfaceMessage &&
            !_opening.Contains((bench.Owner, args.Actor)))
        {
            args.Cancel();
        }
    }

    private void OnOpened(Entity<FishingDepotBenchComponent> bench, ref BoundUIOpenedEvent args)
    {
        if (Equals(args.UiKey, LatheUiKey.Key))
        {
            _catalogueEntrances.Remove((bench.Owner, args.Actor));
            // A new native catalogue opening is not the previous grant's closing view.
            if (_viewers.TryGetValue(args.Actor, out var viewer) && viewer.Bench == bench.Owner)
                viewer.FreshCatalogueToken = 0;
        }
        if (!Equals(args.UiKey, Key))
            return;

        var opening = (bench.Owner, args.Actor);
        if (!_opening.Contains(opening) ||
            _depot.GetUiActor(args.Actor, bench.Owner) is not { } session ||
            (_catalogueFirstOpenings.TryGetValue(opening, out var catalogueRequest) &&
             !CanOpenCatalogueFresh(opening, catalogueRequest)))
        {
            _ui.CloseUi(bench.Owner, Key, args.Actor);
            return;
        }

        _viewers[args.Actor] = new View(bench.Owner, session, ++_nextBinding);
    }

    private void OnClosed(Entity<FishingDepotBenchComponent> bench, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, LatheUiKey.Key))
            _catalogueEntrances.Remove((bench.Owner, args.Actor));
        if (!_viewers.TryGetValue(args.Actor, out var view) || view.Bench != bench.Owner)
            return;

        if (Equals(args.UiKey, Key))
        {
            Retire(args.Actor, view, closeUi: false);
            return;
        }

        if (!Equals(args.UiKey, LatheUiKey.Key))
            return;

        var freshToken = view.FreshCatalogueToken;
        view.FreshCatalogueToken = 0;
        if (freshToken != 0 && view.RecipePortalSequence == 0 && IsCurrentAndValid(args.Actor, view) &&
            !_ui.IsUiOpen(bench.Owner, LatheUiKey.Key, args.Actor) && !_depot.HasActiveDraft(args.Actor))
        {
            _ui.ServerSendUiMessage(view.Bench, Key,
                new FishingAssemblyCatalogueClosedMessage(view.Binding, freshToken, _timing.CurTick), args.Actor);
        }
        if (view.RecipePortalSequence == 0)
            return;

        // The normal server close path has already removed this actor from the
        // native Lathe UI. Publish only one acknowledgment for our accepted portal.
        var sequence = view.RecipePortalSequence;
        view.RecipePortalSequence = 0;
        if (IsCurrentAndValid(args.Actor, view) && !_ui.IsUiOpen(bench.Owner, LatheUiKey.Key, args.Actor))
        {
            _ui.ServerSendUiMessage(view.Bench, Key,
                new FishingDepotRecipeClosedMessage(view.Binding, sequence, _timing.CurTick), args.Actor);
        }
    }

    private void OnDetached(PlayerDetachedEvent args)
    {
        if (_viewers.TryGetValue(args.Entity, out var view) && ReferenceEquals(view.Session, args.Player))
            Retire(args.Entity, view, closeUi: true);
    }

    private void OnCommand(Entity<FishingDepotBenchComponent> bench, ref FishingDepotCommandMessage message)
    {
        var actor = message.Actor;
        if (!Equals(message.UiKey, Key) || !_viewers.TryGetValue(actor, out var view) || view.Bench != bench.Owner)
            return;

        if (!IsCurrentAndValid(actor, view))
        {
            Retire(actor, view, closeUi: true);
            return;
        }

        // The real client can request initial state before its first server unicast
        // arrives. No mutation is accepted without the exact live binding and sequence.
        if (message.Kind == FishingDepotCommand.Refresh && message.Binding == 0 && message.Sequence == 0)
        {
            var now = _timing.CurTime;
            if (now >= view.NextBootstrap)
            {
                view.NextBootstrap = now + RefreshInterval;
                Publish(actor, view, null, force: true);
            }
            return;
        }

        if (message.Binding != view.Binding || message.Sequence == 0 || message.Sequence <= view.LastSequence)
            return;

        view.LastSequence = message.Sequence;
        var result = Apply(actor, view, message);

        // Physical relocation can raise callbacks (including close, invalidating the UI).
        if (IsCurrentAndValid(actor, view))
        {
            if (message.Kind == FishingDepotCommand.OpenRecipes)
            {
                // Only a successful explicit portal with a real native UI open
                // can establish the next owner-specific closure acknowledgment.
                view.RecipePortalSequence = result == FishingDepotResult.Success &&
                    _ui.IsUiOpen(view.Bench, LatheUiKey.Key, actor) ? message.Sequence : 0;
            }
            Publish(actor, view, result, force: true);
        }
    }

    private FishingDepotResult? Apply(EntityUid actor, View view, FishingDepotCommandMessage message)
    {
        var bench = view.Bench;
        EntityUid? item = null;
        if (message.Item is { } net)
        {
            if (!TryGetEntity(net, out var resolved) || resolved is not { } uid || TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid))
            {
                // A failed resolution must never be treated as the Stage "detach" action.
                return FishingDepotResult.InvalidItem;
            }
            item = uid;
        }

        return message.Kind switch
        {
            FishingDepotCommand.Refresh => null,
            FishingDepotCommand.Begin when item is { } rod =>
                _depot.Begin(actor, bench, rod, message.InventoryGeneration),
            FishingDepotCommand.Stage when message.Slot is { } slot =>
                _depot.Stage(actor, bench, message.DraftId, message.Revision, slot, item),
            FishingDepotCommand.Cancel => _depot.Cancel(actor, bench, message.DraftId, message.Revision),
            FishingDepotCommand.Commit =>
                _depot.Commit(actor, bench, message.DraftId, message.Revision, requireOwnerReady: true),
            FishingDepotCommand.Collect when item is { } output && message.ReadyTicket != 0 =>
                _depot.CollectReady(actor, bench, output, message.ReadyTicket,
                    viewerCurrent: () => IsCurrentView(actor, view) && _ui.IsUiOpen(view.Bench, Key, actor)),
            FishingDepotCommand.Collect => FishingDepotResult.Unavailable,
            FishingDepotCommand.OpenRecipes when item == null => OpenRecipes(actor, bench),
            _ => FishingDepotResult.InvalidItem,
        };
    }

    private FishingDepotResult OpenRecipes(EntityUid actor, EntityUid bench)
    {
        if (!_depot.CanOpenRecipeUi(actor, bench) ||
            !TryComp<ActivatableUIComponent>(bench, out var aui) || !Equals(aui.Key, LatheUiKey.Key) ||
            !_ui.HasUi(bench, LatheUiKey.Key))
        {
            return FishingDepotResult.Unavailable;
        }

        // Do not bypass native Lathe material/research/power checks or its UI opening events.
        return _ui.IsUiOpen(bench, LatheUiKey.Key, actor) || _activatable.InteractUI(actor, bench, aui)
            ? FishingDepotResult.Success
            : FishingDepotResult.Unavailable;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_viewers.Count == 0 || _timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + RefreshInterval;
        foreach (var (actor, view) in new List<KeyValuePair<EntityUid, View>>(_viewers))
        {
            if (!IsCurrentAndValid(actor, view))
            {
                Retire(actor, view, closeUi: true);
                continue;
            }

            Publish(actor, view, null);
        }
    }

    private bool IsValid(EntityUid actor, View view)
        => ReferenceEquals(_depot.GetUiActor(actor, view.Bench), view.Session) &&
           _ui.IsUiOpen(view.Bench, Key, actor);

    private bool IsCurrentView(EntityUid actor, View view)
        => _viewers.TryGetValue(actor, out var current) && ReferenceEquals(current, view);

    private bool IsCurrentAndValid(EntityUid actor, View view)
        => IsCurrentView(actor, view) && IsValid(actor, view) && IsCurrentView(actor, view);

    private void Retire(EntityUid actor, View view, bool closeUi)
    {
        if (!_viewers.TryGetValue(actor, out var current) || current != view)
            return;
        _viewers.Remove(actor);
        _depot.OnUiClosed(actor, view.Bench);
        if (closeUi)
            _ui.CloseUi(view.Bench, Key, actor);
    }

    private void Publish(EntityUid actor, View view, FishingDepotResult? result, bool force = false)
    {
        if (!IsCurrentAndValid(actor, view))
            return;

        var snapshot = _depot.GetSnapshot(actor, view.Bench);
        // GetSnapshot checks reachability. An access callback may close and reopen this
        // BUI while it runs; never deliver the old binding or receipt to the replacement.
        if (!IsCurrentAndValid(actor, view))
            return;

        // The last reachability check can itself run a link-changing callback. Never
        // publish the former rack's name or stock; still acknowledge an actual command's
        // result and sequence, rather than leaving a pending action stranded on the client.
        snapshot = _depot.RevalidateSnapshotLink(actor, view.Bench, snapshot);
        if (!force && SameSnapshot(view.LastSnapshot, snapshot))
            return;

        view.LastSnapshot = snapshot;
        // Never set BUI shared state or use the broadcast overload for this actor's draft/receipt.
        _ui.ServerSendUiMessage(view.Bench, Key,
            new FishingDepotViewMessage(view.Binding, view.LastSequence, snapshot, result), actor);
    }

    private static bool SameSnapshot(FishingDepotSnapshot? previous, FishingDepotSnapshot current)
        => previous is not null &&
           previous.Status == current.Status && previous.Depot == current.Depot &&
           previous.DepotPrototype == current.DepotPrototype && previous.DepotLiteralName == current.DepotLiteralName &&
           previous.InventoryGeneration == current.InventoryGeneration && previous.DraftId == current.DraftId &&
           previous.Revision == current.Revision && previous.SelectedRig == current.SelectedRig &&
           previous.ReadyOutput == current.ReadyOutput && previous.ReadyTicket == current.ReadyTicket &&
           previous.RecoverAtDepot == current.RecoverAtDepot && previous.DraftComplete == current.DraftComplete &&
           previous.DraftMissingSlot == current.DraftMissingSlot &&
           previous.InstalledStats == current.InstalledStats && previous.DraftStats == current.DraftStats &&
           previous.Inventory.AsSpan().SequenceEqual(current.Inventory) &&
           previous.Slots.AsSpan().SequenceEqual(current.Slots);

    private sealed class View(EntityUid bench, ICommonSession session, ulong binding)
    {
        public readonly EntityUid Bench = bench;
        public readonly ICommonSession Session = session;
        public readonly ulong Binding = binding;
        public uint LastSequence;
        public uint RecipePortalSequence;
        public long FreshCatalogueToken;
        public TimeSpan NextBootstrap;
        public FishingDepotSnapshot? LastSnapshot;
    }
}
