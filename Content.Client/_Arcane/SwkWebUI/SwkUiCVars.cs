using Robust.Shared.Configuration;

namespace Content.Client._Arcane.SwkWebUI;

/// <summary>
/// Client-only CVars controlling the SPACE-WEB-KIT (SWK) WebUI mode, theme, palette, geometry, and M3E motion speed.
/// </summary>
[CVarDefs]
public static class SwkUiCVars
{
    public const string ModeLegacy = "legacy";
    public const string ModeSwk = "swk";

    public const string PaletteNavy = "nanotrasen";
    public const string PaletteCyan = "ss14-system";

    public const string ColorDark = "dark";
    public const string ColorLight = "light";

    public const string ShapeChamfer = "nano";
    public const string ShapeSharp = "tgui";

    public const string MotionExpressive = "expressive";
    public const string MotionStandard = "standard";
    public const string MotionReduced = "reduced";
    public const string MotionOff = "off";

    public const float MinAnimationSpeed = 0.5f;
    public const float MaxAnimationSpeed = 2.0f;

    /// <summary>UI engine mode for SWK-ported windows: "swk" (SPACE-WEB-KIT WebUI) or "legacy" (native SS14 UI).</summary>
    public static readonly CVarDef<string> UiMode =
        CVarDef.Create("swk.ui_mode", ModeSwk, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Color palette token set: "nanotrasen" (Navy) or "ss14-system" (Cyan).</summary>
    public static readonly CVarDef<string> Palette =
        CVarDef.Create("swk.palette", PaletteNavy, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Theme polarity: "dark" or "light".</summary>
    public static readonly CVarDef<string> ColorMode =
        CVarDef.Create("swk.color_mode", ColorDark, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Surface corner geometry: "nano" (Chamfer) or "tgui" (Sharp).</summary>
    public static readonly CVarDef<string> Shape =
        CVarDef.Create("swk.shape", ShapeChamfer, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>M3E motion profile: "expressive", "standard", "reduced", or "off".</summary>
    public static readonly CVarDef<string> MotionProfile =
        CVarDef.Create("swk.motion_profile", MotionExpressive, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Playback speed multiplier for SWK animations (0.50x to 2.00x; larger is faster).</summary>
    public static readonly CVarDef<float> AnimationSpeed =
        CVarDef.Create("swk.animation_speed", 1.0f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static bool IsSwkMode(string? value)
        => string.Equals(value, ModeSwk, StringComparison.OrdinalIgnoreCase);

    public static string NormalizePalette(string? value)
        => string.Equals(value, PaletteCyan, StringComparison.OrdinalIgnoreCase)
            ? PaletteCyan
            : PaletteNavy;

    public static string NormalizeColorMode(string? value)
        => string.Equals(value, ColorLight, StringComparison.OrdinalIgnoreCase)
            ? ColorLight
            : ColorDark;

    public static string NormalizeShape(string? value)
        => string.Equals(value, ShapeSharp, StringComparison.OrdinalIgnoreCase)
            ? ShapeSharp
            : ShapeChamfer;

    public static string NormalizeMotionProfile(string? value)
    {
        if (string.Equals(value, MotionStandard, StringComparison.OrdinalIgnoreCase))
            return MotionStandard;
        if (string.Equals(value, MotionReduced, StringComparison.OrdinalIgnoreCase))
            return MotionReduced;
        if (string.Equals(value, MotionOff, StringComparison.OrdinalIgnoreCase))
            return MotionOff;
        return MotionExpressive;
    }

    public static float NormalizeAnimationSpeed(float value)
    {
        if (!float.IsFinite(value))
            return 1.0f;

        return Math.Clamp(value, MinAnimationSpeed, MaxAnimationSpeed);
    }
}
