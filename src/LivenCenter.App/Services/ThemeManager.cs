using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using LivenCenter.Core.Settings;

namespace LivenCenter.App.Services;

public sealed record AccentPalette(
    string Id,
    string NameRu,
    string NameEn,
    string DarkHex,
    string DarkFgHex,
    string LightHex,
    string LightFgHex,
    bool IsGradient = false);

public sealed record BackdropState(bool IsLiquidGlass, bool IsDarkGlass, double Density);

public sealed class ThemeManager
{
    public static readonly IReadOnlyList<AccentPalette> Accents = new List<AccentPalette>
    {
        new("prism",   "Градиент", "Gradient", "#7D85FF", "#FFFFFF", "#0E1015", "#FFFFFF", IsGradient: true),
        new("blue",    "Кобальт",  "Cobalt",   "#3B82F6", "#FFFFFF", "#2563EB", "#FFFFFF"),
        new("emerald", "Изумруд",  "Emerald",  "#10B981", "#041711", "#059669", "#FFFFFF"),
        new("amber",   "Янтарь",   "Amber",    "#F59E0B", "#191002", "#D97706", "#FFFFFF"),
        new("crimson", "Кармин",   "Crimson",  "#EF4444", "#FFFFFF", "#DC2626", "#FFFFFF"),
        new("violet",  "Индиго",   "Indigo",   "#8B5CF6", "#FFFFFF", "#7C3AED", "#FFFFFF"),
        new("mono",    "Монохром", "Mono",     "#E4E4E7", "#09090B", "#0E1015", "#FFFFFF")
    };

    private AppThemeMode _mode = AppThemeMode.System;
    private string _accentId = AppSettings.DefaultAccentPrism;
    private LiquidGlassTone _glassTone = LiquidGlassTone.Dark;
    private double _glassDensity = 0.55;

    public AppThemeMode CurrentMode => _mode;
    public string CurrentAccentId => _accentId;
    public LiquidGlassTone CurrentGlassTone => _glassTone;
    public double CurrentGlassDensity => _glassDensity;

    public event EventHandler<BackdropState>? BackdropChanged;

    public void Apply(AppSettings settings)
    {
        Apply(settings.ThemeMode, settings.AccentId, settings.GlassTone, settings.GlassDensity);
    }

    public void Apply(
        AppThemeMode mode,
        string accentId,
        LiquidGlassTone glassTone = LiquidGlassTone.Dark,
        double glassDensity = 0.55)
    {
        _mode = mode;
        _accentId = string.IsNullOrWhiteSpace(accentId) ? AppSettings.DefaultAccentPrism : accentId;
        _glassTone = glassTone;
        _glassDensity = Math.Clamp(glassDensity, 0.0, 1.0);

        var app = Application.Current;
        if (app == null)
            return;

        app.RequestedThemeVariant = mode switch
        {
            AppThemeMode.Light => ThemeVariant.Light,
            AppThemeMode.Dark => ThemeVariant.Dark,
            AppThemeMode.LiquidGlass => glassTone == LiquidGlassTone.Light ? ThemeVariant.Light : ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };

        ApplyDynamicBrushes(app);
    }

    public void OnActualThemeVariantChanged()
    {
        if (Application.Current is { } app)
            ApplyDynamicBrushes(app);
    }

    public BackdropState GetCurrentBackdropState()
        => new(_mode == AppThemeMode.LiquidGlass, _glassTone == LiquidGlassTone.Dark, _glassDensity);

    public static IBrush CreateSwatchBrush(AccentPalette palette)
    {
        if (palette.IsGradient)
        {
            return new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#6EEBD7"), 0.0),
                    new GradientStop(Color.Parse("#A4ACFF"), 0.5),
                    new GradientStop(Color.Parse("#FFA6D6"), 1.0)
                }
            };
        }

        return new SolidColorBrush(Color.Parse(palette.DarkHex));
    }

    private void ApplyDynamicBrushes(Application app)
    {
        var accent = Accents.FirstOrDefault(a => a.Id.Equals(_accentId, StringComparison.OrdinalIgnoreCase)) ?? Accents[0];
        var res = app.Resources;

        if (_mode == AppThemeMode.LiquidGlass)
        {
            ApplyLiquidGlassBrushes(res, accent, _glassTone == LiquidGlassTone.Dark, _glassDensity);
        }
        else
        {
            var isDark = app.ActualThemeVariant == ThemeVariant.Dark;
            ApplyStandardBrushes(res, accent, isDark);
        }

        BackdropChanged?.Invoke(this, GetCurrentBackdropState());
    }

    private static void ApplyStandardBrushes(IResourceDictionary res, AccentPalette accent, bool isDark)
    {
        var accentColor = Color.Parse(isDark ? accent.DarkHex : accent.LightHex);
        var accentFg = Color.Parse(isDark ? accent.DarkFgHex : accent.LightFgHex);
        var accentSoft = WithAlpha(accentColor, isDark ? 0.17 : 0.13);

        IBrush primaryFill = accent.IsGradient
            ? (isDark ? CreateDarkPrismActionBrush() : new SolidColorBrush(Color.Parse("#0E1015")))
            : new SolidColorBrush(accentColor);
        var primaryFg = new SolidColorBrush(accentFg);

        res["AccentColor"] = accentColor;
        res["AccentBrush"] = new SolidColorBrush(accent.IsGradient && !isDark ? Color.Parse("#7C82F8") : accentColor);
        res["AccentForegroundBrush"] = primaryFg;
        res["AccentSoftBrush"] = new SolidColorBrush(accentSoft);

        res["PrimaryButtonBgBrush"] = primaryFill;
        res["PrimaryButtonHoverBgBrush"] = primaryFill;
        res["PrimaryButtonFgBrush"] = primaryFg;
        res["PrimaryButtonBorderBrush"] = Brushes.Transparent;
        res["PillActiveBgBrush"] = primaryFill;
        res["PillActiveFgBrush"] = primaryFg;
        res["NavActiveBgBrush"] = primaryFill;
        res["NavActiveFgBrush"] = primaryFg;
        res["ToggleOnBrush"] = primaryFill;
        res["ToggleThumbOnBrush"] = primaryFg;
        res["ToggleThumbBgBrush"] = new SolidColorBrush(Colors.White);
        res["ToggleTrackBorderBrush"] = Brushes.Transparent;
        res["ToggleThumbBorderBrush"] = Brushes.Transparent;
        res["ProgressFillBrush"] = primaryFill;
        res["StatusUpdateBgBrush"] = primaryFill;
        res["StatusUpdateFgBrush"] = primaryFg;

        if (isDark)
        {
            // Linear / Raycast inspired 4-step dark surface ladder with WCAG AA+ ink contrast
            var stageBg = Color.Parse("#0C0D11");
            var surface2 = new SolidColorBrush(Color.Parse("#1D202A"));
            var surfaceHover = new SolidColorBrush(Color.Parse("#252936"));
            var subtle = new SolidColorBrush(Color.Parse("#232734"));
            var strong = new SolidColorBrush(Color.Parse("#363C4E"));

            res["WindowBackdropBrush"] = new SolidColorBrush(stageBg);
            res["ShellRailBgBrush"] = new SolidColorBrush(Color.Parse("#101217"));
            res["StageBgBrush"] = new SolidColorBrush(stageBg);
            res["SurfaceBrush"] = new SolidColorBrush(Color.Parse("#15171F"));
            res["Surface2Brush"] = surface2;
            res["SurfaceHoverBrush"] = surfaceHover;
            res["ModalSurfaceBrush"] = new SolidColorBrush(Color.Parse("#14161E"));
            res["GlassSubcardBgBrush"] = surface2;

            res["BorderSubtleBrush"] = subtle;
            res["BorderStrongBrush"] = strong;
            res["DividerBrush"] = subtle;
            res["VerticalDividerBrush"] = subtle;

            res["PillTrackBgBrush"] = surface2;
            res["PillTrackBorderBrush"] = subtle;
            res["GlassControlBgBrush"] = surface2;
            res["GlassControlHoverBgBrush"] = surfaceHover;
            res["GlassControlBorderBrush"] = subtle;

            res["InkPrimaryBrush"] = new SolidColorBrush(Color.Parse("#F3F5F9"));
            res["InkSecondaryBrush"] = new SolidColorBrush(Color.Parse("#B7BFCE"));
            res["InkMutedBrush"] = new SolidColorBrush(Color.Parse("#8C95A8"));
            res["ToggleOffBrush"] = new SolidColorBrush(Color.Parse("#2B303E"));
            res["StatusActiveBgBrush"] = new SolidColorBrush(accentSoft);
            res["StatusActiveFgBrush"] = new SolidColorBrush(accent.IsGradient ? Color.Parse("#A4ACFF") : accentColor);
            res["SuccessInkBrush"] = new SolidColorBrush(accent.IsGradient ? Color.Parse("#8CF0DF") : accentColor);

            if (accent.IsGradient)
            {
                res["TopPrismBrush"] = CreatePrismEdgeBrush(alpha: 0.90);
                res["CardCoverPrimaryBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse("#152527"), 0.0),
                        new GradientStop(Color.Parse("#1B1C2E"), 0.52),
                        new GradientStop(Color.Parse("#271A26"), 1.0)
                    }
                };
                res["CardCoverAltBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse("#1A1B2C"), 0.0),
                        new GradientStop(Color.Parse("#152426"), 1.0)
                    }
                };
            }
            else if (accent.Id == "mono")
            {
                res["TopPrismBrush"] = Brushes.Transparent;
                res["CardCoverPrimaryBrush"] = new SolidColorBrush(Color.Parse("#1D1D24"));
                res["CardCoverAltBrush"] = new SolidColorBrush(Color.Parse("#1B1B22"));
            }
            else
            {
                res["TopPrismBrush"] = CreateSolidAccentEdgeBrush(accentColor, alpha: 0.85);
                var coverTint = Blend(Color.Parse("#17171E"), accentColor, 0.14);
                var coverBase = Blend(Color.Parse("#15151B"), accentColor, 0.05);
                res["CardCoverPrimaryBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(coverTint, 0.0),
                        new GradientStop(coverBase, 1.0)
                    }
                };
                res["CardCoverAltBrush"] = new SolidColorBrush(coverBase);
            }

            res["CardTopSpecularBrush"] = new SolidColorBrush(Color.Parse("#14FFFFFF"));
            res["ModalBackdropBrush"] = new SolidColorBrush(Color.Parse("#88050608"));
        }
        else
        {
            // Apple parchment light surface ladder with WCAG AA+ ink contrast
            var stageBg = Color.Parse("#F4F5F8");
            var surface2 = new SolidColorBrush(Color.Parse("#ECEEF3"));
            var surfaceHover = new SolidColorBrush(Color.Parse("#E2E5EC"));
            var subtle = new SolidColorBrush(Color.Parse("#E2E5EC"));
            var strong = new SolidColorBrush(Color.Parse("#C7CDD9"));

            res["WindowBackdropBrush"] = new SolidColorBrush(stageBg);
            res["ShellRailBgBrush"] = new SolidColorBrush(Color.Parse("#FFFFFF"));
            res["StageBgBrush"] = new SolidColorBrush(stageBg);
            res["SurfaceBrush"] = new SolidColorBrush(Color.Parse("#FFFFFF"));
            res["Surface2Brush"] = surface2;
            res["SurfaceHoverBrush"] = surfaceHover;
            res["ModalSurfaceBrush"] = new SolidColorBrush(Color.Parse("#FFFFFF"));
            res["GlassSubcardBgBrush"] = surface2;

            res["BorderSubtleBrush"] = subtle;
            res["BorderStrongBrush"] = strong;
            res["DividerBrush"] = subtle;
            res["VerticalDividerBrush"] = subtle;

            res["PillTrackBgBrush"] = surface2;
            res["PillTrackBorderBrush"] = subtle;
            res["GlassControlBgBrush"] = surface2;
            res["GlassControlHoverBgBrush"] = surfaceHover;
            res["GlassControlBorderBrush"] = subtle;

            res["InkPrimaryBrush"] = new SolidColorBrush(Color.Parse("#111318"));
            res["InkSecondaryBrush"] = new SolidColorBrush(Color.Parse("#3E4554"));
            res["InkMutedBrush"] = new SolidColorBrush(Color.Parse("#5C6578"));
            res["ToggleOffBrush"] = new SolidColorBrush(Color.Parse("#CBD0DA"));
            res["StatusActiveBgBrush"] = accent.IsGradient
                ? new SolidColorBrush(Color.Parse("#E00E1015"))
                : new SolidColorBrush(accentSoft);
            res["StatusActiveFgBrush"] = accent.IsGradient
                ? new SolidColorBrush(Color.Parse("#FFFFFF"))
                : new SolidColorBrush(accentColor);
            res["SuccessInkBrush"] = new SolidColorBrush(accent.IsGradient ? Color.Parse("#0B0C10") : accentColor);

            if (accent.IsGradient)
            {
                res["TopPrismBrush"] = CreatePrismEdgeBrush(alpha: 1.0);
                res["CardCoverPrimaryBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse("#E8FAF6"), 0.0),
                        new GradientStop(Color.Parse("#EEEDFF"), 0.52),
                        new GradientStop(Color.Parse("#FCECF4"), 1.0)
                    }
                };
                res["CardCoverAltBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.Parse("#EFF0FF"), 0.0),
                        new GradientStop(Color.Parse("#E7F9F5"), 1.0)
                    }
                };
            }
            else if (accent.Id == "mono")
            {
                res["TopPrismBrush"] = Brushes.Transparent;
                res["CardCoverPrimaryBrush"] = new SolidColorBrush(Color.Parse("#EFF1F5"));
                res["CardCoverAltBrush"] = new SolidColorBrush(Color.Parse("#EAECEF"));
            }
            else
            {
                res["TopPrismBrush"] = CreateSolidAccentEdgeBrush(accentColor, alpha: 0.90);
                var coverTint = Blend(Color.Parse("#F7F8FB"), accentColor, 0.12);
                var coverSoft = Blend(Color.Parse("#F9FAFC"), accentColor, 0.04);
                res["CardCoverPrimaryBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(coverTint, 0.0),
                        new GradientStop(coverSoft, 1.0)
                    }
                };
                res["CardCoverAltBrush"] = new SolidColorBrush(coverSoft);
            }

            res["CardTopSpecularBrush"] = new SolidColorBrush(Color.Parse("#E6FFFFFF"));
            res["ModalBackdropBrush"] = new SolidColorBrush(Color.Parse("#70080A0F"));
        }
    }

    private static void ApplyLiquidGlassBrushes(
        IResourceDictionary res,
        AccentPalette accent,
        bool isDarkGlass,
        double density)
    {
        // Single unified Apple-style Liquid Glass curve:
        // d = 0.0 -> crystal clear blown glass (crisp edge sheen, translucent dark/light veil for readability)
        // d = 0.55 -> balanced rich Liquid Glass
        // d = 1.0 -> deep obsidian / dense porcelain frosted glass (90-95% peak opacity for effortless contrast)
        var d = Math.Clamp(density, 0.0, 1.0);
        // Gentle ease-in-out curve so mid-to-high slider positions deliver rich deep frosting without losing low-end clarity
        var frost = Math.Pow(d, 0.88);
        var sheen = Lerp(0.86, 0.42, d);
        var tintMix = Lerp(0.04, 0.10, d);

        var accentColor = Color.Parse(isDarkGlass ? accent.DarkHex : accent.LightHex);
        var accentFg = Color.Parse(isDarkGlass ? accent.DarkFgHex : accent.LightFgHex);
        var glassTintColor = accent.IsGradient ? Color.Parse("#9AA2FF") : accentColor;

        // Window backdrop MUST stay transparent so real Windows DWM AcrylicBlur shows through cleanly
        res["WindowBackdropBrush"] = Brushes.Transparent;

        res["AccentColor"] = accentColor;
        res["AccentBrush"] = new SolidColorBrush(accent.IsGradient ? Color.Parse(isDarkGlass ? "#A4ACFF" : "#6D74F6") : accentColor);
        res["AccentForegroundBrush"] = new SolidColorBrush(accentFg);
        res["AccentSoftBrush"] = new SolidColorBrush(WithAlpha(accentColor, isDarkGlass ? 0.26 : 0.18));

        // Translucent glossy Liquid Glass primary capsules (soft top sheen -> velvety core -> delicate bounce)
        var primaryFill = CreateGlassPrimaryBrush(accent, accentColor, isDarkGlass, frost, hover: false);
        var primaryHoverFill = CreateGlassPrimaryBrush(accent, accentColor, isDarkGlass, frost, hover: true);
        var primaryFg = new SolidColorBrush(accent.IsGradient ? Colors.White : accentFg);

        res["PrimaryButtonBgBrush"] = primaryFill;
        res["PrimaryButtonHoverBgBrush"] = primaryHoverFill;
        res["PrimaryButtonFgBrush"] = primaryFg;
        res["PrimaryButtonBorderBrush"] = CreateGlassRimBrush(
            topLeft: WithAlpha(Colors.White, isDarkGlass ? 0.24 + sheen * 0.12 : 0.65 + sheen * 0.20),
            mid: WithAlpha(Colors.White, isDarkGlass ? 0.05 : 0.18),
            bottomRight: WithAlpha(accent.IsGradient ? Color.Parse("#D0D4FF") : Colors.White, isDarkGlass ? 0.12 : 0.34));

        res["PillActiveBgBrush"] = primaryFill;
        res["PillActiveFgBrush"] = primaryFg;
        res["NavActiveBgBrush"] = primaryFill;
        res["NavActiveFgBrush"] = primaryFg;
        res["ToggleOnBrush"] = primaryFill;
        res["ToggleThumbOnBrush"] = CreateGlassThumbBrush(accent, isDarkGlass, isOn: true);
        res["ToggleThumbBgBrush"] = CreateGlassThumbBrush(accent, isDarkGlass, isOn: false);
        res["ProgressFillBrush"] = primaryFill;
        res["StatusUpdateBgBrush"] = primaryFill;
        res["StatusUpdateFgBrush"] = primaryFg;

        if (isDarkGlass)
        {
            // Velvety dark smoked graphite-obsidian glass (rich & dark at peak, never harsh wireframe black!)
            var stageDark = Blend(Color.Parse("#0C0F16"), glassTintColor, tintMix * 0.45);
            var railDark = Blend(Color.Parse("#0B0E15"), glassTintColor, tintMix * 0.35);
            var cardDark = Blend(Color.Parse("#141822"), glassTintColor, tintMix * 0.45);

            // Smooth unified backdrop & rail (seamless transition, no jarring cut between titlebar, sidebar & stage!)
            res["StageBgBrush"] = new SolidColorBrush(WithAlpha(stageDark, Lerp(0.18, 0.89, frost)));
            res["ShellRailBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.25, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Blend(railDark, Colors.White, 0.025 * sheen), Lerp(0.24, 0.92, frost)), 0.0),
                    new GradientStop(WithAlpha(railDark, Lerp(0.22, 0.90, frost)), 1.0)
                }
            };

            // Floating Dark Liquid Glass Cards (silky diagonal gradient, whisper-soft glass depth)
            var cardTopLeft = Blend(cardDark, Colors.White, 0.035 + sheen * 0.035);
            var cardBottomRight = Blend(cardDark, glassTintColor, 0.02 + tintMix * 0.22);
            res["SurfaceBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(cardTopLeft, Lerp(0.36, 0.92, frost)), 0.0),
                    new GradientStop(WithAlpha(cardBottomRight, Lerp(0.30, 0.88, frost)), 1.0)
                }
            };

            // Soft recessed sub-surface (Settings Liquid Glass block) — subtle tonal shift instead of harsh boxed wireframe
            res["GlassSubcardBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Color.Parse("#0B0E16"), Lerp(0.28, 0.60, frost)), 0.0),
                    new GradientStop(WithAlpha(Color.Parse("#0D1019"), Lerp(0.34, 0.68, frost)), 1.0)
                }
            };

            res["Surface2Brush"] = new SolidColorBrush(WithAlpha(Blend(cardDark, Colors.White, 0.10), Lerp(0.38, 0.72, frost)));
            res["SurfaceHoverBrush"] = new SolidColorBrush(WithAlpha(Blend(cardDark, Colors.White, 0.16), Lerp(0.50, 0.82, frost)));
            res["ModalSurfaceBrush"] = new SolidColorBrush(WithAlpha(Blend(Color.Parse("#121620"), glassTintColor, tintMix * 0.35), Lerp(0.88, 0.97, frost)));

            // Segmented Pill Tracks (silky recessed smoked glass well — NO loud white outline!)
            res["PillTrackBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Color.Parse("#080B12"), Lerp(0.44, 0.78, frost)), 0.0),
                    new GradientStop(WithAlpha(Color.Parse("#111521"), Lerp(0.38, 0.72, frost)), 1.0)
                }
            };
            res["PillTrackBorderBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.11 + sheen * 0.06),
                mid: WithAlpha(Colors.White, 0.04),
                bottomRight: WithAlpha(Colors.White, 0.08));

            // Floating Dark Glass Lens Buttons, Search Pills, Capsules & ComboBoxes (smooth velvety finish, soft rim)
            res["GlassControlBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Blend(cardDark, Colors.White, 0.09 + sheen * 0.03), Lerp(0.46, 0.86, frost)), 0.0),
                    new GradientStop(WithAlpha(Blend(cardDark, Colors.White, 0.03), Lerp(0.42, 0.82, frost)), 0.55),
                    new GradientStop(WithAlpha(Color.Parse("#0E121B"), Lerp(0.46, 0.86, frost)), 1.0)
                }
            };
            res["GlassControlHoverBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Blend(cardDark, Colors.White, 0.16 + sheen * 0.04), Lerp(0.58, 0.92, frost)), 0.0),
                    new GradientStop(WithAlpha(Blend(cardDark, Colors.White, 0.09), Lerp(0.52, 0.88, frost)), 1.0)
                }
            };
            res["GlassControlBorderBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.13 + sheen * 0.07),
                mid: WithAlpha(Colors.White, 0.04),
                bottomRight: WithAlpha(Colors.White, 0.08));

            // Whisper-Soft Organic Glass Borders (NO sharp glowing white wireframes!)
            res["BorderSubtleBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.11 + sheen * 0.07),
                mid: WithAlpha(Colors.White, 0.035),
                bottomRight: WithAlpha(accent.IsGradient ? Color.Parse("#B8BDFF") : glassTintColor, 0.07 + sheen * 0.05));
            res["BorderStrongBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.20 + sheen * 0.10),
                mid: WithAlpha(Colors.White, 0.06),
                bottomRight: WithAlpha(accent.IsGradient ? Color.Parse("#B8BDFF") : glassTintColor, 0.14 + sheen * 0.08));

            // Ultra-soft Hairline Dividers (barely-there whisper seam so layout never looks sliced or jagged)
            res["DividerBrush"] = CreateGlassHairlineBrush(horizontal: true, isDarkGlass: true, sheen, glassTintColor);
            res["VerticalDividerBrush"] = CreateGlassHairlineBrush(horizontal: false, isDarkGlass: true, sheen, glassTintColor);

            // Liquid Glass Toggles (smooth soft rim)
            res["ToggleOffBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Color.Parse("#080B12"), Lerp(0.46, 0.78, frost)), 0.0),
                    new GradientStop(WithAlpha(Color.Parse("#1A2030"), Lerp(0.40, 0.72, frost)), 1.0)
                }
            };
            res["ToggleTrackBorderBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.14 + sheen * 0.07),
                mid: WithAlpha(Colors.White, 0.05),
                bottomRight: WithAlpha(Colors.White, 0.09));
            res["ToggleThumbBorderBrush"] = new SolidColorBrush(WithAlpha(Colors.White, 0.45));

            // Crisp, high-contrast Dark Glass Typography (WCAG AA+ over smoked obsidian glass)
            res["InkPrimaryBrush"] = new SolidColorBrush(Color.Parse("#F6F8FC"));
            res["InkSecondaryBrush"] = new SolidColorBrush(Color.Parse("#D5DCE9"));
            res["InkMutedBrush"] = new SolidColorBrush(Color.Parse("#A4AEC2"));

            res["StatusActiveBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Blend(glassTintColor, Colors.White, 0.14), 0.48), 0.0),
                    new GradientStop(WithAlpha(Blend(glassTintColor, Color.Parse("#0B0E16"), 0.25), 0.42), 1.0)
                }
            };
            res["StatusActiveFgBrush"] = new SolidColorBrush(Color.Parse("#F5F7FC"));
            res["SuccessInkBrush"] = new SolidColorBrush(accent.IsGradient ? Color.Parse("#8CF0DF") : accentColor);

            res["TopPrismBrush"] = accent.IsGradient
                ? CreatePrismEdgeBrush(alpha: 0.42 + sheen * 0.32)
                : CreateSolidAccentEdgeBrush(accentColor, alpha: 0.36 + sheen * 0.32);

            res["CardCoverPrimaryBrush"] = CreateGlassCoverBrush(isDark: true, accent, glassTintColor, frost, sheen);
            res["CardCoverAltBrush"] = res["CardCoverPrimaryBrush"];
            res["CardTopSpecularBrush"] = new SolidColorBrush(WithAlpha(Colors.White, 0.12 + sheen * 0.10));
            res["ModalBackdropBrush"] = new SolidColorBrush(Color.Parse("#7804060A"));
        }
        else
        {
            var baseLight = Blend(Color.Parse("#F4F7FE"), glassTintColor, tintMix * 0.60);
            var railLight = Blend(Color.Parse("#F9FBFF"), glassTintColor, tintMix * 0.40);

            // Light Liquid Glass: airy clarity at 0%, rich dense 90-95% porcelain frost at 100% peak
            res["StageBgBrush"] = new SolidColorBrush(WithAlpha(baseLight, Lerp(0.18, 0.90, frost)));
            res["ShellRailBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.25, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Colors.White, Lerp(0.42, 0.95, frost)), 0.0),
                    new GradientStop(WithAlpha(railLight, Lerp(0.34, 0.92, frost)), 1.0)
                }
            };

            // Luminous Apple Light Liquid Glass cards
            res["SurfaceBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Colors.White, Lerp(0.50, 0.96, frost) + sheen * 0.04), 0.0),
                    new GradientStop(WithAlpha(baseLight, Lerp(0.36, 0.92, frost)), 1.0)
                }
            };

            res["GlassSubcardBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Colors.White, Lerp(0.44, 0.86, frost)), 0.0),
                    new GradientStop(WithAlpha(Color.Parse("#E3EAF7"), Lerp(0.32, 0.78, frost)), 1.0)
                }
            };

            res["Surface2Brush"] = new SolidColorBrush(WithAlpha(Colors.White, Lerp(0.46, 0.86, frost)));
            res["SurfaceHoverBrush"] = new SolidColorBrush(WithAlpha(Colors.White, Lerp(0.66, 0.94, frost)));
            res["ModalSurfaceBrush"] = new SolidColorBrush(WithAlpha(Colors.White, Lerp(0.88, 0.98, frost)));

            // Segmented Pill Tracks (frosted porcelain trough for razor-sharp dark ink on every tab!)
            res["PillTrackBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Color.Parse("#E4E9F4"), Lerp(0.48, 0.88, frost)), 0.0),
                    new GradientStop(WithAlpha(Colors.White, Lerp(0.52, 0.90, frost)), 1.0)
                }
            };
            res["PillTrackBorderBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.82 + sheen * 0.16),
                mid: WithAlpha(Color.Parse("#141926"), 0.14),
                bottomRight: WithAlpha(Colors.White, 0.56));

            // Floating Light Glass Lens Buttons, Inputs & Capsules
            res["GlassControlBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Colors.White, Lerp(0.68, 0.96, frost)), 0.0),
                    new GradientStop(WithAlpha(baseLight, Lerp(0.48, 0.90, frost)), 1.0)
                }
            };
            res["GlassControlHoverBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Colors.White, Lerp(0.82, 0.99, frost)), 0.0),
                    new GradientStop(WithAlpha(baseLight, Lerp(0.66, 0.95, frost)), 1.0)
                }
            };
            res["GlassControlBorderBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.86 + sheen * 0.12),
                mid: WithAlpha(Color.Parse("#141926"), 0.15),
                bottomRight: WithAlpha(accent.IsGradient ? Color.Parse("#B8BDFF") : glassTintColor, 0.24 + sheen * 0.16));

            res["BorderSubtleBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.72 + sheen * 0.24),
                mid: WithAlpha(Color.Parse("#141926"), 0.13),
                bottomRight: WithAlpha(accent.IsGradient ? Color.Parse("#B8BDFF") : glassTintColor, 0.20 + sheen * 0.20));
            res["BorderStrongBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.86 + sheen * 0.12),
                mid: WithAlpha(Color.Parse("#141926"), 0.22),
                bottomRight: WithAlpha(accent.IsGradient ? Color.Parse("#8CF0DF") : glassTintColor, 0.34 + sheen * 0.22));

            res["DividerBrush"] = CreateGlassHairlineBrush(horizontal: true, isDarkGlass: false, sheen, glassTintColor);
            res["VerticalDividerBrush"] = CreateGlassHairlineBrush(horizontal: false, isDarkGlass: false, sheen, glassTintColor);

            // Light Liquid Glass Toggles
            res["ToggleOffBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Color.Parse("#121826"), Lerp(0.20, 0.30, frost)), 0.0),
                    new GradientStop(WithAlpha(Colors.White, 0.56), 1.0)
                }
            };
            res["ToggleTrackBorderBrush"] = CreateGlassRimBrush(
                topLeft: WithAlpha(Colors.White, 0.84),
                mid: WithAlpha(Color.Parse("#141926"), 0.16),
                bottomRight: WithAlpha(Colors.White, 0.60));
            res["ToggleThumbBorderBrush"] = new SolidColorBrush(WithAlpha(Color.Parse("#121826"), 0.15));

            // Deep high-contrast Light Glass Ink (zero faded greys!)
            res["InkPrimaryBrush"] = new SolidColorBrush(Color.Parse("#05070D"));
            res["InkSecondaryBrush"] = new SolidColorBrush(Color.Parse("#121826"));
            res["InkMutedBrush"] = new SolidColorBrush(Color.Parse("#2B3447"));

            res["StatusActiveBgBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(accent.IsGradient ? Color.Parse("#1C2234") : Blend(accentColor, Colors.White, 0.16), 0.92), 0.0),
                    new GradientStop(WithAlpha(accent.IsGradient ? Color.Parse("#0D101B") : accentColor, 0.86), 1.0)
                }
            };
            res["StatusActiveFgBrush"] = new SolidColorBrush(Colors.White);
            res["SuccessInkBrush"] = new SolidColorBrush(accent.IsGradient ? Color.Parse("#05070D") : accentColor);

            res["TopPrismBrush"] = accent.IsGradient
                ? CreatePrismEdgeBrush(alpha: 0.60 + sheen * 0.38)
                : CreateSolidAccentEdgeBrush(accentColor, alpha: 0.50 + sheen * 0.40);

            res["CardCoverPrimaryBrush"] = CreateGlassCoverBrush(isDark: false, accent, glassTintColor, frost, sheen);
            res["CardCoverAltBrush"] = res["CardCoverPrimaryBrush"];
            res["CardTopSpecularBrush"] = new SolidColorBrush(WithAlpha(Colors.White, 0.76 + sheen * 0.22));
            res["ModalBackdropBrush"] = new SolidColorBrush(Color.Parse("#620A0E18"));
        }
    }

    private static LinearGradientBrush CreateGlassPrimaryBrush(
        AccentPalette accent,
        Color accentColor,
        bool isDarkGlass,
        double density,
        bool hover)
    {
        var baseAlpha = Lerp(0.72, 0.90, density) + (hover ? 0.08 : 0.0);
        baseAlpha = Math.Clamp(baseAlpha, 0.0, 0.97);

        if (accent.IsGradient)
        {
            if (isDarkGlass)
            {
                var c1 = Blend(Color.Parse("#4F7BF5"), Colors.White, hover ? 0.22 : 0.12);
                var c2 = Color.Parse("#846BF5");
                var c3 = Blend(Color.Parse("#BF6AD4"), Colors.White, hover ? 0.14 : 0.04);
                return new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(WithAlpha(c1, Math.Min(0.96, baseAlpha + 0.04)), 0.0),
                        new GradientStop(WithAlpha(c2, baseAlpha), 0.52),
                        new GradientStop(WithAlpha(c3, Math.Min(0.96, baseAlpha + 0.03)), 1.0)
                    }
                };
            }

            // Light Liquid Glass Prism: refined smoky sapphire-graphite lens with subtle top specular sheen
            var topInk = Blend(Color.Parse("#1E2438"), Colors.White, hover ? 0.22 : 0.14);
            var midInk = Color.Parse("#141826");
            var botInk = Color.Parse("#262944");
            return new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.4, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(topInk, Math.Min(0.96, baseAlpha + 0.06)), 0.0),
                    new GradientStop(WithAlpha(midInk, Math.Min(0.94, baseAlpha + 0.02)), 0.5),
                    new GradientStop(WithAlpha(botInk, Math.Min(0.95, baseAlpha + 0.04)), 1.0)
                }
            };
        }

        // Solid color Liquid Glass button: glossy top highlight -> rich translucent tinted core -> luminous lower glow
        var topHighlight = Blend(accentColor, Colors.White, hover ? 0.30 : 0.22);
        var coreTint = Blend(accentColor, Colors.White, hover ? 0.08 : 0.0);
        var bottomGlow = Blend(accentColor, isDarkGlass ? Colors.White : Color.Parse("#080B14"), isDarkGlass ? 0.08 : 0.10);

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(topHighlight, Math.Min(0.96, baseAlpha + 0.05)), 0.0),
                new GradientStop(WithAlpha(coreTint, baseAlpha), 0.45),
                new GradientStop(WithAlpha(bottomGlow, Math.Min(0.96, baseAlpha + 0.04)), 1.0)
            }
        };
    }

    private static LinearGradientBrush CreateGlassThumbBrush(AccentPalette accent, bool isDarkGlass, bool isOn)
    {
        var baseThumb = isOn
            ? (accent.IsGradient ? Colors.White : Color.Parse(isDarkGlass ? accent.DarkFgHex : accent.LightFgHex))
            : Colors.White;

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(Blend(baseThumb, Colors.White, 0.30), 0.98), 0.0),
                new GradientStop(WithAlpha(baseThumb, 0.88), 1.0)
            }
        };
    }

    private static LinearGradientBrush CreateGlassHairlineBrush(bool horizontal, bool isDarkGlass, double sheen, Color tint)
    {
        var start = horizontal ? new RelativePoint(0, 0.5, RelativeUnit.Relative) : new RelativePoint(0.5, 0, RelativeUnit.Relative);
        var end = horizontal ? new RelativePoint(1, 0.5, RelativeUnit.Relative) : new RelativePoint(0.5, 1, RelativeUnit.Relative);

        if (isDarkGlass)
        {
            // Whisper-soft feathered divider (no bright razor line cutting across dark glass!)
            return new LinearGradientBrush
            {
                StartPoint = start,
                EndPoint = end,
                GradientStops =
                {
                    new GradientStop(WithAlpha(Colors.White, 0.01), 0.0),
                    new GradientStop(WithAlpha(Colors.White, 0.07 + sheen * 0.04), 0.35),
                    new GradientStop(WithAlpha(Blend(Colors.White, tint, 0.20), 0.06 + sheen * 0.03), 0.70),
                    new GradientStop(WithAlpha(Colors.White, 0.01), 1.0)
                }
            };
        }

        return new LinearGradientBrush
        {
            StartPoint = start,
            EndPoint = end,
            GradientStops =
            {
                new GradientStop(WithAlpha(Color.Parse("#0F1420"), 0.02), 0.0),
                new GradientStop(WithAlpha(Colors.White, 0.42 + sheen * 0.14), 0.30),
                new GradientStop(WithAlpha(Color.Parse("#141B2B"), 0.08 + sheen * 0.03), 0.65),
                new GradientStop(WithAlpha(Color.Parse("#0F1420"), 0.02), 1.0)
            }
        };
    }

    private static LinearGradientBrush CreateGlassCoverBrush(bool isDark, AccentPalette accent, Color tint, double density, double sheen)
    {
        if (accent.IsGradient)
        {
            var a = isDark ? Lerp(0.14, 0.30, density) + sheen * 0.06 : Lerp(0.24, 0.48, density) + sheen * 0.06;
            return new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(WithAlpha(Color.Parse("#8CF0DF"), a), 0.0),
                    new GradientStop(WithAlpha(Color.Parse("#B8BDFF"), a * 1.05), 0.52),
                    new GradientStop(WithAlpha(Color.Parse("#FFBDE0"), a), 1.0)
                }
            };
        }

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(tint, isDark ? 0.14 + sheen * 0.14 : 0.12 + sheen * 0.12), 0.0),
                new GradientStop(WithAlpha(Colors.White, isDark ? 0.04 + density * 0.08 : 0.24 + density * 0.26), 1.0)
            }
        };
    }

    private static LinearGradientBrush CreatePrismEdgeBrush(double alpha)
    {
        var a = Math.Clamp(alpha, 0, 1);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(Color.Parse("#8CF0DF"), a), 0.0),
                new GradientStop(WithAlpha(Color.Parse("#B8BDFF"), a), 0.48),
                new GradientStop(WithAlpha(Color.Parse("#FFBDE0"), a), 1.0)
            }
        };
    }

    private static LinearGradientBrush CreateSolidAccentEdgeBrush(Color accent, double alpha)
    {
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(accent, alpha * 0.45), 0.0),
                new GradientStop(WithAlpha(accent, alpha), 0.5),
                new GradientStop(WithAlpha(accent, alpha * 0.45), 1.0)
            }
        };
    }

    private static LinearGradientBrush CreateDarkPrismActionBrush()
    {
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#5570F6"), 0.0),
                new GradientStop(Color.Parse("#8B6FF7"), 0.55),
                new GradientStop(Color.Parse("#C06CD6"), 1.0)
            }
        };
    }

    private static LinearGradientBrush CreateGlassRimBrush(Color topLeft, Color mid, Color bottomRight)
    {
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(topLeft, 0.0),
                new GradientStop(mid, 0.46),
                new GradientStop(bottomRight, 1.0)
            }
        };
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0.0, 1.0);

    private static Color WithAlpha(Color c, double alpha)
        => Color.FromArgb((byte)Math.Clamp(Math.Round(alpha * 255.0), 0, 255), c.R, c.G, c.B);

    private static Color Blend(Color baseColor, Color tint, double amount)
    {
        var t = Math.Clamp(amount, 0.0, 1.0);
        return Color.FromArgb(
            baseColor.A,
            (byte)Math.Round(baseColor.R + (tint.R - baseColor.R) * t),
            (byte)Math.Round(baseColor.G + (tint.G - baseColor.G) * t),
            (byte)Math.Round(baseColor.B + (tint.B - baseColor.B) * t));
    }
}
