using System.Text.Json.Serialization;

namespace LivenCenter.Module.Boost.Models;

public enum BoostRiskLevel
{
    Safe = 0,       // Blue: safe, easily reversible, no side effects
    Moderate = 1,   // Yellow: noticeable trade-off (disables secondary Windows feature)
    Expert = 2      // Red: expert / security or hardware-sensitive
}

public enum BoostImpactLevel
{
    Low = 0,
    Medium = 1,
    High = 2
}

public enum BoostSectionGroup
{
    GamingInput = 0,    // Games, GPU, Mouse, Input, Visual FX
    SystemPower = 1,    // Power plans, SSD, Hibernation, Windows Update, Store, UWP BG, Context Menu
    Telemetry = 2,      // Telemetry, WER, Location, Cloud Sync, Edge BG, Bing, Widgets, Ads, Copilot/Recall
    ServicesNetwork = 3,// Services, FTH, Network
    Defender = 4,       // Windows Defender quiet mode (+ dedicated Exclusions & Manual Disable Guide)
    Expert = 5,         // VBS, GPU MSI Mode, MPO, UAC Secure Desktop, Win32PrioritySeparation
    Interface = 6       // Windows UI customization: Taskbar, Start Menu, File Explorer, Desktop & Windows
}

public enum BoostRegValueKind
{
    DWord = 0,
    String = 1,
    Binary = 2,
    QWord = 3
}

public enum BoostOperationKind
{
    RegistrySet = 0,
    RegistryDeleteValue = 1,
    ServiceStartType = 2,
    PowerSchemeUltimate = 3,
    PowerCoreParkingDisable = 4,
    PowerPcieUsbDisableSaving = 5,
    HibernationDisable = 6,
    SsdTrimEnable = 7,
    WindowsUpdatePause = 8,
    DefenderQuietTuning = 9,
    NetworkAdapterDisablePowerSaving = 10,
    NetworkSecurityHarden = 11,
    GpuMsiModeEnable = 12,
    ScheduledTasksDisable = 13
}

public sealed class TweakOperation
{
    public BoostOperationKind Kind { get; init; }
    public string? Hive { get; init; }          // "HKLM" | "HKCU"
    public string? SubKey { get; init; }
    public string? ValueName { get; init; }
    public BoostRegValueKind ValueKind { get; init; } = BoostRegValueKind.DWord;
    public string? ApplyValue { get; init; }    // string representation (int for DWord, hex bytes for Binary, text for String)
    public string? RevertValue { get; init; }   // null => delete value on revert when no snapshot existed
    public bool RevertDeleteValue { get; init; }
    public string? RevertDeleteSubKey { get; init; }

    // For ServiceStartType
    public string? ServiceName { get; init; }
    public int ApplyStartType { get; init; } = 4;  // 4=Disabled, 3=Manual, 2=Auto
    public int RevertStartType { get; init; } = 3;

    // For ScheduledTasksDisable
    public IReadOnlyList<string>? TaskPaths { get; init; }

    // Optional constraints
    public bool DesktopOnly { get; init; }
}

public sealed class TweakDefinition
{
    public required string Id { get; init; }
    public required BoostSectionGroup Group { get; init; }
    public required string SubGroupRu { get; init; }
    public required string SubGroupEn { get; init; }
    public required string TitleRu { get; init; }
    public required string TitleEn { get; init; }
    public required string DescriptionRu { get; init; }
    public required string DescriptionEn { get; init; }
    public required string WhatBreaksRu { get; init; }
    public required string WhatBreaksEn { get; init; }
    public required BoostImpactLevel Impact { get; init; }
    public required string ImpactTagRu { get; init; }
    public required string ImpactTagEn { get; init; }
    public required BoostRiskLevel Risk { get; init; }
    public bool RequiresReboot { get; init; }
    public bool InSafePreset { get; init; }
    public int MinBuild { get; init; }
    public bool LaptopSensitive { get; init; }
    public bool IsDualCcdX3dWarning { get; init; }
    public bool SkipOnArm64 { get; init; }
    public string SourceTag { get; init; } = "Boost"; // "BoosterX" | "LLC" | "BoosterX + LLC" | "Boost"
    public string IconKey { get; init; } = "sliders";

    public required IReadOnlyList<TweakOperation> Operations { get; init; }

    /// <summary>
    /// Probe rule used by SystemInspector to detect whether this tweak is currently applied on the machine.
    /// </summary>
    public Func<SystemEnvironmentInfo, bool>? CustomProbe { get; init; }

    /// <summary>
    /// Optional capability check returning (IsSupported, ReasonRu, ReasonEn) so tweaks that cannot
    /// be applied on this specific OS/hardware/service setup are cleanly locked with a clear explanation.
    /// </summary>
    public Func<SystemEnvironmentInfo, (bool Supported, string ReasonRu, string ReasonEn)>? CapabilityCheck { get; init; }
}

public readonly record struct LiveMemorySnapshot(
    long TotalMb,
    long UsedMb,
    long CachedMb,
    long AvailableMb,
    long FreeMb);

public enum BoostFixCategory
{
    System = 0,
    Network = 1,
    UpdatesStore = 2,
    GamingDisplay = 3,
    AudioDevices = 4,
    SecurityServices = 5
}

public sealed class BoostFixDefinition
{
    public required string Id { get; init; }
    public required BoostFixCategory Category { get; init; }
    public required string IconKey { get; init; }
    public required string TitleRu { get; init; }
    public required string TitleEn { get; init; }
    public required string DescriptionRu { get; init; }
    public required string DescriptionEn { get; init; }
    public bool RequiresAdmin { get; init; } = true;
    public bool RebootRecommended { get; init; }
}

public sealed class SystemEnvironmentInfo
{
    public string OsDisplayName { get; set; } = "Windows";
    public string DisplayVersion { get; set; } = string.Empty;
    public int BuildNumber { get; set; }
    public bool IsWindows11 => BuildNumber >= 22000;
    public bool IsWin1124H2OrNewer => BuildNumber >= 26100;
    public bool IsLaptop { get; set; }
    public bool IsSystemSsd { get; set; } = true;
    public bool IsArm64 { get; set; }
    public string CpuName { get; set; } = "Unknown CPU";
    public bool IsDualCcdRyzenX3d { get; set; }
    public string GpuName { get; set; } = "Unknown GPU";
    public string GpuVendor { get; set; } = "Unknown"; // "AMD" | "NVIDIA" | "Intel" | "Unknown"
    public string? PrimaryGpuPciRegistrySubKey { get; set; }
    public bool HasGpuMsiCapability { get; set; }
    public bool IsGpuMsiEnabled { get; set; }
    public bool IsHagsSupported { get; set; }
    public double TotalRamGb { get; set; }
    public double AvailableRamGb { get; set; }
    public long TotalRamMb { get; set; }
    public long AvailableRamMb { get; set; }
    public long CachedRamMb { get; set; }
    public long UsedRamMb => Math.Max(0, TotalRamMb - AvailableRamMb);
    public long FreeRamMb => Math.Max(0, AvailableRamMb - CachedRamMb);
    public double UsedRamGb => Math.Max(0, Math.Round(TotalRamGb - AvailableRamGb, 1));
    public int RamUsagePercent => TotalRamGb > 0 ? (int)Math.Clamp(Math.Round(100.0 * (TotalRamGb - AvailableRamGb) / TotalRamGb), 0, 100) : 0;
    public bool IsRunningAsAdmin { get; set; }
    public string ActivePowerPlanName { get; set; } = "Balanced";
    public string ActivePowerPlanGuid { get; set; } = string.Empty;
    public bool IsUltimatePowerPlanActive { get; set; }
    public bool IsCoreParkingDisabled { get; set; }
    public bool IsPcieUsbPowerSavingDisabled { get; set; }
    public bool IsHibernationEnabled { get; set; }
    public bool IsWindowsUpdatePaused { get; set; }
    public DateTime? WindowsUpdatePauseExpiryUtc { get; set; }
    public bool IsDefenderServicePresent { get; set; }
    public bool IsDefenderQuietApplied { get; set; }
    public bool HasPhysicalNicPowerSavingProps { get; set; }
    public bool IsNicPowerSavingDisabled { get; set; }
    public bool IsXboxGameBarInstalled { get; set; } = true;
    public bool AreWindowAnimationsEnabled { get; set; } = true;
    public bool IsVbsEnabled { get; set; }
    public bool IsHagsEnabled { get; set; }
    public bool IsGameModeEnabled { get; set; }
    public int Win32PrioritySeparationValue { get; set; } = 2;
    public HashSet<string> PresentServices { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool AreTelemetryTasksDisabled { get; set; }
    public bool HasNvidiaTelemetry { get; set; }
    public bool IsNvidiaTelemetryDisabled { get; set; }
}

public sealed class RegistryBackupItem
{
    public string Hive { get; set; } = "HKLM";
    public string SubKey { get; set; } = string.Empty;
    public string ValueName { get; set; } = string.Empty;
    public bool Existed { get; set; }
    public BoostRegValueKind Kind { get; set; } = BoostRegValueKind.DWord;
    public string? ValueData { get; set; }
}

public sealed class ServiceBackupItem
{
    public string ServiceName { get; set; } = string.Empty;
    public int OriginalStartType { get; set; } = 3;
}

public sealed class ScheduledTaskBackupItem
{
    public string TaskPath { get; set; } = string.Empty;
    public bool WasEnabled { get; set; } = true;
}

public sealed class RollbackSnapshot
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Label { get; set; } = string.Empty;
    public List<string> TweakIds { get; set; } = new();
    public List<RegistryBackupItem> RegistryBackups { get; set; } = new();
    public List<ServiceBackupItem> ServiceBackups { get; set; } = new();
    public List<ScheduledTaskBackupItem> ScheduledTaskBackups { get; set; } = new();
    public string? OriginalPowerPlanGuid { get; set; }
    public bool? OriginalHibernationEnabled { get; set; }
}

public sealed class BoostPersonalizationPreset
{
    public bool SystemDark { get; set; } = true;
    public bool AppsDark { get; set; } = true;
    public bool TransparencyEnabled { get; set; } = true;
    public bool AutoAccentFromWallpaper { get; set; }
    public string AccentHex { get; set; } = "#0078D4";
    public bool AccentOnStartAndTaskbar { get; set; }
    public bool AccentOnTitleBarsAndBorders { get; set; }
    public int StartLayout { get; set; }
    public bool StartShowMostUsedApps { get; set; }
    public bool StartShowRecentItems { get; set; }
    public bool StartShowRecommendations { get; set; }
    public bool StartShowAccountNotifications { get; set; }
    public bool StartShowSearchHighlights { get; set; }
    public List<Guid> StartVisibleFolders { get; set; } = new();
}

public sealed class BoostPresetFile
{
    public string Format { get; set; } = "LivenCenter.BoostPreset.v1";
    public string Name { get; set; } = "My Boost Preset";
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public List<string> EnabledTweakIds { get; set; } = new();
    public int? Win32PrioritySeparation { get; set; }
    public BoostPersonalizationPreset? Personalization { get; set; }
}

public sealed class BoostConfig
{
    public bool HasAcceptedModuleWarning { get; set; }
    public bool ExpertUnlocked { get; set; }
    public bool CreateRestorePointByDefault { get; set; } = true;
    public bool AutoBackupBeforeApply { get; set; } = true;
    public int WindowsUpdatePauseDays { get; set; } = 365;
}

public sealed class StartupEntryInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string SourceLabel { get; init; }   // "HKCU Run" | "HKLM Run" | "Run32" | "Startup Folder" | "Store App" | "Task Scheduler"
    public required string SourceKind { get; init; }    // "hkcu-run" | "hklm-run" | "hklm-run32" | "folder" | "uwp-task" | "sched-task"
    public bool IsEnabled { get; set; }
    public string? FilePath { get; init; }
    public string? RegSubKey { get; init; }
    public string? TaskPath { get; init; }
}

public sealed class CleanupCategoryInfo
{
    public required string Id { get; init; }
    public required string TitleRu { get; init; }
    public required string TitleEn { get; init; }
    public required string DescriptionRu { get; init; }
    public required string DescriptionEn { get; init; }
    public string? WarningRu { get; init; }
    public string? WarningEn { get; init; }
    public bool IsSafeQuickClean { get; init; }
    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public bool RequiresAdmin { get; init; }
}

public sealed class AppxDebloatInfo
{
    public required string Pattern { get; init; }
    public required string DisplayName { get; init; }
    public required string DescriptionRu { get; init; }
    public required string DescriptionEn { get; init; }
    public string? CautionRu { get; init; }
    public string? CautionEn { get; init; }
    public bool InOptimalPreset { get; init; }
    public string? InstalledPackageFullName { get; set; }
    public bool IsInstalled => !string.IsNullOrWhiteSpace(InstalledPackageFullName);
}

public sealed class BoostExecutionPlan
{
    public bool CreateRestorePoint { get; set; }
    public string RestorePointName { get; set; } = "LivenCenter Boost";
    public string RestorePointProgressLabel { get; set; } = "Creating Windows System Restore Point...";
    public string RestorePointSuccessLabel { get; set; } = "Windows System Restore Point created";
    public string RestorePointSkippedLabel { get; set; } = "Restore Point skipped (System Protection inactive)";
    public List<BoostPlanStep> Steps { get; set; } = new();
}

public sealed class BoostPlanStep
{
    public string Action { get; set; } = string.Empty;
    public string? DisplayLabel { get; set; }
    public string? Hive { get; set; }
    public string? SubKey { get; set; }
    public string? ValueName { get; set; }
    public string? ValueKind { get; set; }
    public string? ValueData { get; set; }
    public string? ServiceName { get; set; }
    public int IntArg { get; set; }
    public string? StringArg { get; set; }
}

public sealed class BoostExecutionResult
{
    public bool Success { get; set; }
    public bool WasCancelledByUser { get; set; }
    public bool RestorePointCreated { get; set; }
    public bool RequiresReboot { get; set; }
    public int AppliedCount { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<string> Errors { get; set; } = new();
}

public sealed class QuestionnaireAnswers
{
    public bool UsesPrinter { get; set; }
    public bool UsesXboxOrGamePass { get; set; }
    public bool UsesOneDrive { get; set; }
    public bool UsesStrictAntiCheats { get; set; } = true;
    public bool IsLaptopOnBattery { get; set; }
    public bool PauseWindowsUpdates { get; set; }
    public bool KeepVisualAnimations { get; set; }
}
