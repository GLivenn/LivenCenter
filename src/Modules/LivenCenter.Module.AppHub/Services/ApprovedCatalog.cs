using LivenCenter.Module.AppHub.Models;

namespace LivenCenter.Module.AppHub.Services;

/// <summary>
/// Curated, verified catalog of approved Windows applications for AppHub.
/// Installer URLs and SHA-256 hashes are resolved live from Microsoft's official winget repository
/// or official GitHub Releases (with mandatory SHA-256 verification before execution).
/// </summary>
public static class ApprovedCatalog
{
    public static ApprovedAppEntry ZenBrowser { get; } = new(
        Id: "zen-browser",
        Name: "Zen Browser",
        Category: AppCategory.Browsers,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "Zen-Team.Zen-Browser",
        PreferredFolderName: "Zen Browser",
        SilentArgs: "/S /PreventRebootRequired=true",
        CustomPathArgTemplate: "/InstallDirectoryPath=\"{PATH}\"");

    public static ApprovedAppEntry Firefox { get; } = new(
        Id: "firefox",
        Name: "Mozilla Firefox",
        Category: AppCategory.Browsers,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "Mozilla.Firefox",
        PreferredFolderName: "Mozilla Firefox",
        SilentArgs: "/S /PreventRebootRequired=true",
        CustomPathArgTemplate: "/InstallDirectoryPath=\"{PATH}\"");

    public static ApprovedAppEntry Chrome { get; } = new(
        Id: "chrome",
        Name: "Google Chrome",
        Category: AppCategory.Browsers,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: false,
        WingetId: "Google.Chrome",
        PathNoteRu: "Путь фиксирован установщиком",
        PathNoteEn: "Installer enforces default path",
        PreferredFolderName: "Google Chrome");

    public static ApprovedAppEntry Opera { get; } = new(
        Id: "opera",
        Name: "Opera",
        Category: AppCategory.Browsers,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "Opera.Opera",
        PreferredFolderName: "Opera",
        SilentArgs: "--silent --launchopera=0",
        CustomPathArgTemplate: "--installfolder=\"{PATH}\"");

    public static ApprovedAppEntry Telegram { get; } = new(
        Id: "telegram",
        Name: "Telegram",
        Category: AppCategory.SocialGaming,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "Telegram.TelegramDesktop",
        PreferredFolderName: "Telegram Desktop",
        SilentArgs: "/VERYSILENT /NORESTART /SP-",
        CustomPathArgTemplate: "/DIR=\"{PATH}\"");

    public static ApprovedAppEntry Discord { get; } = new(
        Id: "discord",
        Name: "Discord",
        Category: AppCategory.SocialGaming,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: false,
        WingetId: "Discord.Discord",
        PathNoteRu: "Путь фиксирован установщиком",
        PathNoteEn: "Installer enforces default path",
        PreferredFolderName: "Discord",
        SilentArgs: "-s");

    public static ApprovedAppEntry Steam { get; } = new(
        Id: "steam",
        Name: "Steam",
        Category: AppCategory.SocialGaming,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "Valve.Steam",
        PreferredFolderName: "Steam",
        SilentArgs: "/S",
        CustomPathArgTemplate: "/D={PATH}"); // NSIS /D= must be unquoted and last!

    public static ApprovedAppEntry EpicGames { get; } = new(
        Id: "epic-games",
        Name: "Epic Games",
        Category: AppCategory.SocialGaming,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: false,
        WingetId: "EpicGames.EpicGamesLauncher",
        PathNoteRu: "Путь фиксирован установщиком",
        PathNoteEn: "Installer enforces default path",
        PreferredFolderName: "Epic Games");

    public static ApprovedAppEntry RiotGames { get; } = new(
        Id: "riot-games",
        Name: "Riot Games",
        Category: AppCategory.SocialGaming,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: false,
        WingetId: "RiotGames.Valorant.EU",
        PathNoteRu: "Установщик Riot Client (путь выбирается внутри)",
        PathNoteEn: "Riot Client installer (path chosen inside)",
        PreferredFolderName: "Riot Games",
        SilentArgs: "");

    public static ApprovedAppEntry Spotify { get; } = new(
        Id: "spotify",
        Name: "Spotify",
        Category: AppCategory.Music,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: false,
        WingetId: "Spotify.Spotify",
        PathNoteRu: "Путь фиксирован установщиком",
        PathNoteEn: "Installer enforces default path",
        PreferredFolderName: "Spotify",
        SilentArgs: "/silent");

    public static ApprovedAppEntry YandexMusic { get; } = new(
        Id: "yandex-music",
        Name: "Яндекс Музыка",
        Category: AppCategory.Music,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: false,
        WingetId: "Yandex.Music",
        PathNoteRu: "Путь фиксирован установщиком",
        PathNoteEn: "Installer enforces default path",
        PreferredFolderName: "Yandex Music",
        SilentArgs: "/S");

    public static ApprovedAppEntry SoundCloud { get; } = new(
        Id: "soundcloud",
        Name: "SoundCloud",
        Category: AppCategory.Music,
        Source: AppInstallSource.OfficialWebPage,
        SupportsCustomPath: false,
        OfficialWebUrl: "https://soundcloud.com",
        PathNoteRu: "Оф. веб-приложение (установка PWA из браузера)",
        PathNoteEn: "Official web app (install PWA from browser)",
        PreferredFolderName: "SoundCloud");

    public static ApprovedAppEntry ObsStudio { get; } = new(
        Id: "obs-studio",
        Name: "OBS Studio",
        Category: AppCategory.Creative,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "OBSProject.OBSStudio",
        PreferredFolderName: "OBS Studio",
        SilentArgs: "/S",
        CustomPathArgTemplate: "/D={PATH}");

    public static ApprovedAppEntry Happ { get; } = new(
        Id: "happ",
        Name: "Happ",
        Category: AppCategory.VpnProxy,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "Happ.Happ",
        PreferredFolderName: "Happ",
        SilentArgs: "/VERYSILENT /NORESTART /SP-",
        CustomPathArgTemplate: "/DIR=\"{PATH}\"");

    public static ApprovedAppEntry Incy { get; } = new(
        Id: "incy",
        Name: "INCY",
        Category: AppCategory.VpnProxy,
        Source: AppInstallSource.GitHubRelease,
        SupportsCustomPath: true,
        GitHubRepo: "INCY-DEV/incy-platforms",
        GitHubSetupAsset: "incy-windows-setup.exe",
        GitHubPortableAsset: "incy-windows-portable.zip",
        PreferredFolderName: "INCY",
        SilentArgs: "/S");

    public static ApprovedAppEntry Figma { get; } = new(
        Id: "figma",
        Name: "Figma",
        Category: AppCategory.Creative,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: false,
        WingetId: "Figma.Figma",
        PathNoteRu: "Путь фиксирован установщиком",
        PathNoteEn: "Installer enforces default path",
        PreferredFolderName: "Figma",
        SilentArgs: "--silent");

    public static ApprovedAppEntry CapCut { get; } = new(
        Id: "capcut",
        Name: "CapCut",
        Category: AppCategory.Creative,
        Source: AppInstallSource.Winget,
        SupportsCustomPath: true,
        WingetId: "ByteDance.CapCut",
        PreferredFolderName: "CapCut",
        SilentArgs: "/silent_install=1",
        CustomPathArgTemplate: "/install_path=\"{PATH}\"");

    public static ApprovedAppEntry DaVinciResolve { get; } = new(
        Id: "davinci-resolve",
        Name: "DaVinci Resolve",
        Category: AppCategory.Creative,
        Source: AppInstallSource.OfficialWebPage,
        SupportsCustomPath: false,
        OfficialWebUrl: "https://www.blackmagicdesign.com/products/davinciresolve",
        PathNoteRu: "Оф. сайт (требует форму Blackmagic)",
        PathNoteEn: "Official site (requires Blackmagic form)",
        PreferredFolderName: "DaVinci Resolve");

    public static IReadOnlyList<ApprovedAppEntry> All { get; } = new List<ApprovedAppEntry>
    {
        ZenBrowser, Firefox, Chrome, Opera,
        Happ, Incy,
        Steam, EpicGames, RiotGames,
        Spotify, YandexMusic, SoundCloud,
        Telegram, Discord,
        ObsStudio, Figma, CapCut, DaVinciResolve
    };

    public static IReadOnlyList<AppCatalogRowDefinition> Rows { get; } = new List<AppCatalogRowDefinition>
    {
        new(
            RowId: "group-browsers",
            Category: AppCategory.Browsers,
            Variants: new[] { ZenBrowser, Firefox, Chrome, Opera },
            GroupLabelRu: "Браузер",
            GroupLabelEn: "Browser"),
        new(
            RowId: "group-vpn",
            Category: AppCategory.VpnProxy,
            Variants: new[] { Happ, Incy },
            GroupLabelRu: "VPN",
            GroupLabelEn: "VPN"),
        new(
            RowId: "group-launchers",
            Category: AppCategory.SocialGaming,
            Variants: new[] { Steam, EpicGames, RiotGames },
            GroupLabelRu: "Игры",
            GroupLabelEn: "Games"),
        new(
            RowId: "group-music",
            Category: AppCategory.Music,
            Variants: new[] { Spotify, YandexMusic, SoundCloud },
            GroupLabelRu: "Музыка",
            GroupLabelEn: "Music"),
        new("app-telegram", AppCategory.SocialGaming, new[] { Telegram }),
        new("app-discord", AppCategory.SocialGaming, new[] { Discord }),
        new("app-obs-studio", AppCategory.Creative, new[] { ObsStudio }),
        new("app-figma", AppCategory.Creative, new[] { Figma }),
        new("app-capcut", AppCategory.Creative, new[] { CapCut }),
        new("app-davinci-resolve", AppCategory.Creative, new[] { DaVinciResolve })
    };
}
