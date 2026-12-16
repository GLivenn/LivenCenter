using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LivenCenter.Module.Boost.Models;
using LivenCenter.SDK;

namespace LivenCenter.Module.Boost.Services;

/// <summary>
/// Safe, transparent execution engine for Boost tweaks, snapshots, Windows Restore Points,
/// clean rollbacks, and elevated maintenance operations using a single UAC prompt.
/// Zero Defender/Tamper-Protection bypasses, zero TrustedInstaller impersonation, zero IFEO hacks.
/// </summary>
public sealed partial class BoostEngine
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly IHostContext _host;
    private readonly BoostConfigStore _store;

    public BoostEngine(IHostContext host, BoostConfigStore store)
    {
        _host = host;
        _store = store;
    }

    /// <summary>
    /// Captures exact pre-change registry, service, power plan, and hibernation values
    /// BEFORE any modification is executed so rollback restores this PC's true original state.
    /// </summary>
    public RollbackSnapshot CaptureSnapshot(
        IReadOnlyList<(TweakDefinition Tweak, bool TargetEnable)> changes,
        SystemEnvironmentInfo env,
        int? newWin32PrioritySeparation,
        string label)
    {
        var snap = new RollbackSnapshot
        {
            Label = label,
            TweakIds = changes.Select(c => $"{c.Tweak.Id}:{(c.TargetEnable ? "on" : "off")}").ToList()
        };

        var seenReg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenSvc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void RecordReg(string hive, string subKey, string valueName)
        {
            var key = $"{hive}|{subKey}|{valueName}";
            if (!seenReg.Add(key)) return;
            snap.RegistryBackups.Add(SystemInspector.ReadRegistryValueForBackup(hive, subKey, valueName));
        }

        void RecordSvc(string serviceName)
        {
            if (!seenSvc.Add(serviceName)) return;
            var current = SystemInspector.ReadServiceStartType(serviceName);
            if (current.HasValue)
            {
                snap.ServiceBackups.Add(new ServiceBackupItem
                {
                    ServiceName = serviceName,
                    OriginalStartType = current.Value
                });
            }
        }

        foreach (var (tweak, _) in changes)
        {
            foreach (var op in tweak.Operations)
            {
                if (op.DesktopOnly && env.IsLaptop) continue;

                switch (op.Kind)
                {
                    case BoostOperationKind.RegistrySet:
                    case BoostOperationKind.RegistryDeleteValue:
                        if (!string.IsNullOrWhiteSpace(op.Hive) && !string.IsNullOrWhiteSpace(op.SubKey))
                            RecordReg(op.Hive, op.SubKey, op.ValueName ?? string.Empty);
                        break;
                    case BoostOperationKind.ServiceStartType:
                        if (!string.IsNullOrWhiteSpace(op.ServiceName))
                            RecordSvc(op.ServiceName);
                        break;
                    case BoostOperationKind.PowerSchemeUltimate:
                        if (!string.IsNullOrWhiteSpace(env.ActivePowerPlanGuid))
                            snap.OriginalPowerPlanGuid = env.ActivePowerPlanGuid;
                        break;
                    case BoostOperationKind.HibernationDisable:
                        snap.OriginalHibernationEnabled = env.IsHibernationEnabled;
                        break;
                    case BoostOperationKind.WindowsUpdatePause:
                        RecordReg("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseUpdatesExpiryTime");
                        RecordReg("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseFeatureUpdatesEndTime");
                        RecordReg("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseQualityUpdatesEndTime");
                        RecordReg("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseUpdatesStartTime");
                        RecordReg("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseFeatureUpdatesStartTime");
                        RecordReg("HKLM", @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "PauseQualityUpdatesStartTime");
                        break;
                    case BoostOperationKind.GpuMsiModeEnable:
                        if (!string.IsNullOrWhiteSpace(env.PrimaryGpuPciRegistrySubKey))
                        {
                            RecordReg("HKLM",
                                $@"{env.PrimaryGpuPciRegistrySubKey}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties",
                                "MSISupported");
                        }
                        break;
                    case BoostOperationKind.ScheduledTasksDisable:
                        if (op.TaskPaths != null)
                        {
                            foreach (var tp in op.TaskPaths)
                            {
                                if (string.IsNullOrWhiteSpace(tp)) continue;
                                var enabled = SystemInspector.IsScheduledTaskEnabled(tp);
                                if (enabled.HasValue)
                                {
                                    snap.ScheduledTaskBackups.Add(new ScheduledTaskBackupItem
                                    {
                                        TaskPath = tp,
                                        WasEnabled = enabled.Value
                                    });
                                }
                            }
                        }
                        break;
                }
            }
        }

        if (newWin32PrioritySeparation.HasValue)
            RecordReg("HKLM", @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation");

        return snap;
    }

    public async Task<(BoostExecutionResult Result, RollbackSnapshot? SavedSnapshot)> ApplyChangesAsync(
        IReadOnlyList<(TweakDefinition Tweak, bool TargetEnable)> changes,
        SystemEnvironmentInfo env,
        int? newWin32PrioritySeparation,
        bool createRestorePoint,
        bool saveRollbackSnapshot,
        int wuPauseDays,
        bool isEn = false,
        Action<int, string>? onProgress = null,
        CancellationToken ct = default)
    {
        onProgress?.Invoke(4, isEn ? "Building execution plan..." : "Подготовка плана изменений...");

        var plan = new BoostExecutionPlan
        {
            CreateRestorePoint = createRestorePoint,
            RestorePointName = $"LivenCenter Boost ({DateTime.Now:yyyy-MM-dd HH:mm})",
            RestorePointProgressLabel = isEn
                ? "Creating Windows System Restore Point..."
                : "Создание Точки восстановления Windows...",
            RestorePointSuccessLabel = isEn
                ? "Windows System Restore Point created"
                : "Точка восстановления Windows создана",
            RestorePointSkippedLabel = isEn
                ? "Restore Point skipped (System Protection inactive)"
                : "Точка восстановления пропущена (Защита системы не активна)"
        };

        var requiresReboot = false;
        foreach (var (tweak, enable) in changes)
        {
            if (tweak.RequiresReboot)
                requiresReboot = true;

            var labelPrefix = enable ? (isEn ? "Applying" : "Применение") : (isEn ? "Reverting" : "Сброс");
            var labelTitle = isEn ? tweak.TitleEn : tweak.TitleRu;
            var stepLabel = $"{labelPrefix}: {labelTitle}";

            var firstOp = true;
            foreach (var op in tweak.Operations)
            {
                if (op.DesktopOnly && env.IsLaptop) continue;
                var prevCount = plan.Steps.Count;
                AddOperationSteps(plan, op, enable, env, wuPauseDays);
                for (var i = prevCount; i < plan.Steps.Count; i++)
                {
                    if (firstOp && i == prevCount)
                    {
                        plan.Steps[i].DisplayLabel = stepLabel;
                        firstOp = false;
                    }
                }
            }
        }

        if (newWin32PrioritySeparation is 0x02 or 0x26 or 0x1A)
        {
            plan.Steps.Add(new BoostPlanStep
            {
                Action = "reg_set",
                DisplayLabel = isEn
                    ? $"Applying: Win32PrioritySeparation (0x{newWin32PrioritySeparation.Value:X2})"
                    : $"Применение: Win32PrioritySeparation (0x{newWin32PrioritySeparation.Value:X2})",
                Hive = "HKLM",
                SubKey = @"SYSTEM\CurrentControlSet\Control\PriorityControl",
                ValueName = "Win32PrioritySeparation",
                ValueKind = "DWord",
                ValueData = newWin32PrioritySeparation.Value.ToString()
            });
        }

        if (plan.Steps.Count == 0 && !createRestorePoint)
        {
            return (new BoostExecutionResult { Success = true, Message = "No changes to apply." }, null);
        }

        RollbackSnapshot? snapshot = null;
        if (saveRollbackSnapshot && (changes.Count > 0 || newWin32PrioritySeparation.HasValue))
        {
            onProgress?.Invoke(10, isEn
                ? "Saving local rollback snapshot of original keys..."
                : "Сохранение снимка исходных значений для отката...");
            snapshot = CaptureSnapshot(changes, env, newWin32PrioritySeparation,
                $"{changes.Count} tweak(s) · {DateTime.Now:dd.MM HH:mm}");
        }

        var result = await ExecutePlanAsync(plan, isEn, onProgress, ct).ConfigureAwait(false);
        result.RequiresReboot = requiresReboot;

        if (result.Success && snapshot != null)
        {
            _store.SaveSnapshot(snapshot);
            onProgress?.Invoke(92, isEn
                ? $"Rollback snapshot #{snapshot.Id} saved."
                : $"Снимок отката #{snapshot.Id} сохранён.");
            return (result, snapshot);
        }

        return (result, null);
    }

    public Task<BoostExecutionResult> RollbackSnapshotAsync(
        RollbackSnapshot snapshot,
        bool isEn = false,
        Action<int, string>? onProgress = null,
        CancellationToken ct = default)
    {
        onProgress?.Invoke(5, isEn
            ? $"Preparing rollback for snapshot #{snapshot.Id}..."
            : $"Подготовка отката снимка #{snapshot.Id}...");

        var plan = new BoostExecutionPlan { CreateRestorePoint = false };

        foreach (var rb in snapshot.RegistryBackups)
        {
            if (!IsSafeHive(rb.Hive) || string.IsNullOrWhiteSpace(rb.SubKey))
                continue;

            var shortKey = rb.SubKey.Contains('\\') ? rb.SubKey[(rb.SubKey.LastIndexOf('\\') + 1)..] : rb.SubKey;
            var label = isEn
                ? $"Restoring registry: {shortKey}\\{rb.ValueName}"
                : $"Восстановление реестра: {shortKey}\\{rb.ValueName}";

            if (rb.Existed)
            {
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = "reg_set",
                    DisplayLabel = label,
                    Hive = rb.Hive,
                    SubKey = rb.SubKey,
                    ValueName = rb.ValueName,
                    ValueKind = rb.Kind.ToString(),
                    ValueData = rb.ValueData ?? string.Empty
                });
            }
            else
            {
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = "reg_del",
                    DisplayLabel = label,
                    Hive = rb.Hive,
                    SubKey = rb.SubKey,
                    ValueName = rb.ValueName
                });
            }
        }

        foreach (var sb in snapshot.ServiceBackups)
        {
            if (!IsSafeServiceName(sb.ServiceName)) continue;
            plan.Steps.Add(new BoostPlanStep
            {
                Action = "svc_start",
                DisplayLabel = isEn
                    ? $"Restoring service: {sb.ServiceName}"
                    : $"Восстановление службы: {sb.ServiceName}",
                ServiceName = sb.ServiceName,
                IntArg = Math.Clamp(sb.OriginalStartType, 2, 4)
            });
        }

        foreach (var tb in snapshot.ScheduledTaskBackups)
        {
            if (string.IsNullOrWhiteSpace(tb.TaskPath)) continue;
            plan.Steps.Add(new BoostPlanStep
            {
                Action = "sched_task_path_toggle",
                DisplayLabel = isEn
                    ? $"Restoring task: {tb.TaskPath}"
                    : $"Восстановление задачи: {tb.TaskPath}",
                StringArg = tb.TaskPath,
                IntArg = tb.WasEnabled ? 1 : 0
            });
        }

        if (!string.IsNullOrWhiteSpace(snapshot.OriginalPowerPlanGuid) && Guid.TryParse(snapshot.OriginalPowerPlanGuid, out _))
        {
            plan.Steps.Add(new BoostPlanStep
            {
                Action = "power_restore",
                DisplayLabel = isEn ? "Restoring previous power plan..." : "Восстановление исходной схемы питания...",
                StringArg = snapshot.OriginalPowerPlanGuid
            });
        }

        if (snapshot.OriginalHibernationEnabled.HasValue)
        {
            plan.Steps.Add(new BoostPlanStep
            {
                Action = snapshot.OriginalHibernationEnabled.Value ? "hiber_on" : "hiber_off",
                DisplayLabel = isEn ? "Restoring hibernation state..." : "Восстановление режима гибернации..."
            });
        }

        return ExecutePlanAsync(plan, isEn, onProgress, ct);
    }

    public Task<BoostExecutionResult> CreateRestorePointOnlyAsync(string name, CancellationToken ct = default)
    {
        var plan = new BoostExecutionPlan
        {
            CreateRestorePoint = true,
            RestorePointName = string.IsNullOrWhiteSpace(name) ? $"LivenCenter Boost ({DateTime.Now:yyyy-MM-dd HH:mm})" : name.Trim()
        };
        return ExecutePlanAsync(plan, ct: ct);
    }

    public Task<BoostExecutionResult> ExecuteSingleActionAsync(
        BoostPlanStep step,
        bool isEn = false,
        Action<int, string>? onProgress = null,
        CancellationToken ct = default)
    {
        var plan = new BoostExecutionPlan { CreateRestorePoint = false };
        plan.Steps.Add(step);
        return ExecutePlanAsync(plan, isEn: isEn, onProgress: onProgress, ct: ct);
    }

    public Task<BoostExecutionResult> ExecuteStepsAsync(IEnumerable<BoostPlanStep> steps, CancellationToken ct = default)
    {
        var plan = new BoostExecutionPlan { CreateRestorePoint = false };
        plan.Steps.AddRange(steps);
        return ExecutePlanAsync(plan, ct: ct);
    }

    private static void AddOperationSteps(
        BoostExecutionPlan plan,
        TweakOperation op,
        bool enable,
        SystemEnvironmentInfo env,
        int wuPauseDays)
    {
        switch (op.Kind)
        {
            case BoostOperationKind.RegistrySet:
                if (!IsSafeHive(op.Hive) || string.IsNullOrWhiteSpace(op.SubKey)) break;
                if (enable)
                {
                    plan.Steps.Add(new BoostPlanStep
                    {
                        Action = "reg_set",
                        Hive = op.Hive,
                        SubKey = op.SubKey,
                        ValueName = op.ValueName ?? string.Empty,
                        ValueKind = op.ValueKind.ToString(),
                        ValueData = op.ApplyValue ?? string.Empty
                    });
                }
                else if (op.RevertDeleteValue || op.RevertValue == null)
                {
                    plan.Steps.Add(new BoostPlanStep
                    {
                        Action = "reg_del",
                        Hive = op.Hive,
                        SubKey = op.SubKey,
                        ValueName = op.ValueName ?? string.Empty
                    });
                }
                else
                {
                    plan.Steps.Add(new BoostPlanStep
                    {
                        Action = "reg_set",
                        Hive = op.Hive,
                        SubKey = op.SubKey,
                        ValueName = op.ValueName ?? string.Empty,
                        ValueKind = op.ValueKind.ToString(),
                        ValueData = op.RevertValue
                    });
                }
                break;

            case BoostOperationKind.ServiceStartType:
                if (!IsSafeServiceName(op.ServiceName)) break;
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = "svc_start",
                    ServiceName = op.ServiceName,
                    IntArg = enable ? op.ApplyStartType : op.RevertStartType
                });
                break;

            case BoostOperationKind.PowerSchemeUltimate:
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = enable ? "power_ultimate" : "power_restore",
                    StringArg = enable ? null : "381b4222-f694-41f0-9685-ff5bb260df2e" // Balanced GUID
                });
                break;

            case BoostOperationKind.PowerCoreParkingDisable:
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = "power_core_parking",
                    IntArg = enable ? 100 : 5
                });
                break;

            case BoostOperationKind.PowerPcieUsbDisableSaving:
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = "power_pcie_usb",
                    IntArg = enable ? 0 : 1
                });
                break;

            case BoostOperationKind.HibernationDisable:
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = enable ? "hiber_off" : "hiber_on"
                });
                break;

            case BoostOperationKind.SsdTrimEnable:
                if (enable)
                    plan.Steps.Add(new BoostPlanStep { Action = "ssd_trim" });
                break;

            case BoostOperationKind.WindowsUpdatePause:
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = enable ? "wu_pause" : "wu_resume",
                    IntArg = Math.Clamp(wuPauseDays, 7, 365)
                });
                break;

            case BoostOperationKind.DefenderQuietTuning:
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = "defender_quiet",
                    IntArg = enable ? 1 : 0
                });
                break;

            case BoostOperationKind.NetworkAdapterDisablePowerSaving:
                plan.Steps.Add(new BoostPlanStep
                {
                    Action = "net_disable_powersaving",
                    IntArg = enable ? 0 : 1
                });
                break;

            case BoostOperationKind.NetworkSecurityHarden:
                if (enable)
                    plan.Steps.Add(new BoostPlanStep { Action = "net_harden" });
                break;

            case BoostOperationKind.GpuMsiModeEnable:
                if (!string.IsNullOrWhiteSpace(env.PrimaryGpuPciRegistrySubKey))
                {
                    plan.Steps.Add(new BoostPlanStep
                    {
                        Action = "reg_set",
                        Hive = "HKLM",
                        SubKey = $@"{env.PrimaryGpuPciRegistrySubKey}\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties",
                        ValueName = "MSISupported",
                        ValueKind = "DWord",
                        ValueData = enable ? "1" : "0"
                    });
                }
                break;

            case BoostOperationKind.ScheduledTasksDisable:
                if (op.TaskPaths != null)
                {
                    foreach (var tp in op.TaskPaths)
                    {
                        if (string.IsNullOrWhiteSpace(tp)) continue;
                        plan.Steps.Add(new BoostPlanStep
                        {
                            Action = "sched_task_path_toggle",
                            StringArg = tp,
                            IntArg = enable ? 0 : 1
                        });
                    }
                }
                break;
        }
    }

    private async Task<BoostExecutionResult> ExecutePlanAsync(
        BoostExecutionPlan plan,
        bool isEn = false,
        Action<int, string>? onProgress = null,
        CancellationToken ct = default)
    {
        var token = Guid.NewGuid().ToString("N");
        var tempRoot = Path.Combine(Path.GetTempPath(), $"liven_boost_{token}");
        Directory.CreateDirectory(tempRoot);

        var planPath = Path.Combine(tempRoot, "plan.json");
        var resultPath = Path.Combine(tempRoot, "result.json");
        var progressPath = Path.Combine(tempRoot, "progress.log");
        var scriptPath = Path.Combine(tempRoot, "runner.ps1");

        try
        {
            // Write plan.json in UTF-8 without BOM; write runner.ps1 WITH UTF-8 BOM so Windows PowerShell 5.1 ALWAYS parses UTF-8 cleanly!
            await File.WriteAllTextAsync(planPath, JsonSerializer.Serialize(plan, JsonOptions), new UTF8Encoding(false), ct).ConfigureAwait(false);
            await File.WriteAllTextAsync(scriptPath, BuildHardenedRunnerScript(), new UTF8Encoding(true), ct).ConfigureAwait(false);

            var isAdmin = SystemInspector.CheckIsAdministrator();
            if (!isAdmin)
            {
                onProgress?.Invoke(14, isEn
                    ? "Waiting for administrator confirmation (UAC)..."
                    : "Ожидание подтверждения прав администратора (UAC)...");
            }
            else
            {
                onProgress?.Invoke(16, isEn
                    ? "Starting elevated system runner..."
                    : "Запуск системного исполнителя...");
            }

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\" -PlanPath \"{planPath}\" -ResultPath \"{resultPath}\" -ProgressPath \"{progressPath}\"",
                UseShellExecute = !isAdmin,
                CreateNoWindow = isAdmin,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            if (!isAdmin)
                psi.Verb = "runas";

            Process? proc;
            try
            {
                proc = Process.Start(psi);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                return new BoostExecutionResult
                {
                    Success = false,
                    WasCancelledByUser = true,
                    Message = "UAC prompt was cancelled by user."
                };
            }

            if (proc == null)
                return new BoostExecutionResult { Success = false, Message = "Failed to launch elevated helper." };

            var exitCode = -1;
            using (proc)
            {
                var readLines = 0;
                var totalSteps = Math.Max(1, plan.Steps.Count + (plan.CreateRestorePoint ? 1 : 0));

                void DrainProgress()
                {
                    if (onProgress == null || !File.Exists(progressPath)) return;
                    try
                    {
                        using var fs = new FileStream(progressPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        using var sr = new StreamReader(fs, Encoding.UTF8);
                        var allLines = new List<string>();
                        while (sr.ReadLine() is { } ln)
                            allLines.Add(ln);

                        while (readLines < allLines.Count)
                        {
                            var line = allLines[readLines++];
                            if (string.IsNullOrWhiteSpace(line)) continue;
                            var parts = line.Split('|', 3);
                            if (parts.Length == 3 && int.TryParse(parts[0], out var idx) && int.TryParse(parts[1], out var tot))
                            {
                                var denom = Math.Max(1, tot > 0 ? tot : totalSteps);
                                var pct = 18 + (int)Math.Round(70.0 * Math.Clamp(idx, 0, denom) / denom);
                                onProgress(Math.Clamp(pct, 18, 90), parts[2]);
                            }
                            else
                            {
                                onProgress(Math.Clamp(18 + readLines * 3, 18, 88), line);
                            }
                        }
                    }
                    catch { }
                }

                while (!proc.HasExited)
                {
                    DrainProgress();
                    await Task.Delay(75, ct).ConfigureAwait(false);
                }

                await proc.WaitForExitAsync(ct).ConfigureAwait(false);
                exitCode = proc.ExitCode;
                DrainProgress();
            }

            if (File.Exists(resultPath))
            {
                var raw = await File.ReadAllTextAsync(resultPath, ct).ConfigureAwait(false);
                var parsed = JsonSerializer.Deserialize<BoostExecutionResult>(raw, JsonOptions);
                if (parsed != null)
                {
                    _host.LogInfo("Boost", $"Executed plan: applied={parsed.AppliedCount}, restorePoint={parsed.RestorePointCreated}, errors={parsed.Errors.Count}");
                    return parsed;
                }
            }

            var failMsg = isEn
                ? $"Elevated helper exited with code {exitCode} without producing a report."
                : $"Системный исполнитель завершился с кодом {exitCode} без отчёта (проверьте права администратора или антивирус).";
            _host.LogError("Boost", failMsg);
            return new BoostExecutionResult
            {
                Success = false,
                Message = failMsg,
                Errors = { failMsg }
            };
        }
        catch (Exception ex)
        {
            _host.LogError("Boost", "Plan execution failed", ex);
            return new BoostExecutionResult
            {
                Success = false,
                Message = ex.Message,
                Errors = { ex.Message }
            };
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, recursive: true);
            }
            catch { }
        }
    }

    public static bool IsSafeHive(string? hive)
        => string.Equals(hive, "HKLM", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(hive, "HKCU", StringComparison.OrdinalIgnoreCase);

    public static bool IsSafeServiceName(string? name)
        => !string.IsNullOrWhiteSpace(name) && SafeServiceNameRegex().IsMatch(name);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{2,64}$")]
    private static partial Regex SafeServiceNameRegex();

    public static string BuildHardenedRunnerScript()
    {
        return """
param(
    [Parameter(Mandatory=$true)][string]$PlanPath,
    [Parameter(Mandatory=$true)][string]$ResultPath,
    [string]$ProgressPath = ""
)

$ErrorActionPreference = 'Continue'
$errors = New-Object System.Collections.Generic.List[string]
$applied = 0
$rpCreated = $false
$totalProgressUnits = 1
$progressIndex = 0
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Write-LiveProgress([string]$msg) {
    if (-not [string]::IsNullOrWhiteSpace($ProgressPath) -and -not [string]::IsNullOrWhiteSpace($msg)) {
        try {
            [System.IO.File]::AppendAllText($ProgressPath, "$progressIndex|$totalProgressUnits|$msg`n", $utf8NoBom)
        } catch {}
    }
}

function Write-FinalResult([bool]$ok, [string]$msg) {
    $outObj = [PSCustomObject]@{
        Success = $ok
        WasCancelledByUser = $false
        RestorePointCreated = $rpCreated
        RequiresReboot = $false
        AppliedCount = $applied
        Message = $msg
        Errors = @($errors)
    }
    $jsonText = $outObj | ConvertTo-Json -Depth 5
    [System.IO.File]::WriteAllText($ResultPath, $jsonText, $utf8NoBom)
}

try {
    $planRaw = [System.IO.File]::ReadAllText($PlanPath, $utf8NoBom)
    $plan = $planRaw | ConvertFrom-Json
    $stepCount = if ($null -ne $plan.Steps) { $plan.Steps.Count } else { 0 }
    $totalProgressUnits = $stepCount + $(if ($plan.CreateRestorePoint) { 1 } else { 0 })
    if ($totalProgressUnits -lt 1) { $totalProgressUnits = 1 }

function Get-RegRoot([string]$hive) {
    if ($hive -eq 'HKCU') { return [Microsoft.Win32.Registry]::CurrentUser }
    if ($hive -eq 'HKLM') { return [Microsoft.Win32.Registry]::LocalMachine }
    throw "Unsupported registry hive: $hive"
}

function Set-RegVal($step) {
    $root = Get-RegRoot $step.Hive
    $key = $root.CreateSubKey($step.SubKey, $true)
    if ($null -eq $key) { throw "Cannot open registry key: $($step.Hive)\$($step.SubKey)" }
    try {
        $kind = $step.ValueKind
        switch ($kind) {
            'DWord' {
                $raw = [string]$step.ValueData
                if ($raw.StartsWith('0x', [System.StringComparison]::OrdinalIgnoreCase)) {
                    $u = [Convert]::ToUInt32($raw.Substring(2), 16)
                    $val = [BitConverter]::ToInt32([BitConverter]::GetBytes($u), 0)
                } else {
                    $l = [Int64]$raw
                    $val = [BitConverter]::ToInt32([BitConverter]::GetBytes($l), 0)
                }
                $key.SetValue($step.ValueName, $val, [Microsoft.Win32.RegistryValueKind]::DWord)
            }
            'QWord' {
                $key.SetValue($step.ValueName, [Int64]$step.ValueData, [Microsoft.Win32.RegistryValueKind]::QWord)
            }
            'Binary' {
                $hex = ([string]$step.ValueData) -replace '[^0-9A-Fa-f]', ''
                $bytes = New-Object byte[] ($hex.Length / 2)
                for ($i = 0; $i -lt $bytes.Length; $i++) {
                    $bytes[$i] = [Convert]::ToByte($hex.Substring($i * 2, 2), 16)
                }
                $key.SetValue($step.ValueName, $bytes, [Microsoft.Win32.RegistryValueKind]::Binary)
            }
            default {
                $key.SetValue($step.ValueName, [string]$step.ValueData, [Microsoft.Win32.RegistryValueKind]::String)
            }
        }
    } finally {
        $key.Dispose()
    }
}

function Remove-RegVal($step) {
    $root = Get-RegRoot $step.Hive
    $key = $root.OpenSubKey($step.SubKey, $true)
    if ($null -ne $key) {
        try { $key.DeleteValue($step.ValueName, $false) } finally { $key.Dispose() }
    }
}

function Create-NativeRestorePoint([string]$desc) {
    try {
        $srKey = [Microsoft.Win32.Registry]::LocalMachine.CreateSubKey('SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore', $true)
        if ($srKey) {
            $srKey.SetValue('SystemRestorePointCreationFrequency', 0, [Microsoft.Win32.RegistryValueKind]::DWord)
            $srKey.Dispose()
        }
        try { Enable-ComputerRestore -Drive "$env:SystemDrive\" -ErrorAction SilentlyContinue } catch {}

        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class LivenSrNative {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct RPINFO {
        public int dwEventType;
        public int dwRestorePtType;
        public long llSequenceNumber;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szDescription;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct SMSTATUS {
        public int nStatus;
        public long llSequenceNumber;
    }
    [DllImport("srclient.dll", CharSet = CharSet.Unicode)]
    public static extern bool SRSetRestorePointW(ref RPINFO pRestorePtSpec, out SMSTATUS pSMgrStatus);
    public static bool Create(string name) {
        var info = new RPINFO { dwEventType = 100, dwRestorePtType = 0, llSequenceNumber = 0, szDescription = name };
        SMSTATUS st;
        if (!SRSetRestorePointW(ref info, out st)) return false;
        info.dwEventType = 101;
        info.llSequenceNumber = st.llSequenceNumber;
        return SRSetRestorePointW(ref info, out st);
    }
}
"@ -ErrorAction Stop

        $ok = [LivenSrNative]::Create($desc)
        $srKey2 = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore', $true)
        if ($srKey2) {
            $srKey2.SetValue('SystemRestorePointCreationFrequency', 1440, [Microsoft.Win32.RegistryValueKind]::DWord)
            $srKey2.Dispose()
        }
        return $ok
    } catch {
        return $false
    }
}

if ($plan.CreateRestorePoint) {
    $rpStartLabel = if (-not [string]::IsNullOrWhiteSpace($plan.RestorePointProgressLabel)) { $plan.RestorePointProgressLabel } else { "Creating Windows System Restore Point..." }
    Write-LiveProgress $rpStartLabel
    $rpCreated = Create-NativeRestorePoint $plan.RestorePointName
    $progressIndex++
    if ($rpCreated) {
        $rpOkLabel = if (-not [string]::IsNullOrWhiteSpace($plan.RestorePointSuccessLabel)) { $plan.RestorePointSuccessLabel } else { "Windows System Restore Point created" }
        Write-LiveProgress $rpOkLabel
    } else {
        $rpSkipLabel = if (-not [string]::IsNullOrWhiteSpace($plan.RestorePointSkippedLabel)) { $plan.RestorePointSkippedLabel } else { "Restore Point skipped" }
        Write-LiveProgress $rpSkipLabel
    }
}

foreach ($step in $plan.Steps) {
    if (-not [string]::IsNullOrWhiteSpace($step.DisplayLabel)) {
        Write-LiveProgress $step.DisplayLabel
    }
    $progressIndex++
    try {
        switch ($step.Action) {
            'reg_set' {
                Set-RegVal $step
                $applied++
            }
            'reg_del' {
                Remove-RegVal $step
                $applied++
            }
            'svc_start' {
                $svcName = $step.ServiceName
                if ($svcName -notmatch '^[A-Za-z0-9_-]{2,64}$') { throw "Invalid service name" }
                $st = [int]$step.IntArg
                $svcKey = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\$svcName", $true)
                if ($svcKey) {
                    try { $svcKey.SetValue('Start', $st, [Microsoft.Win32.RegistryValueKind]::DWord) } finally { $svcKey.Dispose() }
                    if ($st -eq 4) { Stop-Service -Name $svcName -Force -ErrorAction SilentlyContinue }
                    elseif ($st -eq 2) { Start-Service -Name $svcName -ErrorAction SilentlyContinue }
                    $applied++
                }
            }
            'power_ultimate' {
                $ultGuid = 'e9a42b02-d5df-448d-aa00-03f14749eb61'
                $existing = (powercfg /list | Select-String -Pattern $ultGuid)
                if (-not $existing) {
                    $dup = powercfg /duplicatescheme $ultGuid 2>&1 | Out-String
                    if ($dup -match '([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})') {
                        $ultGuid = $Matches[1]
                    }
                }
                powercfg /setactive $ultGuid | Out-Null
                $applied++
            }
            'power_restore' {
                if ($step.StringArg -match '^[0-9a-fA-F-]{36}$') {
                    powercfg /setactive $step.StringArg | Out-Null
                    $applied++
                }
            }
            'power_core_parking' {
                $pct = [Math]::Max(0, [Math]::Min(100, [int]$step.IntArg))
                powercfg /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR CPMINCORES $pct | Out-Null
                powercfg /setactive SCHEME_CURRENT | Out-Null
                $applied++
            }
            'power_pcie_usb' {
                $val = [int]$step.IntArg
                # PCIe ASPM: 0=Off, 1=Moderate
                powercfg /setacvalueindex SCHEME_CURRENT 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 $val | Out-Null
                # USB Selective Suspend: 0=Disabled, 1=Enabled
                powercfg /setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 $val | Out-Null
                powercfg /setactive SCHEME_CURRENT | Out-Null
                $applied++
            }
            'hiber_off' {
                powercfg /h off | Out-Null
                $applied++
            }
            'hiber_on' {
                powercfg /h on | Out-Null
                $applied++
            }
            'ssd_trim' {
                fsutil behavior set disabledeletenotify 0 | Out-Null
                $applied++
            }
            'wu_pause' {
                $days = [Math]::Max(7, [Math]::Min(365, [int]$step.IntArg))
                $now = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
                $end = (Get-Date).AddDays($days).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
                $ux = [Microsoft.Win32.Registry]::LocalMachine.CreateSubKey('SOFTWARE\Microsoft\WindowsUpdate\UX\Settings', $true)
                if ($ux) {
                    try {
                        $ux.SetValue('PauseUpdatesStartTime', $now, [Microsoft.Win32.RegistryValueKind]::String)
                        $ux.SetValue('PauseUpdatesExpiryTime', $end, [Microsoft.Win32.RegistryValueKind]::String)
                        $ux.SetValue('PauseFeatureUpdatesStartTime', $now, [Microsoft.Win32.RegistryValueKind]::String)
                        $ux.SetValue('PauseFeatureUpdatesEndTime', $end, [Microsoft.Win32.RegistryValueKind]::String)
                        $ux.SetValue('PauseQualityUpdatesStartTime', $now, [Microsoft.Win32.RegistryValueKind]::String)
                        $ux.SetValue('PauseQualityUpdatesEndTime', $end, [Microsoft.Win32.RegistryValueKind]::String)
                    } finally { $ux.Dispose() }
                }
                $applied++
            }
            'wu_resume' {
                $ux = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Microsoft\WindowsUpdate\UX\Settings', $true)
                if ($ux) {
                    try {
                        foreach ($v in @('PauseUpdatesStartTime','PauseUpdatesExpiryTime','PauseFeatureUpdatesStartTime','PauseFeatureUpdatesEndTime','PauseQualityUpdatesStartTime','PauseQualityUpdatesEndTime')) {
                            $ux.DeleteValue($v, $false)
                        }
                    } finally { $ux.Dispose() }
                }
                $applied++
            }
            'defender_quiet' {
                if ([int]$step.IntArg -eq 1) {
                    Set-MpPreference -ScanAvgCPULoadFactor 15 -DisableCatchupFullScan $true -DisableCatchupQuickScan $true -SubmitSamplesConsent 2 -MAPSReporting 0 -ErrorAction SilentlyContinue
                } else {
                    Set-MpPreference -ScanAvgCPULoadFactor 50 -DisableCatchupFullScan $false -DisableCatchupQuickScan $false -ErrorAction SilentlyContinue
                }
                $applied++
            }
            'defender_add_excl' {
                if (-not [string]::IsNullOrWhiteSpace($step.StringArg) -and (Test-Path -LiteralPath $step.StringArg)) {
                    Add-MpPreference -ExclusionPath $step.StringArg -ErrorAction Stop
                    $applied++
                }
            }
            'defender_remove_excl' {
                if (-not [string]::IsNullOrWhiteSpace($step.StringArg)) {
                    Remove-MpPreference -ExclusionPath $step.StringArg -ErrorAction Stop
                    $applied++
                }
            }
            'net_disable_powersaving' {
                $keywords = @('ULPMode','EEE','*EEE','EEELinkAdvertisement','AdvancedEEE','EnableGreenEthernet','EeePhyEnable','EnablePowerManagement','EnableSavePowerNow','PowerSavingMode','NicAutoPowerSaver','AutoPowerSaveModeEnabled','SelectiveSuspend','*SelectiveSuspend')
                $adapters = Get-NetAdapter -Physical -ErrorAction SilentlyContinue
                foreach ($ad in $adapters) {
                    $props = Get-NetAdapterAdvancedProperty -Name $ad.Name -ErrorAction SilentlyContinue
                    foreach ($p in $props) {
                        if ($keywords -contains $p.RegistryKeyword) {
                            if ([int]$step.IntArg -eq 0) {
                                Set-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword $p.RegistryKeyword -RegistryValue 0 -NoRestart -ErrorAction SilentlyContinue
                            } else {
                                Reset-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword $p.RegistryKeyword -NoRestart -ErrorAction SilentlyContinue
                            }
                        }
                    }
                    Restart-NetAdapter -Name $ad.Name -ErrorAction SilentlyContinue
                }
                $applied++
            }
            'net_harden' {
                try { Set-SmbServerConfiguration -EnableSMB1Protocol $false -Force -ErrorAction SilentlyContinue } catch {}
                $applied++
            }
            'appx_remove' {
                $pat = [string]$step.StringArg
                if ($pat -match '^[A-Za-z0-9._-]+$') {
                    Get-AppxPackage -AllUsers "*$pat*" -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue
                    Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like "*$pat*" } | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Out-Null
                    $applied++
                }
            }
            'purge_standby' {
                if (-not ('LivenMemoryPurge' -as [type])) {
                    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class LivenMemoryPurge {
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct LUID { public uint LowPart; public int HighPart; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct TOKEN_PRIVILEGES { public int PrivilegeCount; public LUID Luid; public int Attributes; }
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, int BufferLength, IntPtr PreviousState, IntPtr ReturnLength);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int SystemInformationClass, ref int SystemInformation, int SystemInformationLength);
    public static int RunListCommand(int cmd) {
        IntPtr tok;
        if (!OpenProcessToken(GetCurrentProcess(), 0x0028, out tok)) return -1;
        try {
            LUID luid;
            if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out luid)) return -2;
            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = 2 };
            AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            return NtSetSystemInformation(80, ref cmd, sizeof(int));
        } finally { CloseHandle(tok); }
    }
}
"@ -ErrorAction Stop
                }
                $st = [LivenMemoryPurge]::RunListCommand(4)
                if ($st -ne 0) { throw "NtSetSystemInformation(Standby) returned status $st" }
                $applied++
            }
            'purge_memory_full' {
                if (-not ('LivenMemoryPurge' -as [type])) {
                    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class LivenMemoryPurge {
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct LUID { public uint LowPart; public int HighPart; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct TOKEN_PRIVILEGES { public int PrivilegeCount; public LUID Luid; public int Attributes; }
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, int BufferLength, IntPtr PreviousState, IntPtr ReturnLength);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int SystemInformationClass, ref int SystemInformation, int SystemInformationLength);
    public static int RunListCommand(int cmd) {
        IntPtr tok;
        if (!OpenProcessToken(GetCurrentProcess(), 0x0028, out tok)) return -1;
        try {
            LUID luid;
            if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out luid)) return -2;
            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = 2 };
            AdjustTokenPrivileges(tok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
            return NtSetSystemInformation(80, ref cmd, sizeof(int));
        } finally { CloseHandle(tok); }
    }
}
"@ -ErrorAction Stop
                }
                # 2=EmptyWorkingSets, 3=FlushModifiedList, 4=PurgeStandbyList
                [void][LivenMemoryPurge]::RunListCommand(2)
                [void][LivenMemoryPurge]::RunListCommand(3)
                $st = [LivenMemoryPurge]::RunListCommand(4)
                if ($st -ne 0) { throw "NtSetSystemInformation(Full) returned status $st" }
                $applied++
            }
            'cleanup_system' {
                $cat = [string]$step.StringArg
                switch ($cat) {
                    'win_temp' {
                        Get-ChildItem "$env:SystemRoot\Temp" -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
                    }
                    'wu_cache' {
                        Stop-Service -Name wuauserv, bits -Force -ErrorAction SilentlyContinue
                        Get-ChildItem "$env:SystemRoot\SoftwareDistribution\Download" -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
                        Start-Service -Name bits, wuauserv -ErrorAction SilentlyContinue
                    }
                    'minidumps' {
                        Get-ChildItem "$env:SystemRoot\Minidump" -Force -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
                    }
                    'recycle_bin' {
                        Clear-RecycleBin -Force -ErrorAction SilentlyContinue
                    }
                }
                $applied++
            }
            'fix_network' {
                ipconfig /flushdns | Out-Null
                netsh winsock reset | Out-Null
                netsh int ip reset | Out-Null
                $applied++
            }
            'fix_ipv6' {
                $tcKey = [Microsoft.Win32.Registry]::LocalMachine.CreateSubKey('SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters', $true)
                if ($tcKey) {
                    try { $tcKey.SetValue('DisabledComponents', 0, [Microsoft.Win32.RegistryValueKind]::DWord) } finally { $tcKey.Dispose() }
                }
                netsh int ipv6 reset | Out-Null
                Get-NetAdapterBinding -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue | Enable-NetAdapterBinding -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue | Out-Null
                $applied++
            }
            'fix_winhttp_proxy' {
                netsh winhttp reset proxy | Out-Null
                ipconfig /flushdns | Out-Null
                $applied++
            }
            'fix_explorer' {
                Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
                Start-Sleep -Milliseconds 500
                Start-Process explorer.exe
                $applied++
            }
            'fix_iconcache' {
                Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
                Start-Sleep -Milliseconds 400
                Get-ChildItem "$env:LOCALAPPDATA\Microsoft\Windows\Explorer\iconcache_*.db" -Force -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
                Get-ChildItem "$env:LOCALAPPDATA\Microsoft\Windows\Explorer\thumbcache_*.db" -Force -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
                Start-Process explorer.exe
                $applied++
            }
            'fix_store' {
                Start-Process wsreset.exe -WindowStyle Hidden -ErrorAction SilentlyContinue
                Get-AppxPackage -AllUsers Microsoft.WindowsStore -ErrorAction SilentlyContinue | ForEach-Object {
                    Add-AppxPackage -DisableDevelopmentMode -Register "$($_.InstallLocation)\AppXManifest.xml" -ErrorAction SilentlyContinue
                }
                $applied++
            }
            'fix_wu_services' {
                foreach ($s in @('wuauserv','bits','cryptsvc','msiserver')) {
                    sc.exe config $s start= demand | Out-Null
                    Start-Service -Name $s -ErrorAction SilentlyContinue
                }
                $ux = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Microsoft\WindowsUpdate\UX\Settings', $true)
                if ($ux) {
                    try {
                        foreach ($v in @('PauseUpdatesStartTime','PauseUpdatesExpiryTime','PauseFeatureUpdatesStartTime','PauseFeatureUpdatesEndTime','PauseQualityUpdatesStartTime','PauseQualityUpdatesEndTime')) {
                            $ux.DeleteValue($v, $false)
                        }
                    } finally { $ux.Dispose() }
                }
                $au = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU', $true)
                if ($au) {
                    try { $au.DeleteValue('AUOptions', $false) } finally { $au.Dispose() }
                }
                $applied++
            }
            'fix_wu_deep' {
                foreach ($s in @('wuauserv','bits','cryptsvc')) { Stop-Service -Name $s -Force -ErrorAction SilentlyContinue }
                Get-ChildItem "$env:SystemRoot\SoftwareDistribution\Download" -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
                $cat2 = "$env:SystemRoot\System32\catroot2"
                if (Test-Path $cat2) {
                    Get-ChildItem $cat2 -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
                }
                foreach ($s in @('cryptsvc','bits','wuauserv')) {
                    sc.exe config $s start= demand | Out-Null
                    Start-Service -Name $s -ErrorAction SilentlyContinue
                }
                $applied++
            }
            'fix_sfc_dism' {
                Start-Process -FilePath 'cmd.exe' -ArgumentList '/k echo === LivenCenter Boost: DISM + SFC === && DISM /Online /Cleanup-Image /RestoreHealth && sfc /scannow && echo. && echo Done! You can close this window.'
                $applied++
            }
            'fix_search' {
                sc.exe config WSearch start= delayed-auto | Out-Null
                Start-Service -Name WSearch -ErrorAction SilentlyContinue
                Stop-Process -Name SearchHost, SearchApp -Force -ErrorAction SilentlyContinue
                $applied++
            }
            'fix_fontcache' {
                Stop-Service -Name FontCache -Force -ErrorAction SilentlyContinue
                Get-ChildItem "$env:SystemRoot\ServiceProfiles\LocalService\AppData\Local\FontCache" -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
                sc.exe config FontCache start= auto | Out-Null
                Start-Service -Name FontCache -ErrorAction SilentlyContinue
                $applied++
            }
            'fix_directx_cache' {
                foreach ($p in @("$env:LOCALAPPDATA\D3DSCache","$env:LOCALAPPDATA\NVIDIA\DXCache","$env:LOCALAPPDATA\NVIDIA\GLCache","$env:LOCALAPPDATA\AMD\DxCache")) {
                    if (Test-Path $p) {
                        Get-ChildItem $p -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
                    }
                }
                $applied++
            }
            'fix_xbox_services' {
                foreach ($s in @('XboxGipSvc','XblAuthManager','XblGameSave','XboxNetApiSvc')) {
                    $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\$s", $true)
                    if ($k) {
                        try { $k.SetValue('Start', 3, [Microsoft.Win32.RegistryValueKind]::DWord) } finally { $k.Dispose() }
                    }
                }
                $applied++
            }
            'fix_display_cache' {
                foreach ($sub in @('Configuration','Connectivity','ScaleFactors')) {
                    $p = "HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\$sub"
                    if (Test-Path $p) { Remove-Item -Path $p -Recurse -Force -ErrorAction SilentlyContinue }
                }
                $applied++
            }
            'fix_audio' {
                foreach ($s in @('AudioEndpointBuilder','Audiosrv')) {
                    sc.exe config $s start= auto | Out-Null
                    Restart-Service -Name $s -Force -ErrorAction SilentlyContinue
                }
                $applied++
            }
            'fix_bluetooth' {
                foreach ($s in @('bthserv','BTAGService')) {
                    $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\$s", $true)
                    if ($k) {
                        try { $k.SetValue('Start', 3, [Microsoft.Win32.RegistryValueKind]::DWord) } finally { $k.Dispose() }
                        Start-Service -Name $s -ErrorAction SilentlyContinue
                    }
                }
                $applied++
            }
            'fix_print_spooler' {
                sc.exe config Spooler start= auto | Out-Null
                Start-Service -Name Spooler -ErrorAction SilentlyContinue
                $applied++
            }
            'fix_clipboard_sync' {
                $sys = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey('SOFTWARE\Policies\Microsoft\Windows\System', $true)
                if ($sys) {
                    try { $sys.DeleteValue('AllowCrossDeviceClipboard', $false) } finally { $sys.Dispose() }
                }
                $cb = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('SOFTWARE\Microsoft\Clipboard', $true)
                if ($cb) {
                    try { $cb.SetValue('EnableClipboardHistory', 1, [Microsoft.Win32.RegistryValueKind]::DWord) } finally { $cb.Dispose() }
                }
                Get-Service -Name 'cbdhsvc*' -ErrorAction SilentlyContinue | Restart-Service -Force -ErrorAction SilentlyContinue
                $applied++
            }
            'fix_security_center' {
                foreach ($s in @('wscsvc','SecurityHealthService')) {
                    $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\$s", $true)
                    if ($k) {
                        try { $k.SetValue('Start', 2, [Microsoft.Win32.RegistryValueKind]::DWord) } finally { $k.Dispose() }
                        Start-Service -Name $s -ErrorAction SilentlyContinue
                    }
                }
                $applied++
            }
            'fix_wmi' {
                & winmgmt /verifyrepository | Out-Null
                & winmgmt /salvagerepository | Out-Null
                Restart-Service -Name Winmgmt -Force -ErrorAction SilentlyContinue
                $applied++
            }
            'sched_task_toggle' {
                $tName = [string]$step.StringArg
                if (-not [string]::IsNullOrWhiteSpace($tName) -and $tName -notmatch '[;&|`$<>]') {
                    if ([int]$step.IntArg -eq 1) {
                        Enable-ScheduledTask -TaskName $tName -ErrorAction Stop | Out-Null
                    } else {
                        Disable-ScheduledTask -TaskName $tName -ErrorAction Stop | Out-Null
                    }
                    $applied++
                }
            }
            'sched_task_path_toggle' {
                $tPath = [string]$step.StringArg
                if (-not [string]::IsNullOrWhiteSpace($tPath) -and $tPath -match '^\\[A-Za-z0-9 _\\.{}-]+$') {
                    & schtasks.exe /Query /TN $tPath 2>&1 | Out-Null
                    if ($LASTEXITCODE -eq 0) {
                        if ([int]$step.IntArg -eq 1) {
                            & schtasks.exe /Change /TN $tPath /ENABLE 2>&1 | Out-Null
                        } else {
                            & schtasks.exe /Change /TN $tPath /DISABLE 2>&1 | Out-Null
                        }
                        if ($LASTEXITCODE -eq 0) {
                            $applied++
                        }
                    }
                }
            }
        }
    } catch {
        $errMsg = "$($step.Action): $($_.Exception.Message)"
        $errors.Add($errMsg)
        Write-LiveProgress "ERROR: $errMsg"
    }
}

$finalMsg = if ($errors.Count -eq 0) { "OK" } else { ($errors -join '; ') }
Write-FinalResult ($errors.Count -eq 0) $finalMsg
} catch {
    $fatal = "Runner fatal error: $($_.Exception.Message)"
    $errors.Add($fatal)
    Write-LiveProgress "ERROR: $fatal"
    Write-FinalResult $false $fatal
}
""";
    }
}
