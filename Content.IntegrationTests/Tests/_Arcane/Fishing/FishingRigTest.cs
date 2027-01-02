#nullable enable
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(FishingRigSystem))]
public sealed class FishingRigTest : GameTest
{
    private FishingRigSystem Rigs => SEntMan.System<FishingRigSystem>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    [Test]
    public async Task SwapsOnlyOwnedPartsAndReturnsOriginalEntities()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var origin = map.GridCoords;
            var actor = SSpawnAtPosition("MobHuman", origin);
            var other = SSpawnAtPosition("MobHuman", origin);
            var rig = SpawnHeld(actor, origin, "ArcaneFishingRig");
            var body = SpawnHeld(actor, origin, "ArcaneFishingBodyWood");

            Assert.That(Rigs.TryInstall(other, rig, FishingRigSlot.Body, body, null), Is.False);
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Body, body, null), Is.True);
            Assert.That(Rigs.GetInstalledPart(rig, FishingRigSlot.Body), Is.EqualTo(body));

            var original = SpawnHeld(other, origin, "ArcaneFishingTackleLineMono");
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, original, null), Is.False);
            Assert.That(Hands.IsHolding(other, original), Is.True);
            Assert.That(Hands.TryDrop(other, original), Is.True);
            Assert.That(Hands.TryPickupAnyHand(actor, original, animate: false), Is.True);
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, original, null), Is.True);

            var replacement = SpawnHeld(actor, origin, "ArcaneFishingTackleLineMono");
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, replacement, null), Is.False);
            Assert.That(Hands.IsHolding(actor, replacement), Is.True);
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, replacement, original), Is.True);
            Assert.That(Rigs.GetInstalledPart(rig, FishingRigSlot.Line), Is.EqualTo(replacement));
            Assert.That(Hands.IsHolding(actor, original), Is.True);
            Assert.That(Hands.IsHolding(actor, replacement), Is.False);
            Assert.That(Rigs.TryRemove(actor, rig, FishingRigSlot.Line, original), Is.False);
            Assert.That(Rigs.TryRemove(actor, rig, FishingRigSlot.Body, body), Is.False);

            // With both hands occupied, a genuine detach preserves the original item on the floor.
            Assert.That(Rigs.TryRemove(actor, rig, FishingRigSlot.Line, replacement), Is.True);
            Assert.That(Rigs.GetInstalledPart(rig, FishingRigSlot.Line), Is.Null);
            Assert.That(SEntMan.EntityExists(replacement), Is.True);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(replacement, out _), Is.False);
            Assert.That(SEntMan.GetComponent<TransformComponent>(replacement).GridUid, Is.EqualTo(origin.EntityId));
            Assert.That(Rigs.TryRemove(actor, rig, FishingRigSlot.Body, body), Is.True);
        });
    }

    [Test]
    public async Task WholeRigMustShareOneTechniqueAndMeetTheBodyGrade()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var origin = map.GridCoords;
            var actor = SSpawnAtPosition("MobHuman", origin);
            var rig = SpawnHeld(actor, origin, "ArcaneFishingRig");
            var bluespace = SpawnHeld(actor, origin, "ArcaneFishingBodyBluespace");
            var ordinary = SSpawnAtPosition("ArcaneFishingBodyWood", origin);
            var fly = SSpawnAtPosition("ArcaneFishingTackleFlyDry", origin);
            var circle = SSpawnAtPosition("ArcaneFishingTackleHookCircle", origin);
            var legacy = SSpawnAtPosition("FishingRod", origin);
            Assert.That(SEntMan.HasComponent<FishingRodComponent>(legacy), Is.True);
            Assert.That(SEntMan.HasComponent<FishingRigComponent>(legacy), Is.False);
            Assert.That(SComp<FishingRodComponent>(rig).ExternalCycle, Is.True);
            Assert.That(Rigs.CanFit(rig, FishingRigSlot.Terminal, circle), Is.False, "No body installed.");

            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Body, bluespace, null), Is.True);
            Assert.That(Rigs.CanFit(rig, FishingRigSlot.Terminal, fly), Is.True);
            var line = SpawnHeld(actor, origin, "ArcaneFishingTackleLineBluespace");
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, line, null), Is.True);
            Assert.That(Rigs.CanFit(rig, FishingRigSlot.Body, ordinary), Is.True, "Valid grade-three line and ash share a technique; body grade is not an attachment standard.");
            var ordinaryBody=SComp<FishingRodBodyComponent>(ordinary);
            var originalGrade=ordinaryBody.Grade;
            ordinaryBody.Grade=0; // malformed negative-only fixture
            Assert.That(Rigs.CanFit(rig, FishingRigSlot.Body, ordinary), Is.False, "A nonpositive body grade stays invalid.");
            ordinaryBody.Grade=originalGrade;
            var lineComponent=SComp<FishingTackleComponent>(line);
            var originalLineGrade=lineComponent.MinimumBodyGrade;
            lineComponent.MinimumBodyGrade=0; // malformed negative-only fixture
            Assert.That(Rigs.CanFit(rig, FishingRigSlot.Body, ordinary), Is.False, "A nonpositive part grade stays invalid.");
            lineComponent.MinimumBodyGrade=originalLineGrade;
            Assert.That(Rigs.CanFit(rig, FishingRigSlot.Terminal, fly), Is.False, "Bluespace line is not fly line.");

            var floatPart = SpawnHeld(actor, origin, "ArcaneFishingTackleFloatPencil");
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Float, floatPart, null), Is.True);
            Assert.That(Hands.TryPickupAnyHand(actor, circle, animate: false), Is.True);
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Terminal, circle, null), Is.False,
                "Float and bottom components both fit the body, but not the same rig.");
            Assert.That(Rigs.TryInstall(actor, rig, (FishingRigSlot)byte.MaxValue, circle, null), Is.False);
            Assert.That(Hands.IsHolding(actor, circle), Is.True);
            Assert.That(Hands.TryDrop(actor, circle), Is.True);

            var hook = SpawnHeld(actor, origin, "ArcaneFishingTackleHookBarbed");
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Terminal, hook, null), Is.True);
            var bluespaceHook = SpawnHeld(actor, origin, "ArcaneFishingTackleHookBluespace");
            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Terminal, bluespaceHook, hook), Is.True);
            Assert.That(Rigs.GetInstalledPart(rig, FishingRigSlot.Terminal), Is.EqualTo(bluespaceHook));
            Assert.That(Rigs.CanFit(rig, FishingRigSlot.Body, ordinary), Is.True, "Higher grade no longer vetoes a genuinely shared Float technique.");
            Assert.That(Hands.IsHolding(actor, hook), Is.True);
            Assert.That(Rigs.GetInstalledPart(rig, FishingRigSlot.Body), Is.EqualTo(bluespace));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task LateNativeVetoRestoresOriginalOrReturnsBothRealParts(bool vetoRestore)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var origin = map.GridCoords;
            var (actor, rig, original, replacement) = SetUpLineSwap(origin);
            var probe = SEntMan.AddComponent<FishingRigLateEditProbeComponent>(rig);
            probe.Previous = original;
            probe.Replacement = replacement;
            probe.VetoReplacement = true;
            probe.VetoRestore = vetoRestore;

            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, replacement, original), Is.False);
            Assert.That(probe.Detached, Is.True, "The failure must occur after the old part was removed.");
            Assert.That(probe.ReplacementVetoed, Is.True);
            Assert.That(probe.RestoreVetoed, Is.EqualTo(vetoRestore));
            Assert.That(SEntMan.EntityExists(original), Is.True);
            Assert.That(SEntMan.EntityExists(replacement), Is.True);
            var installed = Rigs.GetInstalledPart(rig, FishingRigSlot.Line);
            if (!vetoRestore)
            {
                Assert.That(installed, Is.EqualTo(original));
                Assert.That(Hands.IsHolding(actor, replacement), Is.True);
            }
            else
            {
                Assert.That(installed, Is.Null);
                Assert.That(Hands.IsHolding(actor, original), Is.True);
                Assert.That(Hands.IsHolding(actor, replacement), Is.False);
                var containers = SEntMan.System<SharedContainerSystem>();
                Assert.That(containers.TryGetContainingContainer(replacement, out _), Is.False);
                Assert.That(SEntMan.GetComponent<TransformComponent>(replacement).GridUid, Is.EqualTo(origin.EntityId));
            }
        });
    }

    [Test]
    public async Task LosingRigDuringNativeRemovalStopsTheEdit()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var (actor, rig, original, replacement) = SetUpLineSwap(map.GridCoords);
            var probe = SEntMan.AddComponent<FishingRigLateEditProbeComponent>(rig);
            probe.Previous = original;
            probe.Replacement = replacement;
            probe.DropRigFromActor = actor;

            Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, replacement, original), Is.False);
            Assert.That(probe.Detached, Is.True);
            Assert.That(Hands.IsHolding(actor, rig), Is.False);
            Assert.That(Rigs.GetInstalledPart(rig, FishingRigSlot.Line), Is.EqualTo(original));
            Assert.That(Hands.IsHolding(actor, replacement), Is.True);
        });
    }

    private (EntityUid Actor, EntityUid Rig, EntityUid Original, EntityUid Replacement) SetUpLineSwap(
        EntityCoordinates origin)
    {
        var actor = SSpawnAtPosition("MobHuman", origin);
        var rig = SpawnHeld(actor, origin, "ArcaneFishingRig");
        var body = SpawnHeld(actor, origin, "ArcaneFishingBodyWood");
        Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Body, body, null), Is.True);
        var original = SpawnHeld(actor, origin, "ArcaneFishingTackleLineMono");
        Assert.That(Rigs.TryInstall(actor, rig, FishingRigSlot.Line, original, null), Is.True);
        var replacement = SpawnHeld(actor, origin, "ArcaneFishingTackleLineMono");
        return (actor, rig, original, replacement);
    }

    private EntityUid SpawnHeld(EntityUid actor, EntityCoordinates origin, string prototype)
    {
        var item = SSpawnAtPosition(prototype, origin);
        Assert.That(Hands.TryPickupAnyHand(actor, item, animate: false), Is.True);
        return item;
    }
}


// Simulates other native container/hand rules without changing the production rig or system.
[RegisterComponent]
public sealed partial class FishingRigLateEditProbeComponent : Component
{
    public EntityUid Previous;
    public EntityUid Replacement;
    public EntityUid? DropRigFromActor;
    public bool VetoReplacement;
    public bool VetoRestore;
    public bool Detached;
    public bool ReplacementVetoed;
    public bool RestoreVetoed;
}

public sealed partial class FishingRigLateEditProbeSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FishingRigLateEditProbeComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<FishingRigLateEditProbeComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnInsertAttempt(Entity<FishingRigLateEditProbeComponent> probe, ref ContainerIsInsertingAttemptEvent args)
    {
        if (!probe.Comp.Detached || args.Container.ID != "fishing-line")
            return;

        if (probe.Comp.VetoReplacement && args.EntityUid == probe.Comp.Replacement)
        {
            probe.Comp.ReplacementVetoed = true;
            args.Cancel();
        }

        if (probe.Comp.VetoRestore && args.EntityUid == probe.Comp.Previous)
        {
            probe.Comp.RestoreVetoed = true;
            args.Cancel();
        }
    }

    private void OnRemoved(Entity<FishingRigLateEditProbeComponent> probe, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != "fishing-line" || args.Entity != probe.Comp.Previous)
            return;

        probe.Comp.Detached = true;
        if (probe.Comp.DropRigFromActor is { } actor)
            _hands.TryDrop(actor, probe.Owner, doDropInteraction: false, playSound: false);
    }
}
