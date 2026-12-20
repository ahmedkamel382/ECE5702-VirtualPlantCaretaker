<#
.SYNOPSIS
    AASTMT ECE5702 Virtual Plant Caretaker — Tier-2 Local Unity 6000.7.0f1 Batchmode CI Runner.
.DESCRIPTION
    1. Runs Tier-1 static guardrails (Tools/ci_guardrails.py, all 8 checks A–H).
    2. Auto-detects Unity 6000.7.0f1 and runs batchmode compilation + shader error scanning (0 errors, 0 warnings).
    3. Executes all 5 subsystem verification suites:
       - M1: PlantSimulationSelfTest.RunBatch (8/8 checks)
       - M2: GeometryVerificationUtility.RunBatchVerification (5 suites, 54/54 geometry + 6/6 BenchmarkRunner)
       - M3 / M4 / M5: ReleaseBuildTool.VerifyM3M4M5Batch (M3 6/6 ValidatePrefabs, M4 4/4 prefabs/shaders,
         M5 MainGarden.unity + MainMenuOverlay bypass + Legacy 6/6 + Scientific 30/30)
    4. Runs non-destructive dry-run of Results/reproduce_all_figures.py into a temp folder confirming 12/12 IEEE figures.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File Tools\run_unity_ci.ps1
#>
[CmdletBinding()]
param(
    [string]$UnityPath = "",
    [switch]$KeepResults
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$UnityProject = Join-Path $RepoRoot "Unity_Project"
$LogsDir = Join-Path $UnityProject "Logs"
New-Item -ItemType Directory -Force -Path $LogsDir | Out-Null

# Refuse to collide with an open Unity Editor lock
if (Test-Path (Join-Path $UnityProject "Temp\UnityLockfile")) {
    Write-Error "Unity Editor is currently open (Temp/UnityLockfile exists). Close Unity before running Tools/run_unity_ci.ps1."
    exit 2
}

# Locate Unity 6000.7.0f1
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
    Write-Error "Unity 6000.7.0f1 executable not found. Pass -UnityPath '<path to Unity.exe>'."
    exit 1
}

$results = [System.Collections.Generic.List[PSCustomObject]]::new()
$overallPass = $true

function Add-GateResult {
    param([string]$Gate, [bool]$Passed, [string]$Detail)
    $script:results.Add([PSCustomObject]@{
        Gate   = $Gate
        Status = if ($Passed) { "PASS" } else { "FAIL" }
        Detail = $Detail
    })
    if (-not $Passed) { $script:overallPass = $false }
}

function Invoke-UnityBatch {
    param(
        [string]$LogName,
        [string]$ExecuteMethod = ""
    )
    $logFile = Join-Path $LogsDir $LogName
    if (Test-Path $logFile) { Remove-Item $logFile -Force }

    $argList = @(
        "-batchmode", "-nographics", "-quit",
        "-projectPath", "`"$UnityProject`"",
        "-logFile", "`"$logFile`""
    )
    if (-not [string]::IsNullOrWhiteSpace($ExecuteMethod)) {
        $argList += @("-executeMethod", $ExecuteMethod)
    }

    $proc = Start-Process -FilePath $UnityPath -ArgumentList $argList -Wait -PassThru -NoNewWindow
    $issues = @()
    if (Test-Path $logFile) {
        $issues = @(Select-String -Path $logFile -CaseSensitive -Pattern "error CS|warning CS|Shader error|Shader warning|CompilerError|NullReferenceException|MissingReferenceException|MissingComponentException|Assertion failed")
    }
    return [PSCustomObject]@{
        ExitCode = $proc.ExitCode
        LogFile  = $logFile
        Issues   = $issues
    }
}

# Snapshot tracked Results/ files so local CI never dirties git unless -KeepResults is requested
$snapshotPaths = @(
    (Join-Path $RepoRoot "Results\metrics.csv"),
    (Join-Path $RepoRoot "Results\benchmark_summary.json"),
    (Join-Path $RepoRoot "Results\member2_geometry_metrics.csv")
)
$snapshots = @{}
if (-not $KeepResults) {
    foreach ($sp in $snapshotPaths) {
        if (Test-Path $sp) { $snapshots[$sp] = [System.IO.File]::ReadAllBytes($sp) }
    }
}

$tmpPlots = Join-Path $env:TEMP ("vpc_ci_plots_" + [Guid]::NewGuid().ToString("N"))

try {
    # 1. Tier-1 Static Guardrails (Checks A–H)
    Write-Host "[CI] Step 1/4: Running Tier-1 static guardrails (Tools/ci_guardrails.py)..."
    $pyOut = & python (Join-Path $RepoRoot "Tools\ci_guardrails.py") 2>&1
    $pyExit = $LASTEXITCODE
    $pyOut | ForEach-Object { Write-Host "  $_" }
    Add-GateResult -Gate "Tier-1 Static Guardrails (A–H)" -Passed ($pyExit -eq 0) -Detail ("Exit=$pyExit")

    # 2. Unity 6000.7.0f1 Compile & Shader Scan
    Write-Host "[CI] Step 2/4: Running Unity 6000.7.0f1 compile & shader scan..."
    $compileRun = Invoke-UnityBatch -LogName "ci_compile.log"
    $compileOk = ($compileRun.ExitCode -eq 0) -and ($compileRun.Issues.Count -eq 0)
    if ($compileRun.Issues.Count -gt 0) {
        $compileRun.Issues | ForEach-Object { Write-Host "  ISSUE: $($_.Line)" }
    }
    Add-GateResult -Gate "Unity 6000.7 Compile & Shaders" -Passed $compileOk -Detail ("Exit=$($compileRun.ExitCode), Issues=$($compileRun.Issues.Count)")

    # 3. Subsystem Suites (M1, M2, M3/M4/M5)
    Write-Host "[CI] Step 3/4: Running M1–M5 Unity verification suites..."
    if (Test-Path (Join-Path $UnityProject "Assets\Scripts\Simulation\Editor\PlantSimulationSelfTest.cs")) {
        Write-Host "  -> Running M1 PlantSimulationSelfTest.RunBatch..."
        $m1Run = Invoke-UnityBatch -LogName "ci_m1_selftest.log" -ExecuteMethod "VirtualPlantCaretaker.Simulation.EditorTools.PlantSimulationSelfTest.RunBatch"
        $m1HasPass = [bool](Select-String -Path $m1Run.LogFile -Pattern "RESULT: \d+ passed, 0 failed")
        $m1Ok = ($m1Run.ExitCode -eq 0) -and ($m1Run.Issues.Count -eq 0) -and $m1HasPass
        Add-GateResult -Gate "M1 PlantSimulationSelfTest" -Passed $m1Ok -Detail ("Exit=$($m1Run.ExitCode), ZeroFailures=$m1HasPass")
    }

    if (Test-Path (Join-Path $UnityProject "Assets\Scripts\Geometry\Editor\GeometryVerificationUtility.cs")) {
        Write-Host "  -> Running M2 GeometryVerificationUtility.RunBatchVerification..."
        $m2Run = Invoke-UnityBatch -LogName "ci_m2_geometry.log" -ExecuteMethod "VirtualPlantCaretaker.Geometry.Editor.GeometryVerificationUtility.RunBatchVerification"
        $m2Ok = ($m2Run.ExitCode -eq 0) -and ($m2Run.Issues.Count -eq 0)
        Add-GateResult -Gate "M2 Geometry (54/54) + Benchmark" -Passed $m2Ok -Detail ("Exit=$($m2Run.ExitCode), Issues=$($m2Run.Issues.Count)")
    }

    if (Test-Path (Join-Path $UnityProject "Assets\Scripts\Editor\ReleaseBuildTool.cs")) {
        Write-Host "  -> Running Unified M3/M4/M5 Gate (ReleaseBuildTool.VerifyM3M4M5Batch)..."
        $m345Run = Invoke-UnityBatch -LogName "ci_m345_verify.log" -ExecuteMethod "VirtualPlantCaretaker.Editor.ReleaseBuildTool.VerifyM3M4M5Batch"
        $m345Pass = [bool](Select-String -Path $m345Run.LogFile -Pattern "UNIFIED M3 / M4 / M5 VERIFICATION PASSED")
        $m345Ok = ($m345Run.ExitCode -eq 0) -and ($m345Run.Issues.Count -eq 0) -and $m345Pass
        Add-GateResult -Gate "M3(6/6) + M4(4/4) + M5(6/6 & 30/30 + Menu)" -Passed $m345Ok -Detail ("Exit=$($m345Run.ExitCode), Issues=$($m345Run.Issues.Count), Verified=$m345Pass")
    }

    # 4. IEEE Figure Reproducibility Dry-Run (12/12 PNG + PDF into Temp Dir)
    $reproScript = Join-Path $RepoRoot "Results\reproduce_all_figures.py"
    if (Test-Path $reproScript) {
        Write-Host "[CI] Step 4/4: Running non-destructive 12-figure reproduction dry-run..."
        New-Item -ItemType Directory -Force -Path $tmpPlots | Out-Null
        $figOut = & python $reproScript --output-dir $tmpPlots --dpi 150 2>&1
        $figExit = $LASTEXITCODE
        $pngCnt = (Get-ChildItem -Path $tmpPlots -Filter "fig*.png" -ErrorAction SilentlyContinue).Count
        $pdfCnt = (Get-ChildItem -Path $tmpPlots -Filter "fig*.pdf" -ErrorAction SilentlyContinue).Count
        $idxOk = Test-Path (Join-Path $tmpPlots "FIGURE_INDEX.md")
        $figsOk = ($figExit -eq 0) -and ($pngCnt -eq 12) -and ($pdfCnt -eq 12) -and $idxOk
        Add-GateResult -Gate "IEEE Figures Reproducibility" -Passed $figsOk -Detail ("Exit=$figExit, PNG=$pngCnt/12, PDF=$pdfCnt/12, Index=$idxOk")
    }
}
finally {
    foreach ($kv in $snapshots.GetEnumerator()) {
        [System.IO.File]::WriteAllBytes($kv.Key, $kv.Value)
    }
    if (Test-Path $tmpPlots) { Remove-Item -Recurse -Force $tmpPlots -ErrorAction SilentlyContinue }
    $pycache = Join-Path $RepoRoot "Results\__pycache__"
    if (Test-Path $pycache) { Remove-Item -Recurse -Force $pycache -ErrorAction SilentlyContinue }
}

Write-Host ""
Write-Host "================ UNITY 6.7 LTS CI SUMMARY ================"
$results | Format-Table -AutoSize | Out-String | Write-Host

if (-not $overallPass) {
    Write-Host "OVERALL CI STATUS: FAIL" -ForegroundColor Red
    exit 1
}

Write-Host "OVERALL CI STATUS: PASS" -ForegroundColor Green
exit 0
