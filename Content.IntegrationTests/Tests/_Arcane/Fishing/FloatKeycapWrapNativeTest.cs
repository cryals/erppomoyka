
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Fishing;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Input;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Real registered input and visible native label layout. Does not fabricate a
/// fishing snapshot or force an inactive gameplay HUD to show a fishing phase.
/// The separate real public fishing test covers its center/footer phase switching.
/// </summary>
[TestOf(typeof(FloatKeycapLabel))]
public sealed class FloatKeycapWrapNativeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task RealLongBindingWrapsWithoutLosingGlyphsAtDefaultAndCompactScale()
    {
        KeyBindingRegistration[]? original = null;
        var originalModified = false;
        var oldLayout = string.Empty;
        var oldCulture = string.Empty;
        var oldTheme = string.Empty;
        var oldScale = 0f;
        var oldAuto = true;
        SplitContainer.SplitState? oldSplitState = null;
        var oldSplitFraction = 0f;
        await Client.WaitAssertion(() =>
        {
            var input = Client.ResolveDependency<IInputManager>();
            original = input.GetKeyBindings(ContentKeyFunctions.UseItemInHand).Select(SnapshotBinding).ToArray();
            originalModified = input.IsKeyFunctionModified(ContentKeyFunctions.UseItemInHand);
            oldLayout = Client.CfgMan.GetCVar(Content.Shared.CCVar.CCVars.UILayout);
            oldCulture = Client.CfgMan.GetCVar(CVars.LocCultureName);
            oldTheme = Client.CfgMan.GetCVar(CVars.InterfaceTheme);
            oldScale = Client.CfgMan.GetCVar(CVars.DisplayUIScale);
            oldAuto = Client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
            Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
            Client.CfgMan.SetCVar(CVars.LocCultureName, "ru-RU");
        });
        try
        {
            foreach (var (layout, scale, theme) in new[]
                     {
                         ("Default", 1f, "SS14DefaultTheme"),
                         ("Separated", 1.75f, "SS14OperativeTheme"),
                     })
            {
                await Client.WaitPost(() =>
                {
                    Client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.UILayout, layout);
                    Client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                    Client.CfgMan.SetCVar(CVars.InterfaceTheme, theme);
                });
                await RunTicks(5);
                if (layout == "Separated")
                {
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(UiMan.ActiveScreen, Is.TypeOf<SeparatedChatGameScreen>());
                        var separated = (SeparatedChatGameScreen) UiMan.ActiveScreen!;
                        var split = separated.FindControl<SplitContainer>("ScreenContainer");
                        oldSplitState = split.State;
                        oldSplitFraction = split.SplitFraction;
                        split.SetSplitFractionOnNextArrange(0.58f);
                    });
                    await RunTicks(4);
                }

                FloatKeycapLabel sample = null!;
                PanelContainer panel = null!;
                try
                {
                    await Client.WaitAssertion(() =>
                    {
                        var input = Client.ResolveDependency<IInputManager>();
                        ReplaceBinding(new KeyBindingRegistration
                        {
                            Function = ContentKeyFunctions.UseItemInHand, Type = KeyBindingType.State,
                            BaseKey = Keyboard.Key.NumpadMultiply,
                            Mod1 = Keyboard.Key.Control, Mod2 = Keyboard.Key.Shift, Mod3 = Keyboard.Key.LSystem,
                        });
                        Assert.That(input.TryGetKeyBinding(ContentKeyFunctions.UseItemInHand, out var actual), Is.True);
                        var key = actual!;
                        Assert.That(key.BaseKey, Is.EqualTo(Keyboard.Key.NumpadMultiply));
                        Assert.That(new[] { key.Mod1, key.Mod2, key.Mod3 },
                            Is.EquivalentTo(new[] { Keyboard.Key.Control, Keyboard.Key.Shift, Keyboard.Key.LSystem }));

                        // Read the real controller's actual bound text without
                        // changing its hidden inactive phase or fabricating a view.
                        var (center, footer, footerPanel) = LiveCaps();
                        var display = ExpectedDisplay(input, key);
                        Assert.That(center.Text, Is.EqualTo(display));
                        Assert.That(footer.Text, Is.EqualTo(display));
                        Assert.That(footer.InkSize.X, Is.GreaterThan(FloatKeycapLabel.MaximumLineInkWidth));
                        var style = (StyleBoxTexture) footerPanel.PanelOverride!;
                        sample = new FloatKeycapLabel { Text = footer.Text };
                        panel = new PanelContainer
                        {
                            MinWidth = 24, MinHeight = 18, PanelOverride = style,
                            MouseFilter = Control.MouseFilterMode.Ignore,
                            Children = { sample },
                        };
                        UiMan.PopupRoot.AddChild(panel);
                        LayoutContainer.SetAnchorPreset(panel, LayoutContainer.LayoutPreset.Center);
                        LayoutContainer.SetGrowHorizontal(panel, LayoutContainer.GrowDirection.Both);
                        LayoutContainer.SetGrowVertical(panel, LayoutContainer.GrowDirection.Both);
                    });
                    await RunTicks(5);
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(sample.UIScale, Is.EqualTo(scale).Within(0.001f));
                        Assert.That(sample.VisibleInTree && panel.VisibleInTree, Is.True);
                        Assert.That(sample.DisplayLines, Has.Count.EqualTo(2));
                        Assert.That(panel.Size.X, Is.LessThanOrEqualTo(246f));
                        CheckOpticalBounds(sample);
                        var viewport = UiMan.ActiveScreen!.GetWidget<MainViewport>()!;
                        Assert.That(viewport.VisibleInTree, Is.True);
                        var root = UiMan.PopupRoot.GlobalPixelRect;
                        var world = viewport.GlobalPixelRect;
                        var worldLeft = Math.Max(root.Left, world.Left);
                        var worldRight = Math.Min(root.Right, world.Right);
                        if (layout == "Separated")
                        {
                            var separated = (SeparatedChatGameScreen) UiMan.ActiveScreen!;
                            Assert.That(separated.FindControl<SplitContainer>("ScreenContainer").State, Is.EqualTo(SplitContainer.SplitState.Manual));
                            var chat = separated.FindControl<PanelContainer>("SeparatedChatPanel");
                            Assert.That(chat.VisibleInTree, Is.True);
                            Assert.That(chat.GlobalPixelRect.Left, Is.GreaterThan(worldLeft).And.LessThan(root.Right));
                            worldRight = Math.Min(worldRight, chat.GlobalPixelRect.Left);
                        }
                        if (layout == "Default")
                            Assert.That(UiMan.ActiveScreen, Is.TypeOf<DefaultGameScreen>());
                        Assert.That(worldRight - worldLeft, Is.GreaterThanOrEqualTo(panel.PixelSize.X),
                            "The wrapped native cap must fit the actual visible compact world.");
                        TestContext.Progress.WriteLine($"Actual {layout}/{scale}: {sample.Text}, unwrapped ink={sample.InkSize}, cap={panel.Size}, lines={sample.DisplayLines.Count}.");
                    });

                    // A normal short rebound Z must remain one optically centered line.
                    await Client.WaitPost(() =>
                    {
                        ReplaceBinding(new KeyBindingRegistration
                        {
                            Function = ContentKeyFunctions.UseItemInHand, Type = KeyBindingType.State, BaseKey = Keyboard.Key.Z,
                        });
                        var (center, footer, _) = LiveCaps();
                        var input = Client.ResolveDependency<IInputManager>();
                        Assert.That(input.TryGetKeyBinding(ContentKeyFunctions.UseItemInHand, out var actual), Is.True);
                        var display = ExpectedDisplay(input, actual!);
                        Assert.That(center.Text, Is.EqualTo(display));
                        Assert.That(footer.Text, Is.EqualTo(display));
                        sample.Text = footer.Text;
                    });
                    await RunTicks(4);
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(sample.DisplayLines, Has.Count.EqualTo(1));
                        Assert.That(sample.InkSize.X, Is.LessThanOrEqualTo(30f));
                        CheckOpticalBounds(sample);
                    });

                    // No binding must stay honestly unbound, not an invented Z.
                    await Client.WaitPost(() =>
                    {
                        ReplaceBinding(null);
                        var (center, footer, _) = LiveCaps();
                        var expected = Loc.GetString("float-fishing-strike-unbound");
                        Assert.That(center.Text, Is.EqualTo(expected));
                        Assert.That(footer.Text, Is.EqualTo(expected));
                        sample.Text = footer.Text;
                    });
                    await RunTicks(4);
                    await Client.WaitAssertion(() =>
                    {
                        Assert.That(sample.DisplayLines, Has.Count.EqualTo(1));
                        CheckOpticalBounds(sample);
                    });
                }
                finally
                {
                    if (panel != null)
                        await Client.WaitPost(panel.Dispose);
                }
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                var input = Client.ResolveDependency<IInputManager>();
                input.ReleaseAllKeys();
                if (original != null)
                {
                    if (!originalModified)
                        input.ResetBindingsFor(ContentKeyFunctions.UseItemInHand);
                    else
                    {
                        ReplaceBinding(null);
                        foreach (var binding in original)
                            input.RegisterBinding(binding);
                    }
                }
                if (oldSplitState is { } splitState && UiMan.ActiveScreen is SeparatedChatGameScreen separated)
                {
                    var split = separated.FindControl<SplitContainer>("ScreenContainer");
                    if (splitState == SplitContainer.SplitState.Manual)
                        split.SetSplitFractionOnNextArrange(oldSplitFraction);
                    else
                        split.State = splitState;
                }
                Client.CfgMan.SetCVar(CVars.LocCultureName, oldCulture);
                Client.CfgMan.SetCVar(CVars.InterfaceTheme, oldTheme);
                Client.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.UILayout, oldLayout);
                Client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
                Client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
            });
        }

        void ReplaceBinding(KeyBindingRegistration? replacement)
        {
            var input = Client.ResolveDependency<IInputManager>();
            foreach (var binding in input.GetKeyBindings(ContentKeyFunctions.UseItemInHand).ToArray())
                input.RemoveBinding(binding);
            if (replacement != null)
                input.RegisterBinding(replacement);
        }

        (FloatKeycapLabel Center, FloatKeycapLabel Footer, PanelContainer FooterPanel) LiveCaps()
        {
            var hud = UiMan.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
            var center = Descendants(hud).OfType<PanelContainer>().Single(c => c.Name == "FloatCycleCenterKeycap");
            var footer = Descendants(hud).OfType<PanelContainer>().Single(c => c.Name == "FloatCycleFooterKeycap");
            return (center.Children.OfType<FloatKeycapLabel>().Single(), footer.Children.OfType<FloatKeycapLabel>().Single(), footer);
        }
    }

    private static void CheckOpticalBounds(FloatKeycapLabel sample)
    {
        var lines = sample.DisplayLines;
        Assert.That(string.Concat(lines.Select(line => line.Text)), Is.EqualTo(sample.Text),
            "Every character of the actual binding must survive wrapping.");
        Assert.That(sample.DesiredSize.X, Is.LessThanOrEqualTo(FloatKeycapLabel.MaximumLineInkWidth + 0.5f));
        var top = float.PositiveInfinity;
        var bottom = float.NegativeInfinity;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var origin = sample.BaselineForLine(i);
            var left = origin.X + line.Bounds.Left;
            var right = origin.X + line.Bounds.Right;
            var lineTop = origin.Y + line.Bounds.Top;
            var lineBottom = origin.Y + line.Bounds.Bottom;
            Assert.That((left + right) / 2f, Is.EqualTo(sample.PixelSize.X / 2f).Within(1f));
            Assert.That(left, Is.GreaterThanOrEqualTo(-1));
            Assert.That(right, Is.LessThanOrEqualTo(sample.PixelSize.X + 1));
            Assert.That(lineTop, Is.GreaterThanOrEqualTo(-1));
            Assert.That(lineBottom, Is.LessThanOrEqualTo(sample.PixelSize.Y + 1));
            if (i > 0)
                Assert.That(lineTop, Is.GreaterThan(bottom), "Actual line ink must not overlap.");
            top = Math.Min(top, lineTop);
            bottom = Math.Max(bottom, lineBottom);
        }
        Assert.That((top + bottom) / 2f, Is.EqualTo(sample.PixelSize.Y / 2f).Within(1f));
    }

    private static string ExpectedDisplay(IInputManager input, IKeyBinding binding)
    {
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

    private static KeyBindingRegistration SnapshotBinding(IKeyBinding binding)
        => new()
        {
            Function = binding.Function, Type = binding.BindingType, BaseKey = binding.BaseKey,
            Mod1 = binding.Mod1, Mod2 = binding.Mod2, Mod3 = binding.Mod3,
            Priority = binding.Priority, CanFocus = binding.CanFocus, CanRepeat = binding.CanRepeat,
            AllowSubCombs = binding.AllowSubCombs, CommandWhenUIFocused = binding.CommandWhenUIFocused,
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
}
