using Content.Shared.Construction.Prototypes;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Content.Arcane.Common.Construction.Prototypes; // Arcane

namespace Content.Shared.Lathe
{
    [RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
    public sealed partial class LatheComponent : Component
    {
        /// <summary>
        /// All of the recipe packs that the lathe has by default
        /// </summary>
        [DataField]
        public List<ProtoId<LatheRecipePackPrototype>> StaticPacks = new();

        /// <summary>
        /// All of the recipe packs that the lathe is capable of researching
        /// </summary>
        [DataField]
        public List<ProtoId<LatheRecipePackPrototype>> DynamicPacks = new();
        // Note that this shouldn't be modified dynamically.
        // I.e., this + the static recipies should represent all recipies that the lathe can ever make
        // Otherwise the material arbitrage test and/or LatheSystem.GetAllBaseRecipes needs to be updated

        /// <summary>
        /// The lathe's construction queue.
        /// </summary>
        /// <remarks>
        /// This is a LinkedList to allow for constant time insertion/deletion (vs a List), and more efficient
        /// moves (vs a Queue).
        /// </remarks>
        [DataField]
        public LinkedList<LatheRecipeBatch> Queue = new();

        /// <summary>
        /// The sound that plays when the lathe is producing an item, if any
        /// </summary>
        [DataField]
        public SoundSpecifier? ProducingSound;

        [DataField]
        public string? ReagentOutputSlotId;

        /// <summary>
        /// The default amount that's displayed in the UI for selecting the print amount.
        /// </summary>
        [DataField, AutoNetworkedField]
        public int DefaultProductionAmount = 1;

        #region Visualizer info
        [DataField]
        public string? IdleState;

        [DataField]
        public string? RunningState;

        [DataField]
        public string? UnlitIdleState;

        [DataField]
        public string? UnlitRunningState;
        #endregion

        /// <summary>
        /// The recipe the lathe is currently producing
        /// </summary>
        [ViewVariables]
        public ProtoId<LatheRecipePrototype>? CurrentRecipe;
        // Arcane-Start
        public EntityUid? CurrentRecipeActor;

        /// <summary>
        /// Retains each queued recipe's requester for production callbacks, such as document autofill.
        /// </summary>
        [DataField]
        public bool TrackQueueActors;
        // Arcane-End

        #region MachineUpgrading
        /// <summary>
        /// A modifier that changes how long it takes to print a recipe
        /// </summary>
        [DataField, ViewVariables(VVAccess.ReadWrite)]
        public float TimeMultiplier = 1;

        /// <summary>
        /// A modifier that changes how much of a material is needed to print a recipe
        /// </summary>
        [DataField, ViewVariables(VVAccess.ReadWrite), AutoNetworkedField]
        public float MaterialUseMultiplier = 1;

        // Arcane-Start
        [DataField, AutoNetworkedField]
        public float FinalTimeMultiplier = 1;

        [DataField, AutoNetworkedField]
        public float FinalMaterialMultiplier = 1;

        [DataField]
        public ProtoId<MachinePartPrototype> MachinePartPrintSpeed = "Servo";

        [DataField]
        public float BaseMachinePartEfficiency = 1.2f;

        [DataField]
        public float MachinePartEfficiencyTierStep = 0.1f;

        [DataField]
        public float MachinePartEfficiencyExponent = 0.8f;

        [DataField]
        public float MinMachinePartEfficiency = 0.1f;

        [DataField]
        public ProtoId<MachinePartPrototype> MachinePartMaterialCapacity = "MatterBin";

        [DataField]
        public int MaterialStorageTierCapacityBonus = 3750;

        [DataField]
        public int? BaseStorageLimit;
        // Arcane-End

        #endregion
    }

    public sealed class LatheGetRecipesEvent : EntityEventArgs
    {
        public readonly EntityUid Lathe;
        public readonly LatheComponent Comp;

        public bool GetUnavailable;

        public HashSet<ProtoId<LatheRecipePrototype>> Recipes = new();

        public LatheGetRecipesEvent(Entity<LatheComponent> lathe, bool forced)
        {
            (Lathe, Comp) = lathe;
            GetUnavailable = forced;
        }
    }

    // Arcane-Start
    /// <summary>Server-only narrowing pass, after all ordinary recipe suppliers have provided their results.</summary>
    public sealed class LatheFilterRecipesEvent(Entity<LatheComponent> lathe, bool getUnavailable) : EntityEventArgs
    {
        public readonly EntityUid Lathe = lathe.Owner;
        public readonly bool GetUnavailable = getUnavailable;
        private readonly HashSet<ProtoId<LatheRecipePrototype>> _denied = new();
        public IReadOnlyCollection<ProtoId<LatheRecipePrototype>> Denied => _denied;
        public void Deny(ProtoId<LatheRecipePrototype> recipe) => _denied.Add(recipe);
    }
    // Arcane-End

    [Serializable]
    public sealed partial class LatheRecipeBatch
    {
        public ProtoId<LatheRecipePrototype> Recipe;
        public int ItemsPrinted;
        public int ItemsRequested;
        // Arcane-Start
        [NonSerialized]
        public EntityUid? QueuedBy;
        // Arcane-End

        public LatheRecipeBatch(ProtoId<LatheRecipePrototype> recipe, int itemsPrinted, int itemsRequested, EntityUid? queuedBy = null) // Arcane-Edit: No actor > Optional queue actor
        {
            Recipe = recipe;
            ItemsPrinted = itemsPrinted;
            ItemsRequested = itemsRequested;
            QueuedBy = queuedBy; // Arcane
        }
    }

    /// <summary>
    /// Event raised on a lathe when it starts producing a recipe.
    /// </summary>
    [ByRefEvent]
    public readonly record struct LatheStartPrintingEvent(LatheRecipePrototype Recipe);

    // Arcane-Start
    [ByRefEvent]
    public readonly record struct LatheItemProducedEvent(EntityUid Result, EntityUid? Actor);
    // Arcane-End
}
