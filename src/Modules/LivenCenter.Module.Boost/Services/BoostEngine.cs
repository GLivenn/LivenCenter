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
                else if (!string.IsNullOrWhiteSpace(op.RevertDeleteSubKey))
                {
                    plan.Steps.Add(new BoostPlanStep
                    {
                        Action = "reg_del_key",
                        Hive = op.Hive,
                        SubKey = op.RevertDeleteSubKey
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
        if (!OperatingSystem.IsWindows())
        {
            return new BoostExecutionResult
            {
                Success = false,
                Message = "Boost optimizations require Windows."
            };
        }

        // Fast-path: if LivenCenter is ALREADY elevated (Administrator), run pure C#/Win32 directly in-process!
        // Zero UAC prompt, zero temp files, zero child process startup (~50ms).
        if (SystemInspector.CheckIsAdministrator())
        {
            onProgress?.Invoke(16, isEn
                ? "Running native Boost worker (administrator mode)..."
                : "Выполнение системных изменений (режим администратора)...");

            var directResult = await Task.Run(() =>
            {
                return BoostWorkerExecutor.ExecutePlanDirect(plan, (idx, tot, msg) =>
                {
                    var denom = Math.Max(1, tot);
                    var pct = 18 + (int)Math.Round(70.0 * Math.Clamp(idx, 0, denom) / denom);
                    onProgress?.Invoke(Math.Clamp(pct, 18, 90), msg);
                });
            }, ct).ConfigureAwait(false);

            _host.LogInfo("Boost", $"Executed plan in-process: applied={directResult.AppliedCount}, restorePoint={directResult.RestorePointCreated}, errors={directResult.Errors.Count}");
            return directResult;
        }

        // Standard least-privilege path: spawn LivenCenter.exe --boost-worker with Verb="runas".
        // Windows UAC displays "LivenCenter" (never "Windows PowerShell"), zero .ps1 scripts touch disk!
        var workerExe = ResolveLivenCenterExecutablePath();
        if (string.IsNullOrWhiteSpace(workerExe) || !File.Exists(workerExe))
        {
            var missingMsg = isEn
                ? "LivenCenter.exe was not found to launch the elevated Boost worker."
                : "Не найден LivenCenter.exe для запуска защищённого системного воркера.";
            _host.LogError("Boost", missingMsg);
            return new BoostExecutionResult
            {
                Success = false,
                Message = missingMsg,
                Errors = { missingMsg }
            };
        }

        var token = Guid.NewGuid().ToString("N");
        var tempRoot = Path.Combine(Path.GetTempPath(), $"liven_boost_{token}");
        Directory.CreateDirectory(tempRoot);

        var planPath = Path.Combine(tempRoot, "plan.json");
        var resultPath = Path.Combine(tempRoot, "result.json");
        var progressPath = Path.Combine(tempRoot, "progress.log");

        try
        {
            await File.WriteAllTextAsync(planPath, JsonSerializer.Serialize(plan, JsonOptions), new UTF8Encoding(false), ct).ConfigureAwait(false);

            onProgress?.Invoke(14, isEn
                ? "Waiting for LivenCenter administrator confirmation (UAC)..."
                : "Ожидание подтверждения прав администратора для LivenCenter (UAC)...");

            var psi = new ProcessStartInfo
            {
                FileName = workerExe,
                Arguments = $"--boost-worker --plan \"{planPath}\" --result \"{resultPath}\" --progress \"{progressPath}\"",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };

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
                return new BoostExecutionResult { Success = false, Message = "Failed to launch elevated LivenCenter Boost worker." };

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
                    await Task.Delay(50, ct).ConfigureAwait(false);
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
                    _host.LogInfo("Boost", $"Executed plan via --boost-worker: applied={parsed.AppliedCount}, restorePoint={parsed.RestorePointCreated}, errors={parsed.Errors.Count}");
                    return parsed;
                }
            }

            var failMsg = isEn
                ? $"LivenCenter Boost worker exited with code {exitCode} without producing a report."
                : $"Системный воркер LivenCenter завершился с кодом {exitCode} без отчёта.";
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

    private static string? ResolveLivenCenterExecutablePath()
    {
        var currentProc = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(currentProc) &&
            string.Equals(Path.GetFileName(currentProc), "LivenCenter.exe", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(currentProc))
        {
            return currentProc;
        }

        var baseCandidate = Path.Combine(AppContext.BaseDirectory, "LivenCenter.exe");
        if (File.Exists(baseCandidate))
            return baseCandidate;

        return null;
    }

    public static bool IsSafeHive(string? hive)
        => string.Equals(hive, "HKLM", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(hive, "HKCU", StringComparison.OrdinalIgnoreCase);

    public static bool IsSafeServiceName(string? name)
        => !string.IsNullOrWhiteSpace(name) && SafeServiceNameRegex().IsMatch(name);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{2,64}$")]
    private static partial Regex SafeServiceNameRegex();
}
