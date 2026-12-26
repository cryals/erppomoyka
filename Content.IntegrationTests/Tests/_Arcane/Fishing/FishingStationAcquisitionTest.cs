// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Atmos;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.DeviceLinking;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Station.Components;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>Acquire the actual station workbench through printed board and physical frame,
/// never spawn the finished workbench or the rack on this success route.</summary>
public sealed class FishingStationAcquisitionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private const string Board = "ArcaneFishingWorkbenchBoard";
    private const string Bench = "ArcaneFishingWorkbench";
    private const string Rack = "ArcaneFishingTackleLoadingRack";

    [Test]
    public async Task AdminSearchPrototypesVisibleAndLocalizedWithoutChangingConstructionRecipe()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[] { Board, Bench, Rack })
            {
                var proto = Server.ProtoMan.Index<EntityPrototype>(id);
                Assert.That(proto.Abstract, Is.False);
                Assert.That(proto.HideSpawnMenu, Is.False);
            }

            var rack = Server.ProtoMan.Index<ConstructionPrototype>(Rack);
            Assert.That(rack.Hide, Is.False);
            Assert.That(rack.Graph.Id, Is.EqualTo(Rack));
            Assert.That(rack.TargetNode, Is.EqualTo("rack"));
            var recipe = Server.ProtoMan.Index<LatheRecipePrototype>(Board);
            Assert.That(recipe.Result?.Id, Is.EqualTo(Board));
            Assert.That(recipe.Materials.Count, Is.EqualTo(2));
            Assert.That(recipe.Materials["Steel"], Is.EqualTo(100));
            Assert.That(recipe.Materials["Glass"], Is.EqualTo(500));
            Assert.That(recipe.ApplyMaterialDiscount, Is.False);
        });

        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var prior = cfg.GetCVar(CVars.LocCultureName);
            try
            {
                foreach (var culture in new[] { "en-US", "ru-RU", "en-US" })
                {
                    cfg.SetCVar(CVars.LocCultureName, culture);
                    var ru = culture == "ru-RU";
                    var names = ru
                        ? new[] { "машинная плата станка для рыболовных снастей", "станок для рыболовных снастей", "стойка для рыболовных снастей" }
                        : new[] { "fishing tackle bench machine board", "fishing tackle bench", "fishing tackle loading rack" };
                    var ids = new[] { Board, Bench, Rack };
                    for (var i = 0; i < ids.Length; i++)
                    {
                        var prototype = prototypes.Index<EntityPrototype>(ids[i]);
                        Assert.That(prototype.HideSpawnMenu, Is.False);
                        Assert.That(prototype.Name, Is.EqualTo(names[i]));
                        Assert.That(prototype.Name.Contains(ru ? "рыболов" : "fishing tackle",
                            StringComparison.InvariantCultureIgnoreCase), Is.True);
                    }
                }
            }
            finally
            {
                cfg.SetCVar(CVars.LocCultureName, prior);
            }
        });
    }

    [Test]
    public async Task PaidBoardBuildsAnchoredPoweredWorkbenchAndTwoSteelRack()
    {
        EntityUid service = default, researchServer = default, station = default, board = default;
        EntityUid bench = default, rack = default;
        FishingWorkbenchBoardPrintProbeComponent output = null!;
        await Server.WaitAssertion(() =>
        {
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            Server.System<AtmosphereSystem>().SetMapAtmosphere(MapData.MapUid, false, new GasMixture(gas, Atmospherics.T20C));
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var cells = new List<(Vector2i, Tile)>();
            for (var x = -3; x <= 3; x++)
            for (var y = -2; y <= 2; y++)
                cells.Add((new Vector2i(x, y), plating));
            Server.System<SharedMapSystem>().SetTiles(MapData.Grid.Owner, MapData.Grid.Comp, cells);
            var origin = MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            Transform.SetCoordinates(SPlayer, origin);
            // A regular engineer has the level required by the actual construction graph.
            // Keep the skills system enabled and teach the fixture through its normal API.
            var knowledge = Server.System<SharedKnowledgeSystem>();
            Assert.That(knowledge.SkillsEnabled, Is.True);
            var brain = knowledge.GetContainer(SPlayer);
            Assert.That(brain, Is.Not.Null);
            EntProtoId engineering = "EngineeringKnowledge";
            Assert.That(knowledge.EnsureKnowledge(brain!.Value, engineering, 1, popup: false), Is.Not.Null);
            Assert.That(knowledge.GetKnowledgeLevel(SPlayer, engineering), Is.EqualTo(1));
            PlayerCoords = SEntMan.GetNetCoordinates(origin);
            TargetCoords = SEntMan.GetNetCoordinates(origin.Offset(Vector2.UnitX));
            station = SSpawnAtPosition(null, origin.Offset(-2 * Vector2.UnitX));
            SEntMan.EnsureComponent<StationDataComponent>(station);
            Server.System<ServerStationSystem>().AddGridToStation(station, MapData.Grid.Owner);
            foreach (var coord in new[] { (-2, 0), (-1, 0), (0, 0), (1, 0), (0, 1), (0, -1) })
                SSpawnAtPosition("CableApcExtension", origin.Offset(new Vector2(coord.Item1, coord.Item2)));
            SSpawnAtPosition("APCHyperCapacity", origin.Offset(-Vector2.UnitY));
            service = SSpawnAtPosition("ServiceTechFab", origin.Offset(Vector2.UnitY));
            researchServer = SSpawnAtPosition("ResearchAndDevelopmentServer", origin.Offset(-2 * Vector2.UnitX));
            output = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(service);
        });

        var machinesPowered = false;
        for (var i = 0; i < 40 && !machinesPowered; i++)
        {
            await RunTicks(8);
            await Server.WaitAssertion(() =>
            {
                var power = Server.System<PowerReceiverSystem>();
                machinesPowered = power.IsPowered(service) && power.IsPowered(researchServer);
            });
        }
        Assert.That(machinesPowered, Is.True);
        await Server.WaitAssertion(() =>
        {
            var power = Server.System<PowerReceiverSystem>();
            Assert.That(power.IsPowered(service), Is.True);
            Assert.That(power.IsPowered(researchServer), Is.True);
            var research = Server.System<ResearchSystem>();
            Assert.That(research.TryGetClientServer(service, out var linked, out _), Is.True);
            Assert.That(linked, Is.EqualTo(researchServer));
            var materials = Server.System<SharedMaterialStorageSystem>();
            Assert.That(materials.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetSteel1", MapData.GridCoords), service), Is.True);
            for (var i = 0; i < 5; i++)
                Assert.That(materials.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetGlass1", MapData.GridCoords), service), Is.True);
            Assert.That(materials.GetMaterialAmount(service, "Steel"), Is.EqualTo(100));
            Assert.That(materials.GetMaterialAmount(service, "Glass"), Is.EqualTo(500));
        });
        var netService = SEntMan.GetNetEntity(service);
        Target = netService;
        await Activate(netService);
        Assert.That(IsUiOpen(LatheUiKey.Key));
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Board, 1), netService);
        await SendBui(LatheUiKey.Key, new LatheQueueRecipeMessage(Board, 1), netService);
        var printed = false;
        for (var i = 0; i < 40 && !printed; i++)
        {
            await RunTicks(16);
            await Server.WaitAssertion(() => printed = output.Count > 0);
        }
        await CloseBui(LatheUiKey.Key, netService);
        await Server.WaitAssertion(() =>
        {
            Assert.That(output.Count, Is.EqualTo(1));
            board = output.Output;
            Assert.That(SComp<MetaDataComponent>(board).EntityPrototype?.ID, Is.EqualTo(Board));
            Assert.That(SComp<MachineBoardComponent>(board).Prototype.Id, Is.EqualTo(Bench));
            var materials = Server.System<SharedMaterialStorageSystem>();
            Assert.That(materials.GetMaterialAmount(service, "Steel"), Is.Zero);
            Assert.That(materials.GetMaterialAmount(service, "Glass"), Is.Zero);
        });

        // Use the ordinary construction ghost and actual held tools; the printed board UID is reused.
        await Server.WaitAssertion(() => TargetCoords = SEntMan.GetNetCoordinates(
            MapData.GridCoords.Offset(new Vector2(1.5f, 0.5f))));
        await StartConstruction("MachineFrame");
        await InteractUsing(Steel, 5);
        ClientAssertPrototype("UnfinishedMachineFrame", Target);
        await Interact(Wrench, Cable);
        AssertPrototype("MachineFrame");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(STarget!.Value).Anchored, Is.True);
            HandSys.DropAll(SPlayer);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, board, animate: false), Is.True);
            Assert.That(HandSys.IsHolding(SPlayer, board, out var hand), Is.True);
            if (HandSys.GetActiveHand(SPlayer) != hand)
                Assert.That(HandSys.TrySetActiveHand(SPlayer, hand), Is.True);
            Assert.That(HandSys.TryGetActiveItem(SPlayer, out var active), Is.True);
            Assert.That(active, Is.EqualTo(board));
        });
        await Interact();
        AssertPrototype("MachineFrame");
        await Server.WaitAssertion(() =>
        {
            var frame = STarget!.Value;
            Assert.That(Server.System<SharedContainerSystem>().GetContainer(frame, "machine_board").ContainedEntities,
                Is.EquivalentTo(new[] { board }));
        });
        await Interact(Servo1, MatterBin1, Screw);
        AssertPrototype(Bench);
        await Server.WaitAssertion(() =>
        {
            bench = STarget!.Value;
            Assert.That(SComp<TransformComponent>(bench).Anchored, Is.True);
            Assert.That(Server.System<SharedContainerSystem>().GetContainer(bench, "machine_board").ContainedEntities,
                Is.EquivalentTo(new[] { board }));
            Assert.That(Server.System<FishingWorkbenchSystem>().GetInstalledTier(bench), Is.EqualTo(1));
            var parts = Server.System<SharedContainerSystem>().GetContainer(bench, "machine_parts").ContainedEntities;
            Assert.That(parts, Has.Count.EqualTo(2));
        });
        var powered = false;
        for (var i = 0; i < 40 && !powered; i++)
        {
            await RunTicks(8);
            await Server.WaitAssertion(() => powered = SComp<ApcPowerReceiverComponent>(bench).Powered);
        }
        Assert.That(powered, Is.True);

        await Server.WaitAssertion(() =>
        {
            var origin = MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            TargetCoords = SEntMan.GetNetCoordinates(origin.Offset(new Vector2(-1, 1)));
        });
        await StartConstruction(Rack);
        await InteractUsing(Steel, 2);
        AssertPrototype(Rack);
        await Server.WaitAssertion(() =>
        {
            rack = STarget!.Value;
            Assert.That(SComp<TransformComponent>(rack).Anchored, Is.True);
            Assert.That(SEntMan.HasComponent<FishingStationRackComponent>(rack), Is.True);
            Assert.That(Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, bench, rack,
                FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
            Assert.That(Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench).Status,
                Is.EqualTo(FishingDepotResult.Success));
        });
    }
}
