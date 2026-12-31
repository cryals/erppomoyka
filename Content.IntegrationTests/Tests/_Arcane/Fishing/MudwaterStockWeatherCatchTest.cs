// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Globalization;
using Robust.Shared.Localization;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Client.Gameplay;
using Content.Arcane.Common.Bitrunning.Components;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Server.Fishing.Weather;
using Content.Arcane.Shared.Fishing.Weather;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Arcane.Shared.Bitrunning;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Content.Shared.DeviceLinking;
using Content.Shared.Interaction;
using Content.Shared.Input;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Mind;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.Input;
using Robust.Shared.Physics.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Uses the actual catalog Mudwater route, original loaners and stock
/// water tables. No substituted water, accelerated bite, or forced species.
/// </summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class MudwaterStockWeatherCatchTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, InLobby = true, DummyTicker = false, Dirty = true, Fresh = true, Destructive = true, ServerSeed = 47301, Map = PoolManager.TestMap };

    [TestCase(FishingWeather.Clear, 0f, "ArcaneMudwaterSummerBendFishingWater", 11.5f, 21.5f, 15.5f)]
    [TestCase(FishingWeather.Wind, 0.035f, "ArcaneMudwaterSummerBendFishingWater", 11.5f, 21.5f, 15.5f)]
    [TestCase(FishingWeather.Rain, 0.11f, "ArcaneMudwaterPikeShoalFishingWater", 10.5f, 6.5f, 14.5f)]
    public async Task OriginalLoanerOnMudwaterPilotWaterSendsCircularViewAndAwardsRealFish(
        FishingWeather kind,float pressure,string expectedWater, float originX, float originY, float aimX)
    {
        FishingWeatherSchedule model = null!;
        var ticker = SEntMan.System<ServerGameTicker>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(ServerSession!.AttachedEntity,Is.Null);
            ticker.Paused=true;
            model = MudwaterStockWeatherFixture.AssertStock(SProtoMan);
        });
        var selectedRound=0;
        for (var i=0;i<=24;i++)
        {
            var ready=false;
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(ticker.ReadyPlayerCount(),Is.Zero);
                Assert.That(ServerSession!.AttachedEntity,Is.Null);
                var id=ticker.RoundId;
                var seed=unchecked((uint)id);
                ready=model.GetConditions(TimeSpan.FromSeconds(10),seed).Weather==kind &&
                    model.GetConditions(TimeSpan.FromSeconds(80),seed).Weather==kind;
                if (ready) selectedRound=id;
                else if (i<24)
                {
                    ticker.RestartRound();
                    ticker.Paused=true;
                    Assert.That(ticker.RoundId,Is.GreaterThan(id));
                }
            });
            if (ready) break;
            await Pair.RunTicksSync(3);
        }
        Assert.That(selectedRound,Is.Positive,$"No actual stock {kind} window in 24 ordinary lobby restarts.");
        TestContext.WriteLine($"Actual stock Missouri weather round ID: {selectedRound}, {kind}");
        await Server.WaitAssertion(() =>
        {
            ticker.Paused=false;
            ticker.SetGamePreset("sandbox");
            ticker.StartRound(force:true);
            Assert.That(ticker.RunLevel,Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.RoundId,Is.EqualTo(selectedRound));
            Assert.That(ServerSession!.AttachedEntity,Is.Null);
            ticker.PlayerJoinGame(ServerSession!,silent:true);
        });
        await Pair.RunTicksSync(3);
        await Pair.CreateTestMap();
        var environment = SEntMan.System<FishingMapEnvironmentSystem>();
        var atmosphere = SEntMan.System<AtmosphereSystem>();
        FloatBiteTimingProbeComponent probe = null!;
        var quantum = SEntMan.System<QuantumServerSystem>();
        var cycle = SEntMan.System<FloatCycleSystem>();
        var hands = SEntMan.System<SharedHandsSystem>();
        var zones = SEntMan.System<FishingZoneSystem>();
        var transform = SEntMan.System<SharedTransformSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        var session = ServerSession!;
        EntityUid server = default;
        EntityUid grid = default;
        EntityUid actor = default;
        EntityUid rod = default;
        EntityUid lure = default;
        EntityUid pod = default, body = default, domainMap = default, stationMap = default;
        Entity<MindComponent>? createdMind = null;
        EntityUid[] mapLoaners = [];
        var minds = SEntMan.System<SharedMindSystem>();
        var containers = SEntMan.System<SharedContainerSystem>();
        QuantumServerComponent? run = null;
        EntityCoordinates origin = default;
        EntityCoordinates target = default;
        HashSet<EntityUid> baseline = [];
        uint nonce = 0;
        NetEntity netActor = default;
        NetEntity netRod = default;
        MudwaterBaitSlotState reservedBait = default;
        float settledDistance = 0f;
        Vector2 settledActor = default;

        try
        {
            await Server.WaitAssertion(() =>
            {
                var station = TestMap!.GridCoords;
                SetBreathable(TestMap.MapUid); // standard native fixture station atmosphere
                server = SSpawnAtPosition("QuantumServer", station);
                pod = SSpawnAtPosition("Netpod", station.Offset(Vector2.UnitX));
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(server);
                SEntMan.RemoveComponent<ApcPowerReceiverComponent>(pod);
                // Explicit fixture funding only, not a claim of earning shared points.
                SComp<QuantumServerComponent>(server).Points = 1;
                Assert.That(quantum.TryColdBoot(server, "MudwaterRiver"), Is.True);
                run = SComp<QuantumServerComponent>(server);
                domainMap = run.DomainMapUid!.Value;
                SetBreathable(domainMap); // same controlled atmosphere in each weather case, no fish/clock/pressure shortcut
                grid = run.DomainGridUid!.Value;
                Assert.That(run.SpawnCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(7.5f, 24.5f))));
                Assert.That(run.ExitCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(3.5f, 18.5f))));
                Assert.That(run.CacheCoordinates, Is.EqualTo(new EntityCoordinates(grid, new Vector2(3.5f, 22.5f))));
                Assert.That(run.ObjectiveGoal, Is.EqualTo(5));

                var mind = minds.CreateMind(session.UserId, "Mudwater pilot loaner");
                createdMind = mind;
                SEntMan.System<SharedDeviceLinkSystem>().SaveLinks(null, server, pod,
                    [("BitrunningServerSource", "BitrunningNetpodSink")]);
                Assert.That(SComp<NetpodComponent>(pod).LinkedServer, Is.EqualTo(server));
                body = SSpawnAtPosition("MobHuman", station.Offset(Vector2.UnitX));
                stationMap = SComp<TransformComponent>(body).MapUid!.Value;
                minds.TransferTo(mind.Owner, body, mind: mind.Comp);
                Assert.That(session.AttachedEntity, Is.EqualTo(body));
                Assert.That(containers.Insert(body, containers.GetContainer(pod, "netpod-body")), Is.True);
                Assert.That(SComp<NetpodComponent>(pod).Occupant, Is.EqualTo(body));
                Assert.That(quantum.TryConnectRunner(server, pod, body), Is.True);
                actor = session.AttachedEntity!.Value;
                Assert.That(actor, Is.Not.EqualTo(body));
                Assert.That(SComp<AvatarConnectionComponent>(actor).OriginalBody, Is.EqualTo(body));
                Assert.That(SComp<AvatarConnectionComponent>(actor).Server, Is.EqualTo(server));
                Assert.That(run.ActiveConnections, Does.Contain(actor));
                Assert.That(SComp<TransformComponent>(actor).MapUid, Is.EqualTo(domainMap));
                origin = new EntityCoordinates(grid, new Vector2(originX, originY));
                target = new EntityCoordinates(grid, new Vector2(aimX, originY));

                // Real domain load and physical mapped rods; stage a connected
                // participant at the bank for setup, not an admin or test rod.
                var originals = new List<EntityUid>();
                var rods = SEntMan.AllEntityQueryEnumerator<FishingRodComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out var comp, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "ArcaneMudwaterLoanerRod")
                        continue;

                    Assert.That(comp.ExternalCycle, Is.True);
                    Assert.That(SEntMan.HasComponent<MudwaterLoanerRuntimeComponent>(candidate), Is.True);
                    originals.Add(candidate);
                }

                Assert.That(originals, Has.Count.EqualTo(2), "Both original map rods must receive runtime authority.");
                mapLoaners = originals.ToArray();
                rod = originals.Single(uid => SComp<TransformComponent>(uid).Coordinates.Position == new Vector2(4.52f,25.53f));
                netActor = SEntMan.GetNetEntity(actor);
                netRod = SEntMan.GetNetEntity(rod);
                // Actual connected avatar placed at a dry bank for this fishing fixture, not route traversal.
                transform.SetCoordinates(actor, origin);

                // Pick up the original from the rack from a real accessible aisle; stage the actor only.
                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(4.5f, 24.5f)));
                Assert.That(SEntMan.System<SharedInteractionSystem>().InRangeUnobstructed(actor, rod), Is.True);
                Assert.That(hands.TryPickup(actor, rod, animate: false), Is.True);
                transform.SetCoordinates(actor,new EntityCoordinates(grid,new Vector2(5.5f,24.5f)));
                var physicalStock=MudwaterNativeBaitTestSupport.OpenCabin(SEntMan,actor,grid);
                MudwaterNativeBaitTestSupport.Load(SEntMan,actor,rod,physicalStock[0]);
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().TryCaptureUsable(rod,out reservedBait),Is.True);
                transform.SetCoordinates(actor, origin);
                Assert.That(zones.TryGetZone(actor, out _), Is.False);
                run.ActiveConnections.Remove(actor);
                Cast(rod, target);
                Assert.That(cycle.GetState(actor), Is.Null, "An inactive avatar must not cast an issued loaner.");
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                run.ActiveConnections.Add(actor);
                Cast(rod, TestMap.GridCoords);
                Assert.That(cycle.GetState(actor), Is.Null, "An issued loaner cannot cast across maps.");
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                baseline = FishOnMap(grid);

                // Authorized original rod, real closed eastern cell, no lure or fish.
                transform.SetCoordinates(actor, new EntityCoordinates(grid, new Vector2(22.5f, 14.5f)));
                Cast(rod, new EntityCoordinates(grid, new Vector2(22.5f, 18.5f)));
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                Assert.That(run.ObjectivePoints, Is.Zero);
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                transform.SetCoordinates(actor, origin);
            });

            // Let the natural first stock front occur, never assign clock or weather.
            await Pair.RunTicksSync(16);
            var inFullWindow=false;
            for(var i=0;i<80 && !inFullWindow;i++)
            {
                await Server.WaitAssertion(() => inFullWindow=ticker.RoundDuration()>=TimeSpan.FromSeconds(10));
                if (!inFullWindow) await Pair.RunTicksSync(Pair.SecondsToTicks(.25f));
            }
            Assert.That(inFullWindow,Is.True);
            await Server.WaitAssertion(() => Assert.That(ticker.RoundDuration(),Is.LessThan(TimeSpan.FromSeconds(30))));
            await Server.WaitAssertion(() =>
            {
                Assert.That(environment.TryGetConditions(SComp<TransformComponent>(actor).MapID,out var conditions),Is.True);
                Assert.That(conditions.Weather,Is.EqualTo(kind));
                Assert.That(conditions.LinePressure,Is.EqualTo(pressure));
                Assert.That(environment.TryGetConditions(SComp<TransformComponent>(server).MapID,out _),Is.False);
                probe = SEntMan.AddComponent<FloatBiteTimingProbeComponent>(actor);
                probe.Rod = rod;
                Assert.That(SEntMan.System<MudwaterLoanerBaitSystem>().MatchesUsable(reservedBait),Is.True,"Denied earlier casts must not consume or replace the original.");
                Cast(rod, target);
                lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
                Assert.That(SComp<FishingLureComponent>(lure).ExternalCycle, Is.True);
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                nonce = cycle.GetState(actor)!.Value.Nonce;
            });

            var nibble = false;
            var waitingCaption = false;
            ushort? previousWaitingMinute = null;
            string? previousWaitingText = null;
            var waitingMinuteChanged = false;
            var poll = Pair.SecondsToTicks(0.25f);
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !nibble; elapsed += poll)
            {
                await Pair.RunTicksSync(poll);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Not.Null);
                    nibble = cycle.GetState(actor)?.Phase == FloatPhase.Nibble;
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.EqualTo(lure));
                });
                // Observe the actual live circular HUD during a naturally settled cast.
                // The exact time must be the current physical map's replicated sample.
                if (!nibble)
                {
                    await Client.WaitAssertion(() =>
                    {
                        var fishing = CEntMan.System<FloatCycleClientSystem>();
                        if (fishing.CurrentView?.Phase != FloatPhase.Settled ||
                            !fishing.TryGetLocalFishingTime(out var localWeather, out var localMinute))
                            return;
                        var ui = Client.ResolveDependency<IUserInterfaceManager>();
                        var controller = ui.GetUIController<FloatCycleHudController>();
                        controller.FrameUpdate(new FrameEventArgs(0));
                        var panel = ui.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                        var label = panel.Children.OfType<Label>().Single();
                        var caption = FloatCycleHudController.FormatWaitingConditions(localWeather, localMinute);
                        Assert.That(panel.Visible, Is.True);
                        Assert.That(caption, Is.Not.Null);
                        Assert.That(label.Text, Is.EqualTo(caption));
                        if (!waitingCaption)
                        {
                            // Real loaded locale bundles; no fabricated view or time. Restore before
                            // ticking either process, so the existing gameplay fixture stays intact.
                            var locale = Client.ResolveDependency<ILocalizationManager>();
                            var previous = locale.DefaultCulture!;
                            try
                            {
                                foreach (var culture in new[] { "ru-RU", "en-US" })
                                {
                                    locale.SetCulture(CultureInfo.GetCultureInfo(culture));
                                    controller.FrameUpdate(new FrameEventArgs(0));
                                    var first = label.Text;
                                    Assert.That(first, Is.EqualTo(FloatCycleHudController.FormatWaitingConditions(localWeather, localMinute)));
                                    Assert.That(first, Does.StartWith(culture == "ru-RU" ? "Условия ловли" : "Fishing conditions"));
                                    var distance = panel.GetChild(2).Children.OfType<Label>().Single();
                                    var percent = panel.GetChild(1).Children.OfType<Label>().Single();
                                    var firstDistance = distance.Text;
                                    var firstPercent = percent.Text;
                                    controller.FrameUpdate(new FrameEventArgs(0));
                                    Assert.That(label.Text, Is.SameAs(first));
                                    Assert.That(distance.Text, Is.SameAs(firstDistance));
                                    Assert.That(percent.Text, Is.SameAs(firstPercent));
                                }
                            }
                            finally
                            {
                                locale.SetCulture(previous);
                                controller.FrameUpdate(new FrameEventArgs(0));
                            }
                        }
                        var stable = label.Text;
                        controller.FrameUpdate(new FrameEventArgs(0));
                        Assert.That(label.Text, Is.SameAs(stable));
                        if (previousWaitingMinute is { } previousMinute)
                        {
                            if (previousMinute == localMinute)
                                Assert.That(label.Text, Is.SameAs(previousWaitingText));
                            else
                            {
                                Assert.That(label.Text, Is.Not.EqualTo(previousWaitingText));
                                waitingMinuteChanged = true;
                            }
                        }
                        previousWaitingMinute = localMinute;
                        previousWaitingText = label.Text;
                        waitingCaption = true;
                    });
                }
            }

            Assert.That(waitingCaption, Is.True, "A real Settled view must show the local sampled clock before the bite.");
            Assert.That(waitingMinuteChanged, Is.True, "Actual replicated local minutes must update the visible caption.");
            Assert.That(nibble, Is.True, "The original pilot water must produce an actual bite.");
            await Server.WaitAssertion(() =>
            {
                MudwaterNativeBaitTestSupport.Debited(SEntMan,reservedBait);
                Assert.That(probe.SettledAt,Is.Not.Null);
                var sampled = model.GetConditions(probe.SettledAt!.Value-ticker.RoundStartTimeSpan,unchecked((uint)ticker.RoundId));
                Assert.That(sampled.Weather,Is.EqualTo(kind));
                Assert.That((probe.Deadline!.Value-probe.SettledAt!.Value).TotalSeconds,
                    Is.EqualTo(Math.Clamp(20f/(float)sampled.BiteMultiplier,.1f,45f)).Within(.00001));
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.False);
                Assert.That(zones.TryGetZone(lure, out var water), Is.True);
                Assert.That(SComp<MetaDataComponent>(water.Owner).EntityPrototype?.ID, Is.EqualTo(expectedWater));
                Assert.That(SEntMan.HasComponent<ActiveFishingRodComponent>(rod), Is.False);
                Assert.That(SEntMan.HasComponent<ActiveFisherComponent>(actor), Is.False);
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                settledActor = transform.GetWorldPosition(actor);
                settledDistance = Vector2.Distance(settledActor, transform.GetWorldPosition(lure));
                Assert.That(settledDistance, Is.GreaterThan(3f));

                // The exact shared sampling is used by both the authoritative check
                // and the circular client dial. Both marker and target sector move.
                var state = cycle.GetState(actor)!.Value;
                var start = state.NibbleStartedAt;
                var later = start + TimeSpan.FromSeconds(0.5);
                Assert.That(FloatStrikeTiming.Sample(start, start, state.NibbleEndsAt).Position,
                    Is.Not.EqualTo(FloatStrikeTiming.Sample(later, start, state.NibbleEndsAt).Position));
                Assert.That(FloatStrikeTiming.SampleZone(start, start, state.StrikeZoneMin, state.StrikeZoneMax).Min,
                    Is.Not.EqualTo(FloatStrikeTiming.SampleZone(later, start, state.StrikeZoneMin, state.StrikeZoneMax).Min));
            });
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view, Is.Not.Null);
                Assert.That(view!.Nonce, Is.EqualTo(nonce));
                Assert.That(view.Actor, Is.EqualTo(netActor));
                Assert.That(view.Rod, Is.EqualTo(netRod));
                Assert.That(view.Phase, Is.EqualTo(FloatPhase.Nibble));
                Assert.That(view.DistanceTenths, Is.Positive);
                Assert.That(view.StrikeZoneMax, Is.GreaterThan(view.StrikeZoneMin));
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                ui.GetUIController<FloatCycleHudController>().FrameUpdate(new FrameEventArgs(0));
                var panel = ui.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                var label = panel.Children.OfType<Label>().Single();
                Assert.That(label.Text, Is.EqualTo(Loc.GetString("float-fishing-bite")),
                    "The actual Nibble phase replaces the waiting clock, preserving strike clarity.");
                Assert.That(label.Text, Is.Not.EqualTo(previousWaitingText));
                var strikeCaption = label.Text;
                ui.GetUIController<FloatCycleHudController>().FrameUpdate(new FrameEventArgs(0));
                Assert.That(label.Text, Is.SameAs(strikeCaption));
            });

            // Real use-in-hand, not a server shortcut accepting a strike packet.
            var accepted = false;
            for (var i = 0; i < Pair.SecondsToTicks(5.55f) && !accepted; i++)
            {
                await Server.WaitAssertion(() =>
                {
                    var state = cycle.GetState(actor)!.Value;
                    Assert.That(state.Phase, Is.EqualTo(FloatPhase.Nibble));
                    var marker = FloatStrikeTiming.Sample(timing.CurTime, state.NibbleStartedAt, state.NibbleEndsAt);
                    var sector = FloatStrikeTiming.SampleZone(timing.CurTime, state.NibbleStartedAt,
                        state.StrikeZoneMin, state.StrikeZoneMax);
                    if (!FloatStrikeTiming.IsInside(marker.Position, sector.Min, sector.Max))
                        return;

                    Assert.That(hands.TryUseItemInHand(actor), Is.True);
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Strike));
                    accepted = true;
                });
                if (!accepted)
                    await Pair.RunTicksSync(1);
            }

            Assert.That(accepted, Is.True);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().StrikeAcceptedAt, Is.Not.Null));

            // No input during these eight real Fight ticks; isolate the existing physical pressure term.
            float previousLoad=0;
            TimeSpan neutralStart=default;
            await Server.WaitAssertion(() =>
            {
                var state=cycle.GetState(actor)!.Value;
                Assert.That(state.Phase,Is.EqualTo(FloatPhase.Fight));
                previousLoad=state.Tension;
                neutralStart=timing.CurTime;
            });
            await Pair.RunTicksSync(8);
            await Server.WaitAssertion(() =>
            {
                var state=cycle.GetState(actor)!.Value;
                Assert.That(state.Phase,Is.EqualTo(FloatPhase.Fight));
                Assert.That(state.Tension,Is.EqualTo(previousLoad+(pressure-.15)*(timing.CurTime-neutralStart).TotalSeconds).Within(1e-5));
            });

            // Real connected client packets, as used by the wheel/key controls.
            // Their source/UI mapping is verified separately in actual GUI.
            var ready = false;
            var cadence = Pair.SecondsToTicks(0.25f);
            var pulls = 0;
            var releases = 0;
            for (var i = 0; i < 100 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Not.Null);
                    var state = cycle.GetState(actor)!.Value;
                    ready = state.Phase == FloatPhase.Ready;
                    if (!ready)
                    {
                        Assert.That(state.Phase, Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                        intent = state.Tension >= 0.65f ? FloatIntent.Release : FloatIntent.Pull;
                        if (intent == FloatIntent.Pull)
                            pulls++;
                        else
                            releases++;
                    }
                });
                if (ready)
                    break;
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent)));
                await Pair.RunTicksSync(cadence);
            }

            Assert.That(ready, Is.True, "The real pilot water must permit a completed fight.");
            Assert.That(pulls, Is.Positive);
            Assert.That(releases, Is.Positive);
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var view = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                Assert.That(view?.Phase, Is.EqualTo(FloatPhase.Ready));
            });

            await Server.WaitAssertion(() =>
            {
                Assert.That(FishOnMap(grid), Is.EquivalentTo(baseline));
                Assert.That(run!.ObjectivePoints, Is.Zero);
                Assert.That(Vector2.Distance(settledActor, transform.GetWorldPosition(actor)), Is.LessThan(0.1f));
                Assert.That(Vector2.Distance(settledActor, transform.GetWorldPosition(lure)), Is.LessThanOrEqualTo(3f));
                Assert.That(hands.TryUseItemInHand(actor), Is.True);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
                var caught = FishOnMap(grid);
                caught.ExceptWith(baseline);
                Assert.That(caught, Has.Count.EqualTo(1));
                var fish = caught.Single();
                Assert.That(SEntMan.HasComponent<ItemComponent>(fish), Is.True);
                Assert.That(SEntMan.IsQueuedForDeletion(fish), Is.False);
                var actual = SComp<MetaDataComponent>(fish).EntityPrototype!.ID;
                Assert.That(Allowed(expectedWater), Does.Contain(actual));
                hands.TryUseItemInHand(actor);
                Assert.That(run.ObjectivePoints, Is.EqualTo(1));
            });
            await Pair.RunTicksSync(12);
            await Client.WaitAssertion(() =>
            {
                var presentation = CEntMan.System<FloatCycleClientSystem>();
                Assert.That(presentation.CurrentView, Is.Null);
                Assert.That(presentation.LastOutcome, Is.EqualTo(FloatOutcome.Landed));
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                var controller = ui.GetUIController<FloatCycleHudController>();
                controller.FrameUpdate(new FrameEventArgs(0));
                var panel = ui.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                var label = panel.Children.OfType<Label>().Single();
                Assert.That(label.Text, Is.EqualTo(Loc.GetString("float-fishing-caught")));
                var finalCaption = label.Text;
                controller.FrameUpdate(new FrameEventArgs(0));
                Assert.That(label.Text, Is.SameAs(finalCaption));
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(run!.ObjectivePoints, Is.EqualTo(1));
                var caught = FishOnMap(grid);
                caught.ExceptWith(baseline);
                Assert.That(caught, Has.Count.EqualTo(1));
                Assert.That(SEntMan.EntityExists(lure), Is.False);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
                Assert.That(quantum.TryRequestDisconnectAvatar(actor, actor, false), Is.True);
            });
            await Pair.RunTicksSync(Pair.SecondsToTicks(6f));
            await Server.WaitAssertion(() =>
            {
                Assert.That(session.AttachedEntity, Is.EqualTo(body));
                Assert.That(SComp<TransformComponent>(body).MapUid, Is.EqualTo(stationMap));
                Assert.That(run!.ActiveConnections, Does.Not.Contain(actor));
                foreach (var original in mapLoaners)
                    Assert.That(SComp<TransformComponent>(original).MapUid, Is.EqualTo(domainMap));
                Assert.That(quantum.StopDomain((server, run), immediate: true), Is.True);
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(domainMap), Is.True);
                Assert.That(mapLoaners.All(original => SEntMan.Deleted(original)), Is.True);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (run?.DomainMapUid is not null)
                    quantum.StopDomain((server, run), immediate: true);
                if (createdMind is { } mind)
                    minds.WipeMind(mind.Owner, mind.Comp);
                if (pod.IsValid() && !SEntMan.Deleted(pod))
                    SEntMan.DeleteEntity(pod);
            });
        }

        void SetBreathable(EntityUid map)
        {
            var gas = new float[Atmospherics.AdjustedNumberOfGases];
            gas[(int) Gas.Oxygen] = 21.824779f;
            gas[(int) Gas.Nitrogen] = 82.10312f;
            atmosphere.SetMapAtmosphere(map, false, new GasMixture(gas, Atmospherics.T20C));
        }

        void Cast(EntityUid held, EntityCoordinates coordinates)
        {
            var action = new ThrowFishingLureActionEvent { Performer = actor, Target = coordinates };
            SEntMan.EventBus.RaiseLocalEvent(held, action);
        }
    }

    private HashSet<EntityUid> FishOnMap(EntityUid grid)
    {
        var mapUid = SComp<TransformComponent>(grid).MapUid;
        HashSet<EntityUid> result = [];
        var query = SEntMan.AllEntityQueryEnumerator<FishComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == mapUid)
                result.Add(uid);
        }

        return result;
    }

    private static string[] Allowed(string zone) => zone switch
    {
        "ArcaneMudwaterSummerBendFishingWater" =>
        [
            "ArcaneFishLargemouthBass", "ArcaneFishWhiteCrappie", "ArcaneFishGrassPickerel",
        ],
        "ArcaneMudwaterPikeShoalFishingWater" =>
        [
            "ArcaneFishPumpkinseed", "ArcaneFishGrassPickerel", "ArcaneFishLargemouthBass",
            "ArcaneFishChainPickerel", "ArcaneFishWhiteCrappie",
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
}