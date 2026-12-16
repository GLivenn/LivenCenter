using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using LivenCenter.Module.Boost.Models;
using Microsoft.Win32;

namespace LivenCenter.Module.Boost.Services;

/// <summary>
/// Read-only hardware, OS build, and registry state inspector.
/// Runs cleanly without UAC elevation so users can review every tweak and its live status before applying anything.
/// </summary>
public sealed partial class SystemInspector
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInformation
    {
        public uint cb;
        public nuint CommitTotal;
        public nuint CommitLimit;
        public nuint CommitPeak;
        public nuint PhysicalTotal;
        public nuint PhysicalAvailable;
        public nuint SystemCache;
        public nuint KernelTotal;
        public nuint KernelPaged;
        public nuint KernelNonpaged;
        public nuint PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool K32GetPerformanceInfo(out PerformanceInformation pi, uint cb);

    public static LiveMemorySnapshot ReadLiveMemoryInfo()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var cb = (uint)Marshal.SizeOf<PerformanceInformation>();
                if (K32GetPerformanceInfo(out var pi, cb) && pi.PageSize > 0)
                {
                    var pageSize = (double)pi.PageSize;
                    var totalMb = (long)Math.Round((double)pi.PhysicalTotal * pageSize / (1024.0 * 1024.0));
                    var availMb = (long)Math.Round((double)pi.PhysicalAvailable * pageSize / (1024.0 * 1024.0));
                    var usedMb = Math.Max(0, totalMb - availMb);
                    var rawCacheMb = (long)Math.Round((double)pi.SystemCache * pageSize / (1024.0 * 1024.0));
                    var cachedMb = Math.Clamp(rawCacheMb, 0, availMb);
                    var freeMb = Math.Max(0, availMb - cachedMb);
                    return new LiveMemorySnapshot(totalMb, usedMb, cachedMb, availMb, freeMb);
                }
            }
            catch { }

            try
            {
                var mem = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
                if (GlobalMemoryStatusEx(ref mem))
                {
                    var totalMb = (long)Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0));
                    var availMb = (long)Math.Round(mem.ullAvailPhys / (1024.0 * 1024.0));
                    var usedMb = Math.Max(0, totalMb - availMb);
                    return new LiveMemorySnapshot(totalMb, usedMb, 0, availMb, availMb);
                }
            }
            catch { }
        }

        return new LiveMemorySnapshot(0, 0, 0, 0, 0);
    }

    public SystemEnvironmentInfo Inspect()
    {
        var info = new SystemEnvironmentInfo
        {
            IsArm64 = RuntimeInformation.OSArchitecture == Architecture.Arm64,
            IsRunningAsAdmin = CheckIsAdministrator()
        };

        ReadOsVersion(info);
        ReadHardwareBasics(info);
        ReadGpuAndMsiStatus(info);
        ReadPowerAndFlags(info);
        return info;
    }

    public static bool CheckIsAdministrator()
    {
        if (!OperatingSystem.IsWindows())
            return false;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool DetectDualCcdRyzenX3d(string? cpuName)
    {
        if (string.IsNullOrWhiteSpace(cpuName))
            return false;
        return DualCcdX3dRegex().IsMatch(cpuName);
    }

    private static void ReadOsVersion(SystemEnvironmentInfo info)
    {
        try
        {
            var buildStr = ReadRegistryString("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild")
                           ?? ReadRegistryString("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber");
            if (int.TryParse(buildStr, out var build))
                info.BuildNumber = build;

            info.DisplayVersion = ReadRegistryString("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion")
                                  ?? ReadRegistryString("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ReleaseId")
                                  ?? string.Empty;

            var osPrefix = info.BuildNumber >= 22000 ? "Windows 11" : "Windows 10";
            info.OsDisplayName = string.IsNullOrWhiteSpace(info.DisplayVersion)
                ? $"{osPrefix} (Build {info.BuildNumber})"
                : $"{osPrefix} {info.DisplayVersion} (Build {info.BuildNumber})";
        }
        catch { }
    }

    private static void ReadHardwareBasics(SystemEnvironmentInfo info)
    {
        try
        {
            if (GetSystemPowerStatus(out var power))
            {
                // BatteryFlag 128 = No system battery; 255 = Unknown status
                info.IsLaptop = power.BatteryFlag != 128 && power.BatteryFlag != 255;
            }
        }
        catch { }

        try
        {
            var memSnap = ReadLiveMemoryInfo();
            if (memSnap.TotalMb > 0)
            {
                info.TotalRamMb = memSnap.TotalMb;
                info.AvailableRamMb = memSnap.AvailableMb;
                info.CachedRamMb = memSnap.CachedMb;
                info.TotalRamGb = Math.Round(memSnap.TotalMb / 1024.0, 1);
                info.AvailableRamGb = Math.Round(memSnap.AvailableMb / 1024.0, 1);
            }
        }
        catch { }

        try
        {
            var cpu = ReadRegistryString("HKLM", @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
            if (!string.IsNullOrWhiteSpace(cpu))
            {
                info.CpuName = Regex.Replace(cpu.Trim(), @"\s+", " ");
                info.IsDualCcdRyzenX3d = DetectDualCcdRyzenX3d(info.CpuName);
            }
        }
        catch { }

        // Fast non-elevated SSD heuristic from Disk\Enum registry (NVMe / SSD markers)
        try
        {
            using var diskEnum = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Disk\Enum");
            if (diskEnum != null)
            {
                var d0 = diskEnum.GetValue("0")?.ToString() ?? string.Empty;
                info.IsSystemSsd = d0.Contains("NVME", StringComparison.OrdinalIgnoreCase) ||
                                   d0.Contains("SSD", StringComparison.OrdinalIgnoreCase) ||
                                   d0.Contains("SOLID", StringComparison.OrdinalIgnoreCase) ||
                                   !d0.Contains("HDD", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { }
    }

    private static void ReadGpuAndMsiStatus(SystemEnvironmentInfo info)
    {
        try
        {
            // Display adapters class GUID
            using var displayClass = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (displayClass != null)
            {
                foreach (var sub in displayClass.GetSubKeyNames())
                {
                    if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                    using var card = displayClass.OpenSubKey(sub);
                    var desc = card?.GetValue("DriverDesc")?.ToString();
                    if (string.IsNullOrWhiteSpace(desc) || desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase))
                        continue;

                    // Prefer dedicated NVIDIA/AMD/Intel Arc over generic integrated when multiple exist
                    var isDiscrete = desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                                     desc.Contains("GeForce", StringComparison.OrdinalIgnoreCase) ||
                                     desc.Contains("Radeon RX", StringComparison.OrdinalIgnoreCase) ||
                                     desc.Contains("Arc", StringComparison.OrdinalIgnoreCase);

                    if (info.GpuName == "Unknown GPU" || isDiscrete)
                        info.GpuName = desc.Trim();
                }
            }

            // Locate primary PCI GPU node using Display ClassGUID (works even when Class string is empty on AMD/NVIDIA drivers!)
            const string displayClassGuid = "{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI");
            if (pci != null)
            {
                foreach (var venDev in pci.GetSubKeyNames())
                {
                    if (!venDev.StartsWith("VEN_10DE", StringComparison.OrdinalIgnoreCase) &&
                        !venDev.StartsWith("VEN_1002", StringComparison.OrdinalIgnoreCase) &&
                        !venDev.StartsWith("VEN_8086", StringComparison.OrdinalIgnoreCase))
                        continue;

                    using var devKey = pci.OpenSubKey(venDev);
                    if (devKey == null) continue;
                    foreach (var inst in devKey.GetSubKeyNames())
                    {
                        using var instKey = devKey.OpenSubKey(inst);
                        var cls = instKey?.GetValue("Class")?.ToString();
                        var clsGuid = instKey?.GetValue("ClassGUID")?.ToString();
                        var isDisplay = string.Equals(cls, "Display", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(clsGuid, displayClassGuid, StringComparison.OrdinalIgnoreCase);
                        if (!isDisplay)
                            continue;

                        var desc = instKey?.GetValue("DeviceDesc")?.ToString() ?? string.Empty;
                        var msiPath = $@"SYSTEM\CurrentControlSet\Enum\PCI\{venDev}\{inst}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties";
                        using var msiKey = Registry.LocalMachine.OpenSubKey(msiPath);
                        var msiSupported = msiKey?.GetValue("MSISupported");

                        var isDiscreteVen = venDev.StartsWith("VEN_10DE", StringComparison.OrdinalIgnoreCase) ||
                                            venDev.StartsWith("VEN_1002", StringComparison.OrdinalIgnoreCase);

                        if (info.PrimaryGpuPciRegistrySubKey == null || isDiscreteVen)
                        {
                            info.PrimaryGpuPciRegistrySubKey = $@"SYSTEM\CurrentControlSet\Enum\PCI\{venDev}\{inst}";
                            info.HasGpuMsiCapability = msiKey != null;
                            info.IsGpuMsiEnabled = msiSupported is int m && m == 1;
                            info.GpuVendor = venDev.StartsWith("VEN_10DE", StringComparison.OrdinalIgnoreCase) ? "NVIDIA"
                                : venDev.StartsWith("VEN_1002", StringComparison.OrdinalIgnoreCase) ? "AMD"
                                : "Intel";

                            if (info.GpuName == "Unknown GPU" && !string.IsNullOrWhiteSpace(desc))
                            {
                                var semi = desc.LastIndexOf(';');
                                info.GpuName = semi >= 0 ? desc[(semi + 1)..].Trim() : desc.Trim();
                            }
                        }
                    }
                }
            }

            if (info.GpuVendor == "Unknown")
            {
                if (info.GpuName.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) || info.GpuName.Contains("GeForce", StringComparison.OrdinalIgnoreCase))
                    info.GpuVendor = "NVIDIA";
                else if (info.GpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase) || info.GpuName.Contains("Radeon", StringComparison.OrdinalIgnoreCase))
                    info.GpuVendor = "AMD";
                else if (info.GpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase))
                    info.GpuVendor = "Intel";
            }
        }
        catch { }
    }

    private static void ReadPowerAndFlags(SystemEnvironmentInfo info)
    {
        // Active power scheme via powercfg (fast, no UAC needed)
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", "/getactivescheme")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc != null)
            {
                var output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(2000);
                var guidMatch = GuidRegex().Match(output);
                if (guidMatch.Success)
                {
                    info.ActivePowerPlanGuid = guidMatch.Value;
                    info.IsUltimatePowerPlanActive = output.Contains("e9a42b02-d5df-448d-aa00-03f14749eb61", StringComparison.OrdinalIgnoreCase) ||
                                                     output.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) ||
                                                     output.Contains("Максимальная", StringComparison.OrdinalIgnoreCase);
                }

                var parenMatch = PowerPlanNameRegex().Match(output);
                if (parenMatch.Success)
                    info.ActivePowerPlanName = parenMatch.Groups[1].Value.Trim();
            }
        }
        catch { }

        var hibReg = ReadRegistryDWord("HKLM", @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled");
        info.IsHibernationEnabled = hibReg == 1 || File.Exists(@"C:\hiberfil.sys");

        var vbs = ReadRegistryDWord("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity");
        var hvci = ReadRegistryDWord("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
        info.IsVbsEnabled = vbs == 1 || hvci == 1;

        var hagsReg = ReadRegistryDWord("HKLM", @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
        info.IsHagsSupported = info.BuildNumber >= 19041 && hagsReg.HasValue;
        info.IsHagsEnabled = hagsReg == 2;

        // Real probe for Xbox Game Bar package installation (fast HKCU/HKLM registry check, zero PowerShell delay!)
        info.IsXboxGameBarInstalled = ProbeAppxInstalledFast("Microsoft.XboxGamingOverlay");

        // Real probe for actual Windows window/taskbar animations (matches what user visually sees!)
        var minAnim = ReadRegistryString("HKCU", @"Control Panel\Desktop\WindowMetrics", "MinAnimate");
        var tbAnim = ReadRegistryDWord("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations");
        info.AreWindowAnimationsEnabled = minAnim != "0" || tbAnim != 0;

        var gameMode = ReadRegistryDWord("HKCU", @"SOFTWARE\Microsoft\GameBar", "AutoGameModeEnabled");
        info.IsGameModeEnabled = gameMode == null || gameMode == 1;

        info.Win32PrioritySeparationValue = ReadRegistryDWord("HKLM", @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation") ?? 2;

        // Real probe for Core Parking (AC index == 0x64 => 100%)
        info.IsCoreParkingDisabled = QueryPowerCfgAcValue("SUB_PROCESSOR", "CPMINCORES") == 100;

        // Real probe for PCIe ASPM & USB Selective Suspend (both AC == 0)
        var pcieVal = QueryPowerCfgAcValue("501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5");
        var usbVal = QueryPowerCfgAcValue("2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226");
        info.IsPcieUsbPowerSavingDisabled = pcieVal == 0 && usbVal == 0;

        // Real probe for Windows Update Pause (future expiry date OR AUOptions == 2)
        var pauseExpiryRaw = ReadRegistryString("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseUpdatesExpiryTime")
            ?? ReadRegistryString("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseQualityUpdatesEndTime")
            ?? ReadRegistryString("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseFeatureUpdatesEndTime");
        var auOpts = ReadRegistryDWord("HKLM", @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions");
        if (!string.IsNullOrWhiteSpace(pauseExpiryRaw) &&
            DateTimeOffset.TryParse(pauseExpiryRaw, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedExp))
        {
            info.WindowsUpdatePauseExpiryUtc = parsedExp.UtcDateTime;
        }
        info.IsWindowsUpdatePaused =
            (info.WindowsUpdatePauseExpiryUtc.HasValue && info.WindowsUpdatePauseExpiryUtc.Value > DateTime.UtcNow) ||
            auOpts == 2;

        // Real probe for Windows Defender availability & Quiet tuning
        var defenderStart = ReadServiceStartType("WinDefend");
        info.IsDefenderServicePresent = defenderStart.HasValue && defenderStart.Value != 4;
        var scanCpu = ReadRegistryDWord("HKLM", @"SOFTWARE\Microsoft\Windows Defender\Scan", "AvgCPULoadFactor")
                      ?? ReadRegistryDWord("HKLM", @"SOFTWARE\Policies\Microsoft\Windows Defender\Scan", "AvgCPULoadFactor");
        var maps = ReadRegistryDWord("HKLM", @"SOFTWARE\Microsoft\Windows Defender\Spynet", "SpyNetReporting")
                   ?? ReadRegistryDWord("HKLM", @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "SpyNetReporting");
        info.IsDefenderQuietApplied = info.IsDefenderServicePresent && scanCpu is > 0 and <= 20 && (maps == null || maps == 0);

        // Real probe for physical NIC power-saving properties
        ProbeNicPowerSaving(info);

        // Real probe for presence of all services referenced in catalog
        foreach (var svc in new[] { "DiagTrack", "dmwappushservice", "WerSvc", "SysMain", "WSearch", "Spooler", "ShellHWDetection", "WinDefend", "wuauserv", "MapsBroker", "NvTelemetryContainer", "lfsvc" })
        {
            if (ReadServiceStartType(svc).HasValue)
                info.PresentServices.Add(svc);
        }

        // Real probe for key Windows Telemetry Scheduled Tasks (locale-independent XML check!)
        var keyTelemetryTasks = new[]
        {
            @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
            @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
            @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
            @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector"
        };
        var foundTelTasks = 0;
        var disabledTelTasks = 0;
        foreach (var tp in keyTelemetryTasks)
        {
            var st = IsScheduledTaskEnabled(tp);
            if (!st.HasValue) continue;
            foundTelTasks++;
            if (!st.Value) disabledTelTasks++;
        }
        info.AreTelemetryTasksDisabled = foundTelTasks > 0 && disabledTelTasks >= Math.Ceiling(foundTelTasks * 0.75);

        // Real probe for NVIDIA Telemetry (only available on NVIDIA GPUs with NvTelemetryContainer installed)
        var nvStart = ReadServiceStartType("NvTelemetryContainer");
        info.HasNvidiaTelemetry = info.GpuVendor.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase) && nvStart.HasValue;
        info.IsNvidiaTelemetryDisabled = info.HasNvidiaTelemetry && nvStart == 4;
    }

    public static bool? IsScheduledTaskEnabled(string taskPath)
    {
        if (string.IsNullOrWhiteSpace(taskPath))
            return null;
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{taskPath}\" /XML")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(1500) || proc.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
                return null;

            return !output.Contains("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return null;
        }
    }

    private static bool ProbeAppxInstalledFast(string packagePrefix)
    {
        try
        {
            using var repo = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            if (repo != null)
            {
                foreach (var name in repo.GetSubKeyNames())
                {
                    if (name.StartsWith(packagePrefix, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
        }
        catch { }

        return true;
    }

    private static int? QueryPowerCfgAcValue(string subGroup, string setting)
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", $"/query SCHEME_CURRENT {subGroup} {setting}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(1500);
            // Localized Windows output still prints "0x00000064" on the first AC setting line!
            var matches = HexIndexRegex().Matches(output);
            if (matches.Count > 0 && int.TryParse(matches[0].Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out var acVal))
                return acVal;
        }
        catch { }
        return null;
    }

    private static void ProbeNicPowerSaving(SystemEnvironmentInfo info)
    {
        try
        {
            using var netClass = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4D36E972-E325-11CE-BFC1-08002BE10318}");
            if (netClass == null) return;
            var keywords = new[] { "*EEE", "EEE", "EnableGreenEthernet", "AdvancedEEE", "ULPMode", "PowerSavingMode", "NicAutoPowerSaver", "*SelectiveSuspend" };
            int foundProps = 0;
            int disabledProps = 0;

            foreach (var sub in netClass.GetSubKeyNames())
            {
                if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                using var nic = netClass.OpenSubKey(sub);
                var matchId = nic?.GetValue("MatchingDeviceId")?.ToString() ?? string.Empty;
                if (!matchId.StartsWith("PCI\\", StringComparison.OrdinalIgnoreCase) &&
                    !matchId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase))
                    continue;

                foreach (var kw in keywords)
                {
                    var val = nic?.GetValue(kw)?.ToString();
                    if (val == null) continue;
                    foundProps++;
                    if (val == "0") disabledProps++;
                }
            }

            info.HasPhysicalNicPowerSavingProps = foundProps > 0;
            info.IsNicPowerSavingDisabled = foundProps > 0 && disabledProps >= Math.Ceiling(foundProps * 0.7);
        }
        catch { }
    }

    public (bool Supported, string ReasonRu, string ReasonEn) EvaluateSupport(TweakDefinition tweak, SystemEnvironmentInfo env)
    {
        if (tweak.SkipOnArm64 && env.IsArm64)
            return (false, "Недоступно на архитектуре ARM64", "Not available on ARM64");

        if (tweak.MinBuild > 0 && env.BuildNumber > 0 && env.BuildNumber < tweak.MinBuild)
        {
            var verLabel = tweak.MinBuild >= 22000 ? $"Windows 11 (Build {tweak.MinBuild}+)" : $"Windows Build {tweak.MinBuild}+";
            return (false, $"Требуется {verLabel} (у вас Build {env.BuildNumber})", $"Requires {verLabel} (current: Build {env.BuildNumber})");
        }

        if (tweak.CapabilityCheck != null)
        {
            var cap = tweak.CapabilityCheck(env);
            if (!cap.Supported)
                return cap;
        }

        // Check if every service targeted by this tweak actually exists on this Windows installation
        var svcOps = tweak.Operations.Where(o => o.Kind == BoostOperationKind.ServiceStartType && !string.IsNullOrWhiteSpace(o.ServiceName)).ToList();
        if (svcOps.Count > 0 && env.PresentServices.Count > 0)
        {
            var anyPresent = svcOps.Any(o => env.PresentServices.Contains(o.ServiceName!));
            if (!anyPresent)
            {
                var names = string.Join(", ", svcOps.Select(o => o.ServiceName));
                return (false, $"Служба ({names}) отсутствует в текущей редакции Windows", $"Service ({names}) is not present in this Windows installation");
            }
        }

        return (true, string.Empty, string.Empty);
    }

    public bool IsTweakCurrentlyApplied(TweakDefinition tweak, SystemEnvironmentInfo env)
    {
        if (tweak.CustomProbe != null)
        {
            try { return tweak.CustomProbe(env); }
            catch { return false; }
        }

        var checkable = tweak.Operations
            .Where(o => o.Kind is BoostOperationKind.RegistrySet or BoostOperationKind.ServiceStartType)
            .ToList();

        if (checkable.Count == 0)
            return false;

        var matched = 0;
        var total = 0;
        foreach (var op in checkable)
        {
            if (op.DesktopOnly && env.IsLaptop)
                continue;

            total++;
            if (op.Kind == BoostOperationKind.ServiceStartType && !string.IsNullOrWhiteSpace(op.ServiceName))
            {
                var start = ReadServiceStartType(op.ServiceName);
                if (start == op.ApplyStartType)
                    matched++;
            }
            else if (op.Kind == BoostOperationKind.RegistrySet &&
                     !string.IsNullOrWhiteSpace(op.Hive) &&
                     !string.IsNullOrWhiteSpace(op.SubKey))
            {
                if (MatchesRegistryValue(op.Hive, op.SubKey, op.ValueName ?? string.Empty, op.ValueKind, op.ApplyValue))
                    matched++;
            }
        }

        return total > 0 && matched >= Math.Ceiling(total * 0.6);
    }

    public static bool MatchesRegistryValue(string hive, string subKey, string valueName, BoostRegValueKind kind, string? expected)
    {
        try
        {
            using var key = OpenKeyReadOnly(hive, subKey);
            if (key == null) return false;
            var raw = key.GetValue(valueName);
            if (raw == null) return false;

            return kind switch
            {
                BoostRegValueKind.DWord => ParseInt32(expected, out var expInt) && raw is int actualInt && actualInt == expInt,
                BoostRegValueKind.QWord => long.TryParse(expected, out var expLong) && raw is long actualLong && actualLong == expLong,
                BoostRegValueKind.Binary => raw is byte[] actualBytes && NormalizeHex(BitConverter.ToString(actualBytes)) == NormalizeHex(expected),
                _ => string.Equals(raw.ToString(), expected ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            };
        }
        catch
        {
            return false;
        }
    }

    public static RegistryBackupItem ReadRegistryValueForBackup(string hive, string subKey, string valueName)
    {
        var item = new RegistryBackupItem
        {
            Hive = hive,
            SubKey = subKey,
            ValueName = valueName,
            Existed = false
        };

        try
        {
            using var key = OpenKeyReadOnly(hive, subKey);
            if (key == null) return item;
            var raw = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (raw == null) return item;

            item.Existed = true;
            var rk = key.GetValueKind(valueName);
            switch (rk)
            {
                case RegistryValueKind.DWord:
                    item.Kind = BoostRegValueKind.DWord;
                    item.ValueData = Convert.ToInt32(raw).ToString();
                    break;
                case RegistryValueKind.QWord:
                    item.Kind = BoostRegValueKind.QWord;
                    item.ValueData = Convert.ToInt64(raw).ToString();
                    break;
                case RegistryValueKind.Binary:
                    item.Kind = BoostRegValueKind.Binary;
                    item.ValueData = raw is byte[] b ? Convert.ToHexString(b) : string.Empty;
                    break;
                default:
                    item.Kind = BoostRegValueKind.String;
                    item.ValueData = raw.ToString() ?? string.Empty;
                    break;
            }
        }
        catch { }

        return item;
    }

    public static int? ReadRegistryDWord(string hive, string subKey, string valueName)
    {
        try
        {
            using var key = OpenKeyReadOnly(hive, subKey);
            var val = key?.GetValue(valueName);
            return val is int i ? i : null;
        }
        catch { return null; }
    }

    public static string? ReadRegistryString(string hive, string subKey, string valueName)
    {
        try
        {
            using var key = OpenKeyReadOnly(hive, subKey);
            return key?.GetValue(valueName)?.ToString();
        }
        catch { return null; }
    }

    public static int? ReadServiceStartType(string serviceName)
        => ReadRegistryDWord("HKLM", $@"SYSTEM\CurrentControlSet\Services\{serviceName}", "Start");

    private static RegistryKey? OpenKeyReadOnly(string hive, string subKey)
    {
        var root = hive.Equals("HKCU", StringComparison.OrdinalIgnoreCase)
            ? Registry.CurrentUser
            : Registry.LocalMachine;
        return root.OpenSubKey(subKey, writable: false);
    }

    private static bool ParseInt32(string? raw, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        raw = raw.Trim();
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (uint.TryParse(raw[2..], System.Globalization.NumberStyles.HexNumber, null, out var u))
            {
                value = unchecked((int)u);
                return true;
            }
            return false;
        }

        if (uint.TryParse(raw, out var uDec))
        {
            value = unchecked((int)uDec);
            return true;
        }

        return int.TryParse(raw, out value);
    }

    private static string NormalizeHex(string? hex)
        => string.IsNullOrWhiteSpace(hex) ? string.Empty : hex.Replace("-", "").Replace(" ", "").ToUpperInvariant();

    [GeneratedRegex(@"(7900X3D|7950X3D|9900X3D|9950X3D)", RegexOptions.IgnoreCase)]
    private static partial Regex DualCcdX3dRegex();

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidRegex();

    // Matches outer parentheses cleanly even when power plan name itself contains nested parentheses like "Balanced (LLC)"!
    [GeneratedRegex(@"\((.+)\)\s*$")]
    private static partial Regex PowerPlanNameRegex();

    [GeneratedRegex(@"0x([0-9a-fA-F]{8})")]
    private static partial Regex HexIndexRegex();
}
