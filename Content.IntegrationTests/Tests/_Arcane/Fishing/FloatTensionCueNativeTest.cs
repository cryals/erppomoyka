#nullable enable
using System.Linq;
using Content.Arcane.Client.Fishing;
using Content.Arcane.Server.Fishing;
using Content.Arcane.Shared.Fishing;
using Content.Goobstation.Shared.Fishing.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Real owner transport, HUD and client AudioComponents with controlled server
/// presentation samples. These are not a simulated fish catch or a speaker test.
/// </summary>
[TestOf(typeof(FloatCycleHudController))]
public sealed class FloatTensionCueNativeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SlackWarningIsLocalDistinctRearmedAndMutedWithoutControllingTheRod()
    {
        const string lowPath = "/Audio/Machines/beep.ogg";
        const string highPath = "/Audio/Machines/twobeep.ogg";
        const uint firstNonce = 7001;
        const uint secondNonce = 7002;
        const uint foreignNonce = 7003;
        var gainCVar = Content.Shared.CCVar.CCVars.InterfaceVolume;
        var samples = new List<FloatCycleViewEvent>();
        var low = new Dictionary<EntityUid, float>();
        var high = new Dictionary<EntityUid, float>();
        NetEntity rod = default;
        NetEntity foreign = default;
        EntityUid serverRod = default;
        var originalGain = 1f;
        var listening = false;
        EventHandler<object> capture = (_, message) =>
        {
            if (message is FloatCycleViewEvent sample)
                samples.Add(sample);
        };

        try
        {
            await Server.WaitAssertion(() =>
            {
                var origin = SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates;
                serverRod = SEntMan.SpawnEntity("ArcaneFishingRig", origin);
                rod = SEntMan.GetNetEntity(serverRod);
                foreign = SEntMan.GetNetEntity(SEntMan.SpawnEntity("MobHuman", origin));
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, serverRod, animate: false), Is.True);
                Assert.That(SEntMan.System<FloatCycleSystem>().GetState(SPlayer), Is.Null);
            });
            await RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var config = Client.ResolveDependency<IConfigurationManager>();
                originalGain = config.GetCVar(gainCVar);
                CEntMan.EntityNetManager!.ReceivedSystemMessage += capture;
                listening = true;
                config.SetCVar(gainCVar, 1f);
                Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView, Is.Null);
                FrameAndObserve();
                Assert.That(low, Is.Empty);
                Assert.That(high, Is.Empty);
            });

            // Explicitly deliver the other actor's view to this channel. Its actual
            // arrival is observed, but it cannot create or replace the owner HUD.
            await Send(10, actor: foreign, nonce: foreignNonce);
            Assert.That(low, Is.Empty);
            await Send(10, FloatPhase.Cast);
            await Send(10, FloatPhase.Strike);
            await Send(10, presentation: FloatLinePresentation.PassiveRetrieve);
            await Send(10, presentation: FloatLinePresentation.PassiveMeasuredLoad);
            await Send(25);
            Assert.That(low, Is.Empty);
            Assert.That(high, Is.Empty);

            await Send(24);
            Assert.That(low, Has.Count.EqualTo(1));
            Assert.That(low.Values.Single(), Is.EqualTo(-8f).Within(0.001f));
            var firstAt = Client.Timing.CurTime;
            await Send(24); // A new server heartbeat with unchanged slack.
            await Send(23);
            await Send(36);
            await Send(24);
            Assert.That(Client.Timing.CurTime - firstAt, Is.LessThan(TimeSpan.FromSeconds(1.5)),
                "The acknowledged new slack crossing must actually be inside the cooldown.");
            Assert.That(low, Has.Count.EqualTo(1));

            await ObserveThroughCooldown();
            await Send(23); // The suppressed edge cannot replay when the interval expires.
            await Send(35);
            await Send(24); // 35% is not sufficient recovery.
            Assert.That(low, Has.Count.EqualTo(1));
            await Send(36);
            await Send(24);
            Assert.That(low, Has.Count.EqualTo(2));

            // The high cue is still its original distinct path and full gain.
            await Send(73);
            Assert.That(low, Has.Count.EqualTo(2));
            Assert.That(high, Has.Count.EqualTo(1));
            Assert.That(high.Values.Single(), Is.EqualTo(-8f).Within(0.001f));
            await Send(74);
            Assert.That(high, Has.Count.EqualTo(1));
            await ObserveThroughCooldown();
            await Send(40);

            await SetGain(0f);
            await Send(24);
            Assert.That(low, Has.Count.EqualTo(2));
            await SetGain(0.5f);
            await Send(23);
            Assert.That(low, Has.Count.EqualTo(2), "Unmuting inside slack cannot replay the muted edge.");
            await SetGain(0f);
            await Send(73);
            Assert.That(high, Has.Count.EqualTo(2), "The prior high-tension warning is not muted by this slider.");
            Assert.That(high.Values.All(v => Math.Abs(v + 8f) < 0.001f), Is.True);
            await SetGain(0.5f);
            await ObserveThroughCooldown();
            await Send(24);
            var reduced = -8f + SharedAudioSystem.GainToVolume(0.5f);
            Assert.That(low, Has.Count.EqualTo(3));
            Assert.That(low.Values.Count(v => Math.Abs(v - reduced) < 0.001f), Is.EqualTo(1));

            // Even while latched, a foreign view cannot replace the local session
            // or reset its warning. A new accepted owner nonce does reset it.
            await Send(10, actor: foreign, nonce: foreignNonce);
            await Send(23);
            Assert.That(low, Has.Count.EqualTo(3));
            await Send(10, FloatPhase.Ready);
            await Send(10, FloatPhase.Cast, nonce: secondNonce);
            await Send(24, nonce: secondNonce);
            Assert.That(low, Has.Count.EqualTo(4));
            Assert.That(low.Values.Count(v => Math.Abs(v - reduced) < 0.001f), Is.EqualTo(2));
            Assert.That(high, Has.Count.EqualTo(2));

            await End(secondNonce);
            await Client.WaitAssertion(() => Assert.That(CEntMan.System<FloatCycleClientSystem>().CurrentView, Is.Null));
            await ObserveThroughCooldown();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityQuery<AudioComponent>().Any(a => a.FileName == lowPath || a.FileName == highPath), Is.False);
                Assert.That(SEntMan.System<FloatCycleSystem>().GetState(SPlayer), Is.Null);
                Assert.That(SEntMan.GetComponent<FishingRodComponent>(serverRod).FishingLure, Is.Null);
                Assert.That(SEntMan.System<SharedHandsSystem>().IsHolding(SPlayer, serverRod), Is.True);
            });
        }
        finally
        {
            if (listening)
            {
                // Clear even an assertion-interrupted controlled view on the pooled client.
                await End(firstNonce);
                await End(secondNonce);
                await End(foreignNonce);
                await Client.WaitPost(() =>
                {
                    CEntMan.EntityNetManager!.ReceivedSystemMessage -= capture;
                    Client.ResolveDependency<IConfigurationManager>().SetCVar(gainCVar, originalGain);
                });
            }
        }

        async Task SetGain(float gain)
            => await Client.WaitPost(() => Client.ResolveDependency<IConfigurationManager>().SetCVar(gainCVar, gain));

        async Task Send(byte tension, FloatPhase phase = FloatPhase.Fight,
            FloatLinePresentation presentation = FloatLinePresentation.Ordinary,
            NetEntity? actor = null, uint nonce = firstNonce)
        {
            var targetActor = actor ?? Player;
            FloatCycleViewEvent? previous = null;
            var receivedBefore = 0;
            await Client.WaitPost(() =>
            {
                previous = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                receivedBefore = samples.Count;
            });
            await Server.WaitPost(() => SEntMan.EntityNetManager!.SendSystemNetworkMessage(
                new FloatCycleViewEvent(nonce, targetActor, rod, phase, tension, 25,
                    default, default, 0f, 0f, presentation), ServerSession!.Channel));
            var received = false;
            for (var tick = 0; tick < Pair.SecondsToTicks(1f) && !received; tick++)
            {
                await RunTicksSync(1);
                await Client.WaitAssertion(() =>
                {
                    FrameAndObserve();
                    received = samples.Count > receivedBefore;
                });
            }

            Assert.That(received, Is.True, "The controlled presentation must reach the real entity network channel.");
            await Client.WaitAssertion(() =>
            {
                Assert.That(samples.Count, Is.EqualTo(receivedBefore + 1));
                var sample = samples[^1];
                Assert.That(sample.Actor, Is.EqualTo(targetActor));
                Assert.That(sample.Nonce, Is.EqualTo(nonce));
                Assert.That(sample.TensionPercent, Is.EqualTo(tension));
                Assert.That(sample.Phase, Is.EqualTo(phase));
                Assert.That(sample.Presentation, Is.EqualTo(presentation));
                var current = CEntMan.System<FloatCycleClientSystem>().CurrentView;
                if (targetActor == Player)
                {
                    Assert.That(current, Is.Not.Null);
                    Assert.That(current!.Actor, Is.EqualTo(Player));
                    Assert.That(current.Nonce, Is.EqualTo(nonce));
                    Assert.That(current.TensionPercent, Is.EqualTo(tension));
                    Assert.That(current.Phase, Is.EqualTo(phase));
                    Assert.That(current.Presentation, Is.EqualTo(presentation));
                }
                else
                {
                    Assert.That(ReferenceEquals(current, previous), Is.True);
                }

                // Extra native HUD frames cannot create another cue. Count unique
                // real audio entity IDs.
                var lowCount = low.Count;
                var highCount = high.Count;
                FrameAndObserve();
                FrameAndObserve();
                Assert.That(low, Has.Count.EqualTo(lowCount));
                Assert.That(high, Has.Count.EqualTo(highCount));
            });
        }

        async Task ObserveThroughCooldown()
        {
            var start = Client.Timing.CurTime;
            var lowCount = low.Count;
            var highCount = high.Count;
            var stride = Math.Max(1, Pair.SecondsToTicks(0.1f));
            for (var ticks = 0; ticks < Pair.SecondsToTicks(1.7f); ticks += stride)
            {
                await RunTicksSync(stride);
                // Sample more often than either stock sound's duration, so an
                // erroneous cue cannot disappear unnoticed during the interval.
                await Client.WaitAssertion(() =>
                {
                    FrameAndObserve();
                    Assert.That(low, Has.Count.EqualTo(lowCount));
                    Assert.That(high, Has.Count.EqualTo(highCount));
                });
            }
            Assert.That(Client.Timing.CurTime - start, Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(1.5)));
        }

        async Task End(uint nonce)
        {
            await Server.WaitPost(() => SEntMan.EntityNetManager!.SendSystemNetworkMessage(
                new FloatCycleEndedEvent(nonce, FloatOutcome.Cancelled), ServerSession!.Channel));
            await RunUntilSynced();
            await RunTicksSync(2);
        }

        void FrameAndObserve()
        {
            UiMan.GetUIController<FloatCycleHudController>().FrameUpdate(new FrameEventArgs(0));
            var query = CEntMan.AllEntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out var audio))
            {
                if (audio.FileName == lowPath)
                {
                    Assert.That(audio.Global, Is.True);
                    low.TryAdd(uid, audio.Params.Volume);
                }
                else if (audio.FileName == highPath)
                {
                    Assert.That(audio.Global, Is.True);
                    high.TryAdd(uid, audio.Params.Volume);
                }
            }
        }
    }
}
