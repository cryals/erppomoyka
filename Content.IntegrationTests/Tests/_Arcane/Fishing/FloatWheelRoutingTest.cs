using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Trauma.Client.MouseWheel;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Common.Input;
using Content.Trauma.Common.MouseWheel;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

[TestOf(typeof(MouseWheelSystem))]
public sealed class FloatWheelRoutingTest : GameTest
{
    private sealed class WheelClaimProbe : EntitySystem
    {
        public bool Enabled;
        public int Count;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<UnmodifiedWorldWheelEvent>(OnOffered);
        }

        private void OnOffered(ref UnmodifiedWorldWheelEvent claim)
        {
            if (!Enabled)
                return;
            Count++;
            claim.Claimed = true;
        }
    }

    [Test]
    public async Task OnlyUnmodifiedWorldScrollIsOffered()
    {
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var input = Client.ResolveDependency<IInputManager>();
            var commands = CEntMan.System<InputSystem>().CmdStates;
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var previousFocus = ui.ControlFocused;
            var router = CEntMan.System<MouseWheelSystem>();
            var probe = CEntMan.System<WheelClaimProbe>();
            var original = cfg.GetCVar(TraumaCVars.MouseWheelRotate);
            var previous = commands.GetState(TraumaKeyFunctions.RotateMod);
            try
            {
                cfg.SetCVar(TraumaCVars.MouseWheelRotate, true);
                Assert.That(input.TryGetKeyBinding(TraumaKeyFunctions.RotateMod, out _), Is.True);
                probe.Enabled = true;
                probe.Count = 0;
                commands.SetState(TraumaKeyFunctions.RotateMod, BoundKeyState.Up);

                ui.ControlFocused = ui.StateRoot;
                Assert.That(router.HandleMouseWheel(Vector2.UnitY, allowWorldClaim: true), Is.False);
                Assert.That(probe.Count, Is.Zero);
                ui.ControlFocused = null;

                Assert.That(router.HandleMouseWheel(Vector2.UnitX, allowWorldClaim: true), Is.False);
                Assert.That(probe.Count, Is.Zero);
                Assert.That(router.HandleMouseWheel(Vector2.UnitY, allowWorldClaim: false), Is.False);
                Assert.That(probe.Count, Is.Zero);

                commands.SetState(TraumaKeyFunctions.RotateMod, BoundKeyState.Down);
                Assert.That(router.HandleMouseWheel(Vector2.UnitY, allowWorldClaim: true), Is.False);
                Assert.That(probe.Count, Is.Zero);

                commands.SetState(TraumaKeyFunctions.RotateMod, BoundKeyState.Up);
                Assert.That(router.HandleMouseWheel(Vector2.UnitY, allowWorldClaim: true), Is.True);
                Assert.That(probe.Count, Is.EqualTo(1));
            }
            finally
            {
                ui.ControlFocused = previousFocus;
                probe.Enabled = false;
                probe.Count = 0;
                commands.SetState(TraumaKeyFunctions.RotateMod, previous);
                cfg.SetCVar(TraumaCVars.MouseWheelRotate, original);
            }
        });
    }
}
