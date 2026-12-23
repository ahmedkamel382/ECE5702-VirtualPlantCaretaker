<#
.SYNOPSIS
    Virtual Plant Caretaker — Local Release CD Pipeline (Windows x64).
.DESCRIPTION
    1. Runs full Tier-1 + Tier-2 CI (Tools/run_unity_ci.ps1) unless -SkipTests is passed.
    2. Builds standalone Windows x64 executable via ReleaseBuildTool.BuildWindows64Batch.
    3. Executes real standalone verification:
       - Automated smoke & shader check (-m5AutoVerify <temp> -m5SkipPerf)
       - Native Full HD startup probe (-m5StartupShot) asserting PC_RPAsset, renderScale == 1.0,
         msaaSampleCount == 4, mainMenuOpen == true, and 0 errors.
    4. Strips any Unity *BackUpThisFolder_ButDontShipItWithYourGame* debug folder, bundles README.md,
       Assets/CREDITS.md, and Results/plots/ alongside the executable, packages
       Builds/VirtualPlantCaretaker_<Version>_Win64.zip, verifies zero BackUpThisFolder entries in zip,
       and writes Builds/SHA256SUMS.txt.
    5. Optionally uploads the release zip and SHA256SUMS.txt to GitHub Release <Version> via gh CLI.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File Tools\build_release.ps1 -Version "v1.0.2"
#>
[CmdletBinding()]
param(
    [string]$Version = "v1.0.2",
    [string]$UnityPath = "",
    [switch]$SkipTests,
    [switch]$PublishGitHubRelease
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$UnityProject = Join-Path $RepoRoot "Unity_Project"
$LogsDir = Join-Path $UnityProject "Logs"
$BuildsDir = Join-Path $RepoRoot "Builds"
$BuildOutDir = Join-Path $BuildsDir "VirtualPlantCaretaker_${Version}_Win64"
$ExePath = Join-Path $BuildOutDir "VirtualPlantCaretaker.exe"
$ZipPath = Join-Path $BuildsDir "VirtualPlantCaretaker_${Version}_Win64.zip"
$ShaPath = Join-Path $BuildsDir "SHA256SUMS.txt"

New-Item -ItemType Directory -Force -Path $LogsDir | Out-Null
New-Item -ItemType Directory -Force -Path $BuildsDir | Out-Null

if (Test-Path (Join-Path $UnityProject "Temp\UnityLockfile")) {
    Write-Error "Unity Editor is currently open (Temp/UnityLockfile exists). Close Unity before running build_release.ps1."
    exit 2
}

if ([string]::IsNullOrWhiteSpace($UnityPath)) {
    $defaultUnity = "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe"
    if (Test-Path $defaultUnity) {
        $UnityPath = $defaultUnity
    } else {
        $found = Get-ChildItem "C:\Program Files\Unity\Hub\Editor\6000.7*\Editor\Unity.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($found) { $UnityPath = $found.FullName }
    }
}

if ([string]::IsNullOrWhiteSpace($UnityPath) -or -not (Test-Path $UnityPath)) {
    Write-Error "Unity 6000.7.0f1 executable not found."
    exit 1
}

# Step 1: Full CI Gate (unless -SkipTests)
if (-not $SkipTests) {
    Write-Host "[CD] Step 1/4: Running full Tier-1 + Tier-2 CI..."
    & powershell -ExecutionPolicy Bypass -File (Join-Path $RepoRoot "Tools\run_unity_ci.ps1") -UnityPath $UnityPath
    if ($LASTEXITCODE -ne 0) {
        Write-Error "CI failed — aborting release build."
        exit 1
    }
} else {
    Write-Host "[CD] Step 1/4: Skipping CI tests (-SkipTests specified)."
}

# Step 2: Build Windows x64 Standalone Executable
Write-Host "[CD] Step 2/4: Building Windows x64 standalone release ($Version)..."
if (Test-Path $BuildOutDir) { Remove-Item -Recurse -Force $BuildOutDir }
$buildLog = Join-Path $LogsDir "release_build_${Version}.log"
if (Test-Path $buildLog) { Remove-Item $buildLog -Force }

$buildArgs = @(
    "-batchmode", "-nographics", "-quit",
    "-projectPath", "`"$UnityProject`"",
    "-executeMethod", "VirtualPlantCaretaker.Editor.ReleaseBuildTool.BuildWindows64Batch",
    "-buildVersion", $Version,
    "-buildOutput", "`"$BuildOutDir`"",
    "-logFile", "`"$buildLog`""
)
$proc = Start-Process -FilePath $UnityPath -ArgumentList $buildArgs -Wait -PassThru -NoNewWindow
if ($proc.ExitCode -ne 0 -or -not (Test-Path $ExePath)) {
    Write-Host "Build log tail:"
    if (Test-Path $buildLog) { Get-Content $buildLog -Tail 40 }
    Write-Error "Windows x64 build failed (ExitCode=$($proc.ExitCode))."
    exit 1
}
$buildSummaryLine = Select-String -Path $buildLog -Pattern "BUILD SUCCEEDED" | Select-Object -Last 1
if ($buildSummaryLine) { Write-Host "  $($buildSummaryLine.Line)" }

# Strip Unity Burst/debug backup folder(s) before verification & packaging
Get-ChildItem -Path $BuildOutDir -Directory -Filter "*BackUpThisFolder_ButDontShipItWithYourGame*" -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host "  Removing non-shippable Unity backup folder: $($_.Name)"
    Remove-Item -Recurse -Force $_.FullName
}

# Step 3: Standalone Executable Verification (-m5AutoVerify + Full HD -m5StartupShot)
Write-Host "[CD] Step 3/4: Running standalone executable verification on $ExePath..."
$verifyDir = Join-Path $env:TEMP ("vpc_release_verify_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $verifyDir | Out-Null
try {
    $vProc = Start-Process -FilePath $ExePath -ArgumentList @(
        "-screen-fullscreen", "0",
        "-screen-width", "1280",
        "-screen-height", "720",
        "-m5AutoVerify", "`"$verifyDir`"",
        "-m5SkipPerf"
    ) -Wait -PassThru
    $summaryFile = Join-Path $verifyDir "standalone_verification_summary.json"
    if ($vProc.ExitCode -ne 0 -or -not (Test-Path $summaryFile)) {
        Write-Error "Standalone .exe verification failed (ExitCode=$($vProc.ExitCode), SummaryExists=$(Test-Path $summaryFile))."
        exit 1
    }
    $sum = Get-Content $summaryFile -Raw | ConvertFrom-Json
    Write-Host "  Standalone AutoVerify: backend=$($sum.scriptingBackend), coldStart=$($sum.coldStartPassed), errorShaders=$($sum.errorShaderCount), interaction=$($sum.m3InteractionSuitePassed), hud=$($sum.hudAuditPassed), errors=$($sum.errors.Count)"
    if (-not $sum.coldStartPassed -or $sum.errorShaderCount -gt 0 -or $sum.errors.Count -gt 0) {
        Write-Error "Standalone verification assertions failed! Check $summaryFile."
        exit 1
    }

    # Native Full HD startup quality & Main Menu probe
    $shotPng = Join-Path $verifyDir "startup_probe.png"
    $shotJson = Join-Path $verifyDir "startup_probe.json"
    $sProc = Start-Process -FilePath $ExePath -ArgumentList @("-m5StartupShot", "`"$shotPng`"") -Wait -PassThru
    if ($sProc.ExitCode -ne 0 -or -not (Test-Path $shotJson)) {
        Write-Error "Native Full HD startup probe failed (ExitCode=$($sProc.ExitCode), JsonExists=$(Test-Path $shotJson))."
        exit 1
    }
    $probe = Get-Content $shotJson -Raw | ConvertFrom-Json
    Write-Host "  Full HD Startup Probe: $($probe.screenWidth)x$($probe.screenHeight), RP=$($probe.renderPipeline), renderScale=$($probe.renderScale), MSAA=$($probe.msaaSampleCount)x, menuOpen=$($probe.mainMenuOpen)"
    if ($probe.renderPipeline -ne "PC_RPAsset" -or [Math]::Abs([double]$probe.renderScale - 1.0) -gt 0.01 -or [int]$probe.msaaSampleCount -ne 4 -or -not $probe.mainMenuOpen) {
        Write-Error "Full HD startup quality assertion failed! Expected PC_RPAsset, renderScale=1.0, MSAA=4, mainMenuOpen=true."
        exit 1
    }
}
finally {
    if (Test-Path $verifyDir) { Remove-Item -Recurse -Force $verifyDir -ErrorAction SilentlyContinue }
}

# Step 4: Package Release Zip + Verify Zero BackUpThisFolder Entries + SHA-256 Checksums
Write-Host "[CD] Step 4/4: Packaging release bundle ($ZipPath) & SHA256SUMS.txt..."
Copy-Item -Force (Join-Path $RepoRoot "README.md") (Join-Path $BuildOutDir "README.md")
Copy-Item -Force (Join-Path $RepoRoot "Assets\CREDITS.md") (Join-Path $BuildOutDir "CREDITS.md")
$destPlots = Join-Path $BuildOutDir "IEEE_Figures"
New-Item -ItemType Directory -Force -Path $destPlots | Out-Null
Copy-Item -Force (Join-Path $RepoRoot "Results\plots\*") $destPlots

if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
Compress-Archive -Path "$BuildOutDir\*" -DestinationPath $ZipPath -CompressionLevel Optimal

# Assert zero BackUpThisFolder entries leaked into the zip
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipReader = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
try {
    $badEntries = @($zipReader.Entries | Where-Object { $_.FullName -like "*BackUpThisFolder*" })
    if ($badEntries.Count -gt 0) {
        Write-Error "Release zip unexpectedly contains BackUpThisFolder entries ($($badEntries.Count))!"
        exit 1
    }
}
finally {
    $zipReader.Dispose()
}

$zipHash = (Get-FileHash -Path $ZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$exeHash = (Get-FileHash -Path $ExePath -Algorithm SHA256).Hash.ToLowerInvariant()
$zipSizeMb = [Math]::Round((Get-Item $ZipPath).Length / 1MB, 2)
$shaContent = @(
    "$zipHash  VirtualPlantCaretaker_${Version}_Win64.zip",
    "$exeHash  VirtualPlantCaretaker.exe"
) -join "`n"
[System.IO.File]::WriteAllText($ShaPath, $shaContent + "`n", [System.Text.UTF8Encoding]::new($false))

Write-Host "  Packaged: $ZipPath ($zipSizeMb MB, 0 BackUpThisFolder entries)"
Write-Host "  SHA-256 : $zipHash"

if ($PublishGitHubRelease) {
    Write-Host "[CD] Uploading release assets to GitHub Release $Version..."
    & gh release upload $Version $ZipPath $ShaPath --clobber
    if ($LASTEXITCODE -ne 0) {
        Write-Error "gh release upload failed."
        exit 1
    }
}

Write-Host "[CD] RELEASE BUILD & VERIFICATION COMPLETE: $Version" -ForegroundColor Green
exit 0
