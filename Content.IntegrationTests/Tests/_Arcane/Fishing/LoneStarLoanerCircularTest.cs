// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Common.CCVar;
using Content.Arcane.Common.Input;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Arcane.Server.Bitrunning.Systems;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Bitrunning.Components;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Audio.Components;
using Robust.Shared.Input;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Uses the actual public Lone Star map, its original loaner rods, and the stock
/// water tables. No substituted water, accelerated bite, or forced species.
/// </summary>
[TestOf(typeof(FloatCycleSystem))]
public sealed class LoneStarLoanerCircularTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, ServerSeed = 47301 };

    [TestCase("ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f)]
    [TestCase("ArcaneLoneStarDamFishingWater", 28.5f, 13.5f, 24.5f)]
    public Task OriginalLoanerOnPublicWaterSendsCircularViewAndAwardsRealFish(
        string expectedWater, float originX, float originY, float aimX)
        => RunOriginalLoaner(expectedWater, originX, originY, aimX, false);

    [Test]
    public Task ReadyKeycapUsesCurrentBindingThemeAndNativeKeyInput()
        => RunOriginalLoaner("ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f, true);

    [TestCase(false)]
    [TestCase(true)]
    public Task TargetEntryAudioAndReboundKeyboardLandActualPublicFish(bool muteOutbound)
        => RunOriginalLoaner("ArcaneLoneStarCoveFishingWater", 7.5f, 11.5f, 11.5f, false, muteOutbound);

    private async Task RunOriginalLoaner(
        string expectedWater, float originX, float originY, float aimX, bool verifyReadyKeycap,
        bool? keyboardCueMuteOutbound = null)
    {
        var verifyKeyboardCue = keyboardCueMuteOutbound.HasValue;
        await Pair.CreateTestMap();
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
        EntityUid? previousAttachment = null;
        QuantumServerComponent? run = null;
        EntityCoordinates origin = default;
        EntityCoordinates target = default;
        HashSet<EntityUid> baseline = [];
        uint nonce = 0;
        NetEntity netActor = default;
        NetEntity netRod = default;
        float settledDistance = 0f;
        Vector2 settledActor = default;
        KeyBindingRegistration[]? originalUseBindings = null;
        bool originalUseModified = false;
        string? originalTheme = null;
        Dictionary<BoundKeyFunction, (bool Modified, KeyBindingRegistration[] Bindings)>? originalCueBindings = null;
        bool originalWheel = false;
        float originalInterfaceVolume = 0f;
        const string TargetEntryPath = "/Audio/UserInterface/click.ogg";
        var cueUids = new HashSet<EntityUid>();
        var expectedCueCount = keyboardCueMuteOutbound == true ? 1 : 2;

        try
        {
            await Server.WaitAssertion(() =>
            {
                server = SSpawnAtPosition(null, TestMap!.GridCoords);
                run = SEntMan.AddComponent<QuantumServerComponent>(server);
                Assert.That(quantum.TryColdBoot(server, "LoneStarLake"), Is.True);
                grid = run.DomainGridUid!.Value;
                origin = new EntityCoordinates(grid, new Vector2(originX, originY));
                target = new EntityCoordinates(grid, new Vector2(aimX, originY));

                // Real domain load and physical mapped rods; stage a connected
                // participant at the bank for setup, not an admin or test rod.
                var originals = new List<EntityUid>();
                var rods = SEntMan.AllEntityQueryEnumerator<FishingRodComponent, TransformComponent, MetaDataComponent>();
                while (rods.MoveNext(out var candidate, out var comp, out var xform, out var metadata))
                {
                    if (xform.GridUid != grid || metadata.EntityPrototype?.ID != "ArcaneLoneStarLoanerRod")
                        continue;

                    Assert.That(comp.ExternalCycle, Is.True);
                    Assert.That(SEntMan.HasComponent<LoneStarLoanerRuntimeComponent>(candidate), Is.True);
                    originals.Add(candidate);
                }

                Assert.That(originals, Has.Count.EqualTo(6), "All six original map rods must receive runtime authority.");
                rod = originals[0];
                actor = SSpawnAtPosition("MobHuman", origin);
                previousAttachment = session.AttachedEntity;
                Server.PlayerMan.SetAttachedEntity(session, actor);
                SEntMan.AddComponent<AvatarConnectionComponent>(actor).Server = server;
                run.ActiveConnections.Add(actor);
                netActor = SEntMan.GetNetEntity(actor);
                netRod = SEntMan.GetNetEntity(rod);

                // Same prototype in the same live domain is not an issued map rod.
                var clone = SSpawnAtPosition("ArcaneLoneStarLoanerRod", origin);
                Assert.That(SEntMan.HasComponent<LoneStarLoanerRuntimeComponent>(clone), Is.False);
                Assert.That(hands.TryPickup(actor, clone, animate: false), Is.True);
                Cast(clone, target);
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(SComp<FishingRodComponent>(clone).FishingLure, Is.Null);
                Assert.That(hands.TryDrop(actor, clone, origin), Is.True);
                SEntMan.DeleteEntity(clone);

                transform.SetCoordinates(rod, origin);
                Assert.That(hands.TryPickup(actor, rod, animate: false), Is.True);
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
            });

            // Allow the real client attachment and held item to replicate.
            await Pair.RunTicksSync(16);
            if (verifyReadyKeycap || verifyKeyboardCue)
            {
                // Same actual gameplay-state setup as InteractionTest; instantiate real HUD controllers.
                var state = Client.ResolveDependency<IStateManager>();
                await Client.WaitPost(() =>
                {
                    if (state.CurrentState is not GameplayState)
                        state.RequestStateChange<GameplayState>();
                });
                await Pair.ReallyBeIdle(5);
                await Client.WaitAssertion(() => Assert.That(state.CurrentState, Is.InstanceOf<GameplayState>()));
            }
            if (verifyKeyboardCue)
            {
                await Client.WaitAssertion(() =>
                {
                    var input = Client.ResolveDependency<IInputManager>();
                    var ui = Client.ResolveDependency<IUserInterfaceManager>();
                    var cfg = Client.ResolveDependency<IConfigurationManager>();
                    Assert.That(input.Enabled, Is.True);
                    Assert.That(ui.KeyboardFocused, Is.Null);
                    Assert.That(ui.ControlFocused, Is.Null);
                    Assert.That(input.AllBindings.Any(b => b.BaseKey is Keyboard.Key.F13 or Keyboard.Key.F14 or Keyboard.Key.F15), Is.False);
                    var functions = new[] { ContentKeyFunctions.UseItemInHand, ArcaneKeyFunctions.FishingPull, ArcaneKeyFunctions.FishingRelease };
                    Assert.That(functions.All(f => input.Contexts.ActiveContext.FunctionExistsHierarchy(f)), Is.True);
                    originalCueBindings = functions.ToDictionary(f => f, f => (Modified: input.IsKeyFunctionModified(f),
                        Bindings: input.GetKeyBindings(f).Select(SnapshotBinding).ToArray()));
                    originalWheel = cfg.GetCVar(ArcaneCVars.FishingMouseWheel);
                    originalInterfaceVolume = cfg.GetCVar(Content.Shared.CCVar.CCVars.InterfaceVolume);
                    cfg.SetCVar(ArcaneCVars.FishingMouseWheel, false);
                    cfg.SetCVar(Content.Shared.CCVar.CCVars.InterfaceVolume, keyboardCueMuteOutbound == true ? 0f : 1f);
                    for (var k = 0; k < functions.Length; k++)
                    {
                        foreach (var b in input.GetKeyBindings(functions[k]).ToArray())
                            input.RemoveBinding(b);
                        input.RegisterBinding(new KeyBindingRegistration
                        {
                            Function = functions[k], BaseKey = new[] { Keyboard.Key.F13, Keyboard.Key.F14, Keyboard.Key.F15 }[k],
                            Type = KeyBindingType.State,
                        });
                    }
                    Assert.That(CEntMan.EntityQuery<AudioComponent>().Any(a => a.FileName == TargetEntryPath), Is.False);
                });
            }
            await Server.WaitAssertion(() =>
            {
                Cast(rod, target);
                lure = SComp<FishingRodComponent>(rod).FishingLure!.Value;
                Assert.That(SEntMan.HasComponent<ThrownItemComponent>(lure), Is.True);
                Assert.That(SComp<FishingLureComponent>(lure).ExternalCycle, Is.True);
                Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Cast));
                nonce = cycle.GetState(actor)!.Value.Nonce;
            });

            var nibble = false;
            var poll = verifyKeyboardCue ? 1 : Pair.SecondsToTicks(0.25f);
            for (var elapsed = 0; elapsed < Pair.SecondsToTicks(45) && !nibble; elapsed += poll)
            {
                await Pair.RunTicksSync(poll);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Not.Null);
                    nibble = cycle.GetState(actor)?.Phase == FloatPhase.Nibble;
                    Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.EqualTo(lure));
                });
            }

            Assert.That(nibble, Is.True, "The original public water must produce an actual bite.");
            await Server.WaitAssertion(() =>
            {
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
                if (verifyReadyKeycap)
                {
                    var ui = Client.ResolveDependency<IUserInterfaceManager>();
                    var hud = ui.GetUIController<FloatCycleHudController>();
                    var panel = ui.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                    var hint = Descendants(panel).OfType<RichTextLabel>().Single(c => c.Name == "FloatCycleFightControls");
                    var input = Client.ResolveDependency<IInputManager>();
                    var config = Client.ResolveDependency<IConfigurationManager>();
                    var oldWheel = config.GetCVar(ArcaneCVars.FishingMouseWheel);
                    string CurrentBind(Robust.Shared.Input.BoundKeyFunction function)
                        => input.TryGetKeyBinding(function, out var bound) && bound != null
                            ? ExpectedDisplay(input, bound)
                            : Loc.GetString("float-fishing-strike-unbound");
                    string Caption(bool wheel) => wheel ? Loc.GetString("float-fishing-fight-wheel") :
                        Loc.GetString("float-fishing-fight-keys",
                            ("pull", CurrentBind(ArcaneKeyFunctions.FishingPull)),
                            ("release", CurrentBind(ArcaneKeyFunctions.FishingRelease)));
                    try
                    {
                        // Actual hidden pre-Fight row tracks changes before it is revealed,
                        // not merely after a successful strike when it can resize the dial.
                        config.SetCVar(ArcaneCVars.FishingMouseWheel, !oldWheel);
                        hud.FrameUpdate(new FrameEventArgs(0));
                        Assert.That(hint.Modulate, Is.EqualTo(Color.Transparent));
                        Assert.That(hint.GetMessage(), Is.EqualTo(Caption(!oldWheel)));
                        config.SetCVar(ArcaneCVars.FishingMouseWheel, oldWheel);
                        hud.FrameUpdate(new FrameEventArgs(0));
                        Assert.That(hint.Modulate, Is.EqualTo(Color.Transparent));
                        Assert.That(hint.GetMessage(), Is.EqualTo(Caption(oldWheel)));
                    }
                    finally
                    {
                        config.SetCVar(ArcaneCVars.FishingMouseWheel, oldWheel);
                    }
                }
            });

            // Real use-in-hand, not a server shortcut accepting a strike packet.
            var accepted = false;
            if (verifyKeyboardCue)
            {
                FloatCycleSnapshot initial = default;
                await Server.WaitAssertion(() =>
                {
                    initial = cycle.GetState(actor)!.Value;
                    Assert.That(initial.NibbleEndsAt - initial.NibbleStartedAt, Is.EqualTo(FloatStrikeTiming.NibbleDuration));
                    var marker = FloatStrikeTiming.Sample(timing.CurTime, initial.NibbleStartedAt, initial.NibbleEndsAt);
                    var zone = FloatStrikeTiming.SampleZone(timing.CurTime, initial.NibbleStartedAt, initial.StrikeZoneMin, initial.StrikeZoneMax);
                    Assert.That(marker.MovingRight, Is.True);
                    Assert.That(marker.Position, Is.LessThan(zone.Min - 0.06f), "An early native press must be well outside the sector.");
                });
                await PressNative(Keyboard.Key.F13);
                await Server.WaitAssertion(() =>
                {
                    var current = cycle.GetState(actor)!.Value;
                    Assert.That(current.Phase, Is.EqualTo(FloatPhase.Nibble));
                    Assert.That(current.Nonce, Is.EqualTo(nonce));
                    Assert.That(current.NibbleStartedAt, Is.EqualTo(initial.NibbleStartedAt));
                    Assert.That(current.NibbleEndsAt, Is.EqualTo(initial.NibbleEndsAt));
                    Assert.That(current.StrikeZoneMin, Is.EqualTo(initial.StrikeZoneMin));
                    Assert.That(current.StrikeZoneMax, Is.EqualTo(initial.StrikeZoneMax));
                });

                var outbound = false;
                var leftOutbound = false;
                var returning = false;
                for (var i = 0; i < Pair.SecondsToTicks(5.55f) && !returning; i++)
                {
                    await Client.WaitAssertion(() =>
                    {
                        var client = CEntMan.System<FloatCycleClientSystem>();
                        var view = client.CurrentView!;
                        Assert.That(view.Nonce, Is.EqualTo(nonce));
                        Assert.That(view.Phase, Is.EqualTo(FloatPhase.Nibble));
                        Assert.That(client.StrikeAcceptedAt, Is.Null);
                        Assert.That(view.NibbleStartedAt, Is.EqualTo(initial.NibbleStartedAt));
                        Assert.That(view.NibbleEndsAt, Is.EqualTo(initial.NibbleEndsAt));
                        Assert.That(view.StrikeZoneMin, Is.EqualTo(initial.StrikeZoneMin));
                        Assert.That(view.StrikeZoneMax, Is.EqualTo(initial.StrikeZoneMax));

                        var t = Client.Timing.CurTime;
                        var marker = FloatStrikeTiming.Sample(t, view.NibbleStartedAt, view.NibbleEndsAt);
                        var zone = FloatStrikeTiming.SampleZone(t, view.NibbleStartedAt, view.StrikeZoneMin, view.StrikeZoneMax);
                        var inside = FloatStrikeTiming.IsInside(marker.Position, zone.Min, zone.Max);
                        var hud = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<FloatCycleHudController>();
                        hud.FrameUpdate(new FrameEventArgs(0));
                        ObserveTargetCues();
                        var count = cueUids.Count;
                        for (var repeated = 0; repeated < 4; repeated++)
                        {
                            hud.FrameUpdate(new FrameEventArgs(0));
                            ObserveTargetCues();
                            Assert.That(cueUids, Has.Count.EqualTo(count), "Repeated frames at the same actual time cannot replay the cue.");
                        }

                        if (inside && marker.MovingRight)
                        {
                            var firstCount = keyboardCueMuteOutbound == true ? 0 : 1;
                            Assert.That(cueUids, Has.Count.EqualTo(firstCount));
                            if (!outbound && keyboardCueMuteOutbound == true)
                            {
                                // Turning the slider up while already inside must not replay the muted edge.
                                Client.ResolveDependency<IConfigurationManager>().SetCVar(Content.Shared.CCVar.CCVars.InterfaceVolume, 1f);
                                hud.FrameUpdate(new FrameEventArgs(0));
                                ObserveTargetCues();
                                Assert.That(cueUids, Is.Empty);
                            }
                            outbound = true;
                        }
                        else if (outbound && !inside)
                        {
                            leftOutbound = true;
                            Assert.That(cueUids, Has.Count.EqualTo(keyboardCueMuteOutbound == true ? 0 : 1));
                        }

                        if (inside && !marker.MovingRight)
                        {
                            Assert.That(outbound && leftOutbound, Is.True);
                            Assert.That(cueUids, Has.Count.EqualTo(expectedCueCount));
                            returning = true;
                        }
                        if (!outbound && !inside)
                            Assert.That(cueUids, Is.Empty);
                    });
                    if (!returning)
                        await Pair.RunTicksSync(1);
                }

                Assert.That(returning, Is.True, "Both real passes through the moving sector must be sampled.");
                // The physical key, not the sampled overlap or sound, is still the only strike.
                await PressNative(Keyboard.Key.F13);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor)?.Phase, Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    Assert.That(SEntMan.EntityQuery<AudioComponent>().Any(a => a.FileName == TargetEntryPath), Is.False);
                    accepted = true;
                });
            }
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

            if (verifyReadyKeycap)
            {
                // The actual public run is now hooked. Update the actual live HUD with
                // the real CVar and registered keys; restore all settings before gameplay resumes.
                await Client.WaitAssertion(() =>
                {
                    var input = Client.ResolveDependency<IInputManager>();
                    var ui = Client.ResolveDependency<IUserInterfaceManager>();
                    var config = Client.ResolveDependency<IConfigurationManager>();
                    var hud = ui.GetUIController<FloatCycleHudController>();
                    Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase,
                        Is.EqualTo(FloatPhase.Strike).Or.EqualTo(FloatPhase.Fight));
                    var panel = ui.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                    var hint = Descendants(panel).OfType<RichTextLabel>().Single(c => c.Name == "FloatCycleFightControls");
                    var oldWheel = config.GetCVar(ArcaneCVars.FishingMouseWheel);
                    var functions = new[] { ArcaneKeyFunctions.FishingPull, ArcaneKeyFunctions.FishingRelease };
                    var saved = functions.ToDictionary(f => f, f => (Modified: input.IsKeyFunctionModified(f),
                        Bindings: input.GetKeyBindings(f).Select(SnapshotBinding).ToArray()));
                    try
                    {
                        config.SetCVar(ArcaneCVars.FishingMouseWheel, true);
                        hud.FrameUpdate(new FrameEventArgs(0));
                        Assert.That(hint.Modulate, Is.EqualTo(Color.White));
                        Assert.That(hint.GetMessage(), Is.EqualTo(Loc.GetString("float-fishing-fight-wheel")));

                        foreach (var function in functions)
                        foreach (var bind in input.GetKeyBindings(function).ToArray())
                            input.RemoveBinding(bind);
                        config.SetCVar(ArcaneCVars.FishingMouseWheel, false);
                        hud.FrameUpdate(new FrameEventArgs(0));
                        var unbound = Loc.GetString("float-fishing-strike-unbound");
                        Assert.That(hint.GetMessage(), Is.EqualTo(Loc.GetString("float-fishing-fight-keys",
                            ("pull", unbound), ("release", unbound))));
                        Assert.That(input.AllBindings.Any(b => b.BaseKey is Keyboard.Key.F14 or Keyboard.Key.F15), Is.False);
                        var pull = input.RegisterBinding(new KeyBindingRegistration
                        {
                            Function = ArcaneKeyFunctions.FishingPull, BaseKey = Keyboard.Key.F14,
                            Type = KeyBindingType.State, Mod1 = Keyboard.Key.Control,
                        });
                        var release = input.RegisterBinding(new KeyBindingRegistration
                        {
                            Function = ArcaneKeyFunctions.FishingRelease, BaseKey = Keyboard.Key.F15,
                            Type = KeyBindingType.State,
                        });
                        hud.FrameUpdate(new FrameEventArgs(0));
                        Assert.That(hint.GetMessage(), Is.EqualTo(Loc.GetString("float-fishing-fight-keys",
                            ("pull", ExpectedDisplay(input, pull)), ("release", ExpectedDisplay(input, release)))));
                    }
                    finally
                    {
                        foreach (var function in functions)
                        {
                            if (!saved[function].Modified)
                                input.ResetBindingsFor(function);
                            else
                            {
                                foreach (var bind in input.GetKeyBindings(function).ToArray())
                                    input.RemoveBinding(bind);
                                foreach (var bind in saved[function].Bindings)
                                    input.RegisterBinding(bind);
                            }
                        }
                        config.SetCVar(ArcaneCVars.FishingMouseWheel, oldWheel);
                    }
                });
            }

            // Real connected client packets, as used by the wheel/key controls.
            // Their source/UI mapping is verified separately in actual GUI.
            var ready = false;
            var cadence = Pair.SecondsToTicks(0.25f);
            if (verifyKeyboardCue)
                Assert.That(cadence, Is.GreaterThan(1), "Native directional witness needs a post-transit simulation tick.");
            var pulls = 0;
            var releases = 0;
            Keyboard.Key? heldDirection = null;
            var observedPull = false;
            var observedRelease = false;
            var pullTicks = 0;
            var releaseTicks = 0;
            var greatestPull = 0f;
            var greatestRelease = 0f;
            for (var i = 0; i < 100 && !ready; i++)
            {
                var intent = FloatIntent.Neutral;
                var beforeReel = 0f;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(cycle.GetState(actor), Is.Not.Null);
                    var state = cycle.GetState(actor)!.Value;
                    beforeReel = state.ReelRemaining;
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
                if (verifyKeyboardCue)
                {
                    // Client directional renewal uses real wall time, not simulation
                    // ticks. Let its existing 250ms limiter elapse without mocking it.
                    await Task.Delay(270);
                    var next = intent == FloatIntent.Pull ? Keyboard.Key.F14 : Keyboard.Key.F15;
                    await Client.WaitPost(() =>
                    {
                        var input = Client.ResolveDependency<IInputManager>();
                        if (heldDirection != next)
                        {
                            if (heldDirection is { } held)
                                input.KeyUp(NativeKey(held));
                            input.KeyDown(NativeKey(next));
                            heldDirection = next;
                        }
                    });
                    await Client.WaitAssertion(() =>
                    {
                        var input = Client.ResolveDependency<IInputManager>();
                        var pull = input.GetKeyBindings(ArcaneKeyFunctions.FishingPull).Single();
                        var release = input.GetKeyBindings(ArcaneKeyFunctions.FishingRelease).Single();
                        var command = CEntMan.System<Robust.Client.GameObjects.InputSystem>().CmdStates;
                        Assert.That(pull.State, Is.EqualTo(next == Keyboard.Key.F14 ? BoundKeyState.Down : BoundKeyState.Up));
                        Assert.That(release.State, Is.EqualTo(next == Keyboard.Key.F15 ? BoundKeyState.Down : BoundKeyState.Up));
                        Assert.That(command.GetState(ArcaneKeyFunctions.FishingPull), Is.EqualTo(pull.State));
                        Assert.That(command.GetState(ArcaneKeyFunctions.FishingRelease), Is.EqualTo(release.State));
                    });
                }
                else
                    await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new FloatCycleInputEvent(nonce, intent)));
                if (verifyKeyboardCue)
                {
                    // Read physical deltas on consecutive real synchronized ticks, not the net
                    // across a reversal. One old Pull tick at 1.7 tiles/s can outweigh several
                    // accepted Release ticks at 0.15 tiles/s. The first server-before-client
                    // transit tick cannot establish the new direction, so only observe it.
                    var previousReel = beforeReel;
                    for (var tick = 0; tick < cadence; tick++)
                    {
                        await Pair.RunTicksSync(1);
                        await Server.WaitAssertion(() =>
                        {
                            var state = cycle.GetState(actor)!.Value;
                            var delta = state.ReelRemaining - previousReel;
                            previousReel = state.ReelRemaining;
                            if (tick == 0)
                                return;
                            if (intent == FloatIntent.Pull)
                            {
                                greatestPull = Math.Max(greatestPull, -delta);
                                if (delta < -0.001f)
                                {
                                    observedPull = true;
                                    pullTicks++;
                                }
                            }
                            else if (intent == FloatIntent.Release)
                            {
                                greatestRelease = Math.Max(greatestRelease, delta);
                                if (delta > 0.001f)
                                {
                                    observedRelease = true;
                                    releaseTicks++;
                                }
                            }
                        });
                    }
                    await Client.WaitAssertion(() =>
                    {
                        ObserveTargetCues();
                        Assert.That(cueUids, Has.Count.EqualTo(expectedCueCount));
                    });
                }
                else
                    await Pair.RunTicksSync(cadence);
            }

            if (verifyKeyboardCue)
            {
                TestContext.WriteLine(FormattableString.Invariant(
                    $"Native direction witness: requested pull/release={pulls}/{releases}; physical ticks={pullTicks}/{releaseTicks}; largest pull/release delta={greatestPull:F6}/{greatestRelease:F6}; cadence={cadence}; ready={ready}"));
                Assert.Multiple(() =>
                {
                    Assert.That(observedPull, Is.True,
                        "The real F14 command must decrease actual server ReelRemaining after transit.");
                    Assert.That(observedRelease, Is.True,
                        "The real F15 command must increase actual server ReelRemaining after transit.");
                });
                await Client.WaitPost(() =>
                {
                    if (heldDirection is { } held)
                        Client.ResolveDependency<IInputManager>().KeyUp(NativeKey(held));
                    heldDirection = null;
                });
            }
            Assert.That(ready, Is.True, "The real public water must permit a completed fight.");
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
                if (!verifyReadyKeycap && !verifyKeyboardCue)
                    Assert.That(hands.TryUseItemInHand(actor), Is.True);
            });
            if (verifyReadyKeycap)
            {
                // Headless native control/binding integration: inspect actual controller children,
                // rebind live and route a real native key event through GameplayState to server.
                await Client.WaitAssertion(() =>
                {
                    var input = Client.ResolveDependency<IInputManager>();
                    var ui = Client.ResolveDependency<IUserInterfaceManager>();
                    var configs = Client.ResolveDependency<IConfigurationManager>();
                    var controller = ui.GetUIController<FloatCycleHudController>();

                    Assert.That(input.Enabled, Is.True);
                    Assert.That(ui.KeyboardFocused, Is.Null);
                    Assert.That(ui.ControlFocused, Is.Null);
                    Assert.That(input.Contexts.ActiveContext.FunctionExistsHierarchy(ContentKeyFunctions.UseItemInHand), Is.True);
                    Assert.That(input.AllBindings.Any(b => b.BaseKey == Keyboard.Key.F13), Is.False);

                    originalTheme = configs.GetCVar(CVars.InterfaceTheme);
                    originalUseModified = input.IsKeyFunctionModified(ContentKeyFunctions.UseItemInHand);
                    originalUseBindings = input.GetKeyBindings(ContentKeyFunctions.UseItemInHand)
                        .Select(SnapshotBinding).ToArray();

                    configs.SetCVar(CVars.InterfaceTheme, "SS14OperativeTheme");
                    controller.FrameUpdate(new FrameEventArgs(0));
                    var panel = ui.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                    var center = Descendants(panel).OfType<PanelContainer>().Single(c => c.Name == "FloatCycleCenterKeycap");
                    var footer = Descendants(panel).OfType<PanelContainer>().Single(c => c.Name == "FloatCycleFooterKeycap");
                    var tension = Descendants(panel).OfType<Label>().Single(c => c.Name == "FloatCycleTension");
                    var distance = Descendants(panel).OfType<Label>().Single(c => c.Name == "FloatCycleDistance");
                    var cue = Descendants(panel).OfType<TextureRect>().Single(c => c.Name == "FloatCycleStrikeCue");
                    var fightHint = Descendants(panel).OfType<RichTextLabel>().Single(c => c.Name == "FloatCycleFightControls");
                    Assert.That(fightHint.Modulate, Is.EqualTo(Color.Transparent));
                    var expectedTexture = Client.ResolveDependency<IResourceCache>()
                        .GetResource<TextureResource>("/Textures/_Arcane/Interface/Fishing/ReelThemes/SS14OperativeTheme-keycap.png",
                            useFallback: false).Texture;

                    Assert.That(panel.Visible, Is.True);
                    Assert.That(panel.Children.OfType<Label>().Single().Text, Is.EqualTo(Loc.GetString("float-fishing-at-shore")));
                    Assert.That(((StyleBoxTexture) center.PanelOverride!).Texture, Is.SameAs(expectedTexture));
                    Assert.That(((StyleBoxTexture) footer.PanelOverride!).Texture, Is.SameAs(expectedTexture));
                    Assert.That(tension.Modulate, Is.EqualTo(Color.Transparent));
                    Assert.That(cue.Modulate, Is.EqualTo(Color.Transparent));

                    // Remove binding: real unbound footer, no overlapping distance.
                    foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.UseItemInHand).ToArray())
                        input.RemoveBinding(binding);
                    controller.FrameUpdate(new FrameEventArgs(0));
                    Assert.That(center.Modulate, Is.EqualTo(Color.Transparent));
                    Assert.That(footer.Modulate, Is.EqualTo(Color.White));
                    Assert.That(footer.Children.OfType<Label>().Single().Text,
                        Is.EqualTo(Loc.GetString("float-fishing-strike-unbound")));
                    Assert.That(distance.Modulate, Is.EqualTo(Color.Transparent));

                    // Wide real chord: use the footer and preserve the selected theme.
                    var wide = input.RegisterBinding(new KeyBindingRegistration
                    {
                        Function = ContentKeyFunctions.UseItemInHand,
                        BaseKey = Keyboard.Key.F13,
                        Mod1 = Keyboard.Key.Control,
                        Mod2 = Keyboard.Key.Shift,
                    });
                    controller.FrameUpdate(new FrameEventArgs(0));
                    Assert.That(center.Modulate, Is.EqualTo(Color.Transparent));
                    Assert.That(footer.Modulate, Is.EqualTo(Color.White));
                    Assert.That(footer.Children.OfType<Label>().Single().Text, Is.EqualTo(ExpectedDisplay(input, wide)));
                    Assert.That(distance.Modulate, Is.EqualTo(Color.Transparent));

                    // Short new binding: actual center keycap, optical-center art and free footer.
                    input.RemoveBinding(wide);
                    var shortBinding = input.RegisterBinding(new KeyBindingRegistration
                    {
                        Function = ContentKeyFunctions.UseItemInHand,
                        BaseKey = Keyboard.Key.F13,
                    });
                    controller.FrameUpdate(new FrameEventArgs(0));
                    Assert.That(center.Modulate, Is.EqualTo(Color.White));
                    Assert.That(footer.Modulate, Is.EqualTo(Color.Transparent));
                    Assert.That(center.Children.OfType<Label>().Single().Text, Is.EqualTo(ExpectedDisplay(input, shortBinding)));
                    Assert.That(center.Children.OfType<Label>().Single().Text, Is.Not.Empty);
                    Assert.That(((StyleBoxTexture) center.PanelOverride!).Texture, Is.SameAs(expectedTexture));
                    Assert.That(distance.Modulate, Is.EqualTo(Color.White));
                    Assert.That(tension.Modulate, Is.EqualTo(Color.Transparent));
                });

                // Keep the real Ready state, actual owner and themed HUD. Exercise the
                // actual separated-chat screen, not screenshot coordinates or a fake layout.
                var previousLayout = string.Empty;
                var previousScale = 0f;
                var previousAutoScale = false;
                SplitContainer.SplitState? previousSplitState = null;
                var previousSplitFraction = 0f;
                var automaticChatLeft175 = 0;
                var automaticSplitFraction175 = 0f;
                await Client.WaitAssertion(() =>
                {
                    var config = Client.ResolveDependency<IConfigurationManager>();
                    var input = Client.ResolveDependency<IInputManager>();
                    previousLayout = config.GetCVar(Content.Shared.CCVar.CCVars.UILayout);
                    previousScale = config.GetCVar(CVars.DisplayUIScale);
                    previousAutoScale = config.GetCVar(CVars.ResAutoScaleEnabled);
                    config.SetCVar(CVars.ResAutoScaleEnabled, false);
                    foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.UseItemInHand).ToArray())
                        input.RemoveBinding(binding);
                    input.RegisterBinding(new KeyBindingRegistration
                    {
                        Function = ContentKeyFunctions.UseItemInHand,
                        BaseKey = Keyboard.Key.F13,
                        Mod1 = Keyboard.Key.Control,
                        Mod2 = Keyboard.Key.Shift,
                        Mod3 = Keyboard.Key.Alt,
                    });
                });
                try
                {
                    foreach (var (layout, scale, manual) in new[]
                    {
                        ("Default", 1f, false), ("Default", 1.75f, false),
                        ("Separated", 1f, false), ("Separated", 1.75f, false), ("Separated", 1.75f, true),
                    })
                    {
                        await Client.WaitPost(() =>
                        {
                            var config = Client.ResolveDependency<IConfigurationManager>();
                            config.SetCVar(Content.Shared.CCVar.CCVars.UILayout, layout == "Default" ? "Separated" : "Default");
                            config.SetCVar(Content.Shared.CCVar.CCVars.UILayout, layout);
                            config.SetCVar(CVars.DisplayUIScale, scale);
                            if (Client.ResolveDependency<IUserInterfaceManager>().ActiveScreen is SeparatedChatGameScreen separated)
                            {
                                var split = separated.FindControl<SplitContainer>("ScreenContainer");
                                if (previousSplitState == null)
                                {
                                    previousSplitState = split.State;
                                    previousSplitFraction = split.SplitFraction;
                                }
                                // Test the actual native Auto layout, without forcing any
                                // width, hiding children or overriding their minimum sizes.
                                split.State = SplitContainer.SplitState.Auto;
                            }
                        });
                        await Pair.RunTicksSync(3);
                        if (manual)
                        {
                            // Same native public resize operation used by the real split;
                            // the engine still honors both children and their minimum sizes.
                            await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().ActiveScreen!
                                .FindControl<SplitContainer>("ScreenContainer").SetSplitFractionOnNextArrange(0.58f));
                            await Pair.RunTicksSync(3);
                        }
                        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>()
                            .GetUIController<FloatCycleHudController>().FrameUpdate(new FrameEventArgs(0)));
                        await Pair.RunTicksSync(2);
                        await Client.WaitAssertion(() =>
                        {
                            var ui = Client.ResolveDependency<IUserInterfaceManager>();
                            if (layout == "Separated")
                                Assert.That(ui.ActiveScreen, Is.TypeOf<SeparatedChatGameScreen>());
                            else
                                Assert.That(ui.ActiveScreen, Is.TypeOf<DefaultGameScreen>());
                            var viewport = ui.ActiveScreen!.GetWidget<MainViewport>()!;
                            var panel = ui.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                            var footer = Descendants(panel).OfType<PanelContainer>().Single(c => c.Name == "FloatCycleFooterKeycap");
                            var glyph = footer.Children.OfType<Label>().Single();
                            Assert.That(panel.UIScale, Is.EqualTo(scale).Within(0.001f));
                            Assert.That(panel.VisibleInTree && viewport.VisibleInTree, Is.True);
                            Assert.That(footer.Modulate, Is.EqualTo(Color.White));
                            Assert.That(viewport.PixelSize.X, Is.Positive);
                            var rootBounds = ui.PopupRoot.GlobalPixelRect;
                            var worldBounds = viewport.GlobalPixelRect;
                            var worldLeft = Math.Max(worldBounds.Left, rootBounds.Left);
                            var worldRight = Math.Min(worldBounds.Right, rootBounds.Right);
                            var worldTop = Math.Max(worldBounds.Top, rootBounds.Top);
                            var worldBottom = Math.Min(worldBounds.Bottom, rootBounds.Bottom);
                            Assert.That(worldRight, Is.GreaterThan(worldLeft));
                            Assert.That(worldBottom, Is.GreaterThan(worldTop));
                            var popupCenter = (rootBounds.Left + rootBounds.Right) / 2f;
                            if (layout == "Separated")
                            {
                                var screen = (SeparatedChatGameScreen) ui.ActiveScreen!;
                                var split = screen.FindControl<SplitContainer>("ScreenContainer");
                                var chat = screen.FindControl<PanelContainer>("SeparatedChatPanel");
                                Assert.That(split.State, Is.EqualTo(manual ? SplitContainer.SplitState.Manual : SplitContainer.SplitState.Auto));
                                Assert.That(chat.VisibleInTree, Is.True);
                                var chatBounds = chat.GlobalPixelRect;
                                // Prove actual visible chat, even if its minimum-size panel
                                // overlaps the world or extends beyond the headless window.
                                Assert.That(Math.Min(chatBounds.Right, rootBounds.Right) - Math.Max(chatBounds.Left, rootBounds.Left), Is.Positive);
                                Assert.That(Math.Min(chatBounds.Bottom, worldBottom) - Math.Max(chatBounds.Top, worldTop), Is.Positive);
                                Assert.That(chatBounds.Left, Is.GreaterThan(worldLeft));
                                Assert.That(chatBounds.Left, Is.LessThan(rootBounds.Right));
                                if (scale > 1f && !manual)
                                {
                                    automaticChatLeft175 = chatBounds.Left;
                                    automaticSplitFraction175 = split.SplitFraction;
                                }
                                if (manual)
                                {
                                    Assert.That(automaticChatLeft175, Is.Positive);
                                    Assert.That(Math.Abs(chatBounds.Left - automaticChatLeft175), Is.GreaterThan(10),
                                        "The actual manual resize must move the visible chat boundary.");
                                    Assert.That(Math.Abs(split.SplitFraction - automaticSplitFraction175), Is.GreaterThan(0.01f));
                                }
                                if (scale == 1f)
                                {
                                    var viewportCenter = (worldBounds.Left + worldBounds.Right) / 2f;
                                    Assert.That(Math.Abs(viewportCenter - popupCenter), Is.GreaterThan(10f), "True native world/chat split at 100%.");
                                    Assert.That(worldBounds.Right, Is.LessThanOrEqualTo(chatBounds.Left + 2), "Normal split at 100% does not overlap.");
                                }
                                // The right-hand chat is opaque and painted after the world.
                                // Do not demand that the unrelated global split fit at 175%.
                                worldRight = Math.Min(worldRight, chatBounds.Left);
                                Assert.That(worldRight, Is.GreaterThan(worldLeft));
                                Assert.That(Math.Abs((worldLeft + worldRight) / 2f - popupCenter), Is.GreaterThan(10f));
                                TestContext.Progress.WriteLine($"HUD native {layout}/{scale}/{split.State}: root={rootBounds}, viewport={worldBounds}, visible chat={chatBounds}, usable world X={worldLeft}..{worldRight}, panel={panel.GlobalPixelRect}.");
                            }
                            var panelCenter = panel.GlobalPixelPosition.X + panel.PixelSize.X / 2f;
                            Assert.That(panelCenter, Is.EqualTo((worldLeft + worldRight) / 2f).Within(2f), "Fishing dial is centered on the actual visible world, not covered chat.");
                            Assert.That(glyph.Size.X, Is.GreaterThanOrEqualTo(glyph.DesiredSize.X - 0.5f));
                            // When the real visible world has room, keep the full instrument within it.
                            if (panel.PixelSize.X <= worldRight - worldLeft)
                            {
                                Assert.That(panel.GlobalPixelPosition.X, Is.GreaterThanOrEqualTo(worldLeft - 2));
                                Assert.That(panel.GlobalPixelPosition.X + panel.PixelSize.X, Is.LessThanOrEqualTo(worldRight + 2));
                            }
                            Assert.That(glyph.GlobalPixelPosition.X, Is.GreaterThanOrEqualTo(footer.GlobalPixelPosition.X));
                            Assert.That(glyph.GlobalPixelPosition.X + glyph.PixelSize.X,
                                Is.LessThanOrEqualTo(footer.GlobalPixelPosition.X + footer.PixelSize.X + 1));
                        });
                    }
                }
                finally
                {
                    await Client.WaitPost(() =>
                    {
                        var config = Client.ResolveDependency<IConfigurationManager>();
                        var input = Client.ResolveDependency<IInputManager>();
                        if (previousSplitState is { } splitState &&
                            Client.ResolveDependency<IUserInterfaceManager>().ActiveScreen is SeparatedChatGameScreen separated)
                        {
                            var split = separated.FindControl<SplitContainer>("ScreenContainer");
                            if (splitState == SplitContainer.SplitState.Manual)
                                split.SetSplitFractionOnNextArrange(previousSplitFraction);
                            else
                                split.State = splitState;
                        }
                        config.SetCVar(Content.Shared.CCVar.CCVars.UILayout, previousLayout);
                        config.SetCVar(CVars.ResAutoScaleEnabled, previousAutoScale);
                        config.SetCVar(CVars.DisplayUIScale, previousScale);
                        foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.UseItemInHand).ToArray())
                            input.RemoveBinding(binding);
                        input.RegisterBinding(new KeyBindingRegistration
                        {
                            Function = ContentKeyFunctions.UseItemInHand,
                            BaseKey = Keyboard.Key.F13,
                        });
                    });
                }
                await Pair.RunTicksSync(3);
                await Client.WaitAssertion(() =>
                {
                    var ui = Client.ResolveDependency<IUserInterfaceManager>();
                    Assert.That(ui.KeyboardFocused, Is.Null);
                    Assert.That(ui.ControlFocused, Is.Null);
                    Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView?.Phase, Is.EqualTo(FloatPhase.Ready));
                });
                await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(ReadyKey()));
                await Pair.RunTicksSync(1);
                await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(ReadyKey()));
                await Pair.RunTicksSync(8);
            }
            if (verifyKeyboardCue)
                await PressNative(Keyboard.Key.F13, afterReleaseTicks: 8);
            await Server.WaitAssertion(() =>
            {
                Assert.That(cycle.GetState(actor), Is.Null);
                Assert.That(run!.ObjectivePoints, Is.EqualTo(1));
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
                if (verifyKeyboardCue)
                {
                    ObserveTargetCues();
                    Assert.That(cueUids, Has.Count.EqualTo(expectedCueCount));
                }
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(run!.ObjectivePoints, Is.EqualTo(1));
                var caught = FishOnMap(grid);
                caught.ExceptWith(baseline);
                Assert.That(caught, Has.Count.EqualTo(1));
                Assert.That(SEntMan.EntityExists(lure), Is.False);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
            });
        }
        finally
        {
            if (originalCueBindings != null)
            {
                await Client.WaitPost(() =>
                {
                    var input = Client.ResolveDependency<IInputManager>();
                    var cfg = Client.ResolveDependency<IConfigurationManager>();
                    input.ReleaseAllKeys();
                    foreach (var (function, saved) in originalCueBindings)
                    {
                        if (!saved.Modified)
                            input.ResetBindingsFor(function);
                        else
                        {
                            foreach (var bind in input.GetKeyBindings(function).ToArray())
                                input.RemoveBinding(bind);
                            foreach (var bind in saved.Bindings)
                                input.RegisterBinding(bind);
                        }
                    }
                    cfg.SetCVar(ArcaneCVars.FishingMouseWheel, originalWheel);
                    cfg.SetCVar(Content.Shared.CCVar.CCVars.InterfaceVolume, originalInterfaceVolume);
                });
            }
            if (originalUseBindings != null || originalTheme != null)
            {
                await Client.WaitPost(() =>
                {
                    var input = Client.ResolveDependency<IInputManager>();
                    input.ReleaseAllKeys();
                    if (originalUseBindings != null)
                    {
                        if (!originalUseModified)
                        {
                            input.ResetBindingsFor(ContentKeyFunctions.UseItemInHand);
                        }
                        else
                        {
                            foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.UseItemInHand).ToArray())
                                input.RemoveBinding(binding);
                            foreach (var binding in originalUseBindings)
                                input.RegisterBinding(binding);
                        }
                    }
                    if (originalTheme != null)
                        Client.ResolveDependency<IConfigurationManager>().SetCVar(CVars.InterfaceTheme, originalTheme);
                });
            }
            await Server.WaitPost(() =>
            {
                if (actor != default && session.AttachedEntity == actor)
                    Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
                if (run?.DomainMapUid is not null)
                {
                    run.ActiveConnections.Remove(actor);
                    quantum.StopDomain((server, run), immediate: true);
                }
            });
        }

        void ObserveTargetCues()
        {
            var query = CEntMan.AllEntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out var audio))
            {
                if (audio.FileName != TargetEntryPath)
                    continue;
                Assert.That(audio.Global, Is.True);
                Assert.That(audio.Params.Volume, Is.EqualTo(-8f).Within(0.001f));
                cueUids.Add(uid);
            }
        }

        async Task PressNative(Keyboard.Key key, int afterReleaseTicks = 2)
        {
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyDown(NativeKey(key)));
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() => Client.ResolveDependency<IInputManager>().KeyUp(NativeKey(key)));
            await Pair.RunTicksSync(afterReleaseTicks);
        }

        void Cast(EntityUid held, EntityCoordinates coordinates)
        {
            var action = new ThrowFishingLureActionEvent { Performer = actor, Target = coordinates };
            SEntMan.EventBus.RaiseLocalEvent(held, action);
        }
    }

    private static string ExpectedDisplay(IInputManager input, IKeyBinding binding)
    {
        // Headless input deliberately provides empty OS key names. Real GUI retains its
        // native string; both use the same registered hardware key IDs when unavailable.
        var keys = new[] { binding.Mod3, binding.Mod2, binding.Mod1, binding.BaseKey }
            .Where(k => k != Keyboard.Key.Unknown).ToArray();
        if (keys.All(k => !string.IsNullOrWhiteSpace(input.GetKeyName(k))))
            return binding.GetKeyString();
        return string.Join("+", keys.Select(k =>
        {
            var name = input.GetKeyName(k);
            return string.IsNullOrWhiteSpace(name) ? k.ToString() : name;
        }));
    }

    private static KeyEventArgs ReadyKey() => NativeKey(Keyboard.Key.F13);

    private static KeyEventArgs NativeKey(Keyboard.Key key)
        => new(key, false, false, false, false, false, 0);

    private static KeyBindingRegistration SnapshotBinding(IKeyBinding binding)
        => new()
        {
            Function = binding.Function,
            Type = binding.BindingType,
            BaseKey = binding.BaseKey,
            Mod1 = binding.Mod1,
            Mod2 = binding.Mod2,
            Mod3 = binding.Mod3,
            Priority = binding.Priority,
            CanFocus = binding.CanFocus,
            CanRepeat = binding.CanRepeat,
            AllowSubCombs = binding.AllowSubCombs,
            CommandWhenUIFocused = binding.CommandWhenUIFocused,
        };

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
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
        "ArcaneLoneStarCoveFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishGoldenShiner",
            "ArcaneFishGrassPickerel", "ArcaneFishGreenSunfish", "ArcaneFishRedearSunfish",
            "ArcaneFishSpottedBass", "ArcaneFishWhiteCrappie",
        ],
        "ArcaneLoneStarDamFishingWater" =>
        [
            "ArcaneFishBlacktailShiner", "ArcaneFishBluegill", "ArcaneFishChannelCatfish",
            "ArcaneFishGreenSunfish", "ArcaneFishRedearSunfish", "ArcaneFishSmallmouthBuffalo",
            "ArcaneFishWhiteCrappie",
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
}
