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
    private double _accentIntensity = 0.60;
    private LiquidGlassTone _glassTone = LiquidGlassTone.Dark;
    private double _glassDensity = 0.55;

    public AppThemeMode CurrentMode => _mode;
    public string CurrentAccentId => _accentId;
    public double CurrentAccentIntensity => _accentIntensity;
    public LiquidGlassTone CurrentGlassTone => _glassTone;
    public double CurrentGlassDensity => _glassDensity;

    public event EventHandler<BackdropState>? BackdropChanged;

    public void Apply(AppSettings settings)
    {
        Apply(settings.ThemeMode, settings.AccentId, settings.GlassTone, settings.GlassDensity, settings.AccentIntensity);
    }

    public void Apply(
        AppThemeMode mode,
        string accentId,
        LiquidGlassTone glassTone = LiquidGlassTone.Dark,
        double glassDensity = 0.55,
        double accentIntensity = 0.60)
    {
        _mode = mode;
        _accentId = string.IsNullOrWhiteSpace(accentId) ? AppSettings.DefaultAccentPrism : accentId;
        _accentIntensity = Math.Clamp(accentIntensity, 0.0, 1.0);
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
            ApplyLiquidGlassBrushes(res, accent, _glassTone == LiquidGlassTone.Dark, _glassDensity, _accentIntensity);
        }
        else
        {
            var isDark = app.ActualThemeVariant == ThemeVariant.Dark;
            ApplyStandardBrushes(res, accent, isDark, _accentIntensity);
        }

        BackdropChanged?.Invoke(this, GetCurrentBackdropState());
    }

    private static void ApplyStandardBrushes(IResourceDictionary res, AccentPalette accent, bool isDark, double intensity)
    {
        var rawAccent = Color.Parse(isDark ? accent.DarkHex : accent.LightHex);
        var accentColor = accent.Id == "mono"
            ? rawAccent
            : ScaleAccentColor(rawAccent, isDark, intensity);
        var accentFg = accent.Id == "mono"
            ? Color.Parse(isDark ? accent.DarkFgHex : accent.LightFgHex)
            : PickContrastForeground(accentColor);
        var accentSoft = WithAlpha(accentColor, isDark ? Lerp(0.10, 0.20, intensity) : Lerp(0.08, 0.16, intensity));

        IBrush primaryFill = accent.IsGradient
            ? (isDark ? CreateDarkPrismActionBrush(intensity) : new SolidColorBrush(Color.Parse("#1F2430")))
            : new SolidColorBrush(accentColor);
        var primaryFg = accent.IsGradient
            ? new SolidColorBrush(Colors.White)
            : new SolidColorBrush(accentFg);

        res["AccentColor"] = accentColor;
        res["AccentBrush"] = new SolidColorBrush(accent.IsGradient
            ? ScaleAccentColor(Color.Parse(isDark ? "#8B93F9" : "#5A62D6"), isDark, intensity)
            : accentColor);
        res["AccentForegroundBrush"] = primaryFg;
        res["AccentSoftBrush"] = new SolidColorBrush(accentSoft);

        res["PrimaryButtonBgBrush"] = primaryFill;
        res["PrimaryButtonHoverBgBrush"] = primaryFill;
        res["PrimaryButtonFgBrush"] = primaryFg;
        res["PrimaryButtonBorderBrush"] = Brushes.Transparent;
        res["ToggleOnBrush"] = primaryFill;
        res["ToggleThumbOnBrush"] = primaryFg;
        res["ToggleThumbBgBrush"] = new SolidColorBrush(Colors.White);
        res["ToggleTrackBorderBrush"] = Brushes.Transparent;
        res["ToggleThumbBorderBrush"] = Brushes.Transparent;
        res["ProgressFillBrush"] = primaryFill;
        res["StatusUpdateBgBrush"] = primaryFill;
        res["StatusUpdateFgBrush"] = primaryFg;
        res["TopPrismBrush"] = Brushes.Transparent;

        if (isDark)
        {
            // Calm Linear / Arc dark floating workspace surfaces
            var chromeBg = Color.Parse("#090A0E");
            var stageBg = Color.Parse("#101218");
            var surface2 = new SolidColorBrush(Color.Parse("#1D202B"));
            var surfaceHover = new SolidColorBrush(Color.Parse("#252938"));
            var subtle = new SolidColorBrush(Color.Parse("#222634"));
            var strong = new SolidColorBrush(Color.Parse("#343A4E"));

            res["WindowBackdropBrush"] = new SolidColorBrush(chromeBg);
            res["ShellRailBgBrush"] = new SolidColorBrush(chromeBg);
            res["InnerRailBgBrush"] = new SolidColorBrush(Color.Parse("#0D0F14"));
            res["StageBgBrush"] = new SolidColorBrush(stageBg);
            res["SurfaceBrush"] = new SolidColorBrush(Color.Parse("#161821"));
            res["Surface2Brush"] = surface2;
            res["SurfaceHoverBrush"] = surfaceHover;
            res["ModalSurfaceBrush"] = new SolidColorBrush(Color.Parse("#151720"));
            res["GlassSubcardBgBrush"] = surface2;

            // Quiet Linear-style tinted navigation & pill tabs (NEVER screaming neon blocks!)
            var tintColor = accent.IsGradient ? ScaleAccentColor(Color.Parse("#7D85F7"), true, intensity) : accentColor;
            res["NavActiveBgBrush"] = new SolidColorBrush(Blend(Color.Parse("#1A1E29"), tintColor, Lerp(0.06, 0.20, intensity)));
            res["NavActiveBorderBrush"] = new SolidColorBrush(WithAlpha(tintColor, Lerp(0.14, 0.38, intensity)));
            res["NavActiveFgBrush"] = new SolidColorBrush(Color.Parse("#F4F6FA"));
            res["PillActiveBgBrush"] = new SolidColorBrush(Blend(Color.Parse("#242937"), tintColor, Lerp(0.06, 0.22, intensity)));
            res["PillActiveFgBrush"] = new SolidColorBrush(Color.Parse("#F5F7FB"));

            res["BorderSubtleBrush"] = subtle;
            res["BorderStrongBrush"] = strong;
            res["DividerBrush"] = subtle;
            res["VerticalDividerBrush"] = subtle;

            res["PillTrackBgBrush"] = new SolidColorBrush(Color.Parse("#171A23"));
            res["PillTrackBorderBrush"] = subtle;
            res["GlassControlBgBrush"] = surface2;
            res["GlassControlHoverBgBrush"] = surfaceHover;
            res["GlassControlBorderBrush"] = subtle;

            res["InkPrimaryBrush"] = new SolidColorBrush(Color.Parse("#F2F4F8"));
            res["InkSecondaryBrush"] = new SolidColorBrush(Color.Parse("#B4BCCB"));
            res["InkMutedBrush"] = new SolidColorBrush(Color.Parse("#8A93A6"));
            res["ToggleOffBrush"] = new SolidColorBrush(Color.Parse("#2A2F3E"));
            res["StatusActiveBgBrush"] = new SolidColorBrush(accentSoft);
            res["StatusActiveFgBrush"] = new SolidColorBrush(accent.IsGradient ? tintColor : accentColor);
            res["SuccessInkBrush"] = new SolidColorBrush(Color.Parse("#34D399"));

            if (accent.IsGradient)
            {
                res["CardCoverPrimaryBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Blend(Color.Parse("#151922"), Color.Parse("#1D3335"), 0.4 + 0.6 * intensity), 0.0),
                        new GradientStop(Blend(Color.Parse("#161821"), Color.Parse("#20223A"), 0.4 + 0.6 * intensity), 0.52),
                        new GradientStop(Blend(Color.Parse("#171822"), Color.Parse("#2F1E2E"), 0.4 + 0.6 * intensity), 1.0)
                    }
                };
                res["CardCoverAltBrush"] = res["CardCoverPrimaryBrush"];
            }
            else if (accent.Id == "mono")
            {
                res["CardCoverPrimaryBrush"] = new SolidColorBrush(Color.Parse("#1C1E27"));
                res["CardCoverAltBrush"] = new SolidColorBrush(Color.Parse("#1A1C24"));
            }
            else
            {
                var coverTint = Blend(Color.Parse("#171923"), accentColor, Lerp(0.05, 0.16, intensity));
                var coverBase = Blend(Color.Parse("#151720"), accentColor, Lerp(0.02, 0.06, intensity));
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

            res["CardTopSpecularBrush"] = new SolidColorBrush(Color.Parse("#12FFFFFF"));
            res["ModalBackdropBrush"] = new SolidColorBrush(Color.Parse("#88050608"));
        }
        else
        {
            // Calm eye-friendly Stone/Porcelain Light Theme (NO blinding pure #FFFFFF glare!)
            var chromeBg = Color.Parse("#DCE0E8");
            var stageBg = Color.Parse("#E5E8EF");
            var surface2 = new SolidColorBrush(Color.Parse("#E0E4ED"));
            var surfaceHover = new SolidColorBrush(Color.Parse("#D5DBE7"));
            var subtle = new SolidColorBrush(Color.Parse("#CFD6E3"));
            var strong = new SolidColorBrush(Color.Parse("#B5BFD1"));

            res["WindowBackdropBrush"] = new SolidColorBrush(chromeBg);
            res["ShellRailBgBrush"] = new SolidColorBrush(chromeBg);
            res["InnerRailBgBrush"] = new SolidColorBrush(Color.Parse("#DFE4EC"));
            res["StageBgBrush"] = new SolidColorBrush(stageBg);
            res["SurfaceBrush"] = new SolidColorBrush(Color.Parse("#EFF1F6"));
            res["Surface2Brush"] = surface2;
            res["SurfaceHoverBrush"] = surfaceHover;
            res["ModalSurfaceBrush"] = new SolidColorBrush(Color.Parse("#F2F4F8"));
            res["GlassSubcardBgBrush"] = surface2;

            var tintColor = accent.IsGradient ? ScaleAccentColor(Color.Parse("#5A62D6"), false, intensity) : accentColor;
            res["NavActiveBgBrush"] = new SolidColorBrush(Blend(Color.Parse("#CFD6E4"), tintColor, Lerp(0.05, 0.18, intensity)));
            res["NavActiveBorderBrush"] = new SolidColorBrush(WithAlpha(tintColor, Lerp(0.14, 0.34, intensity)));
            res["NavActiveFgBrush"] = new SolidColorBrush(Color.Parse("#141822"));
            res["PillActiveBgBrush"] = new SolidColorBrush(Color.Parse("#F3F5F9"));
            res["PillActiveFgBrush"] = new SolidColorBrush(Color.Parse("#141822"));

            res["BorderSubtleBrush"] = subtle;
            res["BorderStrongBrush"] = strong;
            res["DividerBrush"] = subtle;
            res["VerticalDividerBrush"] = subtle;

            res["PillTrackBgBrush"] = new SolidColorBrush(Color.Parse("#D9DFE9"));
            res["PillTrackBorderBrush"] = subtle;
            res["GlassControlBgBrush"] = surface2;
            res["GlassControlHoverBgBrush"] = surfaceHover;
            res["GlassControlBorderBrush"] = subtle;

            res["InkPrimaryBrush"] = new SolidColorBrush(Color.Parse("#161922"));
            res["InkSecondaryBrush"] = new SolidColorBrush(Color.Parse("#3D4556"));
            res["InkMutedBrush"] = new SolidColorBrush(Color.Parse("#5B6478"));
            res["ToggleOffBrush"] = new SolidColorBrush(Color.Parse("#BDC5D4"));
            res["StatusActiveBgBrush"] = accent.IsGradient
                ? new SolidColorBrush(Color.Parse("#DCE0EA"))
                : new SolidColorBrush(accentSoft);
            res["StatusActiveFgBrush"] = accent.IsGradient
                ? new SolidColorBrush(Color.Parse("#1D2230"))
                : new SolidColorBrush(accentColor);
            res["SuccessInkBrush"] = new SolidColorBrush(Color.Parse("#047857"));

            if (accent.IsGradient)
            {
                res["CardCoverPrimaryBrush"] = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Blend(Color.Parse("#E3E7EF"), Color.Parse("#D6ECE8"), 0.35 + 0.65 * intensity), 0.0),
                        new GradientStop(Blend(Color.Parse("#E4E7F0"), Color.Parse("#DDDEEF"), 0.35 + 0.65 * intensity), 0.52),
                        new GradientStop(Blend(Color.Parse("#E5E7EE"), Color.Parse("#ECDFEA"), 0.35 + 0.65 * intensity), 1.0)
                    }
                };
                res["CardCoverAltBrush"] = res["CardCoverPrimaryBrush"];
            }
            else if (accent.Id == "mono")
            {
                res["CardCoverPrimaryBrush"] = new SolidColorBrush(Color.Parse("#E4E7EF"));
                res["CardCoverAltBrush"] = new SolidColorBrush(Color.Parse("#DFE3EC"));
            }
            else
            {
                var coverTint = Blend(Color.Parse("#E6E9F0"), accentColor, Lerp(0.04, 0.14, intensity));
                var coverSoft = Blend(Color.Parse("#E9ECF2"), accentColor, Lerp(0.02, 0.05, intensity));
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

            res["CardTopSpecularBrush"] = new SolidColorBrush(Color.Parse("#80FFFFFF"));
            res["ModalBackdropBrush"] = new SolidColorBrush(Color.Parse("#70080A0F"));
        }
    }

    private static void ApplyLiquidGlassBrushes(
        IResourceDictionary res,
        AccentPalette accent,
        bool isDarkGlass,
        double density,
        double intensity)
    {
        // Single unified Apple-style Liquid Glass curve:
        var d = Math.Clamp(density, 0.0, 1.0);
        var frost = Math.Pow(d, 0.88);
        var sheen = Lerp(0.86, 0.42, d);
        var tintMix = Lerp(0.03, 0.09, d) * (0.35 + 0.65 * intensity);

        var rawAccent = Color.Parse(isDarkGlass ? accent.DarkHex : accent.LightHex);
        var accentColor = accent.Id == "mono" ? rawAccent : ScaleAccentColor(rawAccent, isDarkGlass, intensity);
        var accentFg = accent.Id == "mono" ? Color.Parse(isDarkGlass ? accent.DarkFgHex : accent.LightFgHex) : PickContrastForeground(accentColor);
        var glassTintColor = accent.IsGradient ? ScaleAccentColor(Color.Parse("#8A93F6"), isDarkGlass, intensity) : accentColor;

        // Window backdrop MUST stay transparent so real Windows DWM AcrylicBlur shows through cleanly
        res["WindowBackdropBrush"] = Brushes.Transparent;
        res["TopPrismBrush"] = Brushes.Transparent;

        res["AccentColor"] = accentColor;
        res["AccentBrush"] = new SolidColorBrush(accent.IsGradient ? ScaleAccentColor(Color.Parse(isDarkGlass ? "#9AA2FA" : "#5D65DC"), isDarkGlass, intensity) : accentColor);
        res["AccentForegroundBrush"] = new SolidColorBrush(accentFg);
        res["AccentSoftBrush"] = new SolidColorBrush(WithAlpha(accentColor, isDarkGlass ? Lerp(0.14, 0.26, intensity) : Lerp(0.10, 0.20, intensity)));

        // Translucent glossy Liquid Glass primary capsules
        var primaryFill = CreateGlassPrimaryBrush(accent, accentColor, isDarkGlass, frost, hover: false, intensity);
        var primaryHoverFill = CreateGlassPrimaryBrush(accent, accentColor, isDarkGlass, frost, hover: true, intensity);
        var primaryFg = new SolidColorBrush(accent.IsGradient ? Colors.White : accentFg);

        res["PrimaryButtonBgBrush"] = primaryFill;
        res["PrimaryButtonHoverBgBrush"] = primaryHoverFill;
        res["PrimaryButtonFgBrush"] = primaryFg;
        res["PrimaryButtonBorderBrush"] = CreateGlassRimBrush(
            topLeft: WithAlpha(Colors.White, isDarkGlass ? 0.24 + sheen * 0.12 : 0.65 + sheen * 0.20),
            mid: WithAlpha(Colors.White, isDarkGlass ? 0.05 : 0.18),
            bottomRight: WithAlpha(accent.IsGradient ? Color.Parse("#D0D4FF") : Colors.White, isDarkGlass ? 0.12 : 0.34));

        // Calm tinted glass nav & pill active states (NO loud neon slabs over glass!)
        res["NavActiveBgBrush"] = new SolidColorBrush(WithAlpha(Blend(isDarkGlass ? Color.Parse("#1F2636") : Color.Parse("#D8DFEC"), glassTintColor, Lerp(0.12, 0.32, intensity)), isDarkGlass ? 0.68 : 0.78));
        res["NavActiveBorderBrush"] = new SolidColorBrush(WithAlpha(isDarkGlass ? Colors.White : glassTintColor, isDarkGlass ? 0.18 : 0.30));
        res["NavActiveFgBrush"] = new SolidColorBrush(isDarkGlass ? Color.Parse("#F6F8FC") : Color.Parse("#0C101B"));
        res["PillActiveBgBrush"] = new SolidColorBrush(WithAlpha(Blend(isDarkGlass ? Color.Parse("#242C40") : Colors.White, glassTintColor, Lerp(0.08, 0.24, intensity)), isDarkGlass ? 0.78 : 0.90));
        res["PillActiveFgBrush"] = new SolidColorBrush(isDarkGlass ? Color.Parse("#F6F8FC") : Color.Parse("#0C101B"));
        res["InnerRailBgBrush"] = new SolidColorBrush(WithAlpha(isDarkGlass ? Color.Parse("#0B0E15") : Color.Parse("#E9EEF7"), Lerp(0.18, 0.72, frost)));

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
        bool hover,
        double intensity)
    {
        var baseAlpha = Lerp(0.72, 0.90, density) + (hover ? 0.08 : 0.0);
        baseAlpha = Math.Clamp(baseAlpha, 0.0, 0.97);

        if (accent.IsGradient)
        {
            if (isDarkGlass)
            {
                var c1 = ScaleAccentColor(Blend(Color.Parse("#4F7BF5"), Colors.White, hover ? 0.18 : 0.08), true, intensity);
                var c2 = ScaleAccentColor(Color.Parse("#7B68EE"), true, intensity);
                var c3 = ScaleAccentColor(Blend(Color.Parse("#B466CC"), Colors.White, hover ? 0.12 : 0.04), true, intensity);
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

    private static LinearGradientBrush CreateDarkPrismActionBrush(double intensity)
    {
        var c1 = ScaleAccentColor(Color.Parse("#4E6CE6"), true, intensity);
        var c2 = ScaleAccentColor(Color.Parse("#7C65E8"), true, intensity);
        var c3 = ScaleAccentColor(Color.Parse("#B262CA"), true, intensity);
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(c1, 0.0),
                new GradientStop(c2, 0.55),
                new GradientStop(c3, 1.0)
            }
        };
    }

    private static Color ScaleAccentColor(Color raw, bool isDark, double intensity)
    {
        var t = Math.Clamp(intensity, 0.0, 1.0);
        // Calm slate anchor at 0%, refined muted hue at 60% default, full palette at 100%
        var neutral = isDark ? Color.Parse("#424A5C") : Color.Parse("#3B4354");
        var mix = Lerp(0.18, 1.0, t);
        var scaled = Blend(neutral, raw, mix);
        // Also gently tame excessive luminance at lower intensities so buttons never glow harshly on dark chrome
        if (isDark && t < 0.85)
        {
            var calmDark = Blend(scaled, Color.Parse("#141822"), (0.85 - t) * 0.16);
            return calmDark;
        }
        return scaled;
    }

    private static Color PickContrastForeground(Color bg)
    {
        var lum = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0;
        return lum > 0.62 ? Color.Parse("#0B0D12") : Colors.White;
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
