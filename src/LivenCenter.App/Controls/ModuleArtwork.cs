using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace LivenCenter.App.Controls;

/// <summary>
/// Rich, theme-reactive vector cover artwork for module cards rendered purely in code (zero PNGs).
/// Automatically adapts between Light (soft pastel-neon studio glass) and Dark Neutral (obsidian + chosen accent).
/// </summary>
public sealed class ModuleArtwork : Control
{
    public static readonly StyledProperty<string> ArtworkKeyProperty =
        AvaloniaProperty.Register<ModuleArtwork, string>(nameof(ArtworkKey), "smd");

    public static readonly StyledProperty<IBrush?> InkBrushProperty =
        AvaloniaProperty.Register<ModuleArtwork, IBrush?>(nameof(InkBrush));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<ModuleArtwork, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> SurfaceBrushProperty =
        AvaloniaProperty.Register<ModuleArtwork, IBrush?>(nameof(SurfaceBrush));

    static ModuleArtwork()
    {
        AffectsRender<ModuleArtwork>(ArtworkKeyProperty, InkBrushProperty, AccentBrushProperty, SurfaceBrushProperty);
    }

    public string ArtworkKey
    {
        get => GetValue(ArtworkKeyProperty);
        set => SetValue(ArtworkKeyProperty, value);
    }

    public IBrush? InkBrush
    {
        get => GetValue(InkBrushProperty);
        set => SetValue(InkBrushProperty, value);
    }

    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public IBrush? SurfaceBrush
    {
        get => GetValue(SurfaceBrushProperty);
        set => SetValue(SurfaceBrushProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Application.Current != null)
            Application.Current.ActualThemeVariantChanged += OnThemeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Application.Current != null)
            Application.Current.ActualThemeVariantChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 4 || h <= 4)
            return;

        var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var ink = InkBrush is ISolidColorBrush isb ? isb.Color : (isDark ? Color.Parse("#F5F5F7") : Color.Parse("#0B0C10"));
        var accent = AccentBrush is ISolidColorBrush asb ? asb.Color : Color.Parse("#3B82F6");
        var surface = SurfaceBrush is ISolidColorBrush ssb ? ssb.Color : (isDark ? Color.Parse("#17171C") : Colors.White);

        IBrush Rgba(Color c, double a) => new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B));
        Pen Stroke(Color c, double a, double t = 1.8) => new(Rgba(c, a), t, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        // Delicate architectural dot-grid background
        var dotBrush = Rgba(ink, isDark ? 0.08 : 0.075);
        for (double gx = 16; gx < w - 8; gx += 18)
        {
            for (double gy = 14; gy < h - 8; gy += 18)
            {
                context.DrawEllipse(dotBrush, null, new Point(gx, gy), 1.05, 1.05);
            }
        }

        // Fit 280x148 design canvas cleanly with breathing room for corner pills
        var sx = (w - 18.0) / 280.0;
        var sy = (h - 14.0) / 148.0;
        var scale = Math.Max(0.1, Math.Min(sx, sy));
        var ox = (w - 280.0 * scale) / 2.0;
        var oy = (h - 148.0 * scale) / 2.0 + 7.0;

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(ox, oy)))
        {
            switch (ArtworkKey?.ToLowerInvariant())
            {
                case "smd":
                    DrawRichDownloaderArt(context, isDark, ink, accent, surface, Rgba, Stroke);
                    break;
                case "apphub":
                    DrawRichAppHubArt(context, isDark, ink, accent, surface, Rgba, Stroke);
                    break;
                case "converter":
                    DrawRichConverterArt(context, isDark, ink, accent, surface, Rgba, Stroke);
                    break;
                case "boost":
                    DrawRichBoostArt(context, isDark, ink, accent, surface, Rgba, Stroke);
                    break;
                default:
                    DrawRichGenericArt(context, isDark, ink, accent, surface, Rgba, Stroke);
                    break;
            }
        }
    }

    private static void DrawRichDownloaderArt(
        DrawingContext ctx,
        bool isDark,
        Color ink,
        Color accent,
        Color surface,
        Func<Color, double, IBrush> rgba,
        Func<Color, double, double, Pen> stroke)
    {
        // Background layered shadow card (depth cue for batch/pack queue!)
        var backCardFill = isDark ? rgba(Color.Parse("#23232D"), 0.85) : rgba(Colors.White, 0.52);
        var backCardBorder = stroke(ink, isDark ? 0.14 : 0.10, 1.2);
        ctx.DrawRectangle(backCardFill, backCardBorder, new RoundedRect(new Rect(36, 18, 174, 96), 13));

        // Subtle luminous glow behind main card (Accent in Dark Neutral, gentle pastel prism in Light)
        if (isDark)
        {
            var darkHalo = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(46, accent.R, accent.G, accent.B), 0.0),
                    new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1.0)
                }
            };
            ctx.DrawEllipse(darkHalo, null, new Point(195, 92), 64, 48);
        }
        else
        {
            var lightHalo = new RadialGradientBrush
            {
                Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(95, 165, 240, 226), 0.0),
                    new GradientStop(Color.FromArgb(0, 165, 240, 226), 1.0)
                }
            };
            ctx.DrawEllipse(lightHalo, null, new Point(84, 98), 66, 46);
        }

        // Foreground sleek media player window
        var cardBg = isDark
            ? new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#191A21"), 0.0),
                    new GradientStop(Color.Parse("#121318"), 1.0)
                }
            }
            : (IBrush)new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(245, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(232, 248, 249, 253), 1.0)
                }
            };
        var cardStroke = stroke(ink, isDark ? 0.18 : 0.12, 1.4);
        ctx.DrawRectangle(cardBg, cardStroke, new RoundedRect(new Rect(24, 28, 184, 102), 14));

        // Top mini window dots + HD quality pill inside preview
        ctx.DrawEllipse(rgba(ink, 0.22), null, new Point(38, 41), 2.3, 2.3);
        ctx.DrawEllipse(rgba(ink, 0.16), null, new Point(46, 41), 2.3, 2.3);
        ctx.DrawEllipse(rgba(ink, 0.12), null, new Point(54, 41), 2.3, 2.3);

        // Mini resolution pill top-right of player
        var badgeBg = isDark ? rgba(accent, 0.22) : rgba(ink, 0.08);
        var badgeFg = isDark ? rgba(accent, 0.95) : rgba(ink, 0.72);
        ctx.DrawRectangle(badgeBg, null, new RoundedRect(new Rect(168, 35, 28, 12), 6));
        ctx.DrawRectangle(badgeFg, null, new RoundedRect(new Rect(174, 39.5, 16, 3), 1.5));

        // Play button centerpiece
        var playCenter = new Point(116, 76);
        var playRingBg = isDark ? rgba(accent, 0.18) : rgba(ink, 0.07);
        var playCoreBg = isDark ? rgba(accent, 1.0) : rgba(ink, 0.92);
        var playGlyphColor = isDark
            ? ((accent.R * 299 + accent.G * 587 + accent.B * 114) / 1000 > 160 ? Color.Parse("#09090B") : Colors.White)
            : Colors.White;

        ctx.DrawEllipse(playRingBg, null, playCenter, 22, 22);
        ctx.DrawEllipse(playCoreBg, null, playCenter, 15.5, 15.5);

        var tri = new StreamGeometry();
        using (var g = tri.Open())
        {
            g.BeginFigure(new Point(112.5, 69.5), true);
            g.LineTo(new Point(112.5, 82.5));
            g.LineTo(new Point(123.5, 76.0));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(playGlyphColor), null, tri);

        // Bottom timeline scrubber bar inside player
        ctx.DrawRectangle(rgba(ink, 0.12), null, new RoundedRect(new Rect(38, 113, 154, 4.5), 2.2));
        var progBrush = isDark
            ? (IBrush)new SolidColorBrush(accent)
            : new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#0F1117"), 0.0),
                    new GradientStop(Color.Parse("#4B5568"), 1.0)
                }
            };
        ctx.DrawRectangle(progBrush, null, new RoundedRect(new Rect(38, 113, 98, 4.5), 2.2));
        ctx.DrawEllipse(isDark ? new SolidColorBrush(accent) : rgba(ink, 0.92), null, new Point(136, 115.2), 4.2, 4.2);

        // Overlapping floating Download Pod on right (crisp tactile hardware badge)
        var podCenter = new Point(222, 84);
        var podFill = isDark ? rgba(Color.Parse("#1F2029"), 0.96) : rgba(Colors.White, 0.96);
        var podBorder = stroke(isDark ? accent : ink, isDark ? 0.55 : 0.16, 1.6);
        ctx.DrawRectangle(podFill, podBorder, new RoundedRect(new Rect(190, 52, 64, 64), 20));

        // Download icon inside pod
        var arrowColor = isDark ? accent : ink;
        var arrowPen = stroke(arrowColor, 0.95, 2.6);
        ctx.DrawLine(arrowPen, new Point(222, 68), new Point(222, 92));
        ctx.DrawLine(arrowPen, new Point(213, 83.5), new Point(222, 92.5));
        ctx.DrawLine(arrowPen, new Point(231, 83.5), new Point(222, 92.5));
        ctx.DrawLine(stroke(arrowColor, 0.5, 2.4), new Point(210, 100), new Point(234, 100));

        // Decorative subtle queue stack bars beside bottom-left
        ctx.DrawRectangle(rgba(ink, 0.16), null, new RoundedRect(new Rect(38, 102, 42, 3.2), 1.6));
        ctx.DrawRectangle(rgba(ink, 0.09), null, new RoundedRect(new Rect(86, 102, 24, 3.2), 1.6));
    }

    private static void DrawRichAppHubArt(
        DrawingContext ctx,
        bool isDark,
        Color ink,
        Color accent,
        Color surface,
        Func<Color, double, IBrush> rgba,
        Func<Color, double, double, Pen> stroke)
    {
        // Soft ambient glow behind active tile grid
        var haloColor = isDark ? accent : Color.Parse("#B8BDFF");
        var halo = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(isDark ? 48 : 95), haloColor.R, haloColor.G, haloColor.B), 0.0),
                new GradientStop(Color.FromArgb(0, haloColor.R, haloColor.G, haloColor.B), 1.0)
            }
        };
        ctx.DrawEllipse(halo, null, new Point(140, 82), 86, 52);

        // Background preset stack card
        var backFill = isDark ? rgba(Color.Parse("#22232D"), 0.82) : rgba(Colors.White, 0.56);
        ctx.DrawRectangle(backFill, stroke(ink, isDark ? 0.14 : 0.10, 1.2), new RoundedRect(new Rect(42, 18, 196, 106), 14));

        // Main AppHub preset board
        var boardBg = isDark
            ? (IBrush)new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#191A22"), 0.0),
                    new GradientStop(Color.Parse("#121319"), 1.0)
                }
            }
            : new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(245, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(232, 246, 248, 253), 1.0)
                }
            };
        ctx.DrawRectangle(boardBg, stroke(ink, isDark ? 0.18 : 0.12, 1.4), new RoundedRect(new Rect(30, 28, 196, 104), 14));

        // 2x2 crisp app tiles inside preset board
        var tilePositions = new (double x, double y, bool active)[]
        {
            (46, 42, true),
            (130, 42, true),
            (46, 86, true),
            (130, 86, false)
        };

        foreach (var (tx, ty, active) in tilePositions)
        {
            var tFill = isDark ? rgba(Color.Parse("#23242E"), 0.9) : rgba(Color.Parse("#F1F3F7"), 0.95);
            var tStroke = active
                ? stroke(isDark ? accent : ink, isDark ? 0.50 : 0.18, 1.3)
                : stroke(ink, 0.10, 1.1);
            ctx.DrawRectangle(tFill, tStroke, new RoundedRect(new Rect(tx, ty, 74, 34), 9));

            // Mini app icon square
            var icoColor = active ? (isDark ? accent : ink) : ink;
            ctx.DrawRectangle(rgba(icoColor, active ? 0.88 : 0.22), null, new RoundedRect(new Rect(tx + 8, ty + 8, 18, 18), 5));

            // Mini app title bars
            ctx.DrawRectangle(rgba(ink, active ? 0.65 : 0.26), null, new RoundedRect(new Rect(tx + 32, ty + 11, 30, 4), 2));
            ctx.DrawRectangle(rgba(ink, active ? 0.25 : 0.14), null, new RoundedRect(new Rect(tx + 32, ty + 19, 20, 3.2), 1.6));
        }

        // Floating Verified Checkmark / Install Pod on bottom-right
        var podFill = isDark ? rgba(Color.Parse("#1F2029"), 0.97) : rgba(Colors.White, 0.97);
        var podStroke = stroke(isDark ? accent : ink, isDark ? 0.58 : 0.18, 1.6);
        ctx.DrawRectangle(podFill, podStroke, new RoundedRect(new Rect(198, 62, 58, 58), 18));

        var checkColor = isDark ? accent : ink;
        var checkPen = stroke(checkColor, 0.95, 2.8);
        ctx.DrawLine(checkPen, new Point(215, 92), new Point(224, 100));
        ctx.DrawLine(checkPen, new Point(224, 100), new Point(240, 82));
    }

    private static void DrawRichConverterArt(
        DrawingContext ctx,
        bool isDark,
        Color ink,
        Color accent,
        Color surface,
        Func<Color, double, IBrush> rgba,
        Func<Color, double, double, Pen> stroke)
    {
        // Ambient soft studio halo
        var haloColor = isDark ? accent : Color.Parse("#A7F3D0");
        var halo = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(isDark ? 48 : 96), haloColor.R, haloColor.G, haloColor.B), 0.0),
                new GradientStop(Color.FromArgb(0, haloColor.R, haloColor.G, haloColor.B), 1.0)
            }
        };
        ctx.DrawEllipse(halo, null, new Point(140, 78), 88, 52);

        var cardBg = isDark
            ? (IBrush)new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#1A1B23"), 0.0),
                    new GradientStop(Color.Parse("#121319"), 1.0)
                }
            }
            : new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(248, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(234, 246, 249, 253), 1.0)
                }
            };

        var cardBorder = stroke(ink, isDark ? 0.18 : 0.12, 1.4);

        // Left source card (Image/Video frame)
        ctx.DrawRectangle(cardBg, cardBorder, new RoundedRect(new Rect(22, 26, 108, 96), 14));
        // Mini photo mountain + sun glyph inside left card
        ctx.DrawRectangle(isDark ? rgba(Color.Parse("#242632"), 0.9) : rgba(Color.Parse("#F1F4F8"), 0.95), null,
            new RoundedRect(new Rect(34, 38, 84, 52), 9));
        ctx.DrawEllipse(rgba(ink, 0.25), null, new Point(54, 54), 6.5, 6.5);
        var mtn = new StreamGeometry();
        using (var g = mtn.Open())
        {
            g.BeginFigure(new Point(42, 82), true);
            g.LineTo(new Point(66, 58), true);
            g.LineTo(new Point(82, 72), true);
            g.LineTo(new Point(94, 62), true);
            g.LineTo(new Point(110, 82), true);
            g.EndFigure(true);
        }
        ctx.DrawGeometry(rgba(ink, isDark ? 0.34 : 0.22), null, mtn);
        ctx.DrawRectangle(rgba(ink, 0.22), null, new RoundedRect(new Rect(34, 100, 44, 6), 3));
        ctx.DrawRectangle(rgba(ink, 0.12), null, new RoundedRect(new Rect(84, 100, 34, 6), 3));

        // Right target card (Transformed format with waveform bars + accent highlight)
        var rightBorder = stroke(isDark ? accent : ink, isDark ? 0.45 : 0.16, 1.5);
        ctx.DrawRectangle(cardBg, rightBorder, new RoundedRect(new Rect(150, 26, 108, 96), 14));
        ctx.DrawRectangle(isDark ? rgba(accent, 0.12) : rgba(Color.Parse("#F1F4F8"), 0.95), null,
            new RoundedRect(new Rect(162, 38, 84, 52), 9));

        // Crisp audio/media bars inside right card
        var barColor = isDark ? accent : ink;
        var heights = new[] { 14.0, 26.0, 34.0, 20.0, 30.0, 16.0, 24.0 };
        for (int i = 0; i < heights.Length; i++)
        {
            var bh = heights[i];
            var bx = 172.0 + i * 9.8;
            var by = 64.0 - bh / 2.0;
            ctx.DrawRectangle(rgba(barColor, i % 2 == 0 ? 0.85 : 0.45), null, new RoundedRect(new Rect(bx, by, 5.2, bh), 2.6));
        }
        ctx.DrawRectangle(rgba(barColor, isDark ? 0.75 : 0.55), null, new RoundedRect(new Rect(162, 100, 48, 6), 3));
        ctx.DrawRectangle(rgba(ink, 0.14), null, new RoundedRect(new Rect(216, 100, 30, 6), 3));

        // Center Floating Conversion Pod bridging both cards
        var podFill = isDark ? rgba(Color.Parse("#1F212B"), 0.98) : rgba(Colors.White, 0.98);
        var podBorder = stroke(isDark ? accent : ink, isDark ? 0.65 : 0.22, 1.7);
        ctx.DrawRectangle(podFill, podBorder, new RoundedRect(new Rect(112, 46, 56, 56), 18));

        // Crisp bidirectional arrows inside pod
        var arrowPen = stroke(isDark ? accent : ink, 0.95, 2.4);
        // Top arrow -> right
        ctx.DrawLine(arrowPen, new Point(127, 67), new Point(153, 67));
        ctx.DrawLine(arrowPen, new Point(147, 61.5), new Point(153, 67));
        ctx.DrawLine(arrowPen, new Point(147, 72.5), new Point(153, 67));
        // Bottom arrow -> left
        ctx.DrawLine(arrowPen, new Point(153, 81), new Point(127, 81));
        ctx.DrawLine(arrowPen, new Point(133, 75.5), new Point(127, 81));
        ctx.DrawLine(arrowPen, new Point(133, 86.5), new Point(127, 81));
    }

    private static void DrawRichBoostArt(
        DrawingContext ctx,
        bool isDark,
        Color ink,
        Color accent,
        Color surface,
        Func<Color, double, IBrush> rgba,
        Func<Color, double, double, Pen> stroke)
    {
        var haloColor = isDark ? accent : Color.Parse("#7DD3FC");
        var halo = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.5, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.5, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(isDark ? 52 : 95), haloColor.R, haloColor.G, haloColor.B), 0.0),
                new GradientStop(Color.FromArgb(0, haloColor.R, haloColor.G, haloColor.B), 1.0)
            }
        };
        ctx.DrawEllipse(halo, null, new Point(140, 76), 92, 54);

        var cardBg = isDark
            ? (IBrush)new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#1A1B23"), 0.0),
                    new GradientStop(Color.Parse("#121319"), 1.0)
                }
            }
            : new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(248, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb(234, 246, 249, 253), 1.0)
                }
            };

        var cardBorder = stroke(ink, isDark ? 0.18 : 0.12, 1.4);
        ctx.DrawRectangle(cardBg, cardBorder, new RoundedRect(new Rect(28, 22, 224, 108), 16));

        // Risk traffic-light pills top-left (Blue Safe / Yellow Moderate / Red Expert)
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#3B82F6")), null, new Point(46, 39), 3.6, 3.6);
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#F59E0B")), null, new Point(58, 39), 3.6, 3.6);
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#EF4444")), null, new Point(70, 39), 3.6, 3.6);

        // Toggle-style telemetry rows on left side
        var rowFill = isDark ? rgba(Color.Parse("#242632"), 0.9) : rgba(Color.Parse("#F1F4F8"), 0.95);
        for (int r = 0; r < 3; r++)
        {
            var ry = 54 + r * 22;
            ctx.DrawRectangle(rowFill, null, new RoundedRect(new Rect(42, ry, 108, 16), 8));
            ctx.DrawRectangle(rgba(ink, r == 0 ? 0.45 : 0.25), null, new RoundedRect(new Rect(50, ry + 5.5, 48 + (r % 2) * 14, 5), 2.5));
            var togBg = r < 2 ? rgba(isDark ? accent : Color.Parse("#10B981"), 0.85) : rgba(ink, 0.18);
            ctx.DrawRectangle(togBg, null, new RoundedRect(new Rect(124, ry + 3.5, 19, 9), 4.5));
            ctx.DrawEllipse(new SolidColorBrush(Colors.White), null, new Point(r < 2 ? 138.5 : 128.5, ry + 8), 3.1, 3.1);
        }

        // Right gauge pod with crisp lightning bolt
        var podFill = isDark ? rgba(Color.Parse("#1F212B"), 0.98) : rgba(Colors.White, 0.98);
        var podBorder = stroke(isDark ? accent : ink, isDark ? 0.65 : 0.20, 1.7);
        ctx.DrawRectangle(podFill, podBorder, new RoundedRect(new Rect(168, 38, 72, 74), 20));

        var bolt = new StreamGeometry();
        using (var g = bolt.Open())
        {
            g.BeginFigure(new Point(208, 52), true);
            g.LineTo(new Point(191, 77), true);
            g.LineTo(new Point(203, 77), true);
            g.LineTo(new Point(199, 98), true);
            g.LineTo(new Point(217, 72), true);
            g.LineTo(new Point(205, 72), true);
            g.EndFigure(true);
        }
        ctx.DrawGeometry(isDark ? new SolidColorBrush(accent) : rgba(ink, 0.92), null, bolt);
    }

    private static void DrawRichGenericArt(
        DrawingContext ctx,
        bool isDark,
        Color ink,
        Color accent,
        Color surface,
        Func<Color, double, IBrush> rgba,
        Func<Color, double, double, Pen> stroke)
    {
        var center = new Point(140, 74);
        ctx.DrawEllipse(null, stroke(ink, 0.16, 1.8), center, 44, 44);
        ctx.DrawEllipse(null, stroke(isDark ? accent : ink, 0.42, 2.0), center, 26, 26);
        ctx.DrawEllipse(rgba(isDark ? accent : ink, 0.9), null, center, 8, 8);
    }
}
