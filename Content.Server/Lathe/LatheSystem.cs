// <Trauma>
using Content.Trauma.Common.Lathe;
// </Trauma>
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Lathe.Components;
using Content.Server.Materials;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.UserInterface;
using Content.Shared.Database;
using Content.Shared.Emag.Systems;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Materials;
using Content.Shared.Power;
using Content.Shared.ReagentSpeed;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using JetBrains.Annotations;
using Robust.Server.Containers;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Content.Shared.Construction.Events; // Arcane

namespace Content.Server.Lathe
{
    [UsedImplicitly]
    public sealed partial class LatheSystem : SharedLatheSystem
    {
        [Dependency] private IGameTiming _timing = default!;
        [Dependency] private IAdminLogManager _adminLogger = default!;
        [Dependency] private AtmosphereSystem _atmosphere = default!;
        [Dependency] private SharedAppearanceSystem _appearance = default!;
        [Dependency] private SharedAudioSystem _audio = default!;
        [Dependency] private ContainerSystem _container = default!;
        [Dependency] private EmagSystem _emag = default!;
        [Dependency] private UserInterfaceSystem _uiSys = default!;
        [Dependency] private MaterialStorageSystem _materialStorage = default!;
        [Dependency] private PopupSystem _popup = default!;
        [Dependency] private PuddleSystem _puddle = default!;
        [Dependency] private ReagentSpeedSystem _reagentSpeed = default!;
        [Dependency] private SharedSolutionContainerSystem _solution = default!;
        [Dependency] private StackSystem _stack = default!;
        [Dependency] private TransformSystem _transform = default!;

        /// <summary>
        /// Per-tick cache
        /// </summary>
        private readonly List<GasMixture> _environments = new();

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<LatheComponent, GetMaterialWhitelistEvent>(OnGetWhitelist);
            SubscribeLocalEvent<LatheComponent, MapInitEvent>(OnMapInit);
            SubscribeLocalEvent<LatheComponent, PowerChangedEvent>(OnPowerChanged);
            SubscribeLocalEvent<LatheComponent, TechnologyDatabaseModifiedEvent>(OnDatabaseModified);
            SubscribeLocalEvent<LatheComponent, TechnologyDatabaseSynchronizedEvent>(OnDatabaseSynchronized); // Arcane
            SubscribeLocalEvent<LatheComponent, ResearchRegistrationChangedEvent>(OnResearchRegistrationChanged);

            SubscribeLocalEvent<LatheComponent, LatheQueueRecipeMessage>(OnLatheQueueRecipeMessage);
            SubscribeLocalEvent<LatheComponent, LatheSyncRequestMessage>(OnLatheSyncRequestMessage);
            SubscribeLocalEvent<LatheComponent, LatheDeleteRequestMessage>(OnLatheDeleteRequestMessage);
            SubscribeLocalEvent<LatheComponent, LatheMoveRequestMessage>(OnLatheMoveRequestMessage);
            SubscribeLocalEvent<LatheComponent, LatheAbortFabricationMessage>(OnLatheAbortFabricationMessage);

            SubscribeLocalEvent<LatheComponent, BeforeActivatableUIOpenEvent>((u, c, _) => UpdateUserInterfaceState(u, c));
            SubscribeLocalEvent<LatheComponent, MaterialAmountChangedEvent>(OnMaterialAmountChanged);
            // Arcane-Start
            SubscribeLocalEvent<LatheComponent, RefreshPartsEvent>(OnPartsRefresh);
            SubscribeLocalEvent<LatheComponent, UpgradeExamineEvent>(OnUpgradeExamine);
            // Arcane-End
            SubscribeLocalEvent<TechnologyDatabaseComponent, LatheGetRecipesEvent>(OnGetRecipes);
            SubscribeLocalEvent<EmagLatheRecipesComponent, LatheGetRecipesEvent>(GetEmagLatheRecipes);
            SubscribeLocalEvent<LatheHeatProducingComponent, LatheStartPrintingEvent>(OnHeatStartPrinting);
        }
        public override void Update(float frameTime)
        {
            var query = EntityQueryEnumerator<LatheProducingComponent, LatheComponent>();
            while (query.MoveNext(out var uid, out var comp, out var lathe))
            {
                if (lathe.CurrentRecipe == null)
                    continue;

                if (_timing.CurTime - comp.StartTime >= comp.ProductionLength)
                    FinishProducing(uid, lathe);
            }

            var heatQuery = EntityQueryEnumerator<LatheHeatProducingComponent, LatheProducingComponent, TransformComponent>();
            while (heatQuery.MoveNext(out var uid, out var heatComp, out _, out var xform))
            {
                if (_timing.CurTime < heatComp.NextSecond)
                    continue;
                heatComp.NextSecond += TimeSpan.FromSeconds(1);

                var position = _transform.GetGridTilePositionOrDefault((uid, xform));
                _environments.Clear();

                if (_atmosphere.GetTileMixture(xform.GridUid, xform.MapUid, position, true) is { } tileMix)
                    _environments.Add(tileMix);

                if (xform.GridUid != null)
                {
                    var enumerator = _atmosphere.GetAdjacentTileMixtures(xform.GridUid.Value, position, false, true);
                    while (enumerator.MoveNext(out var mix))
                    {
                        _environments.Add(mix);
                    }
                }

                if (_environments.Count > 0)
                {
                    var heatPerTile = heatComp.EnergyPerSecond / _environments.Count;
                    foreach (var env in _environments)
                    {
                        _atmosphere.AddHeat(env, heatPerTile);
                    }
                }
            }
        }

        private void OnGetWhitelist(EntityUid uid, LatheComponent component, ref GetMaterialWhitelistEvent args)
        {
            if (args.Storage != uid)
                return;
            var materialWhitelist = new List<ProtoId<MaterialPrototype>>();
            var recipes = GetAvailableRecipes(uid, component, true);
            foreach (var id in recipes)
            {
                if (!ProtoMan.Resolve(id, out var proto))
                    continue;
                foreach (var (mat, _) in proto.Materials)
                {
                    if (!materialWhitelist.Contains(mat))
                    {
                        materialWhitelist.Add(mat);
                    }
                }
            }

            var combined = args.Whitelist.Union(materialWhitelist).ToList();
            args.Whitelist = combined;
        }

        [PublicAPI]
        public bool TryGetAvailableRecipes(EntityUid uid, [NotNullWhen(true)] out List<ProtoId<LatheRecipePrototype>>? recipes, [NotNullWhen(true)] LatheComponent? component = null, bool getUnavailable = false)
        {
            recipes = null;
            if (!Resolve(uid, ref component))
                return false;
            recipes = GetAvailableRecipes(uid, component, getUnavailable);
            return true;
        }

        public List<ProtoId<LatheRecipePrototype>> GetAvailableRecipes(EntityUid uid, LatheComponent component, bool getUnavailable = false)
        {
            var ev = new LatheGetRecipesEvent((uid, component), getUnavailable);
            AddRecipesFromPacks(ev.Recipes, component.StaticPacks);
            RaiseLocalEvent(uid, ev);
            // Arcane-Start: Final deny-only authority pass after all recipe suppliers.
            var filter = new LatheFilterRecipesEvent((uid, component), getUnavailable);
            RaiseLocalEvent(uid, filter);
            ev.Recipes.ExceptWith(filter.Denied);
            // Arcane-End
            return ev.Recipes.ToList();
        }

        public bool TryAddToQueue(EntityUid uid, LatheRecipePrototype recipe, int quantity, LatheComponent? component = null, EntityUid? queuedBy = null) // Arcane-Edit: No actor > Optional queue actor
        {
            if (!Resolve(uid, ref component))
                return false;

            queuedBy = component.TrackQueueActors ? queuedBy : null; // Arcane

            if (quantity <= 0)
                return false;
            var requestedQuantity = quantity; // Arcane
            quantity = int.Min(quantity, MaxItemsPerRequest);

            if (!CanProduce(uid, recipe, quantity, component, GetAlertLevel(uid))) // Trauma - get alertLevel for the recipe
                return false;

            // Arcane-Start
            var attempt = new BeforeLatheQueueEvent(recipe, requestedQuantity);
            RaiseLocalEvent(uid, ref attempt);
            if (attempt.Cancelled)
                return false;

            if (attempt.PayAndAdmit is { } payAndAdmit)
                return payAndAdmit(() => AdmitBatch(component, recipe, quantity, queuedBy));
            // Arcane-End

            foreach (var (mat, amount) in GetAdjustedAmount(component, recipe))
                _materialStorage.TryChangeMaterialAmount(uid, mat, -amount * quantity);

            // Arcane-Edit-Start: Inlined native admission > shared, callback-safe admission.
            AdmitBatch(component, recipe, quantity, queuedBy);
            // Arcane-Edit-End

            return true;
        }

        // Arcane-Start
        /// <summary>
        /// Commit the already-paid native batch without invoking any additional material or UI callback.
        /// </summary>
        private static void AdmitBatch(LatheComponent component, LatheRecipePrototype recipe, int quantity, EntityUid? queuedBy)
        {
            if (component.Queue.Last is { } node && node.ValueRef.Recipe == recipe.ID && node.ValueRef.QueuedBy == queuedBy)
                node.ValueRef.ItemsRequested += quantity;
            else
                component.Queue.AddLast(new LatheRecipeBatch(recipe.ID, 0, quantity, queuedBy));
        }
        // Arcane-End

        public bool TryStartProducing(EntityUid uid, LatheComponent? component = null,
            bool wasCancelled = false) // Trauma
        {
            if (!Resolve(uid, ref component))
                return false;
            if (component.CurrentRecipe != null || component.Queue.Count <= 0 || !this.IsPowered(uid, EntityManager))
                return false;

            // <Trauma> no using powerless lathes if they are unanchored
            if (!Transform(uid).Anchored)
                return false;
            // </Trauma>

            var batch = component.Queue.First();
            batch.ItemsPrinted++;
            if (batch.ItemsPrinted >= batch.ItemsRequested || batch.ItemsPrinted < 0) // Rollover sanity check
                component.Queue.RemoveFirst();
            var recipe = ProtoMan.Index(batch.Recipe);

            // Arcane-Start
            var baseTime = _reagentSpeed.ApplySpeed(uid, recipe.CompleteTime).TotalSeconds;
            var adjustedTime = baseTime * MathF.Pow(MathF.Max(0.1f, component.FinalTimeMultiplier), component.MachinePartEfficiencyExponent);
            // Arcane-End
            var time = TimeSpan.FromSeconds(Math.Max(0.1f, adjustedTime)); // Arcane-Edit

            var lathe = EnsureComp<LatheProducingComponent>(uid);
            lathe.StartTime = _timing.CurTime;
            lathe.ProductionLength = time;
            component.CurrentRecipe = recipe;
            component.CurrentRecipeActor = batch.QueuedBy; // Arcane

            var ev = new LatheStartPrintingEvent(recipe);
            RaiseLocalEvent(uid, ref ev);

            // <Trauma> - don't spam sounds when canceling
            if (!wasCancelled)
                component.SoundEntity = _audio.PlayPvs(component.ProducingSound, uid)?.Entity;
            // </Trauma>
            UpdateRunningAppearance(uid, true);
            UpdateUserInterfaceState(uid, component);

            if (time == TimeSpan.Zero)
            {
                FinishProducing(uid, component, lathe);
            }
            return true;
        }

        public void FinishProducing(EntityUid uid, LatheComponent? comp = null, LatheProducingComponent? prodComp = null,
            bool wasCancelled = false) // Trauma
        {
            if (!Resolve(uid, ref comp, ref prodComp, false))
                return;

            if (comp.CurrentRecipe != null)
            {
                var currentRecipe = ProtoMan.Index(comp.CurrentRecipe.Value);
                if (currentRecipe.Result is { } resultProto)
                {
                    var result = Spawn(resultProto, Transform(uid).Coordinates);
                    _stack.TryMergeToContacts(result);
                    // <Trauma>
                    var ev = new ProducedByLatheEvent();
                    RaiseLocalEvent(result, ref ev);
                    // </Trauma>
                    // Arcane-Start
                    var produced = new LatheItemProducedEvent(result, comp.CurrentRecipeActor);
                    RaiseLocalEvent(uid, ref produced);
                    // Arcane-End
                }

                if (currentRecipe.ResultReagents is { } resultReagents &&
                    comp.ReagentOutputSlotId is { } slotId)
                {
                    var toAdd = new Solution(
                        resultReagents.Select(p => new ReagentQuantity(p.Key.Id, p.Value, null)));

                    // dispense it in the container if we have it and dump it if we don't
                    if (_container.TryGetContainer(uid, slotId, out var container) &&
                        container.ContainedEntities.Count == 1 &&
                        _solution.TryGetFitsInDispenser(container.ContainedEntities.First(), out var solution, out _))
                    {
                        _solution.AddSolution(solution.Value, toAdd);
                    }
                    else
                    {
                        _popup.PopupEntity(Loc.GetString("lathe-reagent-dispense-no-container", ("name", uid)), uid);
                        _puddle.TrySpillAt(uid, toAdd, out _);
                    }
                }
            }

            comp.CurrentRecipe = null;
            prodComp.StartTime = _timing.CurTime;

            if (!TryStartProducing(uid, comp, wasCancelled)) // Trauma - pass wasCancelled
            {
                RemCompDeferred(uid, prodComp);
                UpdateUserInterfaceState(uid, comp);
                UpdateRunningAppearance(uid, false);
            }
        }

        public void UpdateUserInterfaceState(EntityUid uid, LatheComponent? component = null)
        {
            if (!Resolve(uid, ref component))
                return;

            var producing = component.CurrentRecipe;
            if (producing == null && component.Queue.First is { } node)
                producing = node.Value.Recipe;

            var state = new LatheUpdateState(GetAvailableRecipes(uid, component), component.Queue.ToArray(), producing);
            _uiSys.SetUiState(uid, LatheUiKey.Key, state);
        }

        /// <summary>
        /// Adds every unlocked recipe from each pack to the recipes list.
        /// </summary>
        public void AddRecipesFromDynamicPacks(ref LatheGetRecipesEvent args, TechnologyDatabaseComponent database, IEnumerable<ProtoId<LatheRecipePackPrototype>> packs)
        {
            foreach (var id in packs)
            {
                var pack = ProtoMan.Index(id);
                foreach (var recipe in pack.Recipes)
                {
                    if (args.GetUnavailable || database.UnlockedRecipes.Contains(recipe))
                        args.Recipes.Add(recipe);
                }
            }
        }

        private void OnGetRecipes(EntityUid uid, TechnologyDatabaseComponent component, LatheGetRecipesEvent args)
        {
            if (uid == args.Lathe)
                AddRecipesFromDynamicPacks(ref args, component, args.Comp.DynamicPacks);
        }

        private void GetEmagLatheRecipes(EntityUid uid, EmagLatheRecipesComponent component, LatheGetRecipesEvent args)
        {
            if (uid != args.Lathe)
                return;

            if (!args.GetUnavailable && !_emag.CheckFlag(uid, EmagType.Interaction))
                return;

            AddRecipesFromPacks(args.Recipes, component.EmagStaticPacks);

            if (TryComp<TechnologyDatabaseComponent>(uid, out var database))
                AddRecipesFromDynamicPacks(ref args, database, component.EmagDynamicPacks);
        }

        private void OnHeatStartPrinting(EntityUid uid, LatheHeatProducingComponent component, LatheStartPrintingEvent args)
        {
            component.NextSecond = _timing.CurTime;
        }

        private void OnMaterialAmountChanged(EntityUid uid, LatheComponent component, ref MaterialAmountChangedEvent args)
        {
            UpdateUserInterfaceState(uid, component);
        }

        /// <summary>
        /// Initialize the UI and appearance.
        /// Appearance requires initialization or the layers break
        /// </summary>
        private void OnMapInit(EntityUid uid, LatheComponent component, MapInitEvent args)
        {
            _appearance.SetData(uid, LatheVisuals.IsInserting, false);
            _appearance.SetData(uid, LatheVisuals.IsRunning, false);

            _materialStorage.UpdateMaterialWhitelist(uid);
        }

        /// <summary>
        /// Sets the machine sprite to either play the running animation
        /// or stop.
        /// </summary>
        private void UpdateRunningAppearance(EntityUid uid, bool isRunning)
        {
            _appearance.SetData(uid, LatheVisuals.IsRunning, isRunning);
        }

        private void OnPowerChanged(EntityUid uid, LatheComponent component, ref PowerChangedEvent args)
        {
            if (!args.Powered)
            {
                // Arcane-Start: opt-in powered-machine suspension, not a user cancellation.
                if (component.CurrentRecipe != null)
                {
                    var suspend = new BeforeLathePowerSuspendEvent();
                    RaiseLocalEvent(uid, ref suspend);
                    if (suspend.RetainPaidCurrent && component.CurrentRecipe is { } paid)
                    {
                        // Always restore this exact paid unit. The pending first batch
                        // may be a newer same-recipe/same-actor batch with zero ItemsPrinted;
                        // decrementing its printed count cannot restore a unit in that case.
                        component.Queue.AddFirst(new LatheRecipeBatch(paid, 0, 1, component.CurrentRecipeActor));
                        component.CurrentRecipe = null;
                    }
                }
                // Arcane-End
                AbortProduction(uid);
            }
            else
            {
                TryStartProducing(uid, component);
            }
        }

        private void OnDatabaseModified(EntityUid uid, LatheComponent component, ref TechnologyDatabaseModifiedEvent args)
        {
            UpdateUserInterfaceState(uid, component);

            AnnounceAddedRecipes((uid, component), args.NewlyUnlockedRecipes); // Trauma
        }

        private void OnResearchRegistrationChanged(EntityUid uid, LatheComponent component, ref ResearchRegistrationChangedEvent args)
        {
            UpdateUserInterfaceState(uid, component);
        }

        // Arcane-Start
        private void OnDatabaseSynchronized(EntityUid uid, LatheComponent component, ref TechnologyDatabaseSynchronizedEvent args)
        {
            UpdateUserInterfaceState(uid, component);
        }

        private void OnPartsRefresh(EntityUid uid, LatheComponent component, RefreshPartsEvent args)
        {
            var servoTierSum = args.GetPartRatingSum(component.MachinePartPrintSpeed);
            var efficiency = Math.Clamp(component.BaseMachinePartEfficiency - servoTierSum * component.MachinePartEfficiencyTierStep,
                component.MinMachinePartEfficiency,
                component.BaseMachinePartEfficiency);

            component.FinalTimeMultiplier = component.TimeMultiplier * efficiency;
            component.FinalMaterialMultiplier = component.MaterialUseMultiplier * efficiency;

            if (TryComp<MaterialStorageComponent>(uid, out var materialStorage))
            {
                component.BaseStorageLimit ??= materialStorage.StorageLimit;

                if (component.BaseStorageLimit != null)
                {
                    var matterBinTierSum = args.GetPartRatingSum(component.MachinePartMaterialCapacity);
                    var newLimit = component.BaseStorageLimit.Value + (int) MathF.Round(matterBinTierSum * component.MaterialStorageTierCapacityBonus);
                    _materialStorage.SetStorageLimit(uid, Math.Max(component.BaseStorageLimit.Value, newLimit), materialStorage);
                }
            }

            Dirty(uid, component);
            UpdateUserInterfaceState(uid, component);
        }

        private static void OnUpgradeExamine(EntityUid uid, LatheComponent component, UpgradeExamineEvent args)
        {
            var speedMultiplier = component.FinalTimeMultiplier > 0f
                ? component.TimeMultiplier / component.FinalTimeMultiplier
                : 1f;

            args.AddPercentageUpgrade("lathe-component-upgrade-speed", speedMultiplier, component.TimeMultiplier);
            args.AddPercentageUpgrade("lathe-component-upgrade-material-use", component.FinalMaterialMultiplier, component.MaterialUseMultiplier);
        }
        // Arcane-End

        protected override bool HasRecipe(EntityUid uid, LatheRecipePrototype recipe, LatheComponent component)
        {
            return GetAvailableRecipes(uid, component).Contains(recipe.ID);
        }

        /// <summary>
        /// Iterator returning adjusted amount of material needed to
        /// produce a given recipe
        /// </summary>
        private static IEnumerable<(ProtoId<MaterialPrototype> mat, int amount)> GetAdjustedAmount(LatheComponent lathe, LatheRecipePrototype recipe)
        {
            foreach (var (mat, amount) in recipe.Materials)
            {
                var adjustedAmount = recipe.ApplyMaterialDiscount
                    ? (int)(amount * lathe.FinalMaterialMultiplier) // Arcane-Edit: MaterialUseMultiplier > FinalMaterialMultiplier
                    : amount;

                yield return (mat, adjustedAmount);
            }
        }

        // Arcane-Edit-Start: machine-specific atomic refund with native removal callback.
        /// <summary>
        /// Returns the paid cost of the current recipe and commits its removal, or retains it on refusal.
        /// </summary>
        private bool RefundCurrentRecipe(EntityUid uid, LatheComponent lathe, Action remove)
        {
            ProtoMan.Resolve(lathe.CurrentRecipe, out var recipe);
            var amounts = GetAdjustedAmount(lathe, recipe!).ToDictionary(row => row.mat, row => row.amount);
            if (TryCustomRefund(uid, amounts, remove) is { } handled)
                return handled;

            foreach (var (mat, amount) in amounts)
                _materialStorage.TryChangeMaterialAmount(uid, mat, amount);
            remove();
            return true;
        }
        // Arcane-Edit-End

        // Arcane-Edit-Start: machine-specific atomic refund with native removal callback.
        /// <summary>
        /// Returns the not-yet-produced portion of a paid batch and commits its removal, or retains it on refusal.
        /// </summary>
        private bool RefundBatch(EntityUid uid, LatheComponent lathe, LatheRecipeBatch batch, Action remove)
        {
            var delta = batch.ItemsRequested - batch.ItemsPrinted;
            ProtoMan.Resolve(batch.Recipe, out var recipe);
            var amounts = GetAdjustedAmount(lathe, recipe!).ToDictionary(row => row.mat, row => row.amount * delta);
            if (TryCustomRefund(uid, amounts, remove) is { } handled)
                return handled;

            foreach (var (mat, amount) in amounts)
                _materialStorage.TryChangeMaterialAmount(uid, mat, amount);
            remove();
            return true;
        }
        // Arcane-Edit-End

        // Arcane-Start
        /// <summary>
        /// Opt-in machine refund. Null means use the caller's unchanged native behavior;
        /// false means the opted-in machine retains its paid queue/current recipe.
        /// </summary>
        public bool? TryCustomRefund(EntityUid uid, IReadOnlyDictionary<ProtoId<MaterialPrototype>, int> amounts, Action remove)
        {
            var attempt = new BeforeLatheRefundEvent(amounts);
            RaiseLocalEvent(uid, ref attempt);
            return attempt.RefundAndRemove?.Invoke(remove);
        }
        // Arcane-End

        public void AbortProduction(EntityUid uid, LatheComponent? component = null)
        {
            if (!Resolve(uid, ref component))
                return;

            if (component.CurrentRecipe != null)
            {
                if (component.Queue.Count > 0)
                {
                    // Batch abandoned while printing last item, need to create a one-item batch
                    var batch = component.Queue.First();
                    if (batch.Recipe != component.CurrentRecipe || batch.QueuedBy != component.CurrentRecipeActor) // Arcane-Edit: Recipe > Recipe and actor
                    {
                        var newBatch = new LatheRecipeBatch(component.CurrentRecipe.Value, 0, 1, component.CurrentRecipeActor); // Arcane-Edit: No actor > Preserve current actor
                        component.Queue.AddFirst(newBatch);
                    }
                    else if (batch.ItemsPrinted > 0)
                    {
                        batch.ItemsPrinted--;
                    }
                }
                // <Trauma> - only refund if the queue is empty
                else
                {
                    // Arcane-Edit-Start: refund refused => keep the paid current item in the queue.
                    if (!RefundCurrentRecipe(uid, component, () => component.CurrentRecipe = null))
                    {
                        component.Queue.AddFirst(new LatheRecipeBatch(component.CurrentRecipe!.Value, 0, 1,
                            component.CurrentRecipeActor));
                    }
                    // Arcane-Edit-End
                }
                // </Trauma>
                component.CurrentRecipe = null;
            }
            RemCompDeferred<LatheProducingComponent>(uid);
            UpdateUserInterfaceState(uid, component);
            UpdateRunningAppearance(uid, false);
        }

        #region UI Messages

        private void OnLatheQueueRecipeMessage(EntityUid uid, LatheComponent component, LatheQueueRecipeMessage args)
        {
            if (ProtoMan.TryIndex(args.ID, out LatheRecipePrototype? recipe))
            {
                if (TryAddToQueue(uid, recipe, args.Quantity, component, args.Actor)) // Arcane-Edit: No actor > Authenticated UI actor
                {
                    _adminLogger.Add(LogType.Action,
                        LogImpact.Low,
                        $"{ToPrettyString(args.Actor):player} queued {args.Quantity} {GetRecipeName(recipe)} at {ToPrettyString(uid):lathe}");
                }
            }
            TryStartProducing(uid, component);
            UpdateUserInterfaceState(uid, component);
        }

        private void OnLatheSyncRequestMessage(EntityUid uid, LatheComponent component, LatheSyncRequestMessage args)
        {
            UpdateUserInterfaceState(uid, component);
        }

        /// <summary>
        /// Removes a batch from the batch queue by index.
        /// If the index given does not exist or is outside of the bounds of the lathe's batch queue, nothing happens.
        /// </summary>
        /// <param name="uid">The lathe whose queue is being altered.</param>
        /// <param name="component"></param>
        /// <param name="args"></param>
        public void OnLatheDeleteRequestMessage(EntityUid uid, LatheComponent component, ref LatheDeleteRequestMessage args)
        {
            if (args.Index < 0 || args.Index >= component.Queue.Count)
                return;

            var node = component.Queue.First;
            for (int i = 0; i < args.Index; i++)
                node = node?.Next;

            if (node == null) // Shouldn't happen with checks above.
                return;

            var batch = node.Value;
            // Arcane-Edit-Start: a paid job remains when the custom refund does not fit.
            if (!RefundBatch(uid, component, batch, () => component.Queue.Remove(node)))
            {
                _popup.PopupEntity(Loc.GetString("fishing-workbench-refund-no-space"), uid, args.Actor);
                return;
            }

            _adminLogger.Add(LogType.Action,
                LogImpact.Low,
                $"{ToPrettyString(args.Actor):player} deleted a lathe job for ({batch.ItemsPrinted}/{batch.ItemsRequested}) {GetRecipeName(batch.Recipe)} at {ToPrettyString(uid):lathe}");
            // Arcane-Edit-End
            UpdateUserInterfaceState(uid, component);
        }

        public void OnLatheMoveRequestMessage(EntityUid uid, LatheComponent component, ref LatheMoveRequestMessage args)
        {
            if (args.Change == 0 || args.Index < 0 || args.Index >= component.Queue.Count)
                return;

            // New index must be within the bounds of the batch.
            var newIndex = args.Index + args.Change;
            if (newIndex < 0 || newIndex >= component.Queue.Count)
                return;

            var node = component.Queue.First;
            for (int i = 0; i < args.Index; i++)
                node = node?.Next;

            if (node == null) // Something went wrong.
                return;

            if (args.Change > 0)
            {
                var newRelativeNode = node.Next;
                for (int i = 1; i < args.Change; i++) // 1-indexed: starting from Next
                    newRelativeNode = newRelativeNode?.Next;

                if (newRelativeNode == null) // Something went wrong.
                    return;

                component.Queue.Remove(node);
                component.Queue.AddAfter(newRelativeNode, node);
            }
            else
            {
                var newRelativeNode = node.Previous;
                for (int i = 1; i < -args.Change; i++) // 1-indexed: starting from Previous
                    newRelativeNode = newRelativeNode?.Previous;

                if (newRelativeNode == null) // Something went wrong.
                    return;

                component.Queue.Remove(node);
                component.Queue.AddBefore(newRelativeNode, node);
            }

            UpdateUserInterfaceState(uid, component);
        }

        public void OnLatheAbortFabricationMessage(EntityUid uid, LatheComponent component, ref LatheAbortFabricationMessage args)
        {
            if (component.CurrentRecipe is not { } recipe)
                return;

            // Arcane-Edit-Start: refuse an overflowing custom refund without cancelling current production.
            if (!RefundCurrentRecipe(uid, component, () => component.CurrentRecipe = null))
            {
                _popup.PopupEntity(Loc.GetString("fishing-workbench-refund-no-space"), uid, args.Actor);
                return;
            }

            _adminLogger.Add(LogType.Action,
                LogImpact.Low,
                $"{ToPrettyString(args.Actor):player} aborted printing {GetRecipeName(recipe)} at {ToPrettyString(uid):lathe}");
            // Arcane-Edit-End
            FinishProducing(uid, component,
                wasCancelled: true); // Trauma - don't spam sound when canceling 10 times
        }
        #endregion
    }
}
