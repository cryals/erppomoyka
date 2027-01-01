using System.Linq;
using Content.Arcane.Common.Construction.Prototypes;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Construction.Components;
using Content.Shared.Lathe;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Wires;

namespace Content.Arcane.Server.Fishing.Workbench;

/// <summary>
/// Enforces maintenance, power and live stock part requirements before the native lathe charges anything.
/// </summary>
public sealed partial class FishingWorkbenchSystem : EntitySystem
{
    private static readonly ProtoId<MachinePartPrototype> Servo = "Servo";
    private static readonly ProtoId<MachinePartPrototype> MatterBin = "MatterBin";

    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private SharedOreSiloSystem _silo = default!;
    [Dependency] private FishingResearchLifecycleSystem _researchLifecycle = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingWorkbenchComponent, BeforeLatheQueueEvent>(OnBeforeQueue);
        SubscribeLocalEvent<FishingWorkbenchComponent, BeforeLatheRefundEvent>(OnBeforeRefund);
        SubscribeLocalEvent<FishingWorkbenchComponent, BeforeLathePowerSuspendEvent>(OnBeforePowerSuspend);
    }

    private void OnBeforeQueue(Entity<FishingWorkbenchComponent> bench, ref BeforeLatheQueueEvent args)
    {
        if (args.Cancelled || args.RequestedQuantity <= 0 || args.RequestedQuantity > FishingWorkbenchBatchLimits.MaximumQuantity ||
            args.Recipe.ApplyMaterialDiscount || !CanOperate(bench) ||
            !_researchLifecycle.FirstFamilyAllowsRecipe(bench.Owner, args.Recipe))
        {
            args.Cancelled = true;
            return;
        }

        var recipe = args.Recipe;
        var quantity = args.RequestedQuantity;
        var owner = bench.Owner;

        // Native materials are exact, undiscounted volumes. The complete debit is deferred
        // until all native queue guards have returned; this callback is not a second print path.
        var costs = recipe.Materials.ToDictionary(entry => entry.Key, entry => checked(entry.Value * quantity));
        args.PayAndAdmit = admit => CanOperate(owner) && _researchLifecycle.FirstFamilyAllowsRecipe(owner, recipe) &&
            _silo.TryDebitClientMaterialsAtomically(owner, costs, admit);
    }

    private static void OnBeforePowerSuspend(Entity<FishingWorkbenchComponent> bench,
        ref BeforeLathePowerSuspendEvent args)
    {
        // A temporary outage is neither a refund nor a permanent cancellation.
        args.RetainPaidCurrent = true;
    }

    private void OnBeforeRefund(Entity<FishingWorkbenchComponent> bench, ref BeforeLatheRefundEvent args)
    {
        var amounts = args.Amounts;
        var owner = bench.Owner;
        // A powered-down machine must still be able to refund when the physical banks
        // can accept it. Otherwise retain the already-paid native job.
        args.RefundAndRemove = remove => _silo.TryCreditClientMaterialsAtomically(owner, amounts, remove);
    }

    internal bool CanOperate(EntityUid bench)
        => !TerminatingOrDeleted(bench) && !EntityManager.IsQueuedForDeletion(bench) &&
           HasComp<FishingWorkbenchComponent>(bench) &&
           Transform(bench).Anchored &&
           TryComp<ApcPowerReceiverComponent>(bench, out var receiver) &&
           _power.IsPowered(bench, receiver) &&
           !_wires.IsPanelOpen(bench) &&
           GetInstalledTier(bench) >= 1;

    /// <summary>
    /// Returns the lower tier of the physically installed servo and matter bin, or zero without a complete pair.
    /// </summary>
    public int GetInstalledTier(EntityUid bench)
    {
        if (!TryComp<MachineComponent>(bench, out var machine) || machine.BoardContainer.ContainedEntities.Count != 1)
            return 0;

        var servoTier = 0;
        var binTier = 0;
        var foundServo = false;
        var foundBin = false;
        foreach (var item in machine.PartContainer.ContainedEntities)
        {
            if (!TryComp<MachinePartComponent>(item, out var part))
                continue;

            if (part.Part == Servo)
            {
                if (foundServo)
                    return 0;
                foundServo = true;
                servoTier = part.Tier;
            }
            else if (part.Part == MatterBin)
            {
                if (foundBin)
                    return 0;
                foundBin = true;
                binTier = part.Tier;
            }
        }

        return Math.Max(0, Math.Min(servoTier, binTier));
    }
}
