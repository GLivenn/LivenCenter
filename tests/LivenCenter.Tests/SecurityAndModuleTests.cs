using System.IO.Compression;
using System.Text;
using LivenCenter.Core.Localization;
using LivenCenter.Core.Logging;
using LivenCenter.Core.Modules;
using LivenCenter.Core.Navigation;
using LivenCenter.Core.Paths;
using LivenCenter.Core.Security;
using LivenCenter.Core.Settings;
using LivenCenter.Module.AppHub.Models;
using LivenCenter.Module.AppHub.Services;
using LivenCenter.Module.AppHub.ViewModels;
using LivenCenter.Module.Boost.Models;
using LivenCenter.Module.Boost.Services;
using LivenCenter.Module.Boost.ViewModels;
using LivenCenter.Module.MediaConverter.Models;
using LivenCenter.Module.MediaConverter.Services;
using LivenCenter.Module.MediaConverter.ViewModels;
using LivenCenter.Module.SMDownloader.Services;
using LivenCenter.SDK;
using Xunit;

namespace LivenCenter.Tests;

public sealed class SecurityAndModuleTests
{
    [Fact]
    public void Ed25519_SignVerify_AndRejectsSingleByteTamper()
    {
        var (pub, priv) = IntegrityVerifier.GenerateEd25519KeyPair();
        var payload = Encoding.UTF8.GetBytes("{\"schemaVersion\":1,\"modules\":[{\"id\":\"SMDownloader\"}]}");

        var signature = IntegrityVerifier.SignEd25519(payload, priv);
        Assert.True(IntegrityVerifier.VerifyEd25519(payload, signature, pub));

        // Flip 1 byte — must immediately fail
        var tampered = (byte[])payload.Clone();
        tampered[10] ^= 0x01;
        Assert.False(IntegrityVerifier.VerifyEd25519(tampered, signature, pub));

        // Wrong public key — must fail
        var (otherPub, _) = IntegrityVerifier.GenerateEd25519KeyPair();
        Assert.False(IntegrityVerifier.VerifyEd25519(payload, signature, otherPub));
    }

    [Fact]
    public async Task Sha256_VerifiesValidFile_AndRejectsMismatch()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(tmp, "LivenCenter-integrity-payload");
            var actual = await IntegrityVerifier.ComputeSha256HexAsync(tmp);
            Assert.Equal(64, actual.Length);
            Assert.True(await IntegrityVerifier.VerifyFileSha256Async(tmp, actual));
            Assert.False(await IntegrityVerifier.VerifyFileSha256Async(tmp, new string('0', 64)));
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    [Fact]
    public void SecretProtector_RoundTripsPassword_AndRedactsLogs()
    {
        var secret = "s3cr3t!Pass@2026";
        var protectedVal = SecretProtector.Protect(secret);

        if (OperatingSystem.IsWindows())
        {
            Assert.StartsWith("dpapi:", protectedVal);
            Assert.DoesNotContain(secret, protectedVal);
        }

        Assert.Equal(secret, SecretProtector.Unprotect(protectedVal));

        var logLine = "Using proxy socks5://alice:supersecret@127.0.0.1:10808 for request";
        var safe = SecretProtector.RedactSecrets(logLine);
        Assert.DoesNotContain("supersecret", safe);
        Assert.Contains("socks5://***:***@127.0.0.1:10808", safe);
    }

    [Fact]
    public void ProxySettings_FormatsUrisSafely()
    {
        var socks = new ProxySettings
        {
            Protocol = ProxyProtocol.Socks5,
            Host = "127.0.0.1",
            Port = 10808,
            Username = "user@name",
            Password = "p:w"
        };

        Assert.True(socks.IsEnabled);
        Assert.Equal("socks5://user%40name:p%3Aw@127.0.0.1:10808", socks.ToProxyUri(true));
        Assert.Equal("socks5://127.0.0.1:10808", socks.ToProxyUri(false));
        Assert.DoesNotContain("p:w", socks.ToSafeDisplayString());

        var off = new ProxySettings { Protocol = ProxyProtocol.Off, Host = "127.0.0.1", Port = 8080 };
        Assert.False(off.IsEnabled);
        Assert.Null(off.ToProxyUri());
    }

    [Fact]
    public void UrlSafety_BlocksUntrustedHosts_AndFlagInjection_AndZipSlip()
    {
        Assert.True(UrlSafety.IsTrustedGitHubDownloadUrl("https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe"));
        Assert.True(UrlSafety.IsTrustedGitHubDownloadUrl("https://raw.githubusercontent.com/user/repo/main/registry.json"));
        Assert.False(UrlSafety.IsTrustedGitHubDownloadUrl("http://github.com/user/repo/file.zip"));
        Assert.False(UrlSafety.IsTrustedGitHubDownloadUrl("https://evil-github.com/file.zip"));

        Assert.False(UrlSafety.TryNormalizeMediaUrl("--exec=calc.exe", out _));
        Assert.False(UrlSafety.TryNormalizeMediaUrl("file:///C:/Windows/win.ini", out _));
        Assert.True(UrlSafety.TryNormalizeMediaUrl("https://www.youtube.com/watch?v=dQw4w9WgXcQ", out _));

        // Zip-Slip defense test
        var dir = Path.Combine(Path.GetTempPath(), "liven_zipslip_" + Guid.NewGuid().ToString("N"));
        var zipPath = dir + ".zip";
        try
        {
            Directory.CreateDirectory(dir);
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var badEntry = archive.CreateEntry("../../evil.txt");
                using var w = new StreamWriter(badEntry.Open());
                w.Write("owned");
            }
            Assert.Throws<InvalidDataException>(() => UrlSafety.SafeExtractZip(zipPath, dir));
        }
        finally
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void SMDownloader_BatchExtractor_ProgressParser_AndChecksumParser()
    {
        var rawPack = """
            https://www.youtube.com/watch?v=abc123
            not-a-link
            --exec=bad
            https://www.tiktok.com/@creator/video/7419283712049
            https://www.youtube.com/watch?v=abc123
            https://www.twitch.tv/videos/123456
            """;

        var urls = DownloadEngine.ExtractBatchUrls(rawPack);
        Assert.Equal(3, urls.Count);
        Assert.Equal("YouTube", DownloadEngine.DetectPlatform(urls[0]));
        Assert.Equal("TikTok", DownloadEngine.DetectPlatform(urls[1]));
        Assert.Equal("Twitch", DownloadEngine.DetectPlatform(urls[2]));

        Assert.True(DownloadEngine.TryParseProgressLine("LIVEN_PROG| 64.5%| 12.4MiB/s", out var prog));
        Assert.Equal(64.5, prog.Percent, 1);
        Assert.Equal("12.4MiB/s", prog.SpeedText);

        Assert.True(DownloadEngine.TryParseProgressLine("LIVEN_FILE|C:\\Downloads\\video.mp4", out var done));
        Assert.Equal("C:\\Downloads\\video.mp4", done.DestinationPath);

        Assert.Contains("watermark", DownloadEngine.BuildVideoFormatSelector("1080p", "TikTok"));
        Assert.Contains("height<=1080", DownloadEngine.BuildVideoFormatSelector("1080p", "YouTube"));

        var sums = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855  yt-dlp.exe\n";
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            EngineManager.ParseChecksumLine(sums, "yt-dlp.exe"));
    }

    [Fact]
    public void ModuleManager_DynamicallyLoadsAndDisablesSMDownloaderDll()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "liven_modtest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(sandbox);
            var modDir = Path.Combine(paths.ModulesDirectory, "SMDownloader");
            Directory.CreateDirectory(modDir);

            // Copy built module DLLs and manifests into isolated Modules/<Id>/ directories
            var testBin = AppContext.BaseDirectory;
            File.Copy(Path.Combine(testBin, "LivenCenter.Module.SMDownloader.dll"), Path.Combine(modDir, "LivenCenter.Module.SMDownloader.dll"));
            File.WriteAllText(Path.Combine(modDir, "module.json"), """
            {
              "id": "SMDownloader",
              "name": "SMDownloader",
              "version": "1.0.0",
              "entryAssembly": "LivenCenter.Module.SMDownloader.dll",
              "entryType": "LivenCenter.Module.SMDownloader.SMDownloaderModule"
            }
            """);

            var appHubDir = Path.Combine(paths.ModulesDirectory, "AppHub");
            Directory.CreateDirectory(appHubDir);
            File.Copy(Path.Combine(testBin, "LivenCenter.Module.AppHub.dll"), Path.Combine(appHubDir, "LivenCenter.Module.AppHub.dll"));
            File.WriteAllText(Path.Combine(appHubDir, "module.json"), """
            {
              "id": "AppHub",
              "name": "AppHub",
              "version": "1.0.0",
              "entryAssembly": "LivenCenter.Module.AppHub.dll",
              "entryType": "LivenCenter.Module.AppHub.AppHubModule"
            }
            """);

            var convDir = Path.Combine(paths.ModulesDirectory, "MediaConverter");
            Directory.CreateDirectory(convDir);
            File.Copy(Path.Combine(testBin, "LivenCenter.Module.MediaConverter.dll"), Path.Combine(convDir, "LivenCenter.Module.MediaConverter.dll"));
            File.WriteAllText(Path.Combine(convDir, "module.json"), """
            {
              "id": "MediaConverter",
              "name": "MediaConverter",
              "version": "1.0.0",
              "entryAssembly": "LivenCenter.Module.MediaConverter.dll",
              "entryType": "LivenCenter.Module.MediaConverter.MediaConverterModule"
            }
            """);

            var settings = new SettingsStore(paths);
            var loc = new LocalizationService("ru");
            var logger = new AppLogger(paths);

            using var manager = new ModuleManager(paths, settings, loc, logger, "1.0.0");
            manager.DiscoverLocalModules();

            var conv = manager.GetModule("MediaConverter");
            Assert.NotNull(conv);
            Assert.True(conv!.IsInstalled && conv.IsEnabled);
            Assert.NotNull(conv.Instance);
            Assert.True(conv.Instance!.HasSettings);

            var appHub = manager.GetModule("AppHub");
            Assert.NotNull(appHub);
            Assert.True(appHub!.IsInstalled && appHub.IsEnabled);
            Assert.NotNull(appHub.Instance);
            Assert.True(appHub.Instance!.HasSettings);

            var mod = manager.GetModule("SMDownloader");
            Assert.NotNull(mod);
            Assert.True(mod!.IsInstalled);
            Assert.True(mod.IsEnabled);
            Assert.NotNull(mod.Instance);
            Assert.Equal("SMDownloader", mod.Instance!.Id);

            // Disable -> must cleanly unload instance
            Assert.True(manager.SetModuleEnabled("SMDownloader", false));
            Assert.False(mod.IsEnabled);
            Assert.Null(mod.Instance);

            // Re-enable -> dynamically reloads
            Assert.True(manager.SetModuleEnabled("SMDownloader", true));
            Assert.True(mod.IsEnabled);
            Assert.NotNull(mod.Instance);
            Assert.True(mod.Instance!.HasSettings);
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void TikWmClient_ParsesHdResponse_AndRejectsApiErrors()
    {
        var okJson = """
        {
          "code": 0,
          "msg": "success",
          "data": {
            "id": "7718042953196784914",
            "title": "",
            "duration": 14,
            "cover": "https://cdn.example.com/cover.jpg",
            "hdplay": "https://cdn.example.com/hd.mp4",
            "play": "https://cdn.example.com/sd.mp4",
            "music": "https://cdn.example.com/audio.mp3",
            "author": { "unique_id": "you.cuteees" }
          }
        }
        """;

        var parsed = TikWmClient.ParseApiResponse(okJson, "https://vt.tiktok.com/ZSGrbKyk8/");
        Assert.Equal("7718042953196784914", parsed.VideoId);
        Assert.Equal("@you.cuteees · TikTok", parsed.Title);
        Assert.Equal("https://cdn.example.com/hd.mp4", parsed.HdPlayUrl);
        Assert.Equal("https://cdn.example.com/cover.jpg", parsed.CoverUrl);
        Assert.Equal(14, parsed.DurationSeconds);

        Assert.Throws<InvalidOperationException>(() =>
            TikWmClient.ParseApiResponse("{\"code\":-1,\"msg\":\"Url parsing failed\"}", "https://vt.tiktok.com/bad"));
    }

    [Fact]
    public async Task PlatformScheduler_RunsDifferentPlatformsInParallel_WithoutCrossBlocking()
    {
        using var scheduler = new PlatformDownloadScheduler();
        var active = 0;
        var maxObserved = 0;
        var gate = new object();

        var platforms = new[] { "YouTube", "Twitch", "TikTok" };
        var tasks = platforms.Select(p => scheduler.RunAsync(p, async ct =>
        {
            lock (gate) { active++; maxObserved = Math.Max(maxObserved, active); }
            await Task.Delay(180, ct);
            lock (gate) { active--; }
            return p;
        })).ToArray();

        var results = await Task.WhenAll(tasks);
        Assert.Equal(3, results.Length);
        Assert.Equal(3, maxObserved);
    }

    [Fact]
    public void AppHub_Catalog_PresetRoundTrip_AndGitHubDigestParsing()
    {
        // Zen Browser must be first in Browsers category and SingleElevationMode must default OFF
        var browsers = ApprovedCatalog.All.Where(a => a.Category == AppCategory.Browsers).ToList();
        Assert.True(browsers.Count >= 3);
        Assert.Equal("Zen Browser", browsers[0].Name);
        Assert.False(new AppHubConfig().SingleElevationMode);

        // Preset export / import round-trip
        var tmpPreset = Path.Combine(Path.GetTempPath(), $"liven_preset_{Guid.NewGuid():N}.json");
        try
        {
            var preset = new AppPresetFile
            {
                Name = "Clean Win11",
                Apps =
                {
                    new PresetAppEntry { AppId = "zen-browser", CustomPath = @"D:\Apps\Zen" },
                    new PresetAppEntry { AppId = "steam", CustomPath = @"D:\Games\Steam" }
                }
            };
            AppHubConfigStore.ExportPreset(tmpPreset, preset);
            var loaded = AppHubConfigStore.ImportPreset(tmpPreset);
            Assert.Equal("Clean Win11", loaded.Name);
            Assert.Equal(2, loaded.Apps.Count);
            Assert.Equal(@"D:\Apps\Zen", loaded.Apps[0].CustomPath);
        }
        finally
        {
            if (File.Exists(tmpPreset)) File.Delete(tmpPreset);
        }

        // GitHub release asset + native SHA-256 digest parsing
        var sampleRelease = """
        {
          "assets": [
            {
              "name": "incy-windows-setup.exe",
              "browser_download_url": "https://github.com/INCY-DEV/incy-platforms/releases/download/latest/incy-windows-setup.exe",
              "digest": "sha256:4114aee2d76071391956bb7fddec53f71fd5f97815c2cdc22df008926f3c9c5b"
            },
            {
              "name": "SHA256SUMS",
              "browser_download_url": "https://github.com/INCY-DEV/incy-platforms/releases/download/latest/SHA256SUMS"
            }
          ]
        }
        """;
        var (url, sha, sumsUrl) = AppInstallerEngine.ParseGitHubReleaseAsset(sampleRelease, "incy-windows-setup.exe");
        Assert.Contains("incy-windows-setup.exe", url);
        Assert.Equal("4114aee2d76071391956bb7fddec53f71fd5f97815c2cdc22df008926f3c9c5b", sha);
        Assert.Contains("SHA256SUMS", sumsUrl);
    }

    [Fact]
    public void AppHub_GroupedSelectors_Search_FilterDropdown_AndPresetsWorkflow()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "liven_apphub_vm_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(sandbox);
            var host = new FakeHostContext(sandbox);
            using var vm = new AppHubViewModel(host, probeInstalledOnStart: false);

            // Inner sidebar must be expanded by default, Install tab active, category filter default = All ("Все")
            Assert.True(vm.IsInnerSidebarExpanded);
            Assert.True(vm.IsInstallTabActive);
            Assert.Equal("all", vm.SelectedCategoryOption.Key);

            // Browsers, VPN, Gaming Launchers, and Music are unified into single dropdown rows (10 visible rows total)
            Assert.Equal(10, vm.VisibleApps.Count);

            var browserRow = vm.VisibleApps.First(r => r.RowId == "group-browsers");
            Assert.True(browserRow.HasVariants);
            Assert.Equal(4, browserRow.Variants.Count);
            Assert.Equal("zen-browser", browserRow.Id);
            Assert.True(browserRow.SupportsCustomPath);

            // Switching to Google Chrome updates active entry & disables custom path support
            Assert.True(browserRow.TrySelectVariantById("chrome"));
            Assert.Equal("Google Chrome", browserRow.Name);
            Assert.False(browserRow.SupportsCustomPath);

            // VPN row defaults to Happ and switches cleanly to INCY (GitHub SHA-256)
            var vpnRow = vm.VisibleApps.First(r => r.RowId == "group-vpn");
            Assert.True(vpnRow.HasVariants);
            Assert.Equal("happ", vpnRow.Id);
            Assert.Equal("winget", vpnRow.SourceBadgeText);
            Assert.True(vpnRow.TrySelectVariantById("incy"));
            Assert.Equal("INCY", vpnRow.Name);
            Assert.Equal("GitHub SHA-256", vpnRow.SourceBadgeText);

            // Search for "firefox" matches the Browser row and automatically previews Firefox
            vm.SearchQuery = "firefox";
            Assert.Single(vm.VisibleApps);
            Assert.Equal("group-browsers", vm.VisibleApps[0].RowId);
            Assert.Equal("firefox", vm.VisibleApps[0].Id);
            vm.SearchQuery = string.Empty;

            // Category dropdown filter
            vm.SelectedCategoryOption = vm.CategoryOptions.First(o => o.Key == "vpn");
            Assert.Single(vm.VisibleApps);
            Assert.Equal("group-vpn", vm.VisibleApps[0].RowId);
            vm.SelectedCategoryOption = vm.CategoryOptions.First(o => o.Key == "all");
            Assert.Equal(10, vm.VisibleApps.Count);

            // Applying preset updates ONLY the independent Presets tab rows (Install tab stays untouched!)
            browserRow.IsSelected = false;
            vm.ApplyImportedPreset(new AppPresetFile
            {
                Name = "Work Setup",
                Apps =
                {
                    new PresetAppEntry { AppId = "firefox", CustomPath = @"D:\Apps\Firefox" },
                    new PresetAppEntry { AppId = "incy", CustomPath = @"D:\Apps\INCY" },
                    new PresetAppEntry { AppId = "telegram" }
                }
            });
            Assert.Equal(0, vm.SelectedCount); // Install tab untouched!
            Assert.Equal(3, vm.PresetSelectedCount);
            var presetBrowser = vm.AllPresetRows.First(r => r.RowId == "group-browsers");
            var presetVpn = vm.AllPresetRows.First(r => r.RowId == "group-vpn");
            Assert.Equal("firefox", presetBrowser.Id);
            Assert.Equal(@"D:\Apps\Firefox", presetBrowser.CustomInstallPath);
            Assert.Equal("incy", presetVpn.Id);

            // Saving preset locally in the Presets tab persists to disk
            vm.SaveCurrentAsLocalPreset();
            Assert.Single(vm.SavedPresets);
            Assert.Equal("Work Setup", vm.SavedPresets[0].Name);
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void AppHub_SafeSubfolderResolution_WingetManifestParsing_AndInstallerArgs()
    {
        // Shared container folders (like C:\Software or D:\) must auto-append app's dedicated subfolder
        Assert.Equal(@"C:\Software\Zen Browser", AppInstallerEngine.ResolveSafeInstallDirectory(ApprovedCatalog.ZenBrowser, @"C:\Software"));
        Assert.Equal(@"D:\Steam", AppInstallerEngine.ResolveSafeInstallDirectory(ApprovedCatalog.Steam, @"D:\"));
        Assert.Equal(@"C:\Software\Telegram Desktop", AppInstallerEngine.ResolveSafeInstallDirectory(ApprovedCatalog.Telegram, @"C:\Software"));

        // Already app-dedicated path must NOT double-nest!
        Assert.Equal(@"C:\Software\Zen Browser", AppInstallerEngine.ResolveSafeInstallDirectory(ApprovedCatalog.ZenBrowser, @"C:\Software\Zen Browser"));
        Assert.Equal(@"D:\MyApps\Firefox", AppInstallerEngine.ResolveSafeInstallDirectory(ApprovedCatalog.Firefox, @"D:\MyApps\Firefox"));

        // Existing non-empty custom directory must append app subfolder so loose files never mix
        var mixedDir = Path.Combine(Path.GetTempPath(), "liven_mixed_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(mixedDir);
            File.WriteAllText(Path.Combine(mixedDir, "existing.txt"), "data");
            Assert.Equal(Path.Combine(mixedDir, "Zen Browser"),
                AppInstallerEngine.ResolveSafeInstallDirectory(ApprovedCatalog.ZenBrowser, mixedDir));
        }
        finally
        {
            try { if (Directory.Exists(mixedDir)) Directory.Delete(mixedDir, true); } catch { }
        }

        // winget show parser
        const string sampleShow = """
            Found Zen Browser [Zen-Team.Zen-Browser]
            Version: 1.25.1b
            Installer:
              Installer Type: nullsoft
              Installer Url: https://github.com/zen-browser/desktop/releases/download/1.25.1b/zen.installer.exe
              Installer SHA256: ac226b7cf93a8bd4fe428b478a30ef3bdf0885c441fe70f46a3641d3e490476a
            """;
        var manifest = AppInstallerEngine.ParseWingetShowOutput(sampleShow);
        Assert.NotNull(manifest);
        Assert.Equal("1.25.1b", manifest!.Version);
        Assert.Equal("nullsoft", manifest.InstallerType);
        Assert.Equal("ac226b7cf93a8bd4fe428b478a30ef3bdf0885c441fe70f46a3641d3e490476a", manifest.Sha256Hex);

        // Verified installer execution args per installer family
        var (zenExe, zenArgs) = AppInstallerEngine.BuildInstallerExecutionSpec(
            ApprovedCatalog.ZenBrowser, @"C:\Temp\zen.installer.exe", "nullsoft", @"C:\Software\Zen Browser");
        Assert.Equal(@"C:\Temp\zen.installer.exe", zenExe);
        Assert.Equal("/S /PreventRebootRequired=true /InstallDirectoryPath=\"C:\\Software\\Zen Browser\"", zenArgs);

        var (_, steamArgs) = AppInstallerEngine.BuildInstallerExecutionSpec(
            ApprovedCatalog.Steam, @"C:\Temp\SteamSetup.exe", "nullsoft", @"D:\Games\Steam");
        Assert.Equal(@"/S /D=D:\Games\Steam", steamArgs);

        var (chromeExe, chromeArgs) = AppInstallerEngine.BuildInstallerExecutionSpec(
            ApprovedCatalog.Chrome, @"C:\Temp\chrome.msi", "wix", null);
        Assert.Equal("msiexec.exe", chromeExe);
        Assert.Contains("/i \"C:\\Temp\\chrome.msi\"", chromeArgs);
    }

    [Fact]
    public void SidebarStateMachine_AutoCollapsesInModule_AndRespectsManualOverride()
    {
        // Case 1: Expanded on Home -> Enter module (auto-collapse) -> Return Home (auto-restore)
        var sm1 = new SidebarStateMachine(initialExpanded: true);
        sm1.OnEnterModule();
        Assert.False(sm1.IsExpanded);
        sm1.OnLeaveModule();
        Assert.True(sm1.IsExpanded);

        // Case 2: Collapsed on Home -> Enter module -> Return Home (stays collapsed)
        var sm2 = new SidebarStateMachine(initialExpanded: false);
        sm2.OnEnterModule();
        Assert.False(sm2.IsExpanded);
        sm2.OnLeaveModule();
        Assert.False(sm2.IsExpanded);

        // Case 3: Expanded on Home -> Enter module (auto-collapsed) -> User opens AND closes inside module -> Return Home (MUST stay collapsed!)
        var sm3 = new SidebarStateMachine(initialExpanded: true);
        sm3.OnEnterModule();
        Assert.False(sm3.IsExpanded);
        sm3.ToggleManual(); // opened manually inside module
        Assert.True(sm3.IsExpanded);
        sm3.ToggleManual(); // closed manually inside module
        Assert.False(sm3.IsExpanded);
        sm3.OnLeaveModule();
        Assert.False(sm3.IsExpanded);

        // Case 4: Expanded on Home -> Enter Module A -> Switch directly to Module B -> Return Home (restores expanded!)
        var sm4 = new SidebarStateMachine(initialExpanded: true);
        sm4.OnEnterModule();
        Assert.False(sm4.IsExpanded);
        sm4.OnEnterModule();
        Assert.False(sm4.IsExpanded);
        sm4.OnLeaveModule();
        Assert.True(sm4.IsExpanded);
    }

    [Fact]
    public void AppUninstaller_ParsesCommands_AndEnforcesStrictPathAndRegistryGuards()
    {
        // MSI /I must automatically convert to /X (uninstall)
        var (msiFile, msiArgs) = AppUninstallerEngine.ParseUninstallCommand(
            "MsiExec.exe /I{12345678-1234-1234-1234-1234567890AB}", isWindowsInstaller: true);
        Assert.Equal("msiexec.exe", msiFile);
        Assert.Equal("/X{12345678-1234-1234-1234-1234567890AB}", msiArgs);

        // Quoted path with spaces
        var (qFile, qArgs) = AppUninstallerEngine.ParseUninstallCommand(
            "\"C:\\Program Files\\Demo App\\unins000.exe\" /VERYSILENT /NORESTART");
        Assert.Equal(@"C:\Program Files\Demo App\unins000.exe", qFile);
        Assert.Equal("/VERYSILENT /NORESTART", qArgs);

        // Unquoted path with spaces
        var (uFile, uArgs) = AppUninstallerEngine.ParseUninstallCommand(
            @"C:\Program Files\Demo App\uninstall.exe /S");
        Assert.Equal(@"C:\Program Files\Demo App\uninstall.exe", uFile);
        Assert.Equal("/S", uArgs);

        // Critical OS & root directories must ALWAYS be blocked
        Assert.False(AppUninstallerEngine.IsSafeToDeleteDirectory(@"C:\"));
        Assert.False(AppUninstallerEngine.IsSafeToDeleteDirectory(@"C:\Windows"));
        Assert.False(AppUninstallerEngine.IsSafeToDeleteDirectory(@"C:\Windows\System32"));
        Assert.False(AppUninstallerEngine.IsSafeToDeleteDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
        Assert.False(AppUninstallerEngine.IsSafeToDeleteDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)));
        Assert.False(AppUninstallerEngine.IsSafeToDeleteDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft")));
        Assert.False(AppUninstallerEngine.IsSafeToDeleteDirectory(AppContext.BaseDirectory));

        // Genuine app-specific folder is permitted
        Assert.True(AppUninstallerEngine.IsSafeToDeleteDirectory(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UniqueDemoStudioApp")));

        // Registry path safety guardrails
        Assert.False(AppUninstallerEngine.IsSafeRegistryPath(@"HKLM\SOFTWARE\Microsoft"));
        Assert.False(AppUninstallerEngine.IsSafeRegistryPath(@"HKLM\SOFTWARE\Classes\Something"));
        Assert.False(AppUninstallerEngine.IsSafeRegistryPath(@"HKCU\SOFTWARE\Google")); // generic vendor root blocked
        Assert.True(AppUninstallerEngine.IsSafeRegistryPath(@"HKCU\SOFTWARE\Google\Chrome"));
        Assert.True(AppUninstallerEngine.IsSafeRegistryPath(@"HKCU\SOFTWARE\TelegramDesktop"));
        Assert.True(AppUninstallerEngine.IsSafeRegistryPath(@"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TelegramDesktop"));

        // Live Windows installed apps scan works cleanly
        if (OperatingSystem.IsWindows())
        {
            var apps = InstalledAppsScanner.ScanInstalledApps();
            Assert.NotEmpty(apps);
        }
    }

    [Fact]
    public void MediaConverter_Formats_FfmpegArgs_CollisionSafeOutput_AndQueueViewModel()
    {
        // Media kind classification + smart defaults (mp4->MP3, jpeg->PNG, png->WEBP, mkv->MP4, mp3->WAV)
        Assert.Equal(MediaKind.Video, FormatCatalog.DetectKind("clip.mp4"));
        Assert.Equal(MediaKind.Image, FormatCatalog.DetectKind("photo.jpeg"));
        Assert.Equal(MediaKind.Audio, FormatCatalog.DetectKind("track.flac"));
        Assert.Equal(MediaKind.Unknown, FormatCatalog.DetectKind("readme.txt"));

        Assert.Equal("mp3", FormatCatalog.GetSmartDefaultTarget("clip.mp4", MediaKind.Video).Id);
        Assert.Equal("mp4", FormatCatalog.GetSmartDefaultTarget("movie.mkv", MediaKind.Video).Id);
        Assert.Equal("png", FormatCatalog.GetSmartDefaultTarget("photo.jpeg", MediaKind.Image).Id);
        Assert.Equal("webp", FormatCatalog.GetSmartDefaultTarget("logo.png", MediaKind.Image).Id);
        Assert.Equal("wav", FormatCatalog.GetSmartDefaultTarget("song.mp3", MediaKind.Audio).Id);

        // FFmpeg argument recipes
        var mp4ToMp3 = MediaConversionEngine.BuildFfmpegArguments(
            @"C:\in.mp4", @"C:\out.mp3", MediaKind.Video,
            FormatCatalog.AudioTargets.First(t => t.Id == "mp3"), ConversionQuality.High);
        Assert.Contains("-vn", mp4ToMp3);
        Assert.Contains("libmp3lame", mp4ToMp3);
        Assert.Contains("320k", mp4ToMp3);

        var pngToJpg = MediaConversionEngine.BuildFfmpegArguments(
            @"C:\in.png", @"C:\out.jpg", MediaKind.Image,
            FormatCatalog.ImageTargets.First(t => t.Id == "jpg"), ConversionQuality.High);
        Assert.Contains("-frames:v", pngToJpg);
        Assert.Contains(pngToJpg, a => a.Contains("drawbox=c=white"));

        var pngToIco = MediaConversionEngine.BuildFfmpegArguments(
            @"C:\big.png", @"C:\icon.ico", MediaKind.Image,
            FormatCatalog.ImageTargets.First(t => t.Id == "ico"), ConversionQuality.High);
        Assert.Contains(pngToIco, a => a.Contains("min(256,iw)"));

        var mp4ToGif = MediaConversionEngine.BuildFfmpegArguments(
            @"C:\clip.mp4", @"C:\clip.gif", MediaKind.Video,
            FormatCatalog.VideoTargets.First(t => t.Id == "gif"), ConversionQuality.Balanced);
        Assert.Contains(mp4ToGif, a => a.Contains("palettegen") && a.Contains("paletteuse"));

        // Safe collision-free output path resolution (never overwrites source file or existing output!)
        var sandbox = Path.Combine(Path.GetTempPath(), "liven_conv_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(sandbox);
            var srcPng = Path.Combine(sandbox, "pic.png");
            var srcMp4 = Path.Combine(sandbox, "vid.mp4");
            var badTxt = Path.Combine(sandbox, "notes.txt");
            File.WriteAllBytes(srcPng, [1, 2, 3]);
            File.WriteAllBytes(srcMp4, [1, 2, 3]);
            File.WriteAllText(badTxt, "ignore");

            var cfg = new ConverterConfig { SaveNextToSource = true, OverwriteExisting = false };
            var pngTarget = FormatCatalog.ImageTargets.First(t => t.Id == "png");
            // Converting pic.png -> PNG must NEVER overwrite pic.png itself!
            var resolvedSame = MediaConversionEngine.ResolveOutputPath(srcPng, pngTarget, cfg);
            Assert.NotEqual(srcPng, resolvedSame);
            Assert.EndsWith("pic_1.png", resolvedSame);

            // Queue ViewModel accepts media files, ignores unsupported .txt, and deduplicates
            var host = new FakeHostContext(Path.Combine(sandbox, "mod"));
            using var vm = new MediaConverterViewModel(host);
            var added = vm.AddFiles([srcPng, srcMp4, srcPng, badTxt], loadThumbnails: false);
            Assert.Equal(2, added);
            Assert.Equal(2, vm.Items.Count);
            Assert.True(vm.HasStatusBanner); // reports 1 skipped unsupported file
            Assert.Equal("webp", vm.Items[0].SelectedTarget.Id);
            Assert.Equal("mp3", vm.Items[1].SelectedTarget.Id);
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void SettingsStore_PersistsGradientDefault_AndLiquidGlassParameters()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "liven_theme_" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(sandbox);
            var store = new SettingsStore(paths);

            // Default accent must be "prism" (gradient) and theme mode System
            Assert.Equal("prism", store.Current.AccentId);
            Assert.Equal(AppThemeMode.System, store.Current.ThemeMode);

            // Persist Liquid Glass settings and reload from disk
            store.Current.ThemeMode = AppThemeMode.LiquidGlass;
            store.Current.GlassTone = LiquidGlassTone.Light;
            store.Current.GlassDensity = 0.25;
            store.Current.AccentId = "emerald";
            store.Save();

            var reloaded = new SettingsStore(paths);
            Assert.Equal(AppThemeMode.LiquidGlass, reloaded.Current.ThemeMode);
            Assert.Equal(LiquidGlassTone.Light, reloaded.Current.GlassTone);
            Assert.Equal(0.25, reloaded.Current.GlassDensity, 2);
            Assert.Equal("emerald", reloaded.Current.AccentId);
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void AppHub_RejectsUnsafeOrInjectedCustomInstallPaths()
    {
        var zen = ApprovedCatalog.All.First(a => a.Id == "zen-browser");
        Assert.Null(AppInstallerEngine.ResolveSafeInstallDirectory(zen, @"C:\Apps"" /LOADINF=""\\evil\pwn.inf"));
        Assert.Null(AppInstallerEngine.ResolveSafeInstallDirectory(zen, @"\\attacker\share\Zen"));
        Assert.Null(AppInstallerEngine.ResolveSafeInstallDirectory(zen, "C:\\Apps;whoami"));
        Assert.NotNull(AppInstallerEngine.ResolveSafeInstallDirectory(zen, @"D:\Apps"));
    }

    [Fact]
    public void AppHub_CatalogV11_ContainsAllNewGroupsAndValidVectorLogos()
    {
        var ids = ApprovedCatalog.All.Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("opera", ids);
        Assert.Contains("obs-studio", ids);
        Assert.Contains("spotify", ids);
        Assert.Contains("yandex-music", ids);
        Assert.Contains("soundcloud", ids);
        Assert.Contains("epic-games", ids);
        Assert.Contains("riot-games", ids);

        var launchersRow = ApprovedCatalog.Rows.First(r => r.RowId == "group-launchers");
        Assert.Equal("steam", launchersRow.Variants[0].Id);
        Assert.Equal(3, launchersRow.Variants.Count);

        var musicRow = ApprovedCatalog.Rows.First(r => r.RowId == "group-music");
        Assert.Equal(3, musicRow.Variants.Count);

        var browsersRow = ApprovedCatalog.Rows.First(r => r.RowId == "group-browsers");
        Assert.Equal("zen-browser", browsersRow.Variants[0].Id);
        Assert.Equal(4, browsersRow.Variants.Count);
    }

    [Fact]
    public async Task ModuleManager_UninstallModule_RemovesFilesCleanlyAndBlocksTraversal()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "liven_uninstall_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(sandbox);
            var modDir = Path.Combine(paths.ModulesDirectory, "TempMod");
            Directory.CreateDirectory(modDir);
            File.WriteAllText(Path.Combine(modDir, "module.json"), """
            {
              "id": "TempMod",
              "name": "TempMod",
              "version": "1.0.0",
              "entryAssembly": "Missing.dll"
            }
            """);
            File.WriteAllText(Path.Combine(modDir, "config.json"), "{}");

            var settings = new SettingsStore(paths);
            var loc = new LocalizationService("ru");
            var logger = new AppLogger(paths);
            using var mgr = new ModuleManager(paths, settings, loc, logger, "1.1.0");
            mgr.DiscoverLocalModules();

            var entry = mgr.GetModule("TempMod");
            Assert.NotNull(entry);
            Assert.True(entry!.IsInstalled);

            // Unsafe module id must be rejected with SecurityException
            await Assert.ThrowsAsync<System.Security.SecurityException>(() => mgr.UninstallModuleAsync("../TempMod"));

            // Clean uninstall removes folder and removes local-only module entry
            await mgr.UninstallModuleAsync("TempMod");
            Assert.False(Directory.Exists(modDir));
            Assert.Null(mgr.GetModule("TempMod"));
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void Boost_Catalog_SafetyAudit_NoDefenderFirewallUacOrIfeoTampering()
    {
        Assert.True(TweakCatalog.All.Count >= 30);
        foreach (var tweak in TweakCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(tweak.DescriptionRu));
            Assert.False(string.IsNullOrWhiteSpace(tweak.WhatBreaksRu));

            foreach (var op in tweak.Operations)
            {
                var sub = op.SubKey ?? string.Empty;
                var val = op.ValueName ?? string.Empty;
                var svc = op.ServiceName ?? string.Empty;

                // Strictly forbid AV-triggering / OS-breaking hacks from ever entering the catalog
                Assert.DoesNotContain("Image File Execution Options", sub, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("FirewallPolicy", sub, StringComparison.OrdinalIgnoreCase);
                Assert.NotEqual("WinDefend", svc, StringComparer.OrdinalIgnoreCase);
                Assert.NotEqual("wuauserv", svc, StringComparer.OrdinalIgnoreCase);
                Assert.NotEqual("UCPD", svc, StringComparer.OrdinalIgnoreCase);
                Assert.NotEqual("EnableLUA", val, StringComparer.OrdinalIgnoreCase);
                Assert.NotEqual("VulnerableDriverBlocklistEnable", val, StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Boost_EnvironmentDetection_Capabilities_AndQuestionnaireProtection()
    {
        // Dual-CCD AMD Ryzen X3D detection
        Assert.True(SystemInspector.DetectDualCcdRyzenX3d("AMD Ryzen 9 7950X3D 16-Core Processor"));
        Assert.True(SystemInspector.DetectDualCcdRyzenX3d("AMD Ryzen 9 9950X3D 16-Core Processor"));
        Assert.False(SystemInspector.DetectDualCcdRyzenX3d("AMD Ryzen 7 7800X3D 8-Core Processor"));
        Assert.False(SystemInspector.DetectDualCcdRyzenX3d("Intel(R) Core(TM) i7-14700K"));

        var inspector = new SystemInspector();

        // Simulate Windows 10 laptop with missing Defender service, missing WSearch, unsupported HAGS, missing Game Bar, animations ON
        var win10Laptop = new SystemEnvironmentInfo
        {
            BuildNumber = 19045,
            IsLaptop = true,
            IsSystemSsd = true,
            IsDualCcdRyzenX3d = true,
            IsDefenderServicePresent = false,
            HasPhysicalNicPowerSavingProps = false,
            HasGpuMsiCapability = false,
            IsHagsSupported = false,
            IsXboxGameBarInstalled = false,
            AreWindowAnimationsEnabled = true,
            GpuVendor = "AMD",
            PresentServices = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DiagTrack", "SysMain", "Spooler", "wuauserv" }
        };

        var classicMenu = TweakCatalog.All.First(t => t.Id == "classic-context-menu");
        Assert.False(inspector.EvaluateSupport(classicMenu, win10Laptop).Supported);

        var defenderQuiet = TweakCatalog.All.First(t => t.Id == "defender-quiet-mode");
        Assert.False(inspector.EvaluateSupport(defenderQuiet, win10Laptop).Supported);

        var wsearch = TweakCatalog.All.First(t => t.Id == "disable-search-indexing");
        Assert.False(inspector.EvaluateSupport(wsearch, win10Laptop).Supported);

        var gpuMsi = TweakCatalog.All.First(t => t.Id == "expert-gpu-msi-mode");
        Assert.False(inspector.EvaluateSupport(gpuMsi, win10Laptop).Supported);

        var hags = TweakCatalog.All.First(t => t.Id == "enable-hags");
        Assert.False(inspector.EvaluateSupport(hags, win10Laptop).Supported);

        var gameBar = TweakCatalog.All.First(t => t.Id == "disable-game-bar");
        Assert.False(inspector.EvaluateSupport(gameBar, win10Laptop).Supported);

        var visualFx = TweakCatalog.All.First(t => t.Id == "optimize-visual-fx");
        Assert.False(inspector.IsTweakCurrentlyApplied(visualFx, win10Laptop));
        win10Laptop.AreWindowAnimationsEnabled = false;
        Assert.True(inspector.IsTweakCurrentlyApplied(visualFx, win10Laptop));

        // Quick Safe Cleanup on Overview must NEVER include Recycle Bin or GPU Shader Cache
        var maint = new StartupAndCleanupService();
        var cats = maint.ScanCleanupCategories();
        Assert.Contains(cats, c => c.Id == "user_temp" && c.IsSafeQuickClean);
        Assert.Contains(cats, c => c.Id == "win_temp" && c.IsSafeQuickClean);
        Assert.Contains(cats, c => c.Id == "minidumps" && c.IsSafeQuickClean);
        Assert.All(cats.Where(c => c.Id is "recycle_bin" or "shader_cache"), c =>
        {
            Assert.False(c.IsSafeQuickClean);
            Assert.False(new CleanupCategoryViewModel(c, isEn: false).IsSelected);
            Assert.False(string.IsNullOrWhiteSpace(c.WarningRu));
        });

        // FormatBytes must format cleanly without literal format-specifier typos
        Assert.Equal("0 МБ", StartupAndCleanupService.FormatBytes(0, isEn: false));
        Assert.Contains("КБ", StartupAndCleanupService.FormatBytes(4096, isEn: false));
        Assert.Matches(@"^10[.,]0 МБ$", StartupAndCleanupService.FormatBytes(10L * 1024 * 1024, isEn: false));
        Assert.Matches(@"^2[.,]00 GB$", StartupAndCleanupService.FormatBytes(2L * 1024 * 1024 * 1024, isEn: true));

        // Curated BoosterX-aligned APPX list separates Optimal safe junk from Optional standard Windows apps
        Assert.True(StartupAndCleanupService.CuratedBloatwareList.Count >= 30);
        Assert.Contains(StartupAndCleanupService.CuratedBloatwareList, x => x.Pattern == "Clipchamp.Clipchamp" && x.InOptimal);
        Assert.Contains(StartupAndCleanupService.CuratedBloatwareList, x => x.Pattern == "Microsoft.Paint" && !x.InOptimal);
        Assert.Contains(StartupAndCleanupService.CuratedBloatwareList, x => x.Pattern == "Microsoft.ScreenSketch" && !x.InOptimal);

        // Questionnaire on X3D laptop must protect Game Bar and exclude battery-draining tweaks
        var plan = TweakCatalog.EvaluateQuestionnaire(new QuestionnaireAnswers
        {
            UsesPrinter = true,
            UsesXboxOrGamePass = false,
            IsLaptopOnBattery = true
        }, win10Laptop);

        Assert.DoesNotContain("disable-game-bar", plan);
        Assert.DoesNotContain("power-ultimate", plan);
        Assert.DoesNotContain("disable-core-parking", plan);
        Assert.DoesNotContain("disable-hibernation", plan);
        Assert.DoesNotContain("disable-print-spooler", plan);
        Assert.DoesNotContain("expert-disable-vbs", plan);
    }

    [Fact]
    public void Boost_ConfigStore_PresetAndSnapshot_RoundTrip()
    {
        var sandbox = Path.Combine(Path.GetTempPath(), "liven_boost_store_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new BoostConfigStore(sandbox);
            var snap = new RollbackSnapshot
            {
                Label = "Test snapshot",
                TweakIds = { "game-mode:on", "disable-fth:on" },
                RegistryBackups =
                {
                    new RegistryBackupItem { Hive = "HKLM", SubKey = @"SOFTWARE\Microsoft\FTH", ValueName = "Enabled", Existed = true, Kind = BoostRegValueKind.DWord, ValueData = "1" }
                }
            };
            store.SaveSnapshot(snap);
            var loadedSnaps = store.LoadSnapshots();
            Assert.Single(loadedSnaps);
            Assert.Equal("Test snapshot", loadedSnaps[0].Label);
            Assert.True(store.DeleteSnapshot(snap.Id));
            Assert.Empty(store.LoadSnapshots());

            var presetPath = Path.Combine(sandbox, "my.livenboost.json");
            BoostConfigStore.ExportPreset(presetPath, new BoostPresetFile
            {
                Name = "Clean Gaming",
                EnabledTweakIds = { "game-mode", "disable-fth", "disable-mouse-accel" },
                Win32PrioritySeparation = 0x02
            });
            var loadedPreset = BoostConfigStore.ImportPreset(presetPath);
            Assert.Equal("Clean Gaming", loadedPreset.Name);
            Assert.Equal(3, loadedPreset.EnabledTweakIds.Count);
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void Boost_NativeWorkerExecutor_ExecutesRealHkcuPlanCleanly()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var sandbox = Path.Combine(Path.GetTempPath(), "liven_boost_" + Guid.NewGuid().ToString("N"));
        var testRegSubKey = $@"Software\LivenCenter_UnitTest_{Guid.NewGuid():N}";
        Directory.CreateDirectory(sandbox);
        try
        {
            var planPath = Path.Combine(sandbox, "plan.json");
            var resultPath = Path.Combine(sandbox, "result.json");
            var progressPath = Path.Combine(sandbox, "progress.log");

            var plan = new BoostExecutionPlan
            {
                CreateRestorePoint = false,
                Steps =
                {
                    new BoostPlanStep
                    {
                        Action = "reg_set",
                        DisplayLabel = "Применение: Тестовый ключ SSD",
                        Hive = "HKCU",
                        SubKey = testRegSubKey,
                        ValueName = "TestDword",
                        ValueKind = "DWord",
                        ValueData = unchecked((int)0x80000001).ToString()
                    },
                    new BoostPlanStep
                    {
                        Action = "reg_set",
                        DisplayLabel = "Применение: Тестовый Binary ключ",
                        Hive = "HKCU",
                        SubKey = testRegSubKey,
                        ValueName = "TestBin",
                        ValueKind = "Binary",
                        ValueData = "9012038010000000"
                    },
                    new BoostPlanStep
                    {
                        Action = "reg_del",
                        DisplayLabel = "Сброс: Тестовый ключ SSD",
                        Hive = "HKCU",
                        SubKey = testRegSubKey,
                        ValueName = "TestDword"
                    }
                }
            };

            var jsonOpts = new System.Text.Json.JsonSerializerOptions { WriteIndented = true, PropertyNameCaseInsensitive = true };
            File.WriteAllText(planPath, System.Text.Json.JsonSerializer.Serialize(plan, jsonOpts), new System.Text.UTF8Encoding(false));

            var exitCode = BoostWorkerExecutor.RunFromFiles(planPath, resultPath, progressPath);
            Assert.Equal(0, exitCode);

            Assert.True(File.Exists(resultPath), "result.json was not written");
            var res = System.Text.Json.JsonSerializer.Deserialize<BoostExecutionResult>(File.ReadAllText(resultPath), jsonOpts);
            Assert.NotNull(res);
            Assert.True(res!.Success, $"Worker failed: {res.Message}");
            Assert.Equal(3, res.AppliedCount);
            Assert.Empty(res.Errors);

            // Verify real HKCU state after run: TestDword deleted, TestBin written as exact 8 bytes
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(testRegSubKey))
            {
                Assert.NotNull(k);
                Assert.Null(k!.GetValue("TestDword"));
                var bin = k.GetValue("TestBin") as byte[];
                Assert.NotNull(bin);
                Assert.Equal(new byte[] { 0x90, 0x12, 0x03, 0x80, 0x10, 0x00, 0x00, 0x00 }, bin);
            }

            Assert.True(File.Exists(progressPath), "progress.log was not written");
            var progressText = File.ReadAllText(progressPath, System.Text.Encoding.UTF8);
            Assert.Contains("Применение: Тестовый ключ SSD", progressText);
            Assert.Contains("Сброс: Тестовый ключ SSD", progressText);
        }
        finally
        {
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testRegSubKey, throwOnMissingSubKey: false); } catch { }
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void Boost_ZeroStubs_All20FixesHandled_LiveRamAndPowerPlanClean_NoPersonalCopy()
    {
        // 1. Every tweak in catalog has at least one real system operation (zero stubs!)
        Assert.True(TweakCatalog.All.Count >= 71, $"Expected >=71 tweaks, got {TweakCatalog.All.Count}");
        Assert.Equal(21, TweakCatalog.All.Count(t => t.Group == BoostSectionGroup.Interface));
        foreach (var t in TweakCatalog.All)
        {
            Assert.True(t.Operations.Count > 0, $"Tweak '{t.Id}' has no operations (stub!)");
        }

        // 1b. Verify live Windows Personalization service reads real Colors, Start & Tray states cleanly
        if (OperatingSystem.IsWindows())
        {
            var colors = WindowsPersonalizationService.ReadColorsState();
            Assert.StartsWith("#", colors.AccentHex);
            Assert.Equal(7, colors.AccentHex.Length);
            Assert.Equal(12, WindowsPersonalizationService.AccentSwatches.Count);

            var start = WindowsPersonalizationService.ReadStartMenuState();
            Assert.InRange(start.Layout, 0, 2);
            Assert.Equal(9, WindowsPersonalizationService.StartFolders.Count);

            var tray = WindowsPersonalizationService.ReadTrayIconGroups();
            Assert.NotNull(tray);
        }

        // 2. Every fix in AllFixes (all 20) + memory purge + reg_del_key actions are implemented in native BoostWorkerExecutor (zero stubs!)
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(20, TweakCatalog.AllFixes.Count);
            foreach (var fix in TweakCatalog.AllFixes)
            {
                Assert.Contains(fix.Id, BoostWorkerExecutor.SupportedActions);
            }
            Assert.Contains("reg_del_key", BoostWorkerExecutor.SupportedActions);
            Assert.Contains("purge_standby", BoostWorkerExecutor.SupportedActions);
            Assert.Contains("purge_memory_full", BoostWorkerExecutor.SupportedActions);
        }

        // 3. No hardcoded personal/version copy ("26H2", "25H2", "BoosterX", "LLC OS", "IFEO") in catalog UI text
        var forbidden = new[] { "26H2", "25H2", "BoosterX", "LLC OS", "IFEO" };
        foreach (var t in TweakCatalog.All)
        {
            var allText = $"{t.TitleRu} {t.TitleEn} {t.DescriptionRu} {t.DescriptionEn} {t.WhatBreaksRu} {t.WhatBreaksEn} {t.ImpactTagRu} {t.ImpactTagEn}";
            foreach (var bad in forbidden)
                Assert.DoesNotContain(bad, allText, StringComparison.OrdinalIgnoreCase);
        }
        foreach (var f in TweakCatalog.AllFixes)
        {
            var allText = $"{f.TitleRu} {f.TitleEn} {f.DescriptionRu} {f.DescriptionEn}";
            foreach (var bad in forbidden)
                Assert.DoesNotContain(bad, allText, StringComparison.OrdinalIgnoreCase);
        }

        // 4. Live memory telemetry + balanced PowerPlan regex on Windows
        if (OperatingSystem.IsWindows())
        {
            var ram = SystemInspector.ReadLiveMemoryInfo();
            Assert.True(ram.TotalMb > 512, $"Unexpected TotalMb={ram.TotalMb}");
            Assert.True(ram.UsedMb > 0 && ram.UsedMb <= ram.TotalMb);
            Assert.True(ram.AvailableMb > 0 && ram.AvailableMb <= ram.TotalMb);

            var env = new SystemInspector().Inspect();
            var openParens = env.ActivePowerPlanName.Count(c => c == '(');
            var closeParens = env.ActivePowerPlanName.Count(c => c == ')');
            Assert.Equal(openParens, closeParens);
        }

        // 5. ModuleManifest LongDescription fallback
        var manifest = new ModuleManifest
        {
            DescriptionRu = "Коротко",
            LongDescriptionRu = "Подробное описание модуля."
        };
        Assert.Equal("Подробное описание модуля.", manifest.GetLongDescription("ru"));
        Assert.Equal("Коротко", new ModuleManifest { DescriptionRu = "Коротко" }.GetLongDescription("ru"));
    }

    [Fact]
    public void Boost_CrossVersionMatrix_Win10_Win11_21H2_Win11_25H2_AndHddGuardsWorkAccurately()
    {
        var inspector = new SystemInspector();
        TweakDefinition Find(string id) => TweakCatalog.All.First(t => t.Id == id);

        // 1. Windows 10 22H2 (Build 19045) with HDD (non-SSD)
        var win10Hdd = new SystemEnvironmentInfo
        {
            BuildNumber = 19045,
            IsSystemSsd = false,
            IsHagsSupported = true,
            GpuVendor = "AMD"
        };
        Assert.False(inspector.EvaluateSupport(Find("classic-context-menu"), win10Hdd).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-taskbar-align-left"), win10Hdd).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-taskbar-end-task"), win10Hdd).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-taskbar-hide-copilot"), win10Hdd).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-taskbar-hide-showdesktop"), win10Hdd).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-explorer-compact-mode"), win10Hdd).Supported);
        Assert.False(inspector.EvaluateSupport(Find("win11-global-timer"), win10Hdd).Supported);
        Assert.False(inspector.EvaluateSupport(Find("optimize-ssd-ntfs"), win10Hdd).Supported); // HDD guarded!
        // These MUST remain supported on Win10 22H2:
        Assert.True(inspector.EvaluateSupport(Find("ui-taskbar-clock-seconds"), win10Hdd).Supported);
        Assert.True(inspector.EvaluateSupport(Find("ui-taskbar-never-combine"), win10Hdd).Supported);
        Assert.True(inspector.EvaluateSupport(Find("ui-alttab-windows-only"), win10Hdd).Supported);
        Assert.True(inspector.EvaluateSupport(Find("ui-explorer-file-extensions"), win10Hdd).Supported);

        // 2. Windows 11 21H2 (Build 22000) — Microsoft removed clock seconds & never-combine in 21H2!
        var win1121h2 = new SystemEnvironmentInfo { BuildNumber = 22000, IsSystemSsd = true };
        Assert.True(inspector.EvaluateSupport(Find("classic-context-menu"), win1121h2).Supported);
        Assert.True(inspector.EvaluateSupport(Find("ui-taskbar-align-left"), win1121h2).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-taskbar-clock-seconds"), win1121h2).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-taskbar-never-combine"), win1121h2).Supported);
        Assert.False(inspector.EvaluateSupport(Find("ui-taskbar-end-task"), win1121h2).Supported);

        // 3. Windows 11 25H2 (Build 26200) with SSD
        var win1125h2 = new SystemEnvironmentInfo { BuildNumber = 26200, IsSystemSsd = true };
        Assert.True(inspector.EvaluateSupport(Find("ui-taskbar-clock-seconds"), win1125h2).Supported);
        Assert.True(inspector.EvaluateSupport(Find("ui-taskbar-never-combine"), win1125h2).Supported);
        Assert.True(inspector.EvaluateSupport(Find("ui-taskbar-end-task"), win1125h2).Supported);
        Assert.True(inspector.EvaluateSupport(Find("optimize-ssd-ntfs"), win1125h2).Supported);
    }

    private sealed class FakeHostContext : IHostContext
    {
        public FakeHostContext(string moduleDir) => ModuleDirectory = moduleDir;
        public string ModuleDirectory { get; }
        public ProxySettings CurrentProxy => new();
        public string CurrentLanguage => "ru";
        public string HostVersion => "1.0.0";
        public HttpClient CreateHttpClient(bool useProxy = true, TimeSpan? timeout = null) => new();
        public string ProtectSecret(string? plainText) => plainText ?? string.Empty;
        public string UnprotectSecret(string? storedValue) => storedValue ?? string.Empty;
        public void LogInfo(string source, string message) { }
        public void LogError(string source, string message, Exception? ex = null) { }
        public void RequestOpenModuleSettings() { }
        public event EventHandler<ProxySettings>? ProxyChanged { add { } remove { } }
        public event EventHandler<string>? LanguageChanged { add { } remove { } }
    }
}
