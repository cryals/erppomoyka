// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Logistics;
using Content.Arcane.Server.Fishing.Workbench;
using Content.Arcane.Shared.Fishing.Logistics;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Client.NetworkConfigurator;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Content.Server.Construction.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Atmos;
using Content.Shared.CCVar;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceNetwork;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
    private const string Escrow = "ArcaneFishingPublicRodEscrow";
    private const string EscrowGraph = "ArcaneFishingPublicRodEscrowConstruction";
    private const string EscrowSource = "FishingProjectionEscrowSource", EscrowSink = "FishingProjectionEscrowSink";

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
        => await BuildStationPair(publicVenue: false);

    [Test]
    public async Task OriginalPaidBoardMaterialsBuildFunctionalPublicRodVenueThroughNativeLinks()
        => await BuildStationPair(publicVenue: true);

    private async Task BuildStationPair(bool publicVenue)
    {
        EntityUid service = default, researchServer = default, station = default, board = default;
        EntityUid bench = default, rack = default, pod = default, server = default, forge = default, console = default;
        FishingWorkbenchBoardPrintProbeComponent output = null!;
        // Controlled compact grid, actual attached human and disclosed physical supplies. This is
        // installation, not ordinary WonderBox map acquisition, a purchase, or a domain launch.
        if (publicVenue)
        {
            var admin = Server.ResolveDependency<IAdminManager>();
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CCVars.ConsoleLoginLocal, false);
                admin.ReloadAdmin(ServerSession!);
            });
            var ordinaryActor = false;
            for (var i = 0; i < 240 && !ordinaryActor; i++)
            {
                await RunTicks(2);
                await Server.WaitAssertion(() => ordinaryActor = !admin.IsAdmin(ServerSession!, includeDeAdmin: true));
            }
            Assert.That(ordinaryActor, Is.True);
            await Server.WaitAssertion(() =>
                Assert.That(admin.IsAdmin(ServerSession!, includeDeAdmin: true), Is.False));
        }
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
            if (publicVenue)
                Assert.That(knowledge.GetKnowledgeLevel(SPlayer, engineering), Is.Zero);
            else
            {
                Assert.That(knowledge.EnsureKnowledge(brain!.Value, engineering, 1, popup: false), Is.Not.Null);
                Assert.That(knowledge.GetKnowledgeLevel(SPlayer, engineering), Is.EqualTo(1));
            }
            PlayerCoords = SEntMan.GetNetCoordinates(origin);
            TargetCoords = SEntMan.GetNetCoordinates(origin.Offset(Vector2.UnitX));
            if (publicVenue)
                station = Server.System<ServerStationSystem>().InitializeNewStation(
                    new StationConfig { StationPrototype = "TestStation", StationComponentOverrides = new() },
                    [MapData.Grid.Owner], "Controlled compact fishing construction");
            else
            {
                station = SSpawnAtPosition(null, origin.Offset(-2 * Vector2.UnitX));
                SEntMan.EnsureComponent<StationDataComponent>(station);
                Server.System<ServerStationSystem>().AddGridToStation(station, MapData.Grid.Owner);
            }
            foreach (var coord in new[] { (-2, 0), (-1, 0), (0, 0), (1, 0), (0, 1), (0, -1) })
                SSpawnAtPosition("CableApcExtension", origin.Offset(new Vector2(coord.Item1, coord.Item2)));
            if (publicVenue)
            {
                foreach (var coord in new[] { (-3, 0), (-1, -1), (1, -1), (1, 1), (2, 0) })
                    SSpawnAtPosition("CableApcExtension", origin.Offset(new Vector2(coord.Item1, coord.Item2)));
                SSpawnAtPosition("APCHyperCapacity", origin.Offset(-3 * Vector2.UnitX));
                SSpawnAtPosition("APCHyperCapacity", origin.Offset(2 * Vector2.UnitX));
                service = SSpawnAtPosition("ServiceTechFab", origin.Offset(-Vector2.UnitX));
                // Native infrastructure fixture. BitrunningServerSource has no defaultLinks:
                // these endpoints are within normal 1.5-tile interaction reach for actual wiring below.
                pod = SSpawnAtPosition("Netpod", origin.Offset(-Vector2.UnitY));
                forge = SSpawnAtPosition("Byteforge", origin.Offset(new Vector2(1, -1)));
                console = SSpawnAtPosition("QuantumConsole", origin.Offset(new Vector2(1, 1)));
                server = SSpawnAtPosition("QuantumServer", origin.Offset(new Vector2(-1, -1)));
            }
            else
            {
                SSpawnAtPosition("APCHyperCapacity", origin.Offset(-Vector2.UnitY));
                service = SSpawnAtPosition("ServiceTechFab", origin.Offset(Vector2.UnitY));
            }
            researchServer = SSpawnAtPosition("ResearchAndDevelopmentServer", origin.Offset(-2 * Vector2.UnitX));
            output = SEntMan.AddComponent<FishingWorkbenchBoardPrintProbeComponent>(service);
        });
        if (publicVenue)
        {
            // No EnsureKnowledge in this new path. Learn by actually using the original authored book.
            var book = await HoldFixtureOriginal("BookFabrication");
            await UseInHand();
            await RunTicks(1);
            await AwaitDoAfters();
            await Server.WaitAssertion(() =>
            {
                EntProtoId engineering = "EngineeringKnowledge";
                Assert.That(Server.System<SharedKnowledgeSystem>().GetKnowledgeLevel(SPlayer, engineering), Is.EqualTo(1));
                Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(book));
            });
            await Drop();
        }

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
            if (!publicVenue)
            {
                var materials = Server.System<SharedMaterialStorageSystem>();
                Assert.That(materials.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetSteel1", MapData.GridCoords), service), Is.True);
                for (var i = 0; i < 5; i++)
                    Assert.That(materials.TryInsertMaterialEntity(SPlayer, SSpawnAtPosition("SheetGlass1", MapData.GridCoords), service), Is.True);
                Assert.That(materials.GetMaterialAmount(service, "Steel"), Is.EqualTo(100));
                Assert.That(materials.GetMaterialAmount(service, "Glass"), Is.EqualTo(500));
            }
        });
        if (publicVenue)
        {
            await Server.WaitAssertion(() =>
            {
                TargetCoords = SEntMan.GetNetCoordinates(SComp<TransformComponent>(service).Coordinates);
                Target = SEntMan.GetNetEntity(service);
            });
            var paidSteel = await HoldFixtureOriginal(Steel, 1);
            await Interact();
            await CheckConsumed(paidSteel);
            var paidGlass = await HoldFixtureOriginal(Glass, 5);
            await Interact();
            await CheckConsumed(paidGlass);
            await Server.WaitAssertion(() =>
            {
                var materials = Server.System<SharedMaterialStorageSystem>();
                Assert.That(materials.GetMaterialAmount(service, "Steel"), Is.EqualTo(100));
                Assert.That(materials.GetMaterialAmount(service, "Glass"), Is.EqualTo(500));
            });
        }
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
        if (publicVenue)
        {
            var frameSteel = await HoldFixtureOriginal(Steel, 5);
            await Interact();
            await CheckConsumed(frameSteel);
        }
        else
            await InteractUsing(Steel, 5);
        ClientAssertPrototype("UnfinishedMachineFrame", Target);
        if (publicVenue)
        {
            var wrench = await HoldFixtureOriginal(Wrench);
            await Interact();
            await Server.WaitAssertion(() => Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(wrench)));
            await Drop();
            var cable = await HoldFixtureOriginal(Cable, 1);
            await Interact();
            await CheckConsumed(cable);
        }
        else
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
        EntityUid servo = default, bin = default;
        if (publicVenue)
        {
            servo = await HoldFixtureOriginal(Servo1);
            await Interact();
            bin = await HoldFixtureOriginal(MatterBin1);
            await Interact();
            await Server.WaitAssertion(() =>
                Assert.That(Server.System<SharedContainerSystem>().GetContainer(STarget!.Value, "machine_parts").ContainedEntities,
                    Is.EquivalentTo(new[] { servo, bin })));
            var screwdriver = await HoldFixtureOriginal(Screw);
            await Interact();
            await Server.WaitAssertion(() => Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(screwdriver)));
            await Drop();
        }
        else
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
            if (publicVenue)
                Assert.That(parts, Is.EquivalentTo(new[] { servo, bin }));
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
        if (publicVenue)
        {
            var rackSteel = await HoldFixtureOriginal(Steel, 2);
            await Interact();
            await CheckConsumed(rackSteel);
        }
        else
            await InteractUsing(Steel, 2);
        AssertPrototype(Rack);
        await Server.WaitAssertion(() =>
        {
            rack = STarget!.Value;
            Assert.That(SComp<TransformComponent>(rack).Anchored, Is.True);
            Assert.That(SEntMan.HasComponent<FishingStationRackComponent>(rack), Is.True);
            if (!publicVenue)
            {
                Assert.That(Server.System<SharedDeviceLinkSystem>().ToggleLink(SPlayer, bench, rack,
                    FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort), Is.True);
                Assert.That(Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench).Status,
                    Is.EqualTo(FishingDepotResult.Success));
            }
        });
        if (!publicVenue)
            return;

        // Install all five links through the same normal held multitool and actual native interface.
        // Unlike mapped stations with serialized links, this compact fixture starts unwired.
        var tool = await HoldFixtureOriginal("Multitool");
        await LinkWithTool(tool, server, pod, "BitrunningServerSource", "BitrunningNetpodSink");
        await LinkWithTool(tool, server, forge, "BitrunningServerSource", "BitrunningByteforgeSink");
        await LinkWithTool(tool, server, console, "BitrunningServerSource", "BitrunningConsoleSink");
        await LinkWithTool(tool, bench, rack, FishingDepotSystem.SourcePort, FishingDepotSystem.SinkPort);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<FishingDepotSystem>().GetSnapshot(SPlayer, bench).Status,
                Is.EqualTo(FishingDepotResult.Success));
            Assert.That(Server.System<SharedDeviceLinkSystem>().GetLinkedSinks((bench, SComp<DeviceLinkSourceComponent>(bench)),
                FishingDepotSystem.SourcePort), Is.EquivalentTo(new[] { rack }));
        });
        await Drop();
        await Server.WaitAssertion(() =>
        {
            var origin = MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            TargetCoords = SEntMan.GetNetCoordinates(origin.Offset(Vector2.UnitY));
        });
        await StartConstruction(Escrow);
        var lockerSteel = await HoldFixtureOriginal(Steel, 4);
        await Interact();
        await CheckConsumed(lockerSteel);
        AssertPrototype(Escrow);
        EntityUid escrow = default;
        await Server.WaitAssertion(() =>
        {
            escrow = STarget!.Value;
            Assert.That(SComp<ConstructionComponent>(escrow).Graph.Id, Is.EqualTo(EscrowGraph));
            Assert.That(SComp<ConstructionComponent>(escrow).Node, Is.EqualTo("done"));
            Assert.That(SComp<TransformComponent>(escrow).Anchored, Is.True);
            Assert.That(SComp<TransformComponent>(escrow).ParentUid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(SEntMan.HasComponent<PublicStationFloatEscrowVenueComponent>(escrow), Is.True);
            Assert.That(SComp<EntityStorageComponent>(escrow).Contents.ContainedEntities, Is.Empty);
            Assert.That(Server.System<PrivateStationFloatProjectionSystem>().TryReadPublicVenue(escrow, out _), Is.False,
                "A constructed locker alone must not qualify before its actual native link.");
            Assert.That(SEntMan.Deleted(tool), Is.False);
        });
        await Pickup(SEntMan.GetNetEntity(tool), deleteHeld: false);
        await LinkWithTool(tool, escrow, pod, EscrowSource, EscrowSink);

        var venueReady = false;
        for (var i = 0; i < 40 && !venueReady; i++)
        {
            await RunTicks(8);
            await Server.WaitAssertion(() => venueReady = Server.System<PrivateStationFloatProjectionSystem>().TryReadPublicVenue(escrow, out _));
        }
        Assert.That(venueReady, Is.True);
        await Server.WaitAssertion(() =>
        {
            var stations = Server.System<ServerStationSystem>();
            var power = Server.System<PowerReceiverSystem>();
            var links = Server.System<SharedDeviceLinkSystem>();
            var projection = Server.System<PrivateStationFloatProjectionSystem>();
            Assert.That(projection.TryReadPublicVenue(escrow, out var venue), Is.True);
            Assert.That((venue.Escrow, venue.Pod, venue.Server, venue.Forge, venue.Console, venue.Bench, venue.Rack),
                Is.EqualTo((escrow, pod, server, forge, console, bench, rack)));
            Assert.That((venue.Station, venue.Map, venue.Grid), Is.EqualTo((station, MapData.MapUid, MapData.Grid.Owner)));
            Assert.That(stations.GetLargestGrid(station), Is.EqualTo(MapData.Grid.Owner));
            Assert.That(SComp<StationDataComponent>(station).OwnedGrids, Does.Contain(MapData.Grid.Owner));
            foreach (var endpoint in new[] { escrow, pod, server, forge, console, bench, rack })
            {
                Assert.That(stations.GetOwningStation(endpoint), Is.EqualTo(station));
                Assert.That(SComp<TransformComponent>(endpoint).Anchored, Is.True);
                Assert.That(SComp<TransformComponent>(endpoint).MapUid, Is.EqualTo(MapData.MapUid));
                Assert.That(SComp<TransformComponent>(endpoint).GridUid, Is.EqualTo(MapData.Grid.Owner));
            }
            foreach (var poweredEndpoint in new[] { service, researchServer, pod, server, forge, console, bench })
                Assert.That(power.IsPowered(poweredEndpoint), Is.True);
            Assert.That(links.GetLinkedSinks((escrow, SComp<DeviceLinkSourceComponent>(escrow)), EscrowSource),
                Is.EquivalentTo(new[] { pod }));
            Assert.That(links.GetLinks(escrow, pod).Contains((EscrowSource, EscrowSink)), Is.True);
            Assert.That(links.GetLinks(server, pod).Contains(("BitrunningServerSource", "BitrunningNetpodSink")), Is.True);
            Assert.That(links.GetLinks(server, forge).Contains(("BitrunningServerSource", "BitrunningByteforgeSink")), Is.True);
            Assert.That(links.GetLinks(server, console).Contains(("BitrunningServerSource", "BitrunningConsoleSink")), Is.True);
            Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
            Assert.That(SComp<QuantumServerComponent>(server).LinkedByteforge, Is.EqualTo(forge));
            Assert.That(SComp<QuantumServerComponent>(server).State, Is.EqualTo(BitrunningServerState.Ready));
            Assert.That(Server.System<ResearchSystem>().TryGetClientServer(bench, out var linkedResearch, out _), Is.True);
            Assert.That(linkedResearch, Is.EqualTo(researchServer));
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.GetContainer(bench, "machine_board").ContainedEntities, Is.EquivalentTo(new[] { board }));
            Assert.That(containers.GetContainer(bench, "machine_parts").ContainedEntities, Is.EquivalentTo(new[] { servo, bin }));
            Assert.That(containers.GetContainer(escrow, "entity_storage"), Is.SameAs(SComp<EntityStorageComponent>(escrow).Contents));
            Assert.That(SComp<EntityStorageComponent>(escrow).Contents.ContainedEntities, Is.Empty);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(tool));
            Assert.That(Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession!, includeDeAdmin: true), Is.False);
            var lathe = Server.System<Content.Server.Lathe.LatheSystem>();
            Assert.That(lathe.TryGetAvailableRecipes(bench, out var available), Is.True);
            foreach (var starter in new[] { "ArcaneFishingRig", "ArcaneFishingBodyWood", "ArcaneFishingTackleReelOpenSpin",
                         "ArcaneFishingTackleLineMono", "ArcaneFishingTackleHookBarbed", "ArcaneFishingTackleFloatPear" })
                Assert.That(available.Contains(starter), Is.True);
        });

        async Task<EntityUid> HoldFixtureOriginal(string prototype, int quantity = 1)
        {
            await Server.WaitAssertion(() => Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null));
            var net = await PlaceInHands(prototype, quantity);
            EntityUid original = default;
            await Server.WaitAssertion(() =>
            {
                original = ToServer(net);
                Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(original));
                if (SEntMan.TryGetComponent<StackComponent>(original, out var stack))
                    Assert.That(stack.Count, Is.EqualTo(quantity));
            });
            return original;
        }
        async Task CheckConsumed(EntityUid original)
        {
            await RunTicks(5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(original), Is.True);
                Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);
            });
        }
        async Task LinkWithTool(EntityUid original, EntityUid sourceUid, EntityUid sinkUid, string sourcePort, string sinkPort)
        {
            await RunTicks(40);
            EntityCoordinates sourceCoords = default, sinkCoords = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(original));
                sourceCoords = SComp<TransformComponent>(sourceUid).Coordinates;
                sinkCoords = SComp<TransformComponent>(sinkUid).Coordinates;
                Assert.That(Server.System<SharedDeviceLinkSystem>().GetLinks(sourceUid, sinkUid), Is.Empty);
            });
            await Interact(sourceUid, sourceCoords, awaitDoAfters: false);
            await Interact(sinkUid, sinkCoords, awaitDoAfters: false);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(original, NetworkConfiguratorUiKey.Link, SPlayer), Is.True));
            Button source = null!, sink = null!, done = null!;
            await Client.WaitAssertion(() =>
            {
                var menu = GetWindow<NetworkConfiguratorLinkMenu>();
                var sourceName = Loc.GetString(Client.ProtoMan.Index<SourcePortPrototype>(sourcePort).Name);
                var sinkName = Loc.GetString(Client.ProtoMan.Index<SinkPortPrototype>(sinkPort).Name);
                // Some actual ports share one localized label; the native selector separates source and sink columns.
                source = Descendants(menu.FindControl<BoxContainer>("ButtonContainerLeft")).OfType<Button>()
                    .Single(button => button.VisibleInTree && button.Text == sourceName);
                sink = Descendants(menu.FindControl<BoxContainer>("ButtonContainerRight")).OfType<Button>()
                    .Single(button => button.VisibleInTree && button.Text == sinkName);
                Assert.That(!source.Disabled && !sink.Disabled, Is.True);
            });
            await ClickControl(source);
            await ClickControl(sink);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => done = Descendants(GetWindow<NetworkConfiguratorLinkMenu>()).OfType<Button>()
                .Single(button => button.VisibleInTree && button.Text == Loc.GetString("signal-port-selector-menu-done")));
            await ClickControl(done);
            await RunTicks(20);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SUiSys.IsUiOpen(original, NetworkConfiguratorUiKey.Link, SPlayer), Is.False);
                Assert.That(Server.System<SharedDeviceLinkSystem>().GetLinks(sourceUid, sinkUid).Contains((sourcePort, sinkPort)), Is.True);
            });
        }
        static IEnumerable<Control> Descendants(Control root)
        {
            foreach (var child in root.Children)
            {
                yield return child;
                foreach (var nested in Descendants(child))
                    yield return nested;
            }
        }
    }
}
