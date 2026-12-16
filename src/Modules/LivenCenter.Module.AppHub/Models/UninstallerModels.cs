namespace LivenCenter.Module.AppHub.Models;

public sealed record InstalledAppRecord(
    string KeyId,
    string DisplayName,
    string DisplayVersion,
    string Publisher,
    string InstallLocation,
    string DisplayIcon,
    string UninstallString,
    string QuietUninstallString,
    bool IsWindowsInstaller,
    long EstimatedSizeKb,
    string InstallDateRaw,
    string RegistryHiveName,
    string RegistrySubKeyPath);

public enum LeftoverKind
{
    Directory = 0,
    File = 1,
    RegistryKey = 2,
    RegistryValue = 3
}

public sealed record LeftoverCandidate(
    LeftoverKind Kind,
    string TargetPath,
    string? RegistryValueName,
    long SizeBytes,
    string ReasonRu,
    string ReasonEn,
    bool RecommendedChecked = true);

public enum UninstallModalStage
{
    Hidden = 0,
    ChooseMode = 1,
    RunningUninstaller = 2,
    ScanningLeftovers = 3,
    ReviewLeftovers = 4,
    DeletingLeftovers = 5,
    Completed = 6
}

public sealed record LeftoverCleanupResult(
    int DeletedCount,
    long FreedBytes,
    IReadOnlyList<LeftoverCandidate> AccessDeniedItems,
    IReadOnlyList<string> Errors);
