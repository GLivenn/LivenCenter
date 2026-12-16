using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LivenCenter.Module.Boost.Models;
using Microsoft.Win32;

namespace LivenCenter.Module.Boost.Services;

/// <summary>
/// Pure native C# / Win32 executor invoked either:
///  1. Directly in-process when LivenCenter is already running elevated (zero child process, ~50ms), OR
///  2. Out-of-process via "LivenCenter.exe --boost-worker --plan ... --result ... --progress ..."
///     so Windows UAC displays "LivenCenter" instead of "Windows PowerShell" and zero .ps1 scripts touch disk.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class BoostWorkerExecutor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly string[] NicPowerSavingKeywords =
    [
        "ULPMode", "EEE", "*EEE", "EEELinkAdvertisement", "AdvancedEEE",
        "EnableGreenEthernet", "EeePhyEnable", "EnablePowerManagement",
        "EnableSavePowerNow", "PowerSavingMode", "NicAutoPowerSaver",
        "AutoPowerSaveModeEnabled", "SelectiveSuspend", "*SelectiveSuspend"
    ];

    /// <summary>
    /// Complete list of action IDs implemented by this native executor (used by automated zero-stub tests).
    /// </summary>
    public static IReadOnlySet<string> SupportedActions { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "reg_set",
        "reg_del",
        "reg_del_key",
        "svc_start",
        "power_ultimate",
        "power_restore",
        "power_core_parking",
        "power_pcie_usb",
        "hiber_off",
        "hiber_on",
        "ssd_trim",
        "wu_pause",
        "wu_resume",
        "defender_quiet",
        "defender_add_excl",
        "defender_remove_excl",
        "net_disable_powersaving",
        "net_harden",
        "appx_remove",
        "purge_standby",
        "purge_memory_full",
        "cleanup_system",
        "fix_network",
        "fix_ipv6",
        "fix_winhttp_proxy",
        "fix_explorer",
        "fix_iconcache",
        "fix_store",
        "fix_wu_services",
        "fix_wu_deep",
        "fix_sfc_dism",
        "fix_search",
        "fix_fontcache",
        "fix_directx_cache",
        "fix_xbox_services",
        "fix_display_cache",
        "fix_audio",
        "fix_bluetooth",
        "fix_print_spooler",
        "fix_clipboard_sync",
        "fix_security_center",
        "fix_wmi",
        "sched_task_toggle",
        "sched_task_path_toggle"
    };

    /// <summary>
    /// CLI entry point called by LivenCenter.exe when launched with --boost-worker.
    /// Returns 0 on completion (even when individual steps had warnings, since ResultPath carries full JSON),
    /// or non-zero only on fatal startup/IO failure.
    /// </summary>
    public static int RunFromFiles(string planPath, string resultPath, string? progressPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(planPath) || !File.Exists(planPath))
            {
                WriteFatalResult(resultPath, progressPath, "Plan file not found.");
                return 2;
            }

            var planJson = File.ReadAllText(planPath, Utf8NoBom);
            var plan = JsonSerializer.Deserialize<BoostExecutionPlan>(planJson, JsonOptions);
            if (plan == null)
            {
                WriteFatalResult(resultPath, progressPath, "Failed to deserialize execution plan.");
                return 3;
            }

            var result = ExecutePlanDirect(plan, (idx, total, msg) =>
            {
                AppendProgressLine(progressPath, idx, total, msg);
            });

            var outJson = JsonSerializer.Serialize(result, JsonOptions);
            File.WriteAllText(resultPath, outJson, Utf8NoBom);
            return 0;
        }
        catch (Exception ex)
        {
            WriteFatalResult(resultPath, progressPath, $"Worker fatal error: {ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Executes a BoostExecutionPlan directly using native .NET + Win32 APIs.
    /// </summary>
    public static BoostExecutionResult ExecutePlanDirect(
        BoostExecutionPlan plan,
        Action<int, int, string>? onProgress = null)
    {
        var result = new BoostExecutionResult();
        var totalUnits = Math.Max(1, (plan.Steps?.Count ?? 0) + (plan.CreateRestorePoint ? 1 : 0));
        var progressIndex = 0;

        void Report(string? msg)
        {
            if (!string.IsNullOrWhiteSpace(msg))
                onProgress?.Invoke(progressIndex, totalUnits, msg);
        }

        if (plan.CreateRestorePoint)
        {
            var startLabel = !string.IsNullOrWhiteSpace(plan.RestorePointProgressLabel)
                ? plan.RestorePointProgressLabel
                : "Creating Windows System Restore Point...";
            Report(startLabel);

            result.RestorePointCreated = CreateNativeRestorePoint(
                string.IsNullOrWhiteSpace(plan.RestorePointName) ? "LivenCenter Boost" : plan.RestorePointName);
            progressIndex++;

            if (result.RestorePointCreated)
            {
                Report(!string.IsNullOrWhiteSpace(plan.RestorePointSuccessLabel)
                    ? plan.RestorePointSuccessLabel
                    : "Windows System Restore Point created");
            }
            else
            {
                Report(!string.IsNullOrWhiteSpace(plan.RestorePointSkippedLabel)
                    ? plan.RestorePointSkippedLabel
                    : "Restore Point skipped");
            }
        }

        if (plan.Steps != null)
        {
            foreach (var step in plan.Steps)
            {
                if (!string.IsNullOrWhiteSpace(step.DisplayLabel))
                    Report(step.DisplayLabel);

                progressIndex++;
                try
                {
                    if (ExecuteStep(step))
                        result.AppliedCount++;
                }
                catch (Exception ex)
                {
                    var errMsg = $"{step.Action}: {ex.Message}";
                    result.Errors.Add(errMsg);
                    Report($"ERROR: {errMsg}");
                }
            }
        }

        result.Success = result.Errors.Count == 0;
        result.Message = result.Success ? "OK" : string.Join("; ", result.Errors);
        return result;
    }

    private static bool ExecuteStep(BoostPlanStep step)
    {
        switch (step.Action)
        {
            case "reg_set":
                SetRegistryValue(step);
                return true;

            case "reg_del":
                DeleteRegistryValue(step);
                return true;

            case "reg_del_key":
                DeleteRegistrySubKeySafe(step);
                return true;

            case "svc_start":
                return SetServiceStartType(step.ServiceName, step.IntArg);

            case "power_ultimate":
                ActivateUltimatePowerPlan();
                return true;

            case "power_restore":
                if (!string.IsNullOrWhiteSpace(step.StringArg) && Guid.TryParse(step.StringArg, out var g))
                {
                    RunHiddenExe("powercfg.exe", $"/setactive {g:D}");
                    return true;
                }
                return false;

            case "power_core_parking":
            {
                var pct = Math.Clamp(step.IntArg, 0, 100);
                RunHiddenExe("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT SUB_PROCESSOR CPMINCORES {pct}");
                RunHiddenExe("powercfg.exe", "/setactive SCHEME_CURRENT");
                return true;
            }

            case "power_pcie_usb":
            {
                var val = step.IntArg == 0 ? 0 : 1;
                // PCIe ASPM: 0=Off, 1=Moderate
                RunHiddenExe("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 {val}");
                // USB Selective Suspend: 0=Disabled, 1=Enabled
                RunHiddenExe("powercfg.exe", $"/setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 {val}");
                RunHiddenExe("powercfg.exe", "/setactive SCHEME_CURRENT");
                return true;
            }

            case "hiber_off":
                RunHiddenExe("powercfg.exe", "/h off");
                return true;

            case "hiber_on":
                RunHiddenExe("powercfg.exe", "/h on");
                return true;

            case "ssd_trim":
                RunHiddenExe("fsutil.exe", "behavior set disabledeletenotify 0");
                return true;

            case "wu_pause":
                ApplyWindowsUpdatePause(Math.Clamp(step.IntArg, 7, 365));
                return true;

            case "wu_resume":
                ResumeWindowsUpdatePause();
                return true;

            case "defender_quiet":
                ApplyDefenderQuiet(step.IntArg == 1);
                return true;

            case "defender_add_excl":
                if (!string.IsNullOrWhiteSpace(step.StringArg) && (Directory.Exists(step.StringArg) || File.Exists(step.StringArg)))
                {
                    ModifyDefenderExclusion(step.StringArg, add: true);
                    return true;
                }
                return false;

            case "defender_remove_excl":
                if (!string.IsNullOrWhiteSpace(step.StringArg))
                {
                    ModifyDefenderExclusion(step.StringArg, add: false);
                    return true;
                }
                return false;

            case "net_disable_powersaving":
                SetNicPowerSaving(disableSaving: step.IntArg == 0);
                return true;

            case "net_harden":
                using (var srv = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters", true))
                {
                    srv?.SetValue("SMB1", 0, RegistryValueKind.DWord);
                }
                return true;

            case "appx_remove":
                if (!string.IsNullOrWhiteSpace(step.StringArg) && SafeAppxPatternRegex().IsMatch(step.StringArg))
                {
                    RemoveAppxPackageNative(step.StringArg);
                    return true;
                }
                return false;

            case "purge_standby":
            {
                var st = NativeMemoryPurge.RunListCommand(4); // PurgeStandbyList
                if (st != 0)
                    throw new InvalidOperationException($"NtSetSystemInformation(Standby) returned status 0x{st:X8}");
                return true;
            }

            case "purge_memory_full":
            {
                // 2=EmptyWorkingSets, 3=FlushModifiedList, 4=PurgeStandbyList
                _ = NativeMemoryPurge.RunListCommand(2);
                _ = NativeMemoryPurge.RunListCommand(3);
                var st = NativeMemoryPurge.RunListCommand(4);
                if (st != 0)
                    throw new InvalidOperationException($"NtSetSystemInformation(Full) returned status 0x{st:X8}");
                return true;
            }

            case "cleanup_system":
                RunSystemCleanup(step.StringArg ?? string.Empty);
                return true;

            case "fix_network":
                RunHiddenExe("ipconfig.exe", "/flushdns");
                RunHiddenExe("netsh.exe", "winsock reset");
                RunHiddenExe("netsh.exe", "int ip reset");
                return true;

            case "fix_ipv6":
                using (var tc = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", true))
                {
                    tc?.SetValue("DisabledComponents", 0, RegistryValueKind.DWord);
                }
                RunHiddenExe("netsh.exe", "int ipv6 reset");
                return true;

            case "fix_winhttp_proxy":
                RunHiddenExe("netsh.exe", "winhttp reset proxy");
                RunHiddenExe("ipconfig.exe", "/flushdns");
                return true;

            case "fix_explorer":
                RestartExplorer(clearCaches: false);
                return true;

            case "fix_iconcache":
                RestartExplorer(clearCaches: true);
                return true;

            case "fix_store":
                RunHiddenExe("wsreset.exe", string.Empty, waitMs: 6000);
                RunHiddenPsEncoded(
                    "Get-AppxPackage -AllUsers Microsoft.WindowsStore -ErrorAction SilentlyContinue | ForEach-Object { " +
                    "Add-AppxPackage -DisableDevelopmentMode -Register \"$($_.InstallLocation)\\AppXManifest.xml\" -ErrorAction SilentlyContinue }",
                    timeoutMs: 30000);
                return true;

            case "fix_wu_services":
                FixWindowsUpdateServices();
                return true;

            case "fix_wu_deep":
                FixWindowsUpdateDeep();
                return true;

            case "fix_sfc_dism":
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/k echo === LivenCenter Boost: DISM + SFC === && DISM /Online /Cleanup-Image /RestoreHealth && sfc /scannow && echo. && echo Done! You can close this window.",
                    UseShellExecute = true
                });
                return true;

            case "fix_search":
                RunHiddenExe("sc.exe", "config WSearch start= delayed-auto");
                NativeServiceControl.StartService("WSearch");
                KillProcessesByName("SearchHost", "SearchApp");
                return true;

            case "fix_fontcache":
                NativeServiceControl.StopService("FontCache");
                DeleteDirectoryContentsSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    @"ServiceProfiles\LocalService\AppData\Local\FontCache"));
                RunHiddenExe("sc.exe", "config FontCache start= auto");
                NativeServiceControl.StartService("FontCache");
                return true;

            case "fix_directx_cache":
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                foreach (var rel in new[] { "D3DSCache", @"NVIDIA\DXCache", @"NVIDIA\GLCache", @"AMD\DxCache" })
                    DeleteDirectoryContentsSafe(Path.Combine(localAppData, rel));
                return true;
            }

            case "fix_xbox_services":
                foreach (var svc in new[] { "XboxGipSvc", "XblAuthManager", "XblGameSave", "XboxNetApiSvc" })
                    SetServiceStartKeyOnly(svc, 3);
                return true;

            case "fix_display_cache":
                foreach (var sub in new[] { "Configuration", "Connectivity", "ScaleFactors" })
                {
                    try
                    {
                        Registry.LocalMachine.DeleteSubKeyTree($@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers\{sub}", throwOnMissingSubKey: false);
                    }
                    catch { }
                }
                return true;

            case "fix_audio":
                foreach (var svc in new[] { "AudioEndpointBuilder", "Audiosrv" })
                {
                    RunHiddenExe("sc.exe", $"config {svc} start= auto");
                    NativeServiceControl.RestartService(svc);
                }
                return true;

            case "fix_bluetooth":
                foreach (var svc in new[] { "bthserv", "BTAGService" })
                {
                    if (SetServiceStartKeyOnly(svc, 3))
                        NativeServiceControl.StartService(svc);
                }
                return true;

            case "fix_print_spooler":
                RunHiddenExe("sc.exe", "config Spooler start= auto");
                NativeServiceControl.StartService("Spooler");
                return true;

            case "fix_clipboard_sync":
                FixClipboardSync();
                return true;

            case "fix_security_center":
                foreach (var svc in new[] { "wscsvc", "SecurityHealthService" })
                {
                    if (SetServiceStartKeyOnly(svc, 2))
                        NativeServiceControl.StartService(svc);
                }
                return true;

            case "fix_wmi":
                RunHiddenExe("winmgmt.exe", "/verifyrepository", waitMs: 15000);
                RunHiddenExe("winmgmt.exe", "/salvagerepository", waitMs: 25000);
                NativeServiceControl.RestartService("Winmgmt");
                return true;

            case "sched_task_toggle":
            {
                var taskName = step.StringArg ?? string.Empty;
                if (string.IsNullOrWhiteSpace(taskName) || UnsafeTaskCharRegex().IsMatch(taskName))
                    return false;
                var flag = step.IntArg == 1 ? "/ENABLE" : "/DISABLE";
                var (code, _, err) = RunHiddenExeWithOutput("schtasks.exe", $"/Change /TN \"{taskName}\" {flag}");
                if (code != 0)
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? $"schtasks exited with {code}" : err.Trim());
                return true;
            }

            case "sched_task_path_toggle":
            {
                var taskPath = step.StringArg ?? string.Empty;
                if (string.IsNullOrWhiteSpace(taskPath) || !SafeTaskPathRegex().IsMatch(taskPath))
                    return false;
                var (qCode, _, _) = RunHiddenExeWithOutput("schtasks.exe", $"/Query /TN \"{taskPath}\"");
                if (qCode != 0)
                    return false;
                var flag = step.IntArg == 1 ? "/ENABLE" : "/DISABLE";
                var (cCode, _, _) = RunHiddenExeWithOutput("schtasks.exe", $"/Change /TN \"{taskPath}\" {flag}");
                return cCode == 0;
            }

            default:
                throw new NotSupportedException($"Unsupported Boost action: {step.Action}");
        }
    }

    // =========================================================================
    // Registry Operations
    // =========================================================================

    private static RegistryKey GetRegistryRoot(string? hive)
    {
        if (string.Equals(hive, "HKCU", StringComparison.OrdinalIgnoreCase))
            return Registry.CurrentUser;
        if (string.Equals(hive, "HKLM", StringComparison.OrdinalIgnoreCase))
            return Registry.LocalMachine;
        throw new InvalidOperationException($"Unsupported registry hive: {hive}");
    }

    private static void SetRegistryValue(BoostPlanStep step)
    {
        if (string.IsNullOrWhiteSpace(step.SubKey))
            throw new InvalidOperationException("Registry SubKey is empty.");

        var root = GetRegistryRoot(step.Hive);
        using var key = root.CreateSubKey(step.SubKey, writable: true)
            ?? throw new InvalidOperationException($"Cannot open registry key: {step.Hive}\\{step.SubKey}");

        var raw = step.ValueData ?? string.Empty;
        switch (step.ValueKind)
        {
            case "DWord":
            {
                int intVal;
                if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    var u = Convert.ToUInt32(raw[2..], 16);
                    intVal = unchecked((int)u);
                }
                else
                {
                    var l = long.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
                    intVal = unchecked((int)l);
                }
                key.SetValue(step.ValueName ?? string.Empty, intVal, RegistryValueKind.DWord);
                break;
            }
            case "QWord":
            {
                long qVal = raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                    ? unchecked((long)Convert.ToUInt64(raw[2..], 16))
                    : long.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
                key.SetValue(step.ValueName ?? string.Empty, qVal, RegistryValueKind.QWord);
                break;
            }
            case "Binary":
            {
                var hex = NonHexRegex().Replace(raw, string.Empty);
                var bytes = new byte[hex.Length / 2];
                for (var i = 0; i < bytes.Length; i++)
                    bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                key.SetValue(step.ValueName ?? string.Empty, bytes, RegistryValueKind.Binary);
                break;
            }
            case "ExpandString":
                key.SetValue(step.ValueName ?? string.Empty, raw, RegistryValueKind.ExpandString);
                break;
            case "MultiString":
                key.SetValue(step.ValueName ?? string.Empty, raw.Split('\n', StringSplitOptions.RemoveEmptyEntries), RegistryValueKind.MultiString);
                break;
            default:
                key.SetValue(step.ValueName ?? string.Empty, raw, RegistryValueKind.String);
                break;
        }
    }

    private static void DeleteRegistryValue(BoostPlanStep step)
    {
        if (string.IsNullOrWhiteSpace(step.SubKey))
            return;

        var root = GetRegistryRoot(step.Hive);
        using var key = root.OpenSubKey(step.SubKey, writable: true);
        key?.DeleteValue(step.ValueName ?? string.Empty, throwOnMissingValue: false);
    }

    private static void DeleteRegistrySubKeySafe(BoostPlanStep step)
    {
        if (string.IsNullOrWhiteSpace(step.SubKey))
            return;

        // Safety guard: require at least 2 path levels so top-level hive subkeys can never be deleted
        var depth = step.SubKey.Count(c => c == '\\');
        if (depth < 2)
            throw new InvalidOperationException($"Refusing to delete shallow registry key: {step.SubKey}");

        var root = GetRegistryRoot(step.Hive);
        root.DeleteSubKeyTree(step.SubKey, throwOnMissingSubKey: false);
    }

    // =========================================================================
    // Services, Power, Windows Update, NIC, Cleanup & Fixes
    // =========================================================================

    private static bool SetServiceStartType(string? svcName, int startType)
    {
        if (!BoostEngine.IsSafeServiceName(svcName))
            throw new InvalidOperationException("Invalid service name.");

        var clamped = Math.Clamp(startType, 2, 4);
        if (!SetServiceStartKeyOnly(svcName!, clamped))
            return false;

        if (clamped == 4)
            NativeServiceControl.StopService(svcName!);
        else if (clamped == 2)
            NativeServiceControl.StartService(svcName!);

        return true;
    }

    private static bool SetServiceStartKeyOnly(string svcName, int startType)
    {
        using var svcKey = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{svcName}", writable: true);
        if (svcKey == null) return false;
        svcKey.SetValue("Start", startType, RegistryValueKind.DWord);
        return true;
    }

    private static void ActivateUltimatePowerPlan()
    {
        var ultGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        var (_, listOut, _) = RunHiddenExeWithOutput("powercfg.exe", "/list");
        if (!listOut.Contains(ultGuid, StringComparison.OrdinalIgnoreCase))
        {
            var (_, dupOut, _) = RunHiddenExeWithOutput("powercfg.exe", $"/duplicatescheme {ultGuid}");
            var m = GuidExtractRegex().Match(dupOut);
            if (m.Success)
                ultGuid = m.Groups[1].Value;
        }
        RunHiddenExe("powercfg.exe", $"/setactive {ultGuid}");
    }

    private static void ApplyWindowsUpdatePause(int days)
    {
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
        var end = DateTime.UtcNow.AddDays(days).ToString("yyyy-MM-ddTHH:mm:ssZ");
        using var ux = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", writable: true);
        if (ux == null) return;
        ux.SetValue("PauseUpdatesStartTime", now, RegistryValueKind.String);
        ux.SetValue("PauseUpdatesExpiryTime", end, RegistryValueKind.String);
        ux.SetValue("PauseFeatureUpdatesStartTime", now, RegistryValueKind.String);
        ux.SetValue("PauseFeatureUpdatesEndTime", end, RegistryValueKind.String);
        ux.SetValue("PauseQualityUpdatesStartTime", now, RegistryValueKind.String);
        ux.SetValue("PauseQualityUpdatesEndTime", end, RegistryValueKind.String);
    }

    private static void ResumeWindowsUpdatePause()
    {
        using var ux = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", writable: true);
        if (ux == null) return;
        foreach (var v in new[]
        {
            "PauseUpdatesStartTime", "PauseUpdatesExpiryTime",
            "PauseFeatureUpdatesStartTime", "PauseFeatureUpdatesEndTime",
            "PauseQualityUpdatesStartTime", "PauseQualityUpdatesEndTime"
        })
        {
            ux.DeleteValue(v, throwOnMissingValue: false);
        }
    }

    private static void SetNicPowerSaving(bool disableSaving)
    {
        const string classPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";
        using var classKey = Registry.LocalMachine.OpenSubKey(classPath, writable: false);
        if (classKey == null) return;

        var restartInstanceIds = new List<string>();
        foreach (var subName in classKey.GetSubKeyNames())
        {
            if (subName.Length != 4 || !subName.All(char.IsDigit))
                continue;

            try
            {
                using var nicKey = Registry.LocalMachine.OpenSubKey($@"{classPath}\{subName}", writable: true);
                if (nicKey == null) continue;

                // Physical NICs have Characteristics bit NCF_PHYSICAL (0x4)
                var characteristics = nicKey.GetValue("Characteristics") is int c ? c : 0;
                if ((characteristics & 0x4) == 0)
                    continue;

                var changedAny = false;
                foreach (var kw in NicPowerSavingKeywords)
                {
                    using var paramDef = nicKey.OpenSubKey($@"Ndi\params\{kw}", writable: false);
                    var hasValue = nicKey.GetValue(kw) != null;
                    if (paramDef == null && !hasValue)
                        continue;

                    if (disableSaving)
                    {
                        nicKey.SetValue(kw, "0", RegistryValueKind.String);
                        changedAny = true;
                    }
                    else
                    {
                        var defVal = paramDef?.GetValue("default")?.ToString();
                        if (!string.IsNullOrEmpty(defVal))
                        {
                            nicKey.SetValue(kw, defVal, RegistryValueKind.String);
                            changedAny = true;
                        }
                    }
                }

                if (changedAny)
                {
                    var instanceId = nicKey.GetValue("DeviceInstanceID")?.ToString();
                    if (!string.IsNullOrWhiteSpace(instanceId))
                        restartInstanceIds.Add(instanceId);
                }
            }
            catch { }
        }

        foreach (var id in restartInstanceIds)
        {
            if (!id.Contains('"'))
                RunHiddenExe("pnputil.exe", $"/restart-device \"{id}\"", waitMs: 12000);
        }
    }

    private static void RunSystemCleanup(string category)
    {
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        switch (category)
        {
            case "win_temp":
                DeleteDirectoryContentsSafe(Path.Combine(winDir, "Temp"));
                break;

            case "wu_cache":
                NativeServiceControl.StopService("wuauserv");
                NativeServiceControl.StopService("bits");
                DeleteDirectoryContentsSafe(Path.Combine(winDir, @"SoftwareDistribution\Download"));
                NativeServiceControl.StartService("bits");
                NativeServiceControl.StartService("wuauserv");
                break;

            case "minidumps":
                DeleteDirectoryContentsSafe(Path.Combine(winDir, "Minidump"));
                break;

            case "recycle_bin":
                try { SHEmptyRecycleBinW(IntPtr.Zero, null, 0x00000007); } catch { }
                break;
        }
    }

    private static void RestartExplorer(bool clearCaches)
    {
        KillProcessesByName("explorer");
        Thread.Sleep(450);

        if (clearCaches)
        {
            var explorerDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Microsoft\Windows\Explorer");
            if (Directory.Exists(explorerDir))
            {
                foreach (var pattern in new[] { "iconcache_*.db", "thumbcache_*.db" })
                {
                    foreach (var file in Directory.EnumerateFiles(explorerDir, pattern))
                    {
                        try { File.Delete(file); } catch { }
                    }
                }
            }
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", UseShellExecute = true });
        }
        catch { }
    }

    private static void FixWindowsUpdateServices()
    {
        foreach (var svc in new[] { "wuauserv", "bits", "cryptsvc", "msiserver" })
        {
            RunHiddenExe("sc.exe", $"config {svc} start= demand");
            NativeServiceControl.StartService(svc);
        }

        ResumeWindowsUpdatePause();

        using var au = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", writable: true);
        au?.DeleteValue("AUOptions", throwOnMissingValue: false);
    }

    private static void FixWindowsUpdateDeep()
    {
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var svc in new[] { "wuauserv", "bits", "cryptsvc" })
            NativeServiceControl.StopService(svc);

        DeleteDirectoryContentsSafe(Path.Combine(winDir, @"SoftwareDistribution\Download"));
        DeleteDirectoryContentsSafe(Path.Combine(winDir, @"System32\catroot2"));

        foreach (var svc in new[] { "cryptsvc", "bits", "wuauserv" })
        {
            RunHiddenExe("sc.exe", $"config {svc} start= demand");
            NativeServiceControl.StartService(svc);
        }
    }

    private static void FixClipboardSync()
    {
        using (var sys = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\System", writable: true))
            sys?.DeleteValue("AllowCrossDeviceClipboard", throwOnMissingValue: false);

        using (var cb = Registry.CurrentUser.CreateSubKey(@"SOFTWARE\Microsoft\Clipboard", writable: true))
            cb?.SetValue("EnableClipboardHistory", 1, RegistryValueKind.DWord);

        try
        {
            using var servicesKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", writable: false);
            if (servicesKey != null)
            {
                foreach (var name in servicesKey.GetSubKeyNames())
                {
                    if (name.StartsWith("cbdhsvc", StringComparison.OrdinalIgnoreCase))
                        NativeServiceControl.RestartService(name);
                }
            }
        }
        catch { }
    }

    // Specialized Windows WMI/WinRT cmdlets (run silently inside our ALREADY-elevated worker -> ZERO PowerShell UAC!)
    private static void ApplyDefenderQuiet(bool enable)
    {
        var cmd = enable
            ? "Set-MpPreference -ScanAvgCPULoadFactor 15 -DisableCatchupFullScan $true -DisableCatchupQuickScan $true -SubmitSamplesConsent 2 -MAPSReporting 0 -ErrorAction SilentlyContinue"
            : "Set-MpPreference -ScanAvgCPULoadFactor 50 -DisableCatchupFullScan $false -DisableCatchupQuickScan $false -ErrorAction SilentlyContinue";
        RunHiddenPsEncoded(cmd, timeoutMs: 20000);
    }

    private static void ModifyDefenderExclusion(string path, bool add)
    {
        var escaped = path.Replace("'", "''");
        var verb = add ? "Add-MpPreference" : "Remove-MpPreference";
        var (code, _, err) = RunHiddenPsEncoded($"{verb} -ExclusionPath '{escaped}' -ErrorAction Stop", timeoutMs: 20000);
        if (code != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(err) ? $"{verb} exited with code {code}" : err.Trim());
    }

    private static void RemoveAppxPackageNative(string pattern)
    {
        var cmd =
            $"Get-AppxPackage -AllUsers '*{pattern}*' -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue; " +
            $"Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object {{ $_.DisplayName -like '*{pattern}*' }} | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Out-Null";
        RunHiddenPsEncoded(cmd, timeoutMs: 45000);
    }

    // =========================================================================
    // Helpers: Processes, Files, Progress
    // =========================================================================

    private static void RunHiddenExe(string exe, string args, int waitMs = 15000)
        => _ = RunHiddenExeWithOutput(exe, args, waitMs);

    private static (int ExitCode, string StdOut, string StdErr) RunHiddenExeWithOutput(string exe, string args, int waitMs = 15000)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            if (proc == null) return (-1, string.Empty, string.Empty);

            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(waitMs))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return (-2, string.Empty, "Timed out");
            }
            return (proc.ExitCode, outTask.GetAwaiter().GetResult(), errTask.GetAwaiter().GetResult());
        }
        catch (Exception ex)
        {
            return (-1, string.Empty, ex.Message);
        }
    }

    private static (int ExitCode, string StdOut, string StdErr) RunHiddenPsEncoded(string script, int timeoutMs = 25000)
    {
        var b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return RunHiddenExeWithOutput("powershell.exe", $"-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand {b64}", timeoutMs);
    }

    private static void KillProcessesByName(params string[] names)
    {
        foreach (var name in names)
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try { p.Kill(entireProcessTree: false); } catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
        }
    }

    private static void DeleteDirectoryContentsSafe(string dirPath)
    {
        if (!Directory.Exists(dirPath)) return;
        foreach (var file in Directory.EnumerateFiles(dirPath))
        {
            try
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }
            catch { }
        }
        foreach (var sub in Directory.EnumerateDirectories(dirPath))
        {
            try { Directory.Delete(sub, recursive: true); } catch { }
        }
    }

    private static void AppendProgressLine(string? progressPath, int idx, int total, string msg)
    {
        if (string.IsNullOrWhiteSpace(progressPath) || string.IsNullOrWhiteSpace(msg))
            return;
        try
        {
            File.AppendAllText(progressPath, $"{idx}|{total}|{msg}\n", Utf8NoBom);
        }
        catch { }
    }

    private static void WriteFatalResult(string resultPath, string? progressPath, string message)
    {
        try
        {
            AppendProgressLine(progressPath, 1, 1, $"ERROR: {message}");
            var res = new BoostExecutionResult
            {
                Success = false,
                Message = message,
                Errors = { message }
            };
            File.WriteAllText(resultPath, JsonSerializer.Serialize(res, JsonOptions), Utf8NoBom);
        }
        catch { }
    }

    // =========================================================================
    // Native Win32 P/Invoke: Restore Point, Memory Purge, Service Control, Recycle Bin
    // =========================================================================

    private static bool CreateNativeRestorePoint(string description)
    {
        try
        {
            using (var srKey = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", true))
                srKey?.SetValue("SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);

            var desc = description.Length > 250 ? description[..250] : description;
            var info = new RPINFO
            {
                dwEventType = 100, // BEGIN_SYSTEM_CHANGE
                dwRestorePtType = 0, // APPLICATION_INSTALL
                llSequenceNumber = 0,
                szDescription = desc
            };

            var ok = false;
            if (SRSetRestorePointW(ref info, out var st))
            {
                info.dwEventType = 101; // END_SYSTEM_CHANGE
                info.llSequenceNumber = st.llSequenceNumber;
                ok = SRSetRestorePointW(ref info, out _);
            }

            using (var srKey2 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", true))
                srKey2?.SetValue("SystemRestorePointCreationFrequency", 1440, RegistryValueKind.DWord);

            return ok;
        }
        catch
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RPINFO
    {
        public int dwEventType;
        public int dwRestorePtType;
        public long llSequenceNumber;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szDescription;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SMSTATUS
    {
        public int nStatus;
        public long llSequenceNumber;
    }

    [DllImport("srclient.dll", CharSet = CharSet.Unicode)]
    private static extern bool SRSetRestorePointW(ref RPINFO pRestorePtSpec, out SMSTATUS pSMgrStatus);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBinW(IntPtr hwnd, string? pszRootPath, uint dwFlags);

    private static class NativeMemoryPurge
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct LUID { public uint LowPart; public int HighPart; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TOKEN_PRIVILEGES { public int PrivilegeCount; public LUID Luid; public int Attributes; }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out LUID lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges,
            ref TOKEN_PRIVILEGES NewState, int BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);

        [DllImport("ntdll.dll")]
        private static extern int NtSetSystemInformation(int SystemInformationClass, ref int SystemInformation, int SystemInformationLength);

        public static int RunListCommand(int cmd)
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x0028, out var tok))
                return -1;
            try
            {
                if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out var luid))
                    return -2;
                var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = 2 };
                AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                return NtSetSystemInformation(80, ref cmd, sizeof(int));
            }
            finally
            {
                CloseHandle(tok);
            }
        }
    }

    private static class NativeServiceControl
    {
        private const uint SC_MANAGER_CONNECT = 0x0001;
        private const uint SERVICE_START = 0x0010;
        private const uint SERVICE_STOP = 0x0020;
        private const uint SERVICE_QUERY_STATUS = 0x0004;
        private const uint SERVICE_CONTROL_STOP = 0x00000001;
        private const uint SERVICE_STOPPED = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        private struct SERVICE_STATUS
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenSCManagerW(string? lpMachineName, string? lpDatabaseName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenServiceW(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool StartServiceW(IntPtr hService, int dwNumServiceArgs, IntPtr lpServiceArgVectors);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool ControlService(IntPtr hService, uint dwControl, out SERVICE_STATUS lpServiceStatus);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatus(IntPtr hService, out SERVICE_STATUS lpServiceStatus);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool CloseServiceHandle(IntPtr hSCObject);

        public static void StartService(string serviceName)
        {
            var scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) return;
            try
            {
                var svc = OpenServiceW(scm, serviceName, SERVICE_START | SERVICE_QUERY_STATUS);
                if (svc == IntPtr.Zero) return;
                try { StartServiceW(svc, 0, IntPtr.Zero); }
                finally { CloseServiceHandle(svc); }
            }
            finally { CloseServiceHandle(scm); }
        }

        public static void StopService(string serviceName, int waitMs = 4000)
        {
            var scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
            if (scm == IntPtr.Zero) return;
            try
            {
                var svc = OpenServiceW(scm, serviceName, SERVICE_STOP | SERVICE_QUERY_STATUS);
                if (svc == IntPtr.Zero) return;
                try
                {
                    if (!ControlService(svc, SERVICE_CONTROL_STOP, out _))
                        return;
                    var sw = Stopwatch.StartNew();
                    while (sw.ElapsedMilliseconds < waitMs)
                    {
                        if (QueryServiceStatus(svc, out var st) && st.dwCurrentState == SERVICE_STOPPED)
                            break;
                        Thread.Sleep(120);
                    }
                }
                finally { CloseServiceHandle(svc); }
            }
            finally { CloseServiceHandle(scm); }
        }

        public static void RestartService(string serviceName)
        {
            StopService(serviceName, waitMs: 3500);
            StartService(serviceName);
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9._-]+$")]
    private static partial Regex SafeAppxPatternRegex();

    [GeneratedRegex(@"^\\[A-Za-z0-9 _\\.{}-]+$")]
    private static partial Regex SafeTaskPathRegex();

    [GeneratedRegex(@"[;&|`$<>""]")]
    private static partial Regex UnsafeTaskCharRegex();

    [GeneratedRegex(@"[^0-9A-Fa-f]")]
    private static partial Regex NonHexRegex();

    [GeneratedRegex(@"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})")]
    private static partial Regex GuidExtractRegex();
}
