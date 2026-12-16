using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LivenCenter.Module.Boost.Models;
using Microsoft.Win32;

namespace LivenCenter.Module.Boost.Services;

public sealed class WindowsColorsState
{
    public bool SystemDark { get; set; } = true;
    public bool AppsDark { get; set; } = true;
    public bool TransparencyEnabled { get; set; } = true;
    public bool AutoAccentFromWallpaper { get; set; }
    public string AccentHex { get; set; } = "#0078D4";
    public bool AccentOnStartAndTaskbar { get; set; }
    public bool AccentOnTitleBarsAndBorders { get; set; }
}

public sealed class WindowsStartState
{
    public int Layout { get; set; } // 0=Default, 1=More pins, 2=More recommendations
    public bool ShowMostUsedApps { get; set; }
    public bool ShowRecentItems { get; set; }
    public bool ShowRecommendations { get; set; }
    public bool ShowAccountNotifications { get; set; }
    public bool ShowSearchHighlights { get; set; }
    public HashSet<Guid> VisibleFolders { get; set; } = new();
}

public sealed class TrayIconGroupInfo
{
    public required string AppKey { get; init; }
    public required string DisplayName { get; init; }
    public required string ExecutablePath { get; init; }
    public required List<string> RegistrySubKeys { get; init; }
    public bool IsPromoted { get; set; }
}

public sealed record StartFolderDefinition(Guid FolderGuid, string TitleRu, string TitleEn);

public sealed record WindowsAccentSwatch(string Hex, string NameRu, string NameEn);

/// <summary>
/// Live, zero-UAC HKCU service for genuine Windows 10/11 Personalization:
/// - Colors (System/App Dark & Light modes, Transparency, Accent Color + full 8-shade AccentPalette + live DWM broadcast)
/// - Start Menu (Layout, all native Windows Settings toggles, and all 9 VisiblePlaces folders next to Power button)
/// - Taskbar System Tray Icons (Windows 11 NotifyIconSettings\IsPromoted per-app and bulk show/hide all!)
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsPersonalizationService
{
    private const string PersonalizePath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string DwmPath = @"Software\Microsoft\Windows\DWM";
    private const string AccentPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    private const string DesktopPath = @"Control Panel\Desktop";
    private const string ExplorerAdvPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string StartPath = @"Software\Microsoft\Windows\CurrentVersion\Start";
    private const string SearchSettingsPath = @"Software\Microsoft\Windows\CurrentVersion\SearchSettings";
    private const string NotifyIconPath = @"Control Panel\NotifyIconSettings";

    public static IReadOnlyList<WindowsAccentSwatch> AccentSwatches { get; } =
    [
        new("#0078D4", "Синий Windows", "Windows Blue"),
        new("#0063B1", "Кобальт", "Cobalt"),
        new("#4F46E5", "Индиго", "Indigo"),
        new("#744DA9", "Фиолетовый", "Violet"),
        new("#B146C2", "Орхидея", "Orchid"),
        new("#E3008C", "Малиновый", "Rose"),
        new("#E81123", "Алый", "Crimson"),
        new("#F7630C", "Коралловый", "Coral"),
        new("#FFB900", "Янтарный", "Amber"),
        new("#00B294", "Бирюзовый", "Teal"),
        new("#10893E", "Изумрудный", "Emerald"),
        new("#515C6B", "Графит", "Slate")
    ];

    /// <summary>
    /// All 9 official Windows 11 Start Menu -> Folders GUIDs stored in Start\VisiblePlaces.
    /// </summary>
    public static IReadOnlyList<StartFolderDefinition> StartFolders { get; } =
    [
        new(new Guid("52730886-51AA-4243-9F7B-2776584659D4"), "Параметры", "Settings"),
        new(new Guid("148A24BC-D60C-4289-A080-6ED9BBA24882"), "Проводник", "File Explorer"),
        new(new Guid("2D34D5CE-FA5A-4543-82F2-22E6EAF7773C"), "Документы", "Documents"),
        new(new Guid("E367B32F-89DE-4355-BFCE-61F37B18A937"), "Загрузки", "Downloads"),
        new(new Guid("B00B0620-7F51-4C32-AA1E-34CC547F3115"), "Музыка", "Music"),
        new(new Guid("383F07A0-E80A-4C80-B05A-86DB845DBC4D"), "Изображения", "Pictures"),
        new(new Guid("42B3A5C5-7D86-42F4-80A4-93FACA7A88B5"), "Видео", "Videos"),
        new(new Guid("FE758144-080D-42AE-8BDA-34ED97B66394"), "Сеть", "Network"),
        new(new Guid("74BDB04A-F94A-4F68-8BD6-4398071DA8BC"), "Личная папка", "Personal Folder")
    ];

    // KnownFolder GUID prefix replacements used by Windows inside NotifyIconSettings\ExecutablePath
    private static readonly Dictionary<string, Func<string>> KnownFolderPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}"] = () => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        ["{6D809377-6AF0-444B-8957-A3773F02200E}"] = () => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        ["{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}"] = () => Environment.GetFolderPath(Environment.SpecialFolder.System),
        ["{F38BF404-1D43-42F2-9305-67DE0B28FC23}"] = () => Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        ["{905E63B6-C1BF-494E-B29C-65B732D3D21A}"] = () => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
    };

    // =========================================================================
    // 1. WINDOWS COLORS (Personalization -> Colors)
    // =========================================================================

    public static WindowsColorsState ReadColorsState()
    {
        var state = new WindowsColorsState();
        try
        {
            using (var pers = Registry.CurrentUser.OpenSubKey(PersonalizePath))
            {
                if (pers != null)
                {
                    state.SystemDark = ReadDWord(pers, "SystemUsesLightTheme", 0) == 0;
                    state.AppsDark = ReadDWord(pers, "AppsUseLightTheme", 0) == 0;
                    state.TransparencyEnabled = ReadDWord(pers, "EnableTransparency", 1) == 1;
                    state.AccentOnStartAndTaskbar = ReadDWord(pers, "ColorPrevalence", 0) == 1;
                }
            }

            using (var dwm = Registry.CurrentUser.OpenSubKey(DwmPath))
            {
                if (dwm != null)
                {
                    state.AccentOnTitleBarsAndBorders = ReadDWord(dwm, "ColorPrevalence", 0) == 1;
                    var abgr = unchecked((uint)ReadDWord(dwm, "AccentColor", unchecked((int)0xFFD47800)));
                    var r = (byte)(abgr & 0xFF);
                    var g = (byte)((abgr >> 8) & 0xFF);
                    var b = (byte)((abgr >> 16) & 0xFF);
                    state.AccentHex = $"#{r:X2}{g:X2}{b:X2}";
                }
            }

            using (var desk = Registry.CurrentUser.OpenSubKey(DesktopPath))
            {
                if (desk != null)
                {
                    var autoVal = desk.GetValue("AutoColorization")?.ToString();
                    state.AutoAccentFromWallpaper = autoVal == "1";
                }
            }
        }
        catch { }

        return state;
    }

    public static void ApplyThemeModes(bool systemDark, bool appsDark)
    {
        using var pers = Registry.CurrentUser.CreateSubKey(PersonalizePath, writable: true);
        if (pers == null) return;
        pers.SetValue("SystemUsesLightTheme", systemDark ? 0 : 1, RegistryValueKind.DWord);
        pers.SetValue("AppsUseLightTheme", appsDark ? 0 : 1, RegistryValueKind.DWord);
        // Windows 11 disables Start/Taskbar accent color when System mode is Light
        if (!systemDark)
            pers.SetValue("ColorPrevalence", 0, RegistryValueKind.DWord);
        BroadcastImmersiveColorSet();
    }

    public static void ApplyTransparency(bool enabled)
    {
        using var pers = Registry.CurrentUser.CreateSubKey(PersonalizePath, writable: true);
        pers?.SetValue("EnableTransparency", enabled ? 1 : 0, RegistryValueKind.DWord);
        BroadcastImmersiveColorSet();
    }

    public static void ApplyAutoColorization(bool auto)
    {
        using var desk = Registry.CurrentUser.CreateSubKey(DesktopPath, writable: true);
        desk?.SetValue("AutoColorization", auto ? "1" : "0", RegistryValueKind.String);
        BroadcastImmersiveColorSet();
    }

    public static void ApplyColorPrevalence(bool startAndTaskbar, bool titleBarsAndBorders)
    {
        using (var pers = Registry.CurrentUser.CreateSubKey(PersonalizePath, writable: true))
            pers?.SetValue("ColorPrevalence", startAndTaskbar ? 1 : 0, RegistryValueKind.DWord);

        using (var dwm = Registry.CurrentUser.CreateSubKey(DwmPath, writable: true))
            dwm?.SetValue("ColorPrevalence", titleBarsAndBorders ? 1 : 0, RegistryValueKind.DWord);

        BroadcastImmersiveColorSet();
    }

    public static void ApplyAccentColorHex(string hex)
    {
        if (!TryParseRgbHex(hex, out var r, out var g, out var b))
            return;

        // Disable automatic wallpaper colorization so manual pick sticks
        using (var desk = Registry.CurrentUser.CreateSubKey(DesktopPath, writable: true))
            desk?.SetValue("AutoColorization", "0", RegistryValueKind.String);

        var abgr = (uint)(0xFF000000u | ((uint)b << 16) | ((uint)g << 8) | r);
        var argbDwm = (uint)(0xC4000000u | ((uint)r << 16) | ((uint)g << 8) | b);

        // Compute 8-shade Windows 11 AccentPalette (Light3, Light2, Light1, Base, Dark1, Dark2, Dark3, Complementary)
        var (rL3, gL3, bL3) = AdjustLuminance(r, g, b, +0.42);
        var (rL2, gL2, bL2) = AdjustLuminance(r, g, b, +0.26);
        var (rL1, gL1, bL1) = AdjustLuminance(r, g, b, +0.13);
        var (rD1, gD1, bD1) = AdjustLuminance(r, g, b, -0.14);
        var (rD2, gD2, bD2) = AdjustLuminance(r, g, b, -0.28);
        var (rD3, gD3, bD3) = AdjustLuminance(r, g, b, -0.42);
        var (rD4, gD4, bD4) = AdjustLuminance(r, g, b, -0.52);

        var palette = new byte[32];
        WriteRgba(palette, 0, rL3, gL3, bL3, 0);
        WriteRgba(palette, 4, rL2, gL2, bL2, 0);
        WriteRgba(palette, 8, rL1, gL1, bL1, 0);
        WriteRgba(palette, 12, r, g, b, 0);
        WriteRgba(palette, 16, rD1, gD1, bD1, 0);
        WriteRgba(palette, 20, rD2, gD2, bD2, 0);
        WriteRgba(palette, 24, rD3, gD3, bD3, 0);
        WriteRgba(palette, 28, rD4, gD4, bD4, 0);

        var startColorMenu = (uint)(0xFF000000u | ((uint)bD1 << 16) | ((uint)gD1 << 8) | rD1);

        using (var dwm = Registry.CurrentUser.CreateSubKey(DwmPath, writable: true))
        {
            if (dwm != null)
            {
                dwm.SetValue("AccentColor", unchecked((int)abgr), RegistryValueKind.DWord);
                dwm.SetValue("ColorizationColor", unchecked((int)argbDwm), RegistryValueKind.DWord);
                dwm.SetValue("ColorizationAfterglow", unchecked((int)argbDwm), RegistryValueKind.DWord);
            }
        }

        using (var acc = Registry.CurrentUser.CreateSubKey(AccentPath, writable: true))
        {
            if (acc != null)
            {
                acc.SetValue("AccentPalette", palette, RegistryValueKind.Binary);
                acc.SetValue("AccentColorMenu", unchecked((int)abgr), RegistryValueKind.DWord);
                acc.SetValue("StartColorMenu", unchecked((int)startColorMenu), RegistryValueKind.DWord);
            }
        }

        BroadcastImmersiveColorSet(argbDwm);
    }

    // =========================================================================
    // 2. WINDOWS 11 START MENU (Personalization -> Start + Folders)
    // =========================================================================

    public static WindowsStartState ReadStartMenuState()
    {
        var state = new WindowsStartState();
        try
        {
            using (var adv = Registry.CurrentUser.OpenSubKey(ExplorerAdvPath))
            {
                if (adv != null)
                {
                    state.Layout = Math.Clamp(ReadDWord(adv, "Start_Layout", 0), 0, 2);
                    state.ShowMostUsedApps = ReadDWord(adv, "Start_TrackProgs", 1) == 1;
                    state.ShowRecentItems = ReadDWord(adv, "Start_TrackDocs", 1) == 1;
                    state.ShowRecommendations = ReadDWord(adv, "Start_IrisRecommendations", 1) == 1;
                    state.ShowAccountNotifications = ReadDWord(adv, "Start_AccountNotifications", 1) == 1;
                }
            }

            using (var start = Registry.CurrentUser.OpenSubKey(StartPath))
            {
                if (start != null)
                {
                    if (start.GetValue("VisiblePlaces") is byte[] bytes && bytes.Length >= 16)
                    {
                        for (var offset = 0; offset + 16 <= bytes.Length; offset += 16)
                        {
                            var slice = new byte[16];
                            Buffer.BlockCopy(bytes, offset, slice, 0, 16);
                            state.VisibleFolders.Add(new Guid(slice));
                        }
                    }
                }
            }

            using (var search = Registry.CurrentUser.OpenSubKey(SearchSettingsPath))
            {
                state.ShowSearchHighlights = search == null || ReadDWord(search, "IsDynamicSearchBoxEnabled", 1) == 1;
            }
        }
        catch { }

        return state;
    }

    public static void ApplyStartLayout(int layout)
    {
        var clamped = Math.Clamp(layout, 0, 2);
        using var adv = Registry.CurrentUser.CreateSubKey(ExplorerAdvPath, writable: true);
        adv?.SetValue("Start_Layout", clamped, RegistryValueKind.DWord);
    }

    public static void ApplyStartToggle(string key, bool enabled)
    {
        var val = enabled ? 1 : 0;
        switch (key)
        {
            case "most_used":
                using (var adv = Registry.CurrentUser.CreateSubKey(ExplorerAdvPath, writable: true))
                    adv?.SetValue("Start_TrackProgs", val, RegistryValueKind.DWord);
                using (var st = Registry.CurrentUser.CreateSubKey(StartPath, writable: true))
                    st?.SetValue("ShowFrequentList", val, RegistryValueKind.DWord);
                break;

            case "recent_items":
                using (var adv = Registry.CurrentUser.CreateSubKey(ExplorerAdvPath, writable: true))
                    adv?.SetValue("Start_TrackDocs", val, RegistryValueKind.DWord);
                using (var st = Registry.CurrentUser.CreateSubKey(StartPath, writable: true))
                    st?.SetValue("ShowRecentList", val, RegistryValueKind.DWord);
                break;

            case "recommendations":
                using (var adv = Registry.CurrentUser.CreateSubKey(ExplorerAdvPath, writable: true))
                    adv?.SetValue("Start_IrisRecommendations", val, RegistryValueKind.DWord);
                break;

            case "account_notifications":
                using (var adv = Registry.CurrentUser.CreateSubKey(ExplorerAdvPath, writable: true))
                    adv?.SetValue("Start_AccountNotifications", val, RegistryValueKind.DWord);
                break;

            case "search_highlights":
                using (var srch = Registry.CurrentUser.CreateSubKey(SearchSettingsPath, writable: true))
                    srch?.SetValue("IsDynamicSearchBoxEnabled", val, RegistryValueKind.DWord);
                break;
        }
    }

    public static void SetStartVisibleFolders(IEnumerable<Guid> enabledGuids)
    {
        // Preserve official Windows display order
        var ordered = StartFolders
            .Where(f => enabledGuids.Contains(f.FolderGuid))
            .Select(f => f.FolderGuid)
            .ToList();

        var bytes = new byte[ordered.Count * 16];
        for (var i = 0; i < ordered.Count; i++)
            Buffer.BlockCopy(ordered[i].ToByteArray(), 0, bytes, i * 16, 16);

        using var st = Registry.CurrentUser.CreateSubKey(StartPath, writable: true);
        st?.SetValue("VisiblePlaces", bytes, RegistryValueKind.Binary);
    }

    // =========================================================================
    // 3. WINDOWS 11 SYSTEM TRAY ICONS (Control Panel\NotifyIconSettings)
    // =========================================================================

    public static List<TrayIconGroupInfo> ReadTrayIconGroups()
    {
        var byApp = new Dictionary<string, TrayIconGroupInfo>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(NotifyIconPath);
            if (root == null) return new List<TrayIconGroupInfo>();

            foreach (var subName in root.GetSubKeyNames())
            {
                using var item = root.OpenSubKey(subName);
                if (item == null) continue;

                var rawExe = item.GetValue("ExecutablePath")?.ToString();
                if (string.IsNullOrWhiteSpace(rawExe)) continue;

                var resolvedExe = ResolveKnownFolderPath(rawExe);
                if (!File.Exists(resolvedExe))
                    continue; // skip stale/uninstalled version ghosts (e.g. old Figma/CapCut builds)

                var fileName = Path.GetFileNameWithoutExtension(resolvedExe);
                if (string.IsNullOrWhiteSpace(fileName)) continue;

                // Skip internal Windows system shell noise
                if (fileName.Equals("explorer", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Equals("MoNotificationUx", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                    continue;

                var tip = item.GetValue("InitialTooltip")?.ToString()?.Trim();
                var promoted = ReadDWord(item, "IsPromoted", 0) == 1;

                if (!byApp.TryGetValue(fileName, out var group))
                {
                    var pretty = !string.IsNullOrWhiteSpace(tip) && tip.Length <= 38
                        ? tip.Split('\n', '\r')[0].Trim()
                        : fileName;
                    group = new TrayIconGroupInfo
                    {
                        AppKey = fileName,
                        DisplayName = pretty,
                        ExecutablePath = resolvedExe,
                        RegistrySubKeys = new List<string> { subName },
                        IsPromoted = promoted
                    };
                    byApp[fileName] = group;
                }
                else
                {
                    group.RegistrySubKeys.Add(subName);
                    if (promoted)
                        group.IsPromoted = true;
                }
            }
        }
        catch { }

        return byApp.Values
            .OrderByDescending(x => x.IsPromoted)
            .ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static void SetTrayIconPromoted(IEnumerable<string> subKeyNames, bool promoted)
    {
        var val = promoted ? 1 : 0;
        foreach (var sub in subKeyNames)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey($@"{NotifyIconPath}\{sub}", writable: true);
                key?.SetValue("IsPromoted", val, RegistryValueKind.DWord);
            }
            catch { }
        }
    }

    public static bool ReadWin10ShowAllTrayIcons()
    {
        try
        {
            using var exp = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer");
            // EnableAutoTray: 0 = Always show all icons in notification area, 1 = Hide inactive icons
            return exp != null && ReadDWord(exp, "EnableAutoTray", 1) == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void SetWin10ShowAllTrayIcons(bool showAll)
    {
        try
        {
            using var exp = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer", writable: true);
            exp?.SetValue("EnableAutoTray", showAll ? 0 : 1, RegistryValueKind.DWord);
            BroadcastImmersiveColorSet();
        }
        catch { }
    }

    public static int SetAllTrayIconsPromoted(bool promoted)
    {
        var val = promoted ? 1 : 0;
        var count = 0;
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(NotifyIconPath, writable: true);
            if (root == null) return 0;

            foreach (var sub in root.GetSubKeyNames())
            {
                try
                {
                    using var key = root.OpenSubKey(sub, writable: true);
                    if (key == null) continue;
                    var rawExe = key.GetValue("ExecutablePath")?.ToString();
                    if (string.IsNullOrWhiteSpace(rawExe)) continue;
                    var resolved = ResolveKnownFolderPath(rawExe);
                    if (!File.Exists(resolved)) continue;
                    key.SetValue("IsPromoted", val, RegistryValueKind.DWord);
                    count++;
                }
                catch { }
            }
        }
        catch { }

        return count;
    }

    // =========================================================================
    // Helpers & Win32 Broadcast
    // =========================================================================

    private static string ResolveKnownFolderPath(string rawPath)
    {
        foreach (var kv in KnownFolderPrefixes)
        {
            if (rawPath.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase))
            {
                var baseDir = kv.Value();
                if (!string.IsNullOrWhiteSpace(baseDir))
                    return baseDir + rawPath[kv.Key.Length..];
            }
        }
        return rawPath;
    }

    private static int ReadDWord(RegistryKey key, string name, int fallback)
    {
        var v = key.GetValue(name);
        if (v is int i) return i;
        if (v is long l) return unchecked((int)l);
        return fallback;
    }

    private static bool TryParseRgbHex(string hex, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length != 6) return false;
        return byte.TryParse(clean[0..2], System.Globalization.NumberStyles.HexNumber, null, out r) &&
               byte.TryParse(clean[2..4], System.Globalization.NumberStyles.HexNumber, null, out g) &&
               byte.TryParse(clean[4..6], System.Globalization.NumberStyles.HexNumber, null, out b);
    }

    private static (byte R, byte G, byte B) AdjustLuminance(byte r, byte g, byte b, double delta)
    {
        byte Shift(byte c)
        {
            var v = delta >= 0
                ? c + (255 - c) * delta
                : c * (1.0 + delta);
            return (byte)Math.Clamp((int)Math.Round(v), 0, 255);
        }
        return (Shift(r), Shift(g), Shift(b));
    }

    private static void WriteRgba(byte[] buf, int offset, byte r, byte g, byte b, byte a)
    {
        buf[offset] = r;
        buf[offset + 1] = g;
        buf[offset + 2] = b;
        buf[offset + 3] = a;
    }

    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;
    private const uint SMTO_ABORTIFHUNG = 0x0002;
    private static readonly IntPtr HWND_BROADCAST = new(0xFFFF);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SendMessageTimeoutW(
        IntPtr hWnd, uint msg, UIntPtr wParam, string? lParam,
        uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeoutW(
        IntPtr hWnd, uint msg, UIntPtr wParam, IntPtr lParam,
        uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

    private static void BroadcastImmersiveColorSet(uint? dwmArgb = null)
    {
        try
        {
            SendMessageTimeoutW(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "ImmersiveColorSet", SMTO_ABORTIFHUNG, 300, out _);
            if (dwmArgb.HasValue)
                SendMessageTimeoutW(HWND_BROADCAST, WM_DWMCOLORIZATIONCOLORCHANGED, (UIntPtr)dwmArgb.Value, (IntPtr)1, SMTO_ABORTIFHUNG, 300, out _);
        }
        catch { }
    }
}
