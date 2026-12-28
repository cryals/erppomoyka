using System.Globalization;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Client.WebView;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Runtime capability check and theme/motion preference builder for SPACE-WEB-KIT WebUI windows.
/// </summary>
public static class SwkWebUiSupport
{
    public static readonly ResPath BundleRoot = new("/SwkWebUI");
    public static readonly ResPath EntryHtmlPath = new("/SwkWebUI/index.html");

    /// <summary>
    /// Opens a WebUI window and transfers close handling to its legacy replacement if CEF fails.
    /// </summary>
    public static T OpenSwk<T>(this BoundUserInterface owner, Action fallback) where T : SwkWindow, new()
    {
        var window = owner.CreateWindow<T>();
        window.OnFallbackToLegacy += () =>
        {
            if (!window.IsOpen)
                return;

            window.OnClose -= owner.Close;
            window.Close();
            fallback();
        };
        return window;
    }

    /// <summary>
    /// Opens a legacy fallback window for a BoundUserInterface that already registered a SWK window,
    /// avoiding a duplicate UserInterfaceSystem.RegisterControl assertion.
    /// </summary>
    public static T CreateFallbackWindow<T>(this BoundUserInterface bui) where T : BaseWindow, new()
    {
        var window = bui.CreateDisposableControl<T>();
        window.OnClose += bui.Close;
        window.OpenCentered();
        return window;
    }

    /// <summary>
    /// Returns true only when the user selected SWK mode, the WebView runtime is non-headless,
    /// and the compiled SPA bundle exists in Resources/SwkWebUI/index.html.
    /// </summary>
    public static bool IsSwkEnabled()
    {
        var deps = IoCManager.Instance;
        if (deps == null)
            return false;

        if (!deps.TryResolveType<IConfigurationManager>(out var cfg) ||
            !SwkUiCVars.IsSwkMode(cfg.GetCVar(SwkUiCVars.UiMode)))
        {
            return false;
        }

        if (!deps.TryResolveType<IWebViewManager>(out var webView))
            return false;

        // WebViewManagerHeadless always returns false for TryGetResourceMimeType, whereas CEF registers "html".
        if (!webView.TryGetResourceMimeType("html", out _))
            return false;

        if (!deps.TryResolveType<IResourceManager>(out var res))
            return false;

        return res.ContentFileExists(EntryHtmlPath);
    }

    public static string BuildPreferencesJson(IConfigurationManager cfg)
    {
        var palette = SwkUiCVars.NormalizePalette(cfg.GetCVar(SwkUiCVars.Palette));
        var colorMode = SwkUiCVars.NormalizeColorMode(cfg.GetCVar(SwkUiCVars.ColorMode));
        var shape = SwkUiCVars.NormalizeShape(cfg.GetCVar(SwkUiCVars.Shape));
        var motion = SwkUiCVars.NormalizeMotionProfile(cfg.GetCVar(SwkUiCVars.MotionProfile));
        var speed = SwkUiCVars.NormalizeAnimationSpeed(cfg.GetCVar(SwkUiCVars.AnimationSpeed));
        var lang = ResolveUiLang();

        var w = new SwkJsonWriter(256);
        w.StartObject()
            .Prop("type", "prefs")
            .Property("prefs").StartObject()
                .Prop("theme", palette)
                .Prop("mode", colorMode)
                .Prop("shape", shape)
                .Prop("motion", motion)
                .Prop("speed", speed)
                .Prop("lang", lang)
            .EndObject()
        .EndObject();
        return w.ToString();
    }

    public static string ResolveUiLang()
    {
        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return string.Equals(culture, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";
    }
}
