using System.Linq;
using Content.Arcane.Client.Fishing;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.HUD;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane.Fishing;

/// <summary>
/// Real headless client theme propagation and resource identities. It does not
/// fabricate a fishing snapshot, render pixels or change the global HUD design.
/// </summary>
[TestOf(typeof(FloatReelDial))]
public sealed class FloatReelThemeNativeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ReelAndBothKeycapsFollowAllLiveThemesAndRetainTheActualThemeOnInvalidSelection()
    {
        string? savedSelection = null;
        string? savedActual = null;
        try
        {
            await Client.WaitAssertion(() =>
            {
                savedSelection = Client.CfgMan.GetCVar(CVars.InterfaceTheme);
                savedActual = UiMan.CurrentTheme.ID;
                var resources = Client.ResolveDependency<IResourceCache>();
                var hud = UiMan.PopupRoot.Children.Single(c => c.Name == "FloatCycleHud");
                var dial = Descendants(hud).OfType<FloatReelDial>().Single();
                var center = Descendants(hud).OfType<PanelContainer>().Single(c => c.Name == "FloatCycleCenterKeycap");
                var footer = Descendants(hud).OfType<PanelContainer>().Single(c => c.Name == "FloatCycleFooterKeycap");
                var boundText = center.Children.OfType<FloatKeycapLabel>().Single().Text;

                Client.CfgMan.SetCVar(CVars.InterfaceTheme, FloatReelDial.DefaultTheme);
                UiMan.SetActiveTheme(FloatReelDial.DefaultTheme);
                var themes = CProtoMan.EnumeratePrototypes<HudThemePrototype>().Select(theme => theme.ID).ToArray();
                Assert.That(themes.Length, Is.GreaterThanOrEqualTo(12));
                foreach (var theme in themes)
                {
                    Client.CfgMan.SetCVar(CVars.InterfaceTheme, theme);
                    AssertLiveTheme(theme);
                }

                // An invalid or empty archived selection leaves the engine's live
                // theme unchanged. The fishing instrument must not falsely switch.
                const string retained = "SS14PlasmafireTheme";
                Client.CfgMan.SetCVar(CVars.InterfaceTheme, retained);
                AssertLiveTheme(retained);
                Client.CfgMan.SetCVar(CVars.InterfaceTheme, "ArcaneFishingMissingThemeNativeTest");
                AssertLiveTheme(retained);
                Client.CfgMan.SetCVar(CVars.InterfaceTheme, string.Empty);
                AssertLiveTheme(retained);

                // Explicit default ID is the normal reset/selection path in MiscTab.
                Client.CfgMan.SetCVar(CVars.InterfaceTheme, FloatReelDial.DefaultTheme);
                AssertLiveTheme(FloatReelDial.DefaultTheme);

                // The public engine API can also change the effective theme without
                // changing its archived CVar. This witnesses inherited propagation.
                UiMan.SetActiveTheme("SS14RetroTheme");
                Assert.That(Client.CfgMan.GetCVar(CVars.InterfaceTheme), Is.EqualTo(FloatReelDial.DefaultTheme));
                AssertLiveTheme("SS14RetroTheme");
                UiMan.SetActiveTheme(FloatReelDial.DefaultTheme);
                AssertLiveTheme(FloatReelDial.DefaultTheme);

                void AssertLiveTheme(string theme)
                {
                    Assert.That(UiMan.CurrentTheme.ID, Is.EqualTo(theme));
                    Assert.That(dial.Theme.ID, Is.EqualTo(theme));
                    var root = $"/Textures/_Arcane/Interface/Fishing/ReelThemes/{theme}";
                    var expectedDial = resources.GetResource<TextureResource>($"{root}.png", useFallback: false).Texture;
                    var expectedZone = resources.GetResource<TextureResource>($"{root}-zone.png", useFallback: false).Texture;
                    var expectedCap = resources.GetResource<TextureResource>($"{root}-keycap.png", useFallback: false).Texture;
                    Assert.Multiple(() =>
                    {
                        Assert.That(dial.DialTexture, Is.SameAs(expectedDial));
                        Assert.That(dial.ZoneTexture, Is.SameAs(expectedZone));
                        Assert.That(dial.Keycap, Is.SameAs(expectedCap));
                        Assert.That(((StyleBoxTexture) center.PanelOverride!).Texture, Is.SameAs(expectedCap));
                        Assert.That(((StyleBoxTexture) footer.PanelOverride!).Texture, Is.SameAs(expectedCap));
                        Assert.That(expectedDial.Size, Is.EqualTo(new Vector2i(96, 96)));
                        Assert.That(expectedZone.Size, Is.EqualTo(new Vector2i(9, 9)));
                        Assert.That(expectedCap.Size, Is.EqualTo(new Vector2i(24, 18)));
                        Assert.That(center.Children.OfType<FloatKeycapLabel>().Single().Text, Is.EqualTo(boundText));
                        Assert.That(footer.Children.OfType<FloatKeycapLabel>().Single().Text, Is.EqualTo(boundText));
                    });
                }
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (savedSelection != null)
                    Client.CfgMan.SetCVar(CVars.InterfaceTheme, savedSelection);
                if (savedActual != null)
                    UiMan.SetActiveTheme(savedActual);
            });
        }
    }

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
