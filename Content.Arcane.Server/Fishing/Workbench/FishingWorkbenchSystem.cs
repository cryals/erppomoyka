using Content.Arcane.Common.Construction.Prototypes;
using Content.Arcane.Shared.Fishing.Workbench;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Construction.Components;
using Content.Shared.Lathe;
using Content.Shared.Wires;

namespace Content.Arcane.Server.Fishing.Workbench;

/// <summary>
/// Enforces maintenance, power and live stock part requirements before the native lathe charges anything.
/// </summary>
public sealed partial class FishingWorkbenchSystem : EntitySystem
{
    private static readonly ProtoId<MachinePartPrototype> Servo = "Servo";
    private static readonly ProtoId<MachinePartPrototype> MatterBin = "MatterBin";
    private const int MaxBatchSize = 10;

    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedWiresSystem _wires = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingWorkbenchComponent, BeforeLatheQueueEvent>(OnBeforeQueue);
    }

    private void OnBeforeQueue(Entity<FishingWorkbenchComponent> bench, ref BeforeLatheQueueEvent args)
    {
        if (args.RequestedQuantity > MaxBatchSize ||
            args.Recipe.ApplyMaterialDiscount ||
            !Transform(bench).Anchored ||
            !TryComp<ApcPowerReceiverComponent>(bench, out var receiver) ||
            !_power.IsPowered(bench, receiver) ||
            _wires.IsPanelOpen(bench.Owner) ||
            GetInstalledTier(bench) < 1)
        {
            args.Cancelled = true;
        }
    }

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
