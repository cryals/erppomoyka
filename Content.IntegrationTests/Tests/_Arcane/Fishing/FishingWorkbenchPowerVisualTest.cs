using Content.Client.Power;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Lathe;
using Content.Shared.Power;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

public sealed class FishingWorkbenchPowerVisualTest : InteractionTest
{
    [Test]
    public async Task IdleMotionFollowsPowerReceiver()
    {
        await SpawnTarget("ArcaneFishingWorkbench");
        var bench = STarget!.Value;

        await AssertVisual(false);
        await SetNeedsPower(false);
        await AssertVisual(true);
        await SetNeedsPower(true);
        await AssertVisual(false);
        await SetNeedsPower(false);
        await AssertVisual(true);

        async Task SetNeedsPower(bool needsPower)
        {
            await Server.WaitPost(() => SEntMan.System<PowerReceiverSystem>().SetNeedsPower(bench, needsPower));
        }

        async Task AssertVisual(bool powered)
        {
            // The test grid has no network supply. Toggle the receiver's native RequiresPower
            // input to drive its normal power recalculation/event; no appearance-state injection.
            await RunTicks(10);
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(bench).Powered, Is.EqualTo(powered));
                var appearance = SEntMan.System<SharedAppearanceSystem>();
                Assert.That(appearance.TryGetData<bool>(bench, LatheVisuals.IsRunning, out var running) && running,
                    Is.False, "The fixture must remain idle.");
            });
            await Client.WaitAssertion(() =>
            {
                var sprites = CEntMan.System<SpriteSystem>();
                Assert.That(sprites.TryGetLayer(CTarget!.Value, PowerDeviceVisualLayers.Powered, out var overlay, false), Is.True);
                Assert.That(overlay!.State.Name, Is.EqualTo("powered-idle"));
                Assert.That(sprites.IsVisible(overlay), Is.EqualTo(powered));
            });
        }
    }
}
