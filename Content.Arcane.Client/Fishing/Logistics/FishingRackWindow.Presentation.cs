using System.Linq;
using Content.Arcane.Shared.Fishing.Logistics;
using Robust.Client.ResourceManagement;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Arcane.Client.Fishing.Logistics;

public sealed partial class FishingRackWindow
{
    private readonly PanelContainer _detailPanel = new()
    {
        PanelOverride = Surface,
        ModulateSelfOverride = Color.White,
        MinWidth = 144,
        MaxWidth = 144,
    };

    private readonly IResourceCache _portraitResources = IoCManager.Resolve<IResourceCache>();
    private readonly Dictionary<string, Texture?> _portraitCache = new(StringComparer.Ordinal);

    private Texture? PreviewIcon(FishingRackUiRow row)
    {
        if (row.PrototypeId is not { } id || !_prototypes.TryIndex<EntityPrototype>(id, out _))
            return Icon(row);

        // The curated catalogue contains exactly these IDs. Fitted rods,
        // unknown prototypes and missing/corrupt detailed assets retain the native icon.
        var category = id switch
        {
            "ArcaneFishingTackleFeederCage" or
            "ArcaneFishingTackleSinkerInlineOlive" or
            "ArcaneFishingTackleSinkerPyramid" or
            "ArcaneFishingTackleSinkerSplitShot" => "accessory",
            "ArcaneFishingTackleFloatBluespace" or
            "ArcaneFishingTackleFloatNight" or
            "ArcaneFishingTackleFloatPear" or
            "ArcaneFishingTackleFloatPencil" or
            "ArcaneFishingTackleFloatSlip" => "float",
            "ArcaneFishingTackleHookBarbed" or
            "ArcaneFishingTackleHookBluespace" or
            "ArcaneFishingTackleHookCircle" or
            "ArcaneFishingTackleHookOffset" or
            "ArcaneFishingTackleHookTreble" or
            "ArcaneFishingTackleHookWeedGuard" => "hook",
            "ArcaneFishingTackleLineBluespace" or
            "ArcaneFishingTackleLineBraid" or
            "ArcaneFishingTackleLineFluorocarbon" or
            "ArcaneFishingTackleLineFly" or
            "ArcaneFishingTackleLineHeat" or
            "ArcaneFishingTackleLineMono" or
            "ArcaneFishingTackleLineMono018" or
            "ArcaneFishingTackleLineWire" => "line",
            "ArcaneFishingTackleReelBluespace" or
            "ArcaneFishingTackleReelFlyCenter" or
            "ArcaneFishingTackleReelFineSpin" or
            "ArcaneFishingTackleReelRearSpin" or
            "ArcaneFishingTackleReelLowCast" or
            "ArcaneFishingTackleReelOpenSpin" or
            "ArcaneFishingTackleReelPowerDrum" => "reel",
            "ArcaneFishingBodyBluespace" or
            "ArcaneFishingBodyFeeder" or
            "ArcaneFishingBodyFloatTele" or
            "ArcaneFishingBodyFlyTaper" or
            "ArcaneFishingBodyReinforced" or
            "ArcaneFishingBodySurf" or
            "ArcaneFishingBodyUltralight" or
            "ArcaneFishingBodyWood" => "rod",
            "ArcaneFishingTackleCastingSpoonSilver7g" or
            "ArcaneFishingTackleFlyDry" or
            "ArcaneFishingTackleFlyNymph" or
            "ArcaneFishingTackleFlyStreamer" or
            "ArcaneFishingTackleMormyshkaDrop" or
            "ArcaneFishingTackleMormyshkaFlatBug" or
            "ArcaneFishingTackleSpoonWide" or
            "ArcaneFishingTackleSpoonWillow" => "terminal",
            _ => null,
        };
        if (category == null)
            return Icon(row);
        if (!_portraitCache.TryGetValue(id, out var texture))
        {
            var path = "/Textures/_Arcane/Interface/Fishing/GearPreviews/" + category + "/" + id + ".png";
            texture = _portraitResources.TryGetResource<TextureResource>(path, out var picture) &&
                picture.Texture.Size == new Vector2i(128, 128) ? picture.Texture : null;
            _portraitCache.Add(id, texture);
        }
        return texture ?? Icon(row);
    }

    private Vector2? ViewportSize()
    {
        if (Root is not WindowRoot root || root.UIScale <= 0)
            return null;

        var viewport = root.Window.RenderTarget.Size / root.UIScale;
        return viewport.X > 0 && viewport.Y > 0 ? viewport : null;
    }

    internal void FitWindow()
    {
        if (_resizeParent is not { } parent || Parent != parent || ViewportSize() is not { } viewport)
            return;

        // Same physical viewport and absolute top-left anchor as the workbench.
        // Parent.Size and arranged Position may still be from the previous UIScale.
        var available = Vector2.Max(viewport - new Vector2(18), Vector2.One);
        var minimum = Vector2.Min(new Vector2(435, 320), available);
        if (MinSize != minimum)
            MinSize = minimum;
        if (MaxSize != available)
            MaxSize = available;

        // Constrain layout without overwriting the user's requested SetSize.
        var fitted = Vector2.Clamp(SetSize, minimum, available);
        var left = GetValue<float>(LayoutContainer.MarginLeftProperty);
        var top = GetValue<float>(LayoutContainer.MarginTopProperty);
        var position = Vector2.Clamp(new Vector2(left, top), Vector2.Zero, Vector2.Max(viewport - fitted, Vector2.Zero));
        if (left != position.X)
            LayoutContainer.SetMarginLeft(this, position.X);
        if (top != position.Y)
            LayoutContainer.SetMarginTop(this, position.Y);
        if (GetValue<float>(LayoutContainer.MarginRightProperty) != position.X)
            LayoutContainer.SetMarginRight(this, position.X);
        if (GetValue<float>(LayoutContainer.MarginBottomProperty) != position.Y)
            LayoutContainer.SetMarginBottom(this, position.Y);
    }

    private void ApplyRackChrome()
    {
        var header = FindControl<PanelContainer>("WindowHeader");
        header.PanelOverride = Frame(Shell, Edge);
        header.ModulateSelfOverride = Color.White;
        var title = FindControl<Label>("WindowTitle");
        title.FontColorOverride = TextColor;
        title.Margin = new Thickness(5, 3, 5, 3);
        foreach (var panel in Children.OfType<PanelContainer>())
        {
            if (!panel.StyleClasses.Contains("BackgroundPanel"))
                continue;
            panel.PanelOverride = Frame(Shell, Edge);
            panel.ModulateSelfOverride = Color.White;
        }

        // Preserve the selected HUD theme's textures/fonts; override only local
        // native header icon modulation and the search placeholder contrast.
        var rules = new List<StyleRule>();
        if (UserInterfaceManager.Stylesheet is { } theme)
            rules.AddRange(theme.Rules);
        rules.Add(StylesheetHelpers.Element<LineEdit>()
            .Pseudo(LineEdit.StylePseudoClassPlaceholder)
            .Prop("font-color", HintColor));
        foreach (var styleClass in new[] { StyleClassWindowCloseButton, StyleClassWindowHelpButton })
        {
            rules.Add(StylesheetHelpers.Element<TextureButton>().Class(styleClass)
                .Pseudo(TextureButton.StylePseudoClassNormal).Prop(StylePropertyModulateSelf, TextColor));
            rules.Add(StylesheetHelpers.Element<TextureButton>().Class(styleClass)
                .Pseudo(TextureButton.StylePseudoClassHover).Prop(StylePropertyModulateSelf, Accent));
            rules.Add(StylesheetHelpers.Element<TextureButton>().Class(styleClass)
                .Pseudo(TextureButton.StylePseudoClassPressed).Prop(StylePropertyModulateSelf, HintColor));
        }
        var local = new Stylesheet(rules);
        FindControl<TextureButton>("CloseButton").Stylesheet = local;
        HelpButton.Stylesheet = local;
        _search.Stylesheet = local;
    }

    private static Control? RackTooltip(Control source)
    {
        var message = source.ToolTip;
        if (source.Root is not { } root || string.IsNullOrWhiteSpace(message))
            return null;

        var width = Math.Max(1f, Math.Min(240f, root.Size.X - 8f));
        var text = new RichTextLabel
        {
            Margin = new Thickness(8, 6),
            MouseFilter = MouseFilterMode.Ignore,
        };
        text.SetMessage(message, TextColor);
        return new PanelContainer
        {
            SetWidth = width,
            MaxWidth = width,
            PanelOverride = Frame(Shell, Edge),
            ModulateSelfOverride = Color.White,
            MouseFilter = MouseFilterMode.Ignore,
            Children = { text },
        };
    }

    private static StyleBoxFlat Frame(Color fill, Color edge) => new(fill)
    {
        BorderColor = edge,
        BorderThickness = new Thickness(1),
    };

    private sealed class RackActionButton : Button
    {
        private static readonly StyleBoxFlat Normal = ActionBox(Color.FromHex("#45565D"), Color.FromHex("#778B94"));
        private static readonly StyleBoxFlat Hovered = ActionBox(Color.FromHex("#53676F"), TextColor);
        private static readonly StyleBoxFlat Selected = ActionBox(Color.FromHex("#655944"), Accent);
        private static readonly StyleBoxFlat Unavailable = ActionBox(Color.FromHex("#3B484E"), Color.FromHex("#667982"));
        private bool _ready;

        public RackActionButton()
        {
            _ready = true;
            DrawModeChanged();
        }

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            if (!_ready)
                return;
            ModulateSelfOverride = Color.White;
            Label.FontColorOverride = Disabled ? HintColor : TextColor;
            StyleBoxOverride = Disabled ? Unavailable : DrawMode switch
            {
                DrawModeEnum.Pressed => Selected,
                DrawModeEnum.Hover => Hovered,
                _ => Normal,
            };
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            if (HasKeyboardFocus())
                handle.DrawRect(UIBox2.FromDimensions(Vector2.One, (Vector2) PixelSize - 2 * Vector2.One), TextColor, false);
        }

        private static StyleBoxFlat ActionBox(Color fill, Color edge) => new(fill)
        {
            BorderColor = edge,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 6,
            ContentMarginRightOverride = 6,
            ContentMarginTopOverride = 3,
            ContentMarginBottomOverride = 3,
        };
    }
}
