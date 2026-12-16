using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Media;

namespace LivenCenter.Module.AppHub.Services;

/// <summary>
/// Provides crisp, self-contained, embedded vector brand logos (converted from official SVGs)
/// for every approved AppHub application. Zero runtime network calls and zero external SVG dependencies.
/// </summary>
public static class AppLogoProvider
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, IImage> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, IImage> ExtractedIconCache = new(StringComparer.OrdinalIgnoreCase);

    public static IImage GetLogo(string appId)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(appId, out var existing))
                return existing;

            var built = BuildLogo(appId);
            Cache[appId] = built;
            return built;
        }
    }

    public static IImage GetGenericAppIcon() => GetLogo("__generic_app__");

    public static IImage GetInstalledAppIcon(string displayName, string displayIcon, string installLocation)
    {
        // Prefer our crisp curated vector logo when an installed app matches one of our known apps
        var curatedId = MatchCuratedAppId(displayName);
        if (curatedId != null)
            return GetLogo(curatedId);

        var cacheKey = !string.IsNullOrWhiteSpace(displayIcon) ? displayIcon : installLocation;
        if (string.IsNullOrWhiteSpace(cacheKey))
            return GetGenericAppIcon();

        lock (Gate)
        {
            if (ExtractedIconCache.TryGetValue(cacheKey, out var cached))
                return cached;
        }

        IImage? extracted = NativeWin32Helpers.TryExtractIconImage(displayIcon);
        if (extracted == null && !string.IsNullOrWhiteSpace(installLocation) && Directory.Exists(installLocation))
        {
            try
            {
                var firstExe = Directory.EnumerateFiles(installLocation, "*.exe")
                    .FirstOrDefault(f => !Path.GetFileName(f).Contains("unins", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(firstExe))
                    extracted = NativeWin32Helpers.TryExtractIconImage(firstExe);
            }
            catch { }
        }

        var result = extracted ?? GetGenericAppIcon();
        lock (Gate)
        {
            ExtractedIconCache[cacheKey] = result;
        }
        return result;
    }

    private static string? MatchCuratedAppId(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return null;
        if (displayName.Contains("Zen Browser", StringComparison.OrdinalIgnoreCase) || displayName.Equals("Zen", StringComparison.OrdinalIgnoreCase)) return "zen-browser";
        if (displayName.Contains("Mozilla Firefox", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Firefox", StringComparison.OrdinalIgnoreCase)) return "firefox";
        if (displayName.Contains("Google Chrome", StringComparison.OrdinalIgnoreCase)) return "chrome";
        if (displayName.StartsWith("Opera", StringComparison.OrdinalIgnoreCase)) return "opera";
        if (displayName.Contains("Telegram", StringComparison.OrdinalIgnoreCase)) return "telegram";
        if (displayName.Equals("Discord", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Discord ", StringComparison.OrdinalIgnoreCase)) return "discord";
        if (displayName.Equals("Steam", StringComparison.OrdinalIgnoreCase)) return "steam";
        if (displayName.Contains("Epic Games", StringComparison.OrdinalIgnoreCase)) return "epic-games";
        if (displayName.Contains("Riot Client", StringComparison.OrdinalIgnoreCase) || displayName.Contains("VALORANT", StringComparison.OrdinalIgnoreCase)) return "riot-games";
        if (displayName.Equals("Spotify", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Spotify ", StringComparison.OrdinalIgnoreCase)) return "spotify";
        if (displayName.Contains("Яндекс Музыка", StringComparison.OrdinalIgnoreCase) || displayName.Contains("Yandex Music", StringComparison.OrdinalIgnoreCase)) return "yandex-music";
        if (displayName.Contains("SoundCloud", StringComparison.OrdinalIgnoreCase)) return "soundcloud";
        if (displayName.Equals("Happ", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Happ ", StringComparison.OrdinalIgnoreCase)) return "happ";
        if (displayName.Equals("INCY", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("INCY ", StringComparison.OrdinalIgnoreCase)) return "incy";
        if (displayName.Contains("OBS Studio", StringComparison.OrdinalIgnoreCase)) return "obs-studio";
        if (displayName.Equals("Figma", StringComparison.OrdinalIgnoreCase) || displayName.StartsWith("Figma ", StringComparison.OrdinalIgnoreCase)) return "figma";
        if (displayName.Contains("CapCut", StringComparison.OrdinalIgnoreCase)) return "capcut";
        if (displayName.Contains("DaVinci Resolve", StringComparison.OrdinalIgnoreCase)) return "davinci-resolve";
        return null;
    }

    private static DrawingImage BuildLogo(string appId) => appId.ToLowerInvariant() switch
    {
        "zen-browser" => BuildZenBrowser(),
        "firefox" => BuildFirefox(),
        "chrome" => BuildChrome(),
        "opera" => BuildOpera(),
        "telegram" => BuildTelegram(),
        "discord" => BuildDiscord(),
        "steam" => BuildSteam(),
        "epic-games" => BuildEpicGames(),
        "riot-games" => BuildRiotGames(),
        "spotify" => BuildSpotify(),
        "yandex-music" => BuildYandexMusic(),
        "soundcloud" => BuildSoundCloud(),
        "happ" => BuildHapp(),
        "incy" => BuildIncy(),
        "obs-studio" => BuildObsStudio(),
        "figma" => BuildFigma(),
        "capcut" => BuildCapCut(),
        "davinci-resolve" => BuildDaVinciResolve(),
        _ => BuildFallback()
    };

    private static DrawingImage WrapSquare(double size, params Drawing[] layers)
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing
        {
            Brush = Brushes.Transparent,
            Geometry = new RectangleGeometry(new Rect(0, 0, size, size))
        });
        foreach (var layer in layers)
            group.Children.Add(layer);
        return new DrawingImage(group);
    }

    private static GeometryDrawing PathLayer(string svgPath, IBrush brush, bool evenOdd = false)
    {
        var normalized = NormalizeSvgPathForAvalonia(svgPath);
        var data = (evenOdd ? "F0 " : "F1 ") + normalized;
        return new GeometryDrawing
        {
            Brush = brush,
            Geometry = Geometry.Parse(data)
        };
    }

    private static GeometryDrawing RoundedBadge(double size, double cornerRadius, IBrush fill, double inset = 0)
    {
        return new GeometryDrawing
        {
            Brush = fill,
            Geometry = new RectangleGeometry(new Rect(inset, inset, size - inset * 2, size - inset * 2), cornerRadius, cornerRadius)
        };
    }

    private static SolidColorBrush Solid(string hex) => new(Color.Parse(hex));

    private static LinearGradientBrush Linear(Point start, Point end, params (double Offset, string Hex)[] stops)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(start, RelativeUnit.Relative),
            EndPoint = new RelativePoint(end, RelativeUnit.Relative)
        };
        foreach (var (offset, hex) in stops)
            brush.GradientStops.Add(new GradientStop(Color.Parse(hex), offset));
        return brush;
    }

    private static RadialGradientBrush Radial(Point center, double radius, params (double Offset, string Hex)[] stops)
    {
        var brush = new RadialGradientBrush
        {
            Center = new RelativePoint(center, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(center, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(radius, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(radius, RelativeUnit.Relative)
        };
        foreach (var (offset, hex) in stops)
            brush.GradientStops.Add(new GradientStop(Color.Parse(hex), offset));
        return brush;
    }

    // 1. Zen Browser — official 3-concentric-ring vector mark in signature coral (#F76F53) on warm dark badge
    private static DrawingImage BuildZenBrowser()
    {
        var coral = Solid("#F76F53");
        var ringGroup = new DrawingGroup
        {
            Transform = new MatrixTransform(Matrix.CreateScale(0.76, 0.76) * Matrix.CreateTranslation(7.68, 7.68))
        };
        ringGroup.Children.Add(PathLayer(
            "M32 44.308c6.797 0 12.308-5.51 12.308-12.308c0-6.797-5.51-12.308-12.308-12.308c-6.797 0-12.308 5.51-12.308 12.308c0 6.797 5.51 12.308 12.308 12.308M41.846 32c0 5.438-4.408 9.846-9.846 9.846S22.154 37.438 22.154 32s4.408-9.846 9.846-9.846s9.846 4.408 9.846 9.846",
            coral, evenOdd: true));
        ringGroup.Children.Add(PathLayer(
            "M53.333 32c0 11.782-9.55 21.333-21.333 21.333S10.667 43.783 10.667 32S20.217 10.667 32 10.667S53.333 20.217 53.333 32M32 49.23c9.516 0 17.23-7.714 17.23-17.23S41.517 14.77 32 14.77S14.77 22.483 14.77 32S22.483 49.23 32 49.23",
            coral, evenOdd: true));
        ringGroup.Children.Add(PathLayer(
            "M64 32c0 17.673-14.327 32-32 32S0 49.673 0 32S14.327 0 32 0s32 14.327 32 32M32 58.256c14.501 0 26.256-11.755 26.256-26.256S46.501 5.744 32 5.744S5.744 17.499 5.744 32S17.499 58.256 32 58.256",
            coral, evenOdd: true));

        return WrapSquare(64,
            RoundedBadge(64, 16, Linear(new Point(0, 0), new Point(1, 1), (0, "#242224"), (1, "#151416"))),
            ringGroup);
    }

    // 2. Mozilla Firefox — official multi-layer flame fox wrapping blue-purple globe
    private static DrawingImage BuildFirefox()
    {
        var flameGrad = Linear(new Point(0.86, 0.14), new Point(0.14, 0.88),
            (0.05, "#FFF44F"), (0.24, "#FFC830"), (0.42, "#FF980E"), (0.66, "#FF3647"), (0.95, "#E31587"));
        var lowerFlame = Radial(new Point(0.75, 0.25), 0.9,
            (0.12, "#FFBD4F"), (0.35, "#FF980E"), (0.60, "#FF3750"), (0.92, "#E50080"));
        var globeGrad = Radial(new Point(0.32, 0.72), 0.72,
            (0.15, "#3A8EE6"), (0.45, "#5C79F0"), (0.72, "#9059FF"), (1.0, "#C139E6"));
        var earGrad = Linear(new Point(0.5, 0), new Point(0.5, 1),
            (0.0, "#FFE226"), (0.55, "#FFA930"), (1.0, "#FF7139"));
        var tailHighlight = Linear(new Point(0.78, 0.08), new Point(0.18, 0.75),
            (0.12, "#FFF44F"), (0.48, "#FF980E"), (0.76, "#FF3647"), (1.0, "#E31587"));
        var faceGrad = Linear(new Point(0.2, 0.15), new Point(0.85, 0.85),
            (0.1, "#FFF44F"), (0.5, "#FFAF1E"), (1.0, "#FF7139"));

        var inner = new DrawingGroup
        {
            Transform = new MatrixTransform(Matrix.CreateScale(0.92, 0.92) * Matrix.CreateTranslation(12, 6))
        };

        // Base outer flame silhouette
        inner.Children.Add(PathLayer(
            "M248.033 88.713c-5.569-13.399-16.864-27.866-25.71-32.439a133.2 133.2 0 0 1 12.979 38.9l.023.215c-14.49-36.126-39.062-50.692-59.13-82.41a155 155 0 0 1-3.019-4.907a41 41 0 0 1-1.412-2.645a23.3 23.3 0 0 1-1.912-5.076a.33.33 0 0 0-.291-.331a.5.5 0 0 0-.241 0c-.016 0-.043.03-.063.037s-.063.036-.092.049l.049-.086c-32.19 18.849-43.113 53.741-44.118 71.194a64.1 64.1 0 0 0-35.269 13.593a38 38 0 0 0-3.307-2.506a59.4 59.4 0 0 1-.36-31.324a94.9 94.9 0 0 0-30.848 23.841h-.06c-5.079-6.438-4.722-27.667-4.431-32.102a23 23 0 0 0-4.279 2.272a93.4 93.4 0 0 0-12.526 10.73a112 112 0 0 0-11.98 14.375A108.3 108.3 0 0 0 4.841 108.92l-.171.846a204 204 0 0 0-1.26 8.003c0 .096-.02.185-.03.281a122 122 0 0 0-2.08 17.667v.662c.086 98.661 106.944 160.23 192.344 110.825a128.17 128.17 0 0 0 62.12-89.153c.215-1.653.39-3.29.582-4.96a131.8 131.8 0 0 0-8.313-64.378Z",
            flameGrad));

        // Magenta-orange lower wrap
        inner.Children.Add(PathLayer(
            "M248.033 88.713c-5.569-13.399-16.864-27.866-25.71-32.439a133.2 133.2 0 0 1 12.979 38.9v.122l.023.136a116.07 116.07 0 0 1-3.988 86.497c-14.688 31.516-50.242 63.819-105.894 62.248c-60.132-1.703-113.089-46.323-122.989-104.766c-1.802-9.216 0-13.888.906-21.378a95.4 95.4 0 0 0-2.06 17.684v.662c.086 98.661 106.944 160.23 192.344 110.825a128.17 128.17 0 0 0 62.12-89.153c.215-1.653.39-3.29.582-4.96a131.8 131.8 0 0 0-8.313-64.378Z",
            lowerFlame));

        // Central blue-violet globe
        inner.Children.Add(PathLayer(
            "M129.683 111.734c-.212 3.188-11.475 14.182-15.413 14.182c-36.443 0-42.359 22.046-42.359 22.046c1.614 18.564 14.55 33.854 30.187 41.942c.714.371 1.439.705 2.163 1.032a71 71 0 0 0 3.763 1.541a57 57 0 0 0 16.675 3.217c63.876 2.996 76.25-76.384 30.154-99.419a44.24 44.24 0 0 1 30.901 7.503A64.68 64.68 0 0 0 129.6 70.985c-1.521 0-3.009.126-4.504.229a64.1 64.1 0 0 0-35.269 13.593c1.954 1.654 4.16 3.863 8.806 8.442c8.696 8.568 31 17.443 31.05 18.485Z",
            globeGrad));

        // Fox ear highlight
        inner.Children.Add(PathLayer(
            "M83.852 80.545a82 82 0 0 1 2.645 1.756a59.4 59.4 0 0 1-.36-31.324a94.9 94.9 0 0 0-30.849 23.841c.625-.017 19.216-.351 28.564 5.727Z",
            earGrad));

        // Upper right golden tail curve
        inner.Children.Add(PathLayer(
            "M174.654 88.838a69.8 69.8 0 0 1 11.904 15.542a27 27 0 0 1 1.921 1.574c29.056 26.784 13.832 64.646 12.698 67.341c23.603-19.447 38.688-48.205 34.155-77.89c-14.497-36.142-39.069-50.708-59.137-82.426a155 155 0 0 1-3.019-4.907a41 41 0 0 1-1.412-2.645a23.3 23.3 0 0 1-1.912-5.076a.33.33 0 0 0-.291-.331a.5.5 0 0 0-.241 0c-.016 0-.043.03-.063.037s-.063.036-.092.049c-4.957 2.351-34.35 48.893 5.489 88.732Z",
            tailHighlight));

        // Fox chin / cheek sweep
        inner.Children.Add(PathLayer(
            "M71.911 147.962s5.916-22.046 42.359-22.046c3.938 0 15.211-10.994 15.413-14.182a63.82 63.82 0 0 1-48.119-1.892a48.34 48.34 0 0 0-47.118 1.892a32.91 32.91 0 0 0 30.359 19.096c-2.374 20.955 8.703 45.385 35.517 58.198c.599.288 1.161.599 1.776.873c-15.65-8.085-28.573-23.375-30.187-41.939Z",
            faceGrad));

        return WrapSquare(265, inner);
    }

    // 3. Google Chrome — official 4-color Chrome ring + crisp white gap + blue core
    private static DrawingImage BuildChrome()
    {
        return WrapSquare(256,
            PathLayer("M128.003 199.216c39.335 0 71.221-31.888 71.221-71.223S167.338 56.77 128.003 56.77S56.78 88.658 56.78 127.993s31.887 71.223 71.222 71.223Z", Solid("#FFFFFF")),
            PathLayer("M35.89 92.997Q27.92 79.192 17.154 64.02a127.98 127.98 0 0 0 110.857 191.981q17.671-24.785 23.996-35.74q12.148-21.042 31.423-60.251v-.015a63.993 63.993 0 0 1-110.857.017Q46.395 111.19 35.89 92.998Z", Solid("#229342")),
            PathLayer("M128.008 255.996A127.97 127.97 0 0 0 256 127.997A128 128 0 0 0 238.837 64q-36.372-3.585-53.686-3.585q-19.632 0-57.152 3.585l-.014.01a63.99 63.99 0 0 1 55.444 31.987a63.99 63.99 0 0 1-.001 64.01Z", Solid("#FBC116")),
            PathLayer("M128.003 178.677c27.984 0 50.669-22.685 50.669-50.67s-22.685-50.67-50.67-50.67c-27.983 0-50.669 22.686-50.669 50.67s22.686 50.67 50.67 50.67Z", Solid("#1A73E8")),
            PathLayer("M128.003 64.004H238.84a127.973 127.973 0 0 0-221.685.015l55.419 95.99l.015.008a63.993 63.993 0 0 1 55.415-96.014Z", Solid("#E33B2E")));
    }

    // 4. Telegram — official sky-blue gradient circle + white paper plane
    private static DrawingImage BuildTelegram()
    {
        var bg = Linear(new Point(0.5, 0), new Point(0.5, 1), (0, "#2AABEE"), (1, "#229ED9"));
        return WrapSquare(256,
            PathLayer("M128 0C94.06 0 61.48 13.494 37.5 37.49A128.04 128.04 0 0 0 0 128c0 33.934 13.5 66.514 37.5 90.51C61.48 242.506 94.06 256 128 256s66.52-13.494 90.5-37.49c24-23.996 37.5-56.576 37.5-90.51s-13.5-66.514-37.5-90.51C194.52 13.494 161.94 0 128 0Z", bg),
            PathLayer("M57.94 126.648q55.98-24.385 74.64-32.152c35.56-14.786 42.94-17.354 47.76-17.441c1.06-.017 3.42.245 4.96 1.49c1.28 1.05 1.64 2.47 1.82 3.467c.16.996.38 3.266.2 5.038c-1.92 20.24-10.26 69.356-14.5 92.026c-1.78 9.592-5.32 12.808-8.74 13.122c-7.44.684-13.08-4.912-20.28-9.63c-11.26-7.386-17.62-11.982-28.56-19.188c-12.64-8.328-4.44-12.906 2.76-20.386c1.88-1.958 34.64-31.748 35.26-34.45c.08-.338.16-1.598-.6-2.262c-.74-.666-1.84-.438-2.64-.258c-1.14.256-19.12 12.152-54 35.686c-5.1 3.508-9.72 5.218-13.88 5.128c-4.56-.098-13.36-2.584-19.9-4.708c-8-2.606-14.38-3.984-13.82-8.41c.28-2.304 3.46-4.662 9.52-7.072Z", Solid("#FFFFFF")));
    }

    // 5. Discord — official blurple rounded badge + crisp white Clyde mark
    private static DrawingImage BuildDiscord()
    {
        var clydeGroup = new DrawingGroup
        {
            Transform = new MatrixTransform(Matrix.CreateScale(0.70, 0.70) * Matrix.CreateTranslation(38.4, 58.4))
        };
        clydeGroup.Children.Add(PathLayer(
            "M216.856 16.597A208.5 208.5 0 0 0 164.042 0c-2.275 4.113-4.933 9.645-6.766 14.046q-29.538-4.442-58.533 0c-1.832-4.4-4.55-9.933-6.846-14.046a207.8 207.8 0 0 0-52.855 16.638C5.618 67.147-3.443 116.4 1.087 164.956c22.169 16.555 43.653 26.612 64.775 33.193A161 161 0 0 0 79.735 175.3a136.4 136.4 0 0 1-21.846-10.632a109 109 0 0 0 5.356-4.237c42.122 19.702 87.89 19.702 129.51 0a132 132 0 0 0 5.355 4.237a136 136 0 0 1-21.886 10.653c4.006 8.02 8.638 15.67 13.873 22.848c21.142-6.58 42.646-16.637 64.815-33.213c5.316-56.288-9.08-105.09-38.056-148.36ZM85.474 135.095c-12.645 0-23.015-11.805-23.015-26.18s10.149-26.2 23.015-26.2s23.236 11.804 23.015 26.2c.02 14.375-10.148 26.18-23.015 26.18m85.051 0c-12.645 0-23.014-11.805-23.014-26.18s10.148-26.2 23.014-26.2c12.867 0 23.236 11.804 23.015 26.2c0 14.375-10.148 26.18-23.015 26.18Z",
            Solid("#FFFFFF"), evenOdd: true));

        return WrapSquare(256,
            RoundedBadge(256, 62, Linear(new Point(0, 0), new Point(1, 1), (0, "#6674FA"), (1, "#5865F2"))),
            clydeGroup);
    }

    // 6. Steam — official deep navy-to-cyan gradient circle + white mechanical arm
    private static DrawingImage BuildSteam()
    {
        var bg = Linear(new Point(0.5, 0), new Point(0.5, 1),
            (0.0, "#111D2E"), (0.25, "#051839"), (0.55, "#132E62"), (0.80, "#144B7E"), (1.0, "#1387B8"));

        var shifted = new DrawingGroup
        {
            Transform = new MatrixTransform(Matrix.CreateTranslation(0.5, 0.5))
        };
        shifted.Children.Add(PathLayer(
            "M1.305 41.202C5.259 54.386 17.488 64 31.959 64c17.673 0 32-14.327 32-32s-14.327-32-32-32C15.001 0 1.124 13.193.028 29.874c2.074 3.477 2.879 5.628 1.275 11.328Z",
            bg));
        shifted.Children.Add(PathLayer(
            "M30.31 23.985l.003.158l-7.83 11.375a8.8 8.8 0 0 0-3.748.662a8 8 0 0 0-1.498.8L.042 29.893s-.398 6.546 1.26 11.424l12.156 5.016a8.84 8.84 0 0 0 5.242 6.27a8.88 8.88 0 0 0 11.603-4.782a8.9 8.9 0 0 0 .684-3.656L42.18 36.16l.275.005c6.705 0 12.155-5.466 12.155-12.18s-5.44-12.16-12.155-12.174c-6.702 0-12.155 5.46-12.155 12.174Zm-1.88 23.05a6.844 6.844 0 0 1-8.953 3.694a6.84 6.84 0 0 1-3.524-3.362l3.957 1.64a5.04 5.04 0 0 0 6.591-2.719a5.05 5.05 0 0 0-2.715-6.601l-4.1-1.695a6.8 6.8 0 0 1 5.05.077c1.7.703 3 2.027 3.696 3.72s.692 3.56-.01 5.246M42.466 32.1a8.12 8.12 0 0 1-8.098-8.113a8.12 8.12 0 0 1 8.098-8.111a8.12 8.12 0 0 1 8.1 8.111a8.12 8.12 0 0 1-8.1 8.113m-6.068-8.126a6.09 6.09 0 0 1 6.08-6.095c3.355 0 6.084 2.73 6.084 6.095a6.09 6.09 0 0 1-6.084 6.093a6.09 6.09 0 0 1-6.081-6.093Z",
            Solid("#FFFFFF"), evenOdd: true));

        return WrapSquare(65, shifted);
    }

    // 7. Happ — pixel-exact vectorized official slashed bold italic "H" on charcoal rounded badge
    private static DrawingImage BuildHapp()
    {
        var white = Solid("#FFFFFF");
        return WrapSquare(460,
            RoundedBadge(460, 112, Linear(new Point(0, 0), new Point(1, 1), (0, "#2C2C2E"), (1, "#1C1C1E"))),
            // Top-left wedge above upper slash
            PathLayer("M 137 77 L 208 77 L 202 110 L 116 196 Z", white),
            // Top-right wedge above upper slash
            PathLayer("M 282 77 L 353 77 L 347 110 L 261 196 Z", white),
            // Center-left slanted stem + left half of crossbar
            PathLayer("M 213 115 L 198 205 L 254 205 L 204 256 L 188 256 L 101 356 L 125 204 Z", white),
            // Center-right slanted stem + right half of crossbar
            PathLayer("M 359 115 L 333 271 L 247 357 L 262 262 L 214 262 L 269 207 Z", white),
            // Bottom-left wedge below lower slash
            PathLayer("M 200 274 L 181 394 L 110 394 L 114 362 Z", white),
            // Bottom-right wedge below lower slash
            PathLayer("M 347 274 L 326 394 L 254 394 L 258 362 Z", white));
    }

    // 8. INCY — official https://incy.cc/favicon.svg vector badge & gradient wordmark
    private static DrawingImage BuildIncy()
    {
        var rimGrad = Linear(new Point(0.1, 0), new Point(0.95, 1), (0, "#05C867"), (1, "#B7D949"));
        var innerBg = Linear(new Point(0.5, 0), new Point(0.5, 1), (0, "#004D21"), (1, "#0B0F0C"));
        var wordGrad = Linear(new Point(0.15, 0.25), new Point(0.88, 0.78), (0, "#05C867"), (1, "#B7D949"));

        return WrapSquare(256,
            RoundedBadge(256, 64, rimGrad),
            RoundedBadge(256, 56, innerBg, inset: 8),
            PathLayer("M45.3039 154.904H30V100.096H45.3039V154.904Z", wordGrad),
            PathLayer("M92.674 129.301V100.096H107.669V154.904H95.07L71.1867 125.699V154.904H56.1919V100.096H68.7906L92.674 129.301Z", wordGrad),
            PathLayer("M145.439 156C139.771 156 134.669 154.799 130.135 152.398C125.652 149.945 122.122 146.552 119.546 142.22C116.969 137.887 115.681 132.981 115.681 127.5C115.681 122.019 116.969 117.113 119.546 112.78C122.122 108.448 125.652 105.081 130.135 102.68C134.669 100.227 139.771 99 145.439 99C150.386 99 154.843 99.8874 158.81 101.662C162.778 103.437 166.076 105.995 168.704 109.335L158.965 118.261C155.461 113.981 151.21 111.841 146.212 111.841C143.275 111.841 140.647 112.493 138.328 113.798C136.061 115.103 134.283 116.956 132.995 119.357C131.758 121.706 131.14 124.42 131.14 127.5C131.14 130.58 131.758 133.32 132.995 135.721C134.283 138.07 136.061 139.897 138.328 141.202C140.647 142.507 143.275 143.159 146.212 143.159C151.21 143.159 155.461 141.019 158.965 136.739L168.704 145.665C166.076 149.005 162.778 151.563 158.81 153.338C154.843 155.113 150.386 156 145.439 156Z", wordGrad),
            PathLayer("M210.16 100.096H225L204.286 135.251V154.904H188.982V135.016L168.345 100.096H184.499L197.329 121.863L210.16 100.096Z", wordGrad));
    }

    // 9. Figma — official 5-color vector mark centered on dark studio rounded badge
    private static DrawingImage BuildFigma()
    {
        var mark = new DrawingGroup
        {
            Transform = new MatrixTransform(Matrix.CreateScale(0.72, 0.72) * Matrix.CreateTranslation(20.8, 11.2))
        };
        mark.Children.Add(PathLayer("M13.333 80c7.36 0 13.334-5.973 13.334-13.333V53.334H13.333C5.973 53.334 0 59.307 0 66.667S5.973 80 13.333 80Z", Solid("#0ACF83")));
        mark.Children.Add(PathLayer("M0 40c0-7.36 5.973-13.333 13.333-13.333h13.334v26.666H13.333C5.973 53.333 0 47.36 0 40Z", Solid("#A259FF")));
        mark.Children.Add(PathLayer("M0 13.333C0 5.973 5.973 0 13.333 0h13.334v26.667H13.333C5.973 26.667 0 20.693 0 13.333Z", Solid("#F24E1E")));
        mark.Children.Add(PathLayer("M26.667 0H40c7.36 0 13.333 5.973 13.333 13.333S47.36 26.667 40 26.667H26.667Z", Solid("#FF7262")));
        mark.Children.Add(PathLayer("M53.333 40c0 7.36-5.973 13.333-13.333 13.333S26.667 47.36 26.667 40S32.64 26.667 40 26.667S53.333 32.64 53.333 40Z", Solid("#1ABCFE")));

        return WrapSquare(80,
            RoundedBadge(80, 20, Linear(new Point(0, 0), new Point(1, 1), (0, "#2B2B2E"), (1, "#161618"))),
            mark);
    }

    // 10. CapCut — official crisp white ribbon mark on matte black rounded badge
    private static DrawingImage BuildCapCut()
    {
        var mark = new DrawingGroup
        {
            Transform = new MatrixTransform(Matrix.CreateScale(0.68, 0.68) * Matrix.CreateTranslation(3.8, 3.8))
        };
        mark.Children.Add(PathLayer(
            "M24.189 6.442V2.671l-4.535 2.383V4.91c.002-1.505-1.078-2.411-2.638-2.411H2.64C.993 2.5 0 3.407 0 4.91v3.81L6.354 12L0 15.316v3.8C0 20.595 1 21.5 2.64 21.5h14.373c1.56 0 2.639-.907 2.639-2.382v-.197l4.536 2.409v-3.828L13.64 12l10.55-5.557zM9.982 13.873l7.797 4.083H2.157zm7.741-7.828l-7.742 4.057l-7.825-4.057z",
            Solid("#FFFFFF"), evenOdd: true));

        return WrapSquare(24,
            RoundedBadge(24, 6, Linear(new Point(0, 0), new Point(1, 1), (0, "#222226"), (1, "#0B0B0D"))),
            mark);
    }

    // 11. DaVinci Resolve — official 3-color-wheel petal mark inside dark metallic circle
    private static DrawingImage BuildDaVinciResolve()
    {
        var outerDisc = Radial(new Point(0.5, 0.35), 0.7, (0, "#414954"), (0.72, "#242A33"), (1, "#181C23"));
        var bluePetal = Radial(new Point(0.5, 0.38), 0.68, (0, "#A8F0FF"), (0.55, "#00A8E8"), (1, "#0069B4"));
        var redPetal = Radial(new Point(0.60, 0.56), 0.68, (0, "#FFB0B8"), (0.55, "#FF3044"), (1, "#C8162D"));
        var greenPetal = Radial(new Point(0.40, 0.56), 0.68, (0, "#F6FF9E"), (0.55, "#4AD95A"), (1, "#19963A"));

        return WrapSquare(65,
            PathLayer("M 33.14 60 h -1.66 c -0.08 -0.03 -0.15 -0.04 -0.23 -0.04 c -0.89 -0.04 -1.77 -0.11 -2.64 -0.23 c -1.63 -0.21 -3.24 -0.57 -4.80 -1.07 c -2.68 -0.86 -5.18 -2.09 -7.49 -3.69 c -2.15 -1.49 -4.04 -3.25 -5.70 -5.27 c -1.95 -2.38 -3.47 -5.00 -4.54 -7.88 c -0.96 -2.56 -1.54 -5.21 -1.72 -7.95 c 0 -0.15 -0.03 -0.30 -0.08 -0.44 V 30.53 c 0.05 -0.13 0.07 -0.26 0.08 -0.39 c 0.04 -0.65 0.11 -1.31 0.19 -1.95 c 0.42 -3.12 1.35 -6.08 2.78 -8.89 c 0.98 -1.93 2.18 -3.73 3.59 -5.39 c 1.39 -1.65 2.95 -3.12 4.68 -4.40 c 2.82 -2.10 5.92 -3.61 9.31 -4.54 c 1.65 -0.45 3.33 -0.74 5.03 -0.89 c 0.30 -0.03 0.62 0 0.92 -0.08 h 2.84 c 0.22 0.06 0.44 0.03 0.66 0.05 c 1.13 0.10 2.24 0.24 3.36 0.46 c 3.50 0.69 6.74 2.00 9.74 3.93 c 2.33 1.50 4.38 3.31 6.18 5.41 c 1.44 1.69 2.67 3.52 3.66 5.51 c 1.18 2.34 2.03 4.80 2.50 7.38 c 0.25 1.36 0.44 2.74 0.45 4.14 c 0 0.09 0.02 0.19 0.03 0.28 v 1.66 c -0.03 0.10 -0.03 0.22 -0.04 0.33 c 0 0.27 0 0.54 -0.02 0.80 c -0.13 1.70 -0.39 3.38 -0.82 5.04 c -0.81 3.12 -2.11 6.01 -3.92 8.67 c -1.34 1.98 -2.91 3.77 -4.71 5.35 c -1.79 1.58 -3.76 2.90 -5.89 3.98 c -2.46 1.24 -5.04 2.10 -7.75 2.57 c -1.04 0.18 -2.09 0.30 -3.14 0.37 c -0.28 0.03 -0.57 0.03 -0.86 0.09 z", outerDisc),
            PathLayer("M 25.003 20.382 c -0.020 0.514 0.072 1.077 0.223 1.639 c 0.289 1.070 0.767 2.051 1.332 2.978 c 1.286 2.107 2.906 3.910 4.664 5.585 c 0.144 0.138 0.315 0.254 0.499 0.343 c 0.184 0.096 0.367 0.096 0.557 0.014 c 0.184 -0.082 0.348 -0.199 0.486 -0.350 c 0.610 -0.631 1.213 -1.263 1.791 -1.915 c 0.813 -0.926 1.588 -1.879 2.290 -2.902 c 0.637 -0.926 1.207 -1.901 1.627 -2.957 c 0.419 -1.050 0.623 -2.133 0.486 -3.272 c -0.230 -1.879 -0.997 -3.472 -2.368 -4.720 c -1.622 -1.474 -3.510 -2.064 -5.636 -1.735 c -3.457 0.536 -5.964 3.719 -5.950 7.293 z", bluePetal),
            PathLayer("M 42.895 45.998 c -0.435 0.013 -0.924 -0.041 -1.412 -0.144 c -1.445 -0.316 -2.673 -0.973 -3.616 -2.138 c -0.574 -0.710 -1.056 -1.480 -1.472 -2.290 c -0.489 -0.954 -0.897 -1.948 -1.253 -2.954 c -0.435 -1.217 -0.805 -2.461 -1.089 -3.718 c -0.158 -0.704 0.020 -1.145 0.798 -1.388 c 0.989 -0.309 1.986 -0.586 3.002 -0.810 c 1.682 -0.369 3.378 -0.605 5.107 -0.547 c 0.489 0.020 0.976 0.072 1.458 0.158 c 1.399 0.244 2.586 0.889 3.556 1.908 c 1.657 1.737 2.315 3.810 1.907 6.173 c -0.587 3.376 -3.583 5.777 -6.987 5.751 z", redPetal),
            PathLayer("M 21.105 45.998 c 0.435 0.013 0.924 -0.041 1.412 -0.144 c 1.445 -0.316 2.673 -0.973 3.616 -2.138 c 0.574 -0.710 1.056 -1.480 1.472 -2.290 c 0.489 -0.954 0.897 -1.948 1.253 -2.954 c 0.435 -1.217 0.805 -2.461 1.089 -3.718 c 0.158 -0.704 -0.020 -1.145 -0.798 -1.388 c -0.989 -0.309 -1.986 -0.586 -3.002 -0.810 c -1.682 -0.369 -3.378 -0.605 -5.107 -0.547 c -0.489 0.020 -0.976 0.072 -1.458 0.158 c -1.399 0.244 -2.586 0.889 -3.556 1.908 c -1.657 1.737 -2.315 3.810 -1.907 6.173 c 0.587 3.376 3.583 5.777 6.987 5.751 z", greenPetal));
    }

    // 12. Opera — iconic crimson-red 3D ring on crisp dark-neutral circle
    private static DrawingImage BuildOpera()
    {
        var redOuter = Linear(new Point(0.5, 0), new Point(0.5, 1), (0, "#FF1B2D"), (0.55, "#FA1E2E"), (1, "#A70014"));
        var redInner = Linear(new Point(0.5, 0), new Point(0.5, 1), (0, "#9C0000"), (0.7, "#FF4B4B"), (1, "#FF1B2D"));
        return WrapSquare(64,
            // Full crimson outer O with elliptical inner cutout (even-odd)
            PathLayer("M 32 4 A 28 28 0 1 0 32 60 A 28 28 0 1 0 32 4 Z M 32 13 C 39.5 13 44 21.5 44 32 C 44 42.5 39.5 51 32 51 C 24.5 51 20 42.5 20 32 C 20 21.5 24.5 13 32 13 Z", redOuter, evenOdd: true),
            // Right inner dimensional crescent highlight
            PathLayer("M 32 10 C 42 10 51 19 51 32 C 51 45 42 54 32 54 C 39.5 52 44.5 43.5 44.5 32 C 44.5 20.5 39.5 12 32 10 Z", redInner));
    }

    // 13. OBS Studio — iconic 3-blade aperture swirl on sleek dark studio circle
    private static DrawingImage BuildObsStudio()
    {
        var bg = Radial(new Point(0.5, 0.35), 0.72, (0, "#3A3F4B"), (0.75, "#1E2128"), (1, "#121419"));
        var ringPen = new Pen(Solid("#FFFFFF"), 3.6);
        var swirl = Solid("#FFFFFF");
        return WrapSquare(64,
            new GeometryDrawing { Brush = bg, Geometry = new EllipseGeometry(new Rect(2, 2, 60, 60)) },
            new GeometryDrawing { Brush = Brushes.Transparent, Pen = ringPen, Geometry = new EllipseGeometry(new Rect(6, 6, 52, 52)) },
            // 3 symmetric comma-like aperture blades
            PathLayer("M 33.5 11 C 25.5 11 19.5 17 19.5 24.5 C 19.5 28.8 21.8 32.5 25.5 34.4 C 24.2 31.2 25.2 26.8 28.4 24.6 C 32.2 22 37.4 23.2 40.2 27 C 41.8 20.2 39.5 11.5 33.5 11 Z", swirl),
            PathLayer("M 15.8 42.5 C 19.8 49.4 28 51.6 34.5 47.8 C 38.2 45.6 40.3 41.8 40.1 37.6 C 38 40.4 33.7 41.6 30.2 39.9 C 26 37.8 24.5 32.8 26.5 28.4 C 19.8 30.4 13.2 36.8 15.8 42.5 Z", swirl),
            PathLayer("M 49.5 41.2 C 53.5 34.3 51.2 26.1 44.7 22.4 C 41 20.2 36.6 20.4 33.2 22.7 C 36.6 23.2 39.8 26.2 40 30.2 C 40.2 34.8 36.6 38.6 31.9 39.1 C 37 44 45.6 46.6 49.5 41.2 Z", swirl));
    }

    // 14. Spotify — iconic green circle (#1ED760) + 3 bold curved sound waves
    private static DrawingImage BuildSpotify()
    {
        var green = Linear(new Point(0.2, 0), new Point(0.85, 1), (0, "#24E367"), (1, "#18B850"));
        var wavePen1 = new Pen(Solid("#111315"), 5.4) { LineCap = PenLineCap.Round };
        var wavePen2 = new Pen(Solid("#111315"), 4.6) { LineCap = PenLineCap.Round };
        var wavePen3 = new Pen(Solid("#111315"), 4.0) { LineCap = PenLineCap.Round };
        return WrapSquare(64,
            new GeometryDrawing { Brush = green, Geometry = new EllipseGeometry(new Rect(2, 2, 60, 60)) },
            new GeometryDrawing { Brush = Brushes.Transparent, Pen = wavePen1, Geometry = Geometry.Parse("M 16 25.5 C 26.5 22.2 39.5 23.2 48.8 28.4") },
            new GeometryDrawing { Brush = Brushes.Transparent, Pen = wavePen2, Geometry = Geometry.Parse("M 18.8 34.6 C 27.6 32.0 38.2 32.8 45.6 37.2") },
            new GeometryDrawing { Brush = Brushes.Transparent, Pen = wavePen3, Geometry = Geometry.Parse("M 21.6 43.2 C 28.8 41.2 37.0 41.9 42.6 45.4") });
    }

    // 15. Yandex Music — signature vibrant gold-amber gradient disc + sleek stylized music beam mark
    private static DrawingImage BuildYandexMusic()
    {
        var bg = Linear(new Point(0.15, 0.1), new Point(0.88, 0.92), (0, "#FFE033"), (0.55, "#FFBE0B"), (1, "#FF8A00"));
        var dark = Solid("#141418");
        return WrapSquare(64,
            new GeometryDrawing { Brush = bg, Geometry = new EllipseGeometry(new Rect(2, 2, 60, 60)) },
            // Crisp modern beamed eighth-note silhouette
            PathLayer("M 27 41.5 A 6.5 5.2 0 1 1 20.5 36.3 A 6.5 5.2 0 0 1 27 41.5 Z M 45 37.5 A 6.5 5.2 0 1 1 38.5 32.3 A 6.5 5.2 0 0 1 45 37.5 Z", dark),
            PathLayer("M 24 41 V 21.5 L 45 16.5 V 37 H 40.5 V 22.8 L 28.5 25.6 V 41 Z", dark));
    }

    // 16. SoundCloud — vibrant orange gradient rounded badge + iconic white cloud & vertical bars
    private static DrawingImage BuildSoundCloud()
    {
        var bg = Linear(new Point(0.5, 0), new Point(0.5, 1), (0, "#FF7E00"), (1, "#FF3A00"));
        var white = Solid("#FFFFFF");
        return WrapSquare(64,
            RoundedBadge(64, 16, bg),
            // Left vertical waveform bars
            PathLayer("M 11 33 H 14 V 42 H 11 Z M 16.5 29 H 19.5 V 42 H 16.5 Z M 22 31 H 25 V 42 H 22 Z", white),
            // Right iconic SoundCloud cloud silhouette
            PathLayer("M 28 24.5 C 29.8 23.6 31.8 23 34 23 C 40.5 23 45.6 27.9 46 34.1 C 46.8 33.8 47.7 33.6 48.6 33.6 C 52.4 33.6 55.4 36.5 55.4 40 C 55.4 41.2 54.4 42 53.2 42 H 28 Z", white));
    }

    // 17. Epic Games — clean matte charcoal badge + white shield & crisp bold "E"
    private static DrawingImage BuildEpicGames()
    {
        var bg = Linear(new Point(0, 0), new Point(1, 1), (0, "#2F3136"), (1, "#16171A"));
        var shieldPen = new Pen(Solid("#FFFFFF"), 2.4) { LineJoin = PenLineJoin.Round };
        var white = Solid("#FFFFFF");
        return WrapSquare(64,
            RoundedBadge(64, 16, bg),
            new GeometryDrawing
            {
                Brush = Brushes.Transparent,
                Pen = shieldPen,
                Geometry = Geometry.Parse("M 16 12 H 48 V 41 L 32 52 L 16 41 Z")
            },
            // Bold geometric E + top accent bar
            PathLayer("M 24 20 H 40 V 24.5 H 29.2 V 29 H 38.2 V 33.3 H 29.2 V 38 H 40.4 V 42.5 H 24 Z", white));
    }

    // 18. Riot Games — signature Riot crimson badge (#EB0029) + crisp stylized fist mark
    private static DrawingImage BuildRiotGames()
    {
        var bg = Linear(new Point(0, 0), new Point(1, 1), (0, "#F5163B"), (1, "#C80022"));
        var white = Solid("#FFFFFF");
        return WrapSquare(64,
            RoundedBadge(64, 16, bg),
            // Iconic angular Riot fist silhouette + bottom bar
            PathLayer("M 15 31 L 20.5 16 L 26 20 L 25 29 L 27.5 29 L 28.5 15 L 34.5 17.5 L 33.5 29 L 36 29 L 37.5 17.5 L 43 20 L 41.8 29.5 L 44.2 29.5 L 45.8 21.5 L 50.5 24 L 47.5 40.5 L 22 40.5 L 18 35.5 Z", white),
            PathLayer("M 23.5 44 H 46.5 L 45 49 L 25 47 Z", white));
    }

    private static DrawingImage BuildFallback()
    {
        var cubePen = new Pen(Solid("#A1A1AA"), 2.2)
        {
            LineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        return WrapSquare(32,
            RoundedBadge(32, 8, Linear(new Point(0, 0), new Point(1, 1), (0, "#2E3036"), (1, "#1D1E22"))),
            new GeometryDrawing
            {
                Brush = Brushes.Transparent,
                Pen = cubePen,
                Geometry = Geometry.Parse("M 16 7 L 24 11.5 L 24 20.5 L 16 25 L 8 20.5 L 8 11.5 Z M 8 11.5 L 16 16 L 24 11.5 M 16 16 L 16 25")
            });
    }

    /// <summary>
    /// Normalizes minified SVG path tokens (e.g. adjacent decimals ".33.33" or negative sign separators)
    /// into unambiguous whitespace-separated path syntax for Avalonia's StreamGeometry parser.
    /// </summary>
    private static string NormalizeSvgPathForAvalonia(string raw)
    {
        var sb = new StringBuilder(raw.Length + 32);
        var i = 0;
        var len = raw.Length;

        while (i < len)
        {
            var c = raw[i];
            if (char.IsWhiteSpace(c) || c == ',')
            {
                if (sb.Length > 0 && sb[^1] != ' ')
                    sb.Append(' ');
                i++;
                continue;
            }

            if (char.IsLetter(c))
            {
                if (sb.Length > 0 && sb[^1] != ' ')
                    sb.Append(' ');
                sb.Append(c);
                sb.Append(' ');
                i++;
                continue;
            }

            // Parse a single SVG numeric token (handling leading dot and stopping before second dot or new minus)
            if (c == '-' || c == '+' || c == '.' || char.IsDigit(c))
            {
                if (sb.Length > 0 && sb[^1] != ' ')
                    sb.Append(' ');

                var start = i;
                var hasDot = false;
                if (raw[i] == '-' || raw[i] == '+')
                    i++;
                if (i < len && raw[i] == '.')
                {
                    hasDot = true;
                    i++;
                }
                while (i < len && char.IsDigit(raw[i]))
                    i++;
                if (i < len && raw[i] == '.' && !hasDot)
                {
                    hasDot = true;
                    i++;
                    while (i < len && char.IsDigit(raw[i]))
                        i++;
                }
                // Scientific notation if present
                if (i < len && (raw[i] == 'e' || raw[i] == 'E'))
                {
                    i++;
                    if (i < len && (raw[i] == '+' || raw[i] == '-')) i++;
                    while (i < len && char.IsDigit(raw[i])) i++;
                }

                var token = raw.Substring(start, i - start);
                if (token.StartsWith('.'))
                    token = "0" + token;
                else if (token.StartsWith("-."))
                    token = "-0" + token[1..];
                sb.Append(token);
                continue;
            }

            i++;
        }

        return sb.ToString().Trim();
    }
}
