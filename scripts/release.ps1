<#
.SYNOPSIS
    One-button build, test, package, and Ed25519 signing script for LivenCenter.
    Produces:
      - ../2_Prebuild_Local/LivenCenter/        (personal local build with all modules, preserving your Data/)
      - ../3_Ready_Build_GitHub/                (clean GitHub Release ZIPs: Core-only, Full portable, Module ZIPs, SHA256SUMS.txt)
      - registry/registry.json + registry.json.sig (updated SHA-256 & signed with your private Ed25519 key)
#>
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipTests = $false,
    [string[]]$RefreshModules = @()
)

$ErrorActionPreference = "Stop"

$devRoot = Split-Path -Parent $PSScriptRoot
$workspaceRoot = Split-Path -Parent $devRoot
$prebuildDir = Join-Path $workspaceRoot "2_Prebuild_Local\LivenCenter"
$readyDir = Join-Path $workspaceRoot "3_Ready_Build_GitHub"
$readyModulesDir = Join-Path $readyDir "Modules"
$privateKeyPath = Join-Path $workspaceRoot "_Private_And_Design\Keys\liven-signing.key"

$dotnet = if (Test-Path "$env:USERPROFILE\.dotnet\dotnet.exe") { "$env:USERPROFILE\.dotnet\dotnet.exe" } else { "dotnet" }

# Read core version from Directory.Build.props
[xml]$propsXml = Get-Content (Join-Path $devRoot "Directory.Build.props")
$coreVersion = ($propsXml.Project.PropertyGroup.Version | Select-Object -First 1).Trim()
if ([string]::IsNullOrWhiteSpace($coreVersion)) { $coreVersion = "1.0.0" }

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " LivenCenter Release Pipeline (v$coreVersion, $Runtime)" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

# Ensure LivenCenter.exe is not locking files
Get-Process -Name LivenCenter -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# 1. Run unit tests
if (-not $SkipTests) {
    Write-Host "[1/6] Running unit tests..." -ForegroundColor Yellow
    & $dotnet test (Join-Path $devRoot "LivenCenter.sln") -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed!" }
}

# 2. Prepare staging directory (temp outside 1_Development)
$stageRoot = Join-Path $env:TEMP ("liven_release_stage_" + [guid]::NewGuid().ToString("N"))
$stageCoreApp = Join-Path $stageRoot "core\LivenCenter"
$stageFullApp = Join-Path $stageRoot "full\LivenCenter"
New-Item -ItemType Directory -Force -Path $stageCoreApp, (Join-Path $stageCoreApp "Modules"), (Join-Path $stageCoreApp "Data") | Out-Null
# Clean stale artifacts from previous releases so 3_Ready_Build_GitHub always contains ONLY the current release ZIPs
if (Test-Path $readyDir) {
    Get-ChildItem -Path $readyDir -Force | Remove-Item -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $readyDir, $readyModulesDir | Out-Null

try {
    # 3. Publish self-contained core shell (zero .NET runtime dependency for end users)
    Write-Host "[2/6] Publishing self-contained LivenCenter core shell..." -ForegroundColor Yellow
    & $dotnet publish (Join-Path $devRoot "src\LivenCenter.App\LivenCenter.App.csproj") `
        -c $Configuration `
        -r $Runtime `
        --self-contained true `
        -p:PublishSingleFile=false `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $stageCoreApp
    if ($LASTEXITCODE -ne 0) { throw "Failed to publish LivenCenter.App" }

    # Clone core stage into full stage
    Copy-Item -Path $stageCoreApp -Destination $stageFullApp -Recurse -Force

    # 4. Build & package each module dynamically
    Write-Host "[3/6] Building & packaging modules..." -ForegroundColor Yellow
    $modules = @(
        @{ Id = "SMDownloader";   Project = "src\Modules\LivenCenter.Module.SMDownloader\LivenCenter.Module.SMDownloader.csproj";     Dll = "LivenCenter.Module.SMDownloader.dll" },
        @{ Id = "AppHub";         Project = "src\Modules\LivenCenter.Module.AppHub\LivenCenter.Module.AppHub.csproj";                 Dll = "LivenCenter.Module.AppHub.dll" },
        @{ Id = "MediaConverter"; Project = "src\Modules\LivenCenter.Module.MediaConverter\LivenCenter.Module.MediaConverter.csproj"; Dll = "LivenCenter.Module.MediaConverter.dll" },
        @{ Id = "Boost";          Project = "src\Modules\LivenCenter.Module.Boost\LivenCenter.Module.Boost.csproj";                   Dll = "LivenCenter.Module.Boost.dll" }
    )

    $moduleHashes = @{}
    $moduleVersions = @{}
    $moduleMinHosts = @{}
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)

    foreach ($mod in $modules) {
        $modBuildOut = Join-Path $stageRoot ("modbuild_" + $mod.Id)
        $modStageDir = Join-Path $stageFullApp ("Modules\" + $mod.Id)
        New-Item -ItemType Directory -Force -Path $modStageDir | Out-Null

        & $dotnet build (Join-Path $devRoot $mod.Project) `
            -c $Configuration `
            -p:DebugType=None `
            -p:DebugSymbols=false `
            -o $modBuildOut
        if ($LASTEXITCODE -ne 0) { throw "Failed to build module $($mod.Id)" }

        Copy-Item (Join-Path $modBuildOut $mod.Dll) $modStageDir -Force
        Copy-Item (Join-Path $modBuildOut "module.json") $modStageDir -Force

        $manifestObj = Get-Content (Join-Path $modStageDir "module.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        $modVer = if ($manifestObj.version) { [string]$manifestObj.version } else { $coreVersion }
        $moduleVersions[$mod.Id] = $modVer
        $modMinHost = if ($manifestObj.minHostVersion) { [string]$manifestObj.minHostVersion } else { "1.0.0" }
        $moduleMinHosts[$mod.Id] = $modMinHost

        $modZipName = "$($mod.Id)-$modVer.zip"
        $modZipPath = Join-Path $readyModulesDir $modZipName
        if (Test-Path $modZipPath) { Remove-Item -Force $modZipPath }
        Compress-Archive -Path "$modStageDir\*" -DestinationPath $modZipPath -CompressionLevel Optimal

        $sha = (Get-FileHash -Algorithm SHA256 -Path $modZipPath).Hash.ToLowerInvariant()
        $moduleHashes[$mod.Id] = $sha
        Write-Host "  + $modZipName (SHA-256: $sha)" -ForegroundColor Green
    }

    # 5. Update 2_Prebuild_Local/LivenCenter (preserving your personal Data/ and module configs!)
    Write-Host "[4/6] Updating 2_Prebuild_Local (preserving your personal Data/ and configs)..." -ForegroundColor Yellow
    $backupData = Join-Path $stageRoot "backup_data"
    $backupModConfigs = Join-Path $stageRoot "backup_mod_configs"
    if (Test-Path (Join-Path $prebuildDir "Data")) {
        Copy-Item -Path (Join-Path $prebuildDir "Data") -Destination $backupData -Recurse -Force
    }
    if (Test-Path (Join-Path $prebuildDir "Modules")) {
        Get-ChildItem (Join-Path $prebuildDir "Modules") -Directory | ForEach-Object {
            $mId = $_.Name
            $mBackup = Join-Path $backupModConfigs $mId
            Get-ChildItem $_.FullName -File | Where-Object { $_.Name -in @("config.json", "history.json") } | ForEach-Object {
                New-Item -ItemType Directory -Force -Path $mBackup | Out-Null
                Copy-Item $_.FullName (Join-Path $mBackup $_.Name) -Force
            }
            foreach ($subDir in @("bin", "backups")) {
                if (Test-Path (Join-Path $_.FullName $subDir)) {
                    New-Item -ItemType Directory -Force -Path $mBackup | Out-Null
                    Copy-Item (Join-Path $_.FullName $subDir) (Join-Path $mBackup $subDir) -Recurse -Force
                }
            }
        }
    }

    if (Test-Path $prebuildDir) { Remove-Item -Recurse -Force $prebuildDir }
    Copy-Item -Path $stageFullApp -Destination $prebuildDir -Recurse -Force

    if (Test-Path $backupData) {
        Copy-Item -Path "$backupData\*" -Destination (Join-Path $prebuildDir "Data") -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $backupModConfigs) {
        Get-ChildItem $backupModConfigs -Directory | ForEach-Object {
            $targetMod = Join-Path $prebuildDir ("Modules\" + $_.Name)
            if (Test-Path $targetMod) {
                Copy-Item -Path "$($_.FullName)\*" -Destination $targetMod -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }

    # 6. Create clean Ready-for-GitHub ZIP archives
    Write-Host "[5/6] Creating GitHub Release ZIP archives in 3_Ready_Build_GitHub..." -ForegroundColor Yellow

    # A) Clean Core Shell ZIP (empty Modules/ — modules download dynamically from GitHub!)
    $coreZipName = "LivenCenter-v$coreVersion-$Runtime.zip"
    $coreZipPath = Join-Path $readyDir $coreZipName
    if (Test-Path $coreZipPath) { Remove-Item -Force $coreZipPath }
    Compress-Archive -Path $stageCoreApp -DestinationPath $coreZipPath -CompressionLevel Optimal
    $coreSha = (Get-FileHash -Algorithm SHA256 -Path $coreZipPath).Hash.ToLowerInvariant()
    Write-Host "  + $coreZipName (Core only, SHA-256: $coreSha)" -ForegroundColor Green

    # B) Complete All-in-One Portable ZIP (Core + all 3 modules preinstalled for direct sharing)
    $fullZipName = "LivenCenter-v$coreVersion-full-$Runtime.zip"
    $fullZipPath = Join-Path $readyDir $fullZipName
    if (Test-Path $fullZipPath) { Remove-Item -Force $fullZipPath }
    Compress-Archive -Path $stageFullApp -DestinationPath $fullZipPath -CompressionLevel Optimal
    $fullSha = (Get-FileHash -Algorithm SHA256 -Path $fullZipPath).Hash.ToLowerInvariant()
    Write-Host "  + $fullZipName (All-in-one, SHA-256: $fullSha)" -ForegroundColor Green

    # Remove legacy combined SHA256SUMS.txt if present
    $legacySums = Join-Path $readyDir "SHA256SUMS.txt"
    if (Test-Path $legacySums) { Remove-Item -Force $legacySums }

    # 7. Update registry/registry.json with real hashes & versions, then sign with Ed25519 private key
    Write-Host "[6/6] Updating & signing registry/registry.json..." -ForegroundColor Yellow
    $regPath = Join-Path $devRoot "registry\registry.json"
    $regJson = Get-Content $regPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $repoBase = $regJson.repository.TrimEnd('/')

    # Record latest core version & GitHub Release URL for automatic startup update checks
    if ($regJson.PSObject.Properties['latestCoreVersion']) {
        $regJson.latestCoreVersion = $coreVersion
    } else {
        $regJson | Add-Member -NotePropertyName 'latestCoreVersion' -NotePropertyValue $coreVersion
    }
    $coreReleaseUrl = "$repoBase/releases/tag/v$coreVersion"
    if ($regJson.PSObject.Properties['coreReleaseUrl']) {
        $regJson.coreReleaseUrl = $coreReleaseUrl
    } else {
        $regJson | Add-Member -NotePropertyName 'coreReleaseUrl' -NotePropertyValue $coreReleaseUrl
    }

    # Read currently published versions from origin/main so we only freeze hashes of ALREADY PUBLISHED releases
    $publishedVersions = @{}
    try {
        $origRaw = git -C $devRoot show "origin/main:registry/registry.json" 2>$null
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($origRaw)) {
            $origReg = ($origRaw -join "`n") | ConvertFrom-Json
            foreach ($om in $origReg.modules) {
                $publishedVersions[$om.id] = $om.version
            }
        }
    } catch { }

    foreach ($entry in $regJson.modules) {
        if ($moduleHashes.ContainsKey($entry.id)) {
            $ver = $moduleVersions[$entry.id]
            $expectedUrl = "$repoBase/releases/download/mod-$($entry.id)-v$ver/$($entry.id)-$ver.zip"
            # Preserve sha256 ONLY if this exact version is already published on origin/main and not explicitly refreshed
            $forceRefresh = $RefreshModules -contains $entry.id
            $alreadyPublished = (-not $forceRefresh) -and $publishedVersions.ContainsKey($entry.id) -and ($publishedVersions[$entry.id] -eq $ver) -and (-not [string]::IsNullOrWhiteSpace($entry.sha256))
            if (-not $alreadyPublished) {
                $entry.version = $ver
                $entry.sha256 = $moduleHashes[$entry.id]
                $entry.downloadUrl = $expectedUrl
                if ($moduleMinHosts.ContainsKey($entry.id)) {
                    $entry.minHostVersion = $moduleMinHosts[$entry.id]
                }
            } else {
                # Remove duplicate ZIP for already-published unchanged module version so 3_Ready_Build_GitHub
                # contains ONLY new/updated release archives matching registry.json SHA-256!
                $dupZip = Join-Path $readyModulesDir "$($entry.id)-$ver.zip"
                if (Test-Path $dupZip) { Remove-Item -Force $dupZip }
                Write-Host "  = $($entry.id)-$ver.zip already published on GitHub (SHA-256 preserved; skipped redundant upload ZIP)" -ForegroundColor DarkGray
            }
        }
    }

    $formattedReg = ($regJson | ConvertTo-Json -Depth 10).Replace("`r`n", "`n")
    [System.IO.File]::WriteAllText($regPath, $formattedReg + "`n", $utf8NoBom)

    if (Test-Path $privateKeyPath) {
        & $dotnet run --project (Join-Path $devRoot "src\Tools\LivenCenter.Signer\LivenCenter.Signer.csproj") -c $Configuration -- sign $regPath $privateKeyPath
        if ($LASTEXITCODE -ne 0) { throw "Failed to sign registry.json!" }
        & $dotnet run --project (Join-Path $devRoot "src\Tools\LivenCenter.Signer\LivenCenter.Signer.csproj") -c $Configuration -- verify $regPath
        if ($LASTEXITCODE -ne 0) { throw "Signature verification failed!" }
    }
    else {
        Write-Warning "Private key not found at $privateKeyPath — registry.json was NOT signed!"
    }

    Write-Host ""
    Write-Host "ALL READY!" -ForegroundColor Cyan
    Write-Host "  1. Local Prebuild : $prebuildDir"
    Write-Host "  2. GitHub Releases: $readyDir"
    Write-Host "  3. Signed Registry: $regPath (+ .sig)"
}
finally {
    if (Test-Path $stageRoot) {
        Remove-Item -Recurse -Force $stageRoot -ErrorAction SilentlyContinue
    }
}
