using System.Numerics;
using Content.Arcane.Common.CCVar;
using Content.Goobstation.Shared.Fishing.Components;
using Content.Goobstation.Shared.Fishing.Events;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Movement.Components;
using Content.Trauma.Client.MouseWheel;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Common.Input;
using Robust.Client.Input;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(MouseWheelSystem))]
public sealed class FishingWheelZoomTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task WheelDoesNotZoomDuringStockCastWithFishingWheelDisabled()
    {
        var rod = ToServer(await PlaceInHands("FishingRod"));
        var configs = Client.ResolveDependency<IConfigurationManager>();
        var old = (Zoom: false, Rotate: false, Target: false, Fishing: false, Predict: false);
        await Client.WaitAssertion(() =>
        {
            var input = Client.ResolveDependency<IInputManager>();
            Assert.That(input.TryGetKeyBinding(TraumaKeyFunctions.ZoomMod, out _), Is.False);
            old = (configs.GetCVar(TraumaCVars.MouseWheelZoom), configs.GetCVar(TraumaCVars.MouseWheelRotate),
                configs.GetCVar(TraumaCVars.MouseWheelTargeting), configs.GetCVar(ArcaneCVars.FishingMouseWheel),
                configs.GetCVar(CVars.NetPredict));
            configs.SetCVar(TraumaCVars.MouseWheelZoom, true);
            configs.SetCVar(TraumaCVars.MouseWheelRotate, false);
            configs.SetCVar(TraumaCVars.MouseWheelTargeting, false);
            configs.SetCVar(ArcaneCVars.FishingMouseWheel, false);
            // WaitPost drives the router out of prediction; assert the actual server request.
            configs.SetCVar(CVars.NetPredict, false);
        });

        try
        {
            var originalZoom = 0f;
            await Server.WaitAssertion(() => originalZoom = SComp<ContentEyeComponent>(SPlayer).TargetZoom.X);
            await Scroll();
            var freeZoom = 0f;
            await Server.WaitAssertion(() =>
            {
                freeZoom = SComp<ContentEyeComponent>(SPlayer).TargetZoom.X;
                Assert.That(freeZoom, Is.LessThan(originalZoom), "A held but unused rod does not lock zoom.");

                var start = SComp<TransformComponent>(SPlayer).Coordinates;
                var cast = new ThrowFishingLureActionEvent { Performer = SPlayer, Target = start.Offset(Vector2.UnitX) };
                SEntMan.EventBus.RaiseLocalEvent(rod, cast);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Not.Null);
            });

            await RunTicks(10);
            await Scroll();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Not.Null);
                Assert.That(SComp<ContentEyeComponent>(SPlayer).TargetZoom.X, Is.EqualTo(freeZoom));
                var recall = new PullFishingLureActionEvent { Performer = SPlayer };
                SEntMan.EventBus.RaiseLocalEvent(rod, recall);
                Assert.That(SComp<FishingRodComponent>(rod).FishingLure, Is.Null);
            });

            await RunTicks(10);
            await Scroll();
            await Server.WaitAssertion(() =>
                Assert.That(SComp<ContentEyeComponent>(SPlayer).TargetZoom.X, Is.LessThan(freeZoom)));
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                configs.SetCVar(TraumaCVars.MouseWheelZoom, old.Zoom);
                configs.SetCVar(TraumaCVars.MouseWheelRotate, old.Rotate);
                configs.SetCVar(TraumaCVars.MouseWheelTargeting, old.Target);
                configs.SetCVar(ArcaneCVars.FishingMouseWheel, old.Fishing);
                configs.SetCVar(CVars.NetPredict, old.Predict);
            });
        }

        async Task Scroll()
        {
            await Client.WaitPost(() => CEntMan.System<MouseWheelSystem>().HandleMouseWheel(Vector2.UnitY, allowWorldClaim: true));
            await RunTicks(10);
        }
    }
}
