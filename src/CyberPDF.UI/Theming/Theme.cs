using CyberPDF.Common.Settings;

namespace CyberPDF.UI.Theming;

/// <summary>
/// Central palette for the whole app. Every control reads colors from here, so
/// adding a theme means adding one entry instead of hunting for scattered
/// literals. Values follow the suite's three functional schemes: a deep default
/// with the CyberGems teal, a sober gray, and a warm off-white light theme that
/// is never pure white.
/// </summary>
public static class Theme
{
    public record Palette(
        string Bg,
        string Surface,
        string SurfaceAlt,
        string TraySurface,
        string Canvas,
        string DarkPaper,
        string PageShadow,
        string PageBorder,
        string Text,
        string TextMuted,
        string Accent,
        string AccentText,
        string Border,
        string BorderStrong,
        string Hover,
        string Pressed,
        string DangerHover,
        string DangerPressed,
        string DangerText,
        string Selection,
        string PageSelection,
        string ScrollThumb,
        string ScrollThumbHover,
        string SearchMatch,
        string SearchMatchActive,
        string HighlightYellow,
        string HighlightGreen,
        string HighlightBlue,
        string HighlightPink,
        string DonateHeart,
        string StatusSuccess,
        string DevBadgeText,
        string DevBadgeBorder);

    private static readonly Dictionary<AppTheme, Palette> Palettes = new()
    {
        [AppTheme.Default] = new Palette(
            Bg: "#0A0E14",
            Surface: "#111823",
            SurfaceAlt: "#18212E",
            TraySurface: "#141D29",
            Canvas: "#080B10",
            DarkPaper: "#1A1D22",
            PageShadow: "#2E000000",
            PageBorder: "#2A3A4D",
            Text: "#EDF3FA",
            TextMuted: "#8A9AAD",
            Accent: "#2AA9B8",
            AccentText: "#04181B",
            Border: "#22303F",
            BorderStrong: "#33465A",
            Hover: "#1B2634",
            Pressed: "#233243",
            DangerHover: "#C42B1C",
            DangerPressed: "#A22216",
            DangerText: "#FFFFFF",
            Selection: "#332AA9B8",
            PageSelection: "#5C2AA9B8",
            ScrollThumb: "#2C3B4C",
            ScrollThumbHover: "#3E536A",
            SearchMatch: "#66E0B341",
            SearchMatchActive: "#B3F2A03D",
            HighlightYellow: "#78F7D64A",
            HighlightGreen: "#7849C97E",
            HighlightBlue: "#7848B8E8",
            HighlightPink: "#78E874B0",
            DonateHeart: "#F43F5E",
            StatusSuccess: "#4ADE80",
            DevBadgeText: "#FFFFB74D",
            DevBadgeBorder: "#66FFB74D"),

        [AppTheme.Gray] = new Palette(
            Bg: "#151517",
            Surface: "#1D1D20",
            SurfaceAlt: "#252529",
            TraySurface: "#212126",
            Canvas: "#121214",
            DarkPaper: "#1E1E22",
            PageShadow: "#2E000000",
            PageBorder: "#3A3A42",
            Text: "#ECECEF",
            TextMuted: "#9C9CA6",
            Accent: "#B4BBC4",
            AccentText: "#151517",
            Border: "#2E2E34",
            BorderStrong: "#42424A",
            Hover: "#27272C",
            Pressed: "#32323A",
            DangerHover: "#C42B1C",
            DangerPressed: "#A22216",
            DangerText: "#FFFFFF",
            Selection: "#33B4BBC4",
            PageSelection: "#666C7A89",
            ScrollThumb: "#3A3A42",
            ScrollThumbHover: "#4E4E58",
            SearchMatch: "#66C9A227",
            SearchMatchActive: "#B3E0B93A",
            HighlightYellow: "#78E8CB4A",
            HighlightGreen: "#7857B882",
            HighlightBlue: "#785EAEE0",
            HighlightPink: "#78DA77A6",
            DonateHeart: "#F43F5E",
            StatusSuccess: "#8FB49B",
            DevBadgeText: "#FFFFB74D",
            DevBadgeBorder: "#66FFB74D"),

        [AppTheme.Light] = new Palette(
            Bg: "#F4F1EC",
            Surface: "#FBF9F5",
            SurfaceAlt: "#EFEBE4",
            TraySurface: "#F5F1EB",
            Canvas: "#E8E4DC",
            DarkPaper: "#1F1E1C",
            PageShadow: "#28000000",
            PageBorder: "#C6BFB4",
            Text: "#1C1A17",
            TextMuted: "#6B655D",
            Accent: "#1F6F7A",
            AccentText: "#FFFFFF",
            Border: "#D8D2C8",
            BorderStrong: "#BFB7AA",
            Hover: "#EDE8E0",
            Pressed: "#E2DCD2",
            DangerHover: "#C42B1C",
            DangerPressed: "#A22216",
            DangerText: "#FFFFFF",
            Selection: "#331F6F7A",
            PageSelection: "#541F6F7A",
            ScrollThumb: "#C4BCB0",
            ScrollThumbHover: "#A9A093",
            SearchMatch: "#66E8C547",
            SearchMatchActive: "#B3F2B01E",
            HighlightYellow: "#84F6D440",
            HighlightGreen: "#764BC47C",
            HighlightBlue: "#7646ABE0",
            HighlightPink: "#76E26FA8",
            DonateHeart: "#E11D48",
            StatusSuccess: "#15803D",
            DevBadgeText: "#FFB45309",
            DevBadgeBorder: "#5AB45309"),
    };

    public record TintPalette(string DefaultHex, string GrayHex, string LightHex);

    private static readonly Dictionary<string, TintPalette> Tints = new(StringComparer.Ordinal)
    {
        [AccentTints.Cyan] = new TintPalette("#2AA9B8", "#30B8C8", "#1F6F7A"),
        [AccentTints.Blue] = new TintPalette("#5EA0F5", "#6BA8F8", "#225EB3"),
        [AccentTints.Violet] = new TintPalette("#A685F7", "#B296FA", "#6540C2"),
        [AccentTints.Pink] = new TintPalette("#F45BB8", "#F45BB8", "#B91C7A"),
        [AccentTints.Rose] = new TintPalette("#EC6C8F", "#F47C9D", "#B62B54"),
        [AccentTints.Red] = new TintPalette("#FF4D4D", "#FF4D4D", "#7F1D1D"),
        [AccentTints.Coral] = new TintPalette("#F07E5A", "#F68D6B", "#B84220"),
        [AccentTints.Amber] = new TintPalette("#E0A42B", "#EBB13C", "#915C08"),
        [AccentTints.Green] = new TintPalette("#34C282", "#3FD08E", "#17754B"),
        [AccentTints.Silver] = new TintPalette("#B4BBC4", "#B4BBC4", "#525862"),
    };

    public static AppTheme CurrentTheme { get; private set; } = AppTheme.Default;

    public static string CurrentTint { get; private set; } = AccentTints.Cyan;

    public static int CurrentIntensity { get; private set; } = AccentTints.DefaultIntensity;

    public static Palette Current => Palettes[CurrentTheme];

    /// <summary>
    /// Palette of any theme, including the ones that are not active. Exists for
    /// previews such as the theme cards in Settings; paint live UI from
    /// <see cref="Current"/> so it follows the applied theme.
    /// </summary>
    public static Palette PaletteOf(AppTheme theme)
    {
        return Palettes.TryGetValue(theme, out var palette) ? palette : Palettes[AppTheme.Default];
    }

    /// <summary>Resolved accent color for a theme, tint and intensity combination.</summary>
    public static Color AccentOf(
        AppTheme theme,
        string? tintId,
        int intensity = AccentTints.DefaultIntensity)
    {
        var normalized = AccentTints.Normalize(tintId);
        var tint = Tints.TryGetValue(normalized, out var entry) ? entry : Tints[AccentTints.Cyan];
        var hex = theme switch
        {
            AppTheme.Gray => tint.GrayHex,
            AppTheme.Light => tint.LightHex,
            _ => tint.DefaultHex,
        };
        return TintIntensity.Mute(FromHex(hex), intensity);
    }

    /// <summary>Fixed official brand cyan for external and suite identity surfaces, unaffected by UI accent tints or intensity.</summary>
    public static Color BrandAccent => AccentOf(CurrentTheme, AccentTints.Cyan);

    /// <summary>Calibrated five-token icon palette for the active theme and accent tint.</summary>
    public static BrandPalette Brand => BrandPalettes.Resolve(CurrentTheme, CurrentTint);

    /// <summary>Adaptive wordmark suffix color (55% brand bright blended with 45% primary text).</summary>
    public static Color WordmarkSuffix => BrandPalettes.MixWordmarkSuffix(Brand.Bright, Text);

    /// <summary>Opaque wordmark prefix color composited over <paramref name="surface"/> at 80% text opacity.</summary>
    public static Color WordmarkPrefix(Color surface) => BrandPalettes.PrefixColor(Text, surface);

    public static bool IsDark => CurrentTheme != AppTheme.Light;

    /// <summary>Foreground ink of the DEBUG-only Dev badge in the tray header.</summary>
    public static Color DevBadgeText => FromHex(Current.DevBadgeText);

    /// <summary>Hairline border of the DEBUG-only Dev badge in the tray header.</summary>
    public static Color DevBadgeBorder => FromHex(Current.DevBadgeBorder);

    public static event Action? Changed;

    public static void Apply(AppTheme theme, string? tintId = null, int? intensity = null)
    {
        if (!Palettes.ContainsKey(theme))
        {
            theme = AppTheme.Default;
        }
        CurrentTheme = theme;
        if (tintId is not null)
        {
            CurrentTint = AccentTints.Normalize(tintId);
        }
        if (intensity is not null)
        {
            CurrentIntensity = AccentTints.NormalizeIntensity(intensity.Value);
        }
        Changed?.Invoke();
    }

    public static void ApplyTint(string? tintId) => Apply(CurrentTheme, AccentTints.Normalize(tintId));

    public static void ApplyIntensity(int intensity) => Apply(CurrentTheme, null, intensity);

    // Frequently used colors as properties, so call sites read naturally.

    public static Color Bg => FromHex(Current.Bg);

    public static Color Surface => FromHex(Current.Surface);

    public static Color SurfaceAlt => FromHex(Current.SurfaceAlt);

    /// <summary>Flyout surface, nudged slightly away from the window panels.</summary>
    public static Color TraySurface => FromHex(Current.TraySurface);

    /// <summary>Tooltip card fill matching the suite's floating surfaces.</summary>
    public static Color TooltipSurface => CurrentTheme == AppTheme.Light ? Surface : TraySurface;

    /// <summary>Top color of the tooltip card vertical gradient.</summary>
    public static Color TooltipSurfaceTop => TrayCardTop;

    /// <summary>Tooltip outer hairline border tinted gently by the active theme.</summary>
    public static Color TooltipBorder => TrayCardBorder;

    /// <summary>Subtle top specular edge inside the tooltip card.</summary>
    public static Color TooltipSpecularity => TrayTopSpecularity;

    /// <summary>Shortcut keycap pill background inside tooltips.</summary>
    public static Color TooltipChipFill => CurrentTheme == AppTheme.Light
        ? SurfaceAlt
        : Blend(SurfaceAlt, Text, 0.08);

    /// <summary>Shortcut keycap pill border inside tooltips.</summary>
    public static Color TooltipChipBorder => CurrentTheme == AppTheme.Light
        ? BorderStrong
        : Blend(BorderStrong, Text, 0.14);

    /// <summary>Shortcut keycap pill text inside tooltips.</summary>
    public static Color TooltipChipText => CurrentTheme == AppTheme.Light
        ? TextMuted
        : Blend(Text, TextMuted, 0.20);

    /// <summary>Top color of the tray card vertical gradient.</summary>
    public static Color TrayCardTop => CurrentTheme switch
    {
        AppTheme.Gray => Blend(TraySurface, SurfaceAlt, 0.18),
        AppTheme.Light => Blend(TraySurface, Surface, 0.45),
        _ => Blend(TraySurface, SurfaceAlt, 0.22),
    };

    /// <summary>Outer border color of the floating tray card.</summary>
    public static Color TrayCardBorder => CurrentTheme switch
    {
        AppTheme.Gray => BorderStrong,
        AppTheme.Light => Blend(BorderStrong, Accent, 0.20),
        _ => Blend(BorderStrong, Accent, 0.24),
    };

    /// <summary>Subtle specular hairline across the top edge of the tray card.</summary>
    public static Color TrayTopSpecularity => CurrentTheme switch
    {
        AppTheme.Gray => Color.FromArgb(18, 255, 255, 255),
        AppTheme.Light => Color.FromArgb(165, 255, 255, 255),
        _ => Color.FromArgb(24, 255, 255, 255),
    };

    /// <summary>Soft ambient radial glow at the top of the tray card.</summary>
    public static Color TrayAmbientGlow => CurrentTheme switch
    {
        AppTheme.Gray => Color.Transparent,
        AppTheme.Light => Color.FromArgb(14, Accent),
        _ => Color.FromArgb(26, Accent),
    };

    /// <summary>Hover fill for normal rows in the tray menu.</summary>
    public static Color TrayRowHover => CurrentTheme switch
    {
        AppTheme.Gray => Hover,
        AppTheme.Light => Blend(Hover, Accent, 0.12),
        _ => Blend(Hover, Accent, 0.16),
    };

    /// <summary>Pressed fill for normal rows in the tray menu.</summary>
    public static Color TrayRowPressed => CurrentTheme switch
    {
        AppTheme.Gray => Pressed,
        AppTheme.Light => Blend(Pressed, Accent, 0.20),
        _ => Blend(Pressed, Accent, 0.24),
    };

    /// <summary>Soft red hover wash for the Exit row in the tray menu.</summary>
    public static Color TrayDangerRowHover => Color.FromArgb(IsDark ? 36 : 24, DangerHover);

    /// <summary>Pressed red wash for the Exit row in the tray menu.</summary>
    public static Color TrayDangerRowPressed => Color.FromArgb(IsDark ? 56 : 40, DangerHover);

    /// <summary>Background fill of the version badge inside the tray header.</summary>
    public static Color TrayVersionPillFill => CurrentTheme == AppTheme.Gray
        ? SurfaceAlt
        : Color.FromArgb(IsDark ? 24 : 20, Accent);

    /// <summary>Border color of the version badge inside the tray header.</summary>
    public static Color TrayVersionPillBorder => CurrentTheme == AppTheme.Gray
        ? BorderStrong
        : Color.FromArgb(IsDark ? 64 : 56, Accent);

    /// <summary>Foreground ink of the version badge inside the tray header.</summary>
    public static Color TrayVersionPillText => CurrentTheme == AppTheme.Gray ? TextMuted : Accent;

    /// <summary>Resting fill of the Suite flyout footer pill button.</summary>
    public static Color TrayFooterPillFill => CurrentTheme == AppTheme.Gray
        ? SurfaceAlt
        : Color.FromArgb(IsDark ? 20 : 14, Accent);

    /// <summary>Hover fill of the Suite flyout footer pill button.</summary>
    public static Color TrayFooterPillHover => CurrentTheme == AppTheme.Gray
        ? Hover
        : Color.FromArgb(IsDark ? 42 : 30, Accent);

    /// <summary>Resting border of the Suite flyout footer pill button.</summary>
    public static Color TrayFooterPillBorder => CurrentTheme == AppTheme.Gray
        ? BorderStrong
        : Color.FromArgb(IsDark ? 64 : 52, Accent);

    /// <summary>Soft halo drawn behind the active tray status dot.</summary>
    public static Color TrayStatusGlow => Color.FromArgb(IsDark ? 72 : 44, StatusSuccess);

    /// <summary>Soft halo drawn behind sister-app icons in the Suite flyout.</summary>
    public static Color TraySuiteIconGlow => CurrentTheme switch
    {
        AppTheme.Gray => Color.FromArgb(20, TextMuted),
        AppTheme.Light => Color.FromArgb(20, Accent),
        _ => Color.FromArgb(34, Accent),
    };

    // About modal tokens aligned with CyberNotes's AboutModal surface hierarchy.

    public static Color AboutCardTop => CurrentTheme switch
    {
        AppTheme.Gray => Surface,
        AppTheme.Light => Surface,
        _ => Blend(Surface, Bg, 0.35),
    };

    public static Color AboutCardBottom => Bg;

    public static Color AboutCardBorder => CurrentTheme switch
    {
        AppTheme.Gray => BorderStrong,
        AppTheme.Light => Blend(BorderStrong, Accent, 0.22),
        _ => Blend(BorderStrong, Accent, 0.30),
    };

    public static Color AboutTopSpecularity => CurrentTheme switch
    {
        AppTheme.Gray => Color.FromArgb(24, 255, 255, 255),
        AppTheme.Light => Color.FromArgb(190, 255, 255, 255),
        _ => Color.FromArgb(44, 255, 255, 255),
    };

    public static Color AboutAmbientGlowPrimary => CurrentTheme switch
    {
        AppTheme.Gray => Color.Transparent,
        AppTheme.Light => Color.FromArgb(20, Accent),
        _ => Color.FromArgb(34, Accent),
    };

    public static Color AboutAmbientGlowSecondary => CurrentTheme switch
    {
        AppTheme.Gray => Color.Transparent,
        AppTheme.Light => Color.FromArgb(12, Brand.Tab),
        _ => Color.FromArgb(20, Brand.Mid),
    };

    public static Color AboutMaintenanceBg => CurrentTheme switch
    {
        AppTheme.Gray => Blend(Surface, Bg, 0.50),
        AppTheme.Light => Blend(SurfaceAlt, Surface, 0.45),
        _ => Blend(Surface, Bg, 0.55),
    };

    public static Color AboutMaintenanceBorder => Border;

    public static Color AboutActionBg => CurrentTheme switch
    {
        AppTheme.Gray => SurfaceAlt,
        AppTheme.Light => Surface,
        _ => Surface,
    };

    public static Color AboutActionHoverBg => CurrentTheme switch
    {
        AppTheme.Gray => Hover,
        AppTheme.Light => Blend(Hover, Accent, 0.10),
        _ => Blend(Hover, Accent, 0.14),
    };

    public static Color AboutActionHoverBorder => CurrentTheme switch
    {
        AppTheme.Gray => BorderStrong,
        AppTheme.Light => Blend(BorderStrong, Accent, 0.40),
        _ => Blend(BorderStrong, Accent, 0.45),
    };

    public static Color AboutSuiteTileBg => CurrentTheme switch
    {
        AppTheme.Gray => SurfaceAlt,
        AppTheme.Light => Surface,
        _ => Surface,
    };

    public static Color AboutSuiteTileHoverBg => CurrentTheme switch
    {
        AppTheme.Gray => Hover,
        AppTheme.Light => Blend(Hover, Accent, 0.12),
        _ => Blend(Hover, Accent, 0.16),
    };

    public static Color AboutSuiteTileHoverBorder => CurrentTheme switch
    {
        AppTheme.Gray => BorderStrong,
        AppTheme.Light => Blend(BorderStrong, Accent, 0.50),
        _ => Blend(BorderStrong, Accent, 0.55),
    };

    public static Color AboutFooterBg => CurrentTheme switch
    {
        AppTheme.Gray => Blend(Surface, Bg, 0.60),
        AppTheme.Light => SurfaceAlt,
        _ => Blend(Surface, Bg, 0.65),
    };

    // Shared suite modal tokens for CloseConfirmDialog, KeyboardShortcutsDialog, and VersionBadge.

    public static Color ModalSectionDivider => CurrentTheme == AppTheme.Gray
        ? Color.FromArgb(75, Accent)
        : Color.FromArgb(96, Accent);

    public static Color ModalAccentBadgeFill => CurrentTheme switch
    {
        AppTheme.Gray => SurfaceAlt,
        AppTheme.Light => Color.FromArgb(24, Accent),
        _ => Color.FromArgb(32, Accent),
    };

    public static Color ModalAccentBadgeBorder => CurrentTheme switch
    {
        AppTheme.Gray => BorderStrong,
        AppTheme.Light => Color.FromArgb(80, Accent),
        _ => Color.FromArgb(96, Accent),
    };

    public static Color ModalDangerBadgeFill => Color.FromArgb(IsDark ? 36 : 24, DangerHover);

    public static Color ModalDangerBadgeBorder => Color.FromArgb(IsDark ? 95 : 78, DangerHover);

    public static Color ModalDangerCardHoverBg => Color.FromArgb(IsDark ? 28 : 18, DangerHover);

    public static Color ModalDangerCardHoverBorder => Color.FromArgb(IsDark ? 120 : 96, DangerHover);

    public static Color ModalKeyChipBg => SurfaceAlt;

    public static Color ModalKeyChipBorder => BorderStrong;

    public static Color VersionBadgeAccentFill => CurrentTheme switch
    {
        AppTheme.Gray => SurfaceAlt,
        AppTheme.Light => Color.FromArgb(26, Accent),
        _ => Color.FromArgb(40, Accent),
    };

    public static Color VersionBadgeAccentBorder => CurrentTheme == AppTheme.Gray ? BorderStrong : Accent;

    public static Color VersionBadgeAccentText => CurrentTheme == AppTheme.Gray ? Text : Accent;

    // Suite toggle switch tokens aligned with CyberNotes .custom-switch.

    public static Color SwitchOffBg => CurrentTheme switch
    {
        AppTheme.Gray => FromHex("#737373"),
        AppTheme.Light => FromHex("#D1D5DE"),
        _ => FromHex("#5E6672"),
    };

    public static Color SwitchOffBorder => CurrentTheme switch
    {
        AppTheme.Gray => FromHex("#858585"),
        AppTheme.Light => FromHex("#939BA8"),
        _ => Color.Transparent,
    };

    public static Color SwitchOffThumb => CurrentTheme switch
    {
        AppTheme.Gray => FromHex("#161616"),
        AppTheme.Light => FromHex("#5A6270"),
        _ => FromHex("#12161E"),
    };

    public static Color SwitchOnThumb => Color.White;

    public static Color SwitchOnCheck => Color.FromArgb(0x12, 0x16, 0x1E);

    public static Color SwitchOnGlow => CurrentTheme switch
    {
        AppTheme.Gray => Color.FromArgb(26, Accent),
        AppTheme.Light => Color.FromArgb(32, Accent),
        _ => Color.FromArgb(64, Accent),
    };

    /// <summary>Blends <paramref name="a"/> toward <paramref name="b"/> by <paramref name="bWeight"/> (0..1).</summary>
    public static Color Blend(Color a, Color b, double bWeight)
    {
        var w = Math.Clamp(bWeight, 0.0, 1.0);
        var inv = 1.0 - w;
        return Color.FromArgb(
            (int)Math.Round(a.A * inv + b.A * w),
            (int)Math.Round(a.R * inv + b.R * w),
            (int)Math.Round(a.G * inv + b.G * w),
            (int)Math.Round(a.B * inv + b.B * w));
    }

    public static Color Canvas => FromHex(Current.Canvas);

    public static Color Text => FromHex(Current.Text);

    public static Color TextMuted => FromHex(Current.TextMuted);

    public static Color Accent => AccentOf(CurrentTheme, CurrentTint, CurrentIntensity);

    public static Color AccentText => FromHex(Current.AccentText);

    public static Color Border => FromHex(Current.Border);

    public static Color BorderStrong => FromHex(Current.BorderStrong);

    public static Color Hover => FromHex(Current.Hover);

    public static Color Pressed => FromHex(Current.Pressed);

    public static Color DangerHover => FromHex(Current.DangerHover);

    public static Color DangerPressed => FromHex(Current.DangerPressed);

    public static Color DangerText => FromHex(Current.DangerText);

    public static Color Selection => Color.FromArgb(0x33, Accent);

    public static Color PageSelection => Color.FromArgb(CurrentTheme == AppTheme.Light ? 0x54 : 0x5C, Accent);

    public static Color ScrollThumb => FromHex(Current.ScrollThumb);

    public static Color ScrollThumbHover => FromHex(Current.ScrollThumbHover);

    public static Color PageShadow => FromHex(Current.PageShadow);

    public static Color PageBorder => FromHex(Current.PageBorder);

    /// <summary>Search hit highlight, drawn under the selection.</summary>
    public static Color SearchMatch => FromHex(Current.SearchMatch);

    /// <summary>Highlight for the match the navigation is currently on.</summary>
    public static Color SearchMatchActive => FromHex(Current.SearchMatchActive);

    /// <summary>Paper color. Always white, in every theme: it is the document.</summary>
    /// <summary>Quiet fill for resting inactive document tabs.</summary>
    public static Color TabInactiveFill => CurrentTheme switch
    {
        AppTheme.Light => Blend(Bg, SurfaceAlt, 0.45),
        _ => Blend(Bg, SurfaceAlt, 0.34),
    };

    /// <summary>Fill for hovered inactive document tabs.</summary>
    public static Color TabInactiveHoverFill => CurrentTheme switch
    {
        AppTheme.Light => Blend(Bg, Hover, 0.78),
        _ => Blend(Bg, Hover, 0.72),
    };

    /// <summary>Subtle outline for resting inactive document tabs.</summary>
    public static Color TabInactiveBorder => CurrentTheme switch
    {
        AppTheme.Light => Blend(Bg, Border, 0.72),
        _ => Blend(Bg, Border, 0.60),
    };

    public static Color Paper => Color.White;

    /// <summary>Inverted paper color when dark reading filter is active.</summary>
    public static Color DarkPaper => FromHex(Current.DarkPaper);

    /// <summary>Heart accent color for donate links and buttons.</summary>
    public static Color DonateHeart => FromHex(Current.DonateHeart);

    /// <summary>
    /// Success-state color of the tray status card dot: tuned per theme so the
    /// dot reads as "working" on both dark and warm light surfaces.
    /// </summary>
    public static Color StatusSuccess => FromHex(Current.StatusSuccess);

    /// <summary>User highlight color by identifier (<c>yellow</c>, <c>green</c>, <c>blue</c>, <c>pink</c>).</summary>
    public static Color HighlightColor(string? colorKey)
    {
        return HighlightColors.Normalize(colorKey) switch
        {
            HighlightColors.Green => FromHex(Current.HighlightGreen),
            HighlightColors.Blue => FromHex(Current.HighlightBlue),
            HighlightColors.Pink => FromHex(Current.HighlightPink),
            _ => FromHex(Current.HighlightYellow),
        };
    }

    /// <summary>Parses a palette hex literal; public so previews can draw the palette of a theme that is not active.</summary>
    public static Color FromHex(string hex)
    {
        var value = hex.TrimStart('#');
        if (value.Length == 8)
        {
            return Color.FromArgb(
                Convert.ToInt32(value.Substring(0, 2), 16),
                Convert.ToInt32(value.Substring(2, 2), 16),
                Convert.ToInt32(value.Substring(4, 2), 16),
                Convert.ToInt32(value.Substring(6, 2), 16));
        }
        if (value.Length == 6)
        {
            return Color.FromArgb(
                Convert.ToInt32(value.Substring(0, 2), 16),
                Convert.ToInt32(value.Substring(2, 2), 16),
                Convert.ToInt32(value.Substring(4, 2), 16));
        }
        throw new FormatException($"Unsupported color literal '{hex}'.");
    }
}
