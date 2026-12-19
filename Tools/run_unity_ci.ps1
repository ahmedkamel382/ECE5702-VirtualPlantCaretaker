<#
.SYNOPSIS
    AASTMT ECE5702 Virtual Plant Caretaker — Tier-2 Local Unity 6000.7.0f1 Batchmode CI Runner.
.DESCRIPTION
    1. Runs Tier-1 static guardrails (Tools/ci_guardrails.py).
    2. Auto-detects Unity 6000.7.0f1 and runs batchmode compilation + shader error scanning (0 errors, 0 warnings).
    3. Executes whichever subsystem verification suites exist on the active branch:
       - M1: PlantSimulationSelfTest (8/8 checks)
       - M2: GeometryVerificationUtility.RunBatchVerification (5 suites, 54/54 geometry + 6/6 BenchmarkRunner)
       - M3: InteractionPrefabBuilder (prefab assets + compilation)
       - M4: EnvironmentPrefabGenerator (environment prefabs + compilation)
       - M5: GardenSceneBuilder.RunAutomatedBenchmarkFromMenu (6/6 scenarios, non-destructive to Results/ unless -KeepResults)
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

# Snapshot M5 Results/ so local CI never dirties git unless -KeepResults is requested
$metricsFile = Join-Path $RepoRoot "Results\metrics.csv"
$summaryFile = Join-Path $RepoRoot "Results\benchmark_summary.json"
$savedMetrics = if (-not $KeepResults -and (Test-Path $metricsFile)) { [System.IO.File]::ReadAllBytes($metricsFile) } else { $null }
$savedSummary = if (-not $KeepResults -and (Test-Path $summaryFile)) { [System.IO.File]::ReadAllBytes($summaryFile) } else { $null }

try {
    # 1. Tier-1 Static Guardrails
    Write-Host "[CI] Step 1/3: Running Tier-1 static guardrails (Tools/ci_guardrails.py)..."
    $pyOut = & python (Join-Path $RepoRoot "Tools\ci_guardrails.py") 2>&1
    $pyExit = $LASTEXITCODE
    $pyOut | ForEach-Object { Write-Host "  $_" }
    Add-GateResult -Gate "Tier-1 Static Guardrails" -Passed ($pyExit -eq 0) -Detail ("Exit=$pyExit")

    # 2. Unity 6000.7.0f1 Compile & Shader Scan
    Write-Host "[CI] Step 2/3: Running Unity 6000.7.0f1 compile & shader scan..."
    $compileRun = Invoke-UnityBatch -LogName "ci_compile.log"
    $compileOk = ($compileRun.ExitCode -eq 0) -and ($compileRun.Issues.Count -eq 0)
    if ($compileRun.Issues.Count -gt 0) {
        $compileRun.Issues | ForEach-Object { Write-Host "  ISSUE: $($_.Line)" }
    }
    Add-GateResult -Gate "Unity 6000.7 Compile & Shaders" -Passed $compileOk -Detail ("Exit=$($compileRun.ExitCode), Issues=$($compileRun.Issues.Count)")

    # 3. Subsystem Suites Present on Active Branch
    Write-Host "[CI] Step 3/3: Running available subsystem suites on active branch..."
    $hasM1SelfTest = Test-Path (Join-Path $UnityProject "Assets\Scripts\Simulation\Editor\PlantSimulationSelfTest.cs")
    $hasM2Verifier = Test-Path (Join-Path $UnityProject "Assets\Scripts\Geometry\Editor\GeometryVerificationUtility.cs")
    $hasM3Builder  = Test-Path (Join-Path $UnityProject "Assets\Scripts\Interaction\Editor\InteractionPrefabBuilder.cs")
    $hasM4Builder  = Test-Path (Join-Path $UnityProject "Assets\Scripts\Environment\Editor\EnvironmentPrefabGenerator.cs")
    $hasSceneBuild = Test-Path (Join-Path $UnityProject "Assets\Scripts\Editor\GardenSceneBuilder.cs")

    $ranBenchmarkViaM2 = $false

    if ($hasM1SelfTest) {
        Write-Host "  -> Running M1 PlantSimulationSelfTest.RunBatch..."
        $m1Run = Invoke-UnityBatch -LogName "ci_m1_selftest.log" -ExecuteMethod "VirtualPlantCaretaker.Simulation.EditorTools.PlantSimulationSelfTest.RunBatch"
        $m1HasPass = [bool](Select-String -Path $m1Run.LogFile -Pattern "RESULT: \d+ passed, 0 failed")
        $m1Ok = ($m1Run.ExitCode -eq 0) -and ($m1Run.Issues.Count -eq 0) -and $m1HasPass
        Add-GateResult -Gate "M1 PlantSimulationSelfTest" -Passed $m1Ok -Detail ("Exit=$($m1Run.ExitCode), ZeroFailures=$m1HasPass")
    }

    if ($hasM2Verifier) {
        Write-Host "  -> Running M2 GeometryVerificationUtility.RunBatchVerification..."
        $m2Run = Invoke-UnityBatch -LogName "ci_m2_geometry.log" -ExecuteMethod "VirtualPlantCaretaker.Geometry.Editor.GeometryVerificationUtility.RunBatchVerification"
        $m2Ok = ($m2Run.ExitCode -eq 0) -and ($m2Run.Issues.Count -eq 0)
        $ranBenchmarkViaM2 = $m2Ok
        Add-GateResult -Gate "M2 Geometry + 6/6 Benchmark" -Passed $m2Ok -Detail ("Exit=$($m2Run.ExitCode), Issues=$($m2Run.Issues.Count)")
    }

    if ($hasM3Builder) {
        $m3Prefabs = @(
            "Assets\Prefabs\Interaction\WaterFeedbackVFX.prefab",
            "Assets\Prefabs\Interaction\FertilizerFeedbackVFX.prefab",
            "Assets\Prefabs\Interaction\PruneFeedbackVFX.prefab",
            "Assets\Prefabs\Interaction\SelectionHighlightRing.prefab",
            "Assets\Prefabs\Interaction\InteractionFeedbackRig.prefab"
        )
        $missingM3 = @($m3Prefabs | Where-Object { -not (Test-Path (Join-Path $UnityProject $_)) })
        Add-GateResult -Gate "M3 Interaction Prefabs Present" -Passed ($missingM3.Count -eq 0) -Detail ("Found $($m3Prefabs.Count - $missingM3.Count)/$($m3Prefabs.Count)")
    }

    if ($hasM4Builder) {
        $m4Prefabs = @(
            "Assets\Prefabs\Environment\GreenhouseBench.prefab",
            "Assets\Prefabs\Environment\TerracottaPot.prefab",
            "Assets\Prefabs\Environment\GrowLampRig.prefab",
            "Assets\Prefabs\Environment\GreenhouseEnvironmentRig.prefab"
        )
        $missingM4 = @($m4Prefabs | Where-Object { -not (Test-Path (Join-Path $UnityProject $_)) })
        Add-GateResult -Gate "M4 Environment Prefabs Present" -Passed ($missingM4.Count -eq 0) -Detail ("Found $($m4Prefabs.Count - $missingM4.Count)/$($m4Prefabs.Count)")
    }

    if ($hasSceneBuild -and -not $ranBenchmarkViaM2) {
        Write-Host "  -> Running M5 BenchmarkRunner via GardenSceneBuilder.RunAutomatedBenchmarkFromMenu..."
        $m5Run = Invoke-UnityBatch -LogName "ci_m5_benchmark.log" -ExecuteMethod "VirtualPlantCaretaker.Editor.GardenSceneBuilder.RunAutomatedBenchmarkFromMenu"
        $m5PassLine = Select-String -Path $m5Run.LogFile -Pattern "6/6 verified" | Select-Object -First 1
        $m5Ok = ($m5Run.ExitCode -eq 0) -and ($m5Run.Issues.Count -eq 0) -and ($null -ne $m5PassLine)
        Add-GateResult -Gate "M5 BenchmarkRunner Regression" -Passed $m5Ok -Detail ("Exit=$($m5Run.ExitCode), 6/6=$([bool]$m5PassLine)")
    }
}
finally {
    if ($null -ne $savedMetrics) { [System.IO.File]::WriteAllBytes($metricsFile, $savedMetrics) }
    if ($null -ne $savedSummary) { [System.IO.File]::WriteAllBytes($summaryFile, $savedSummary) }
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
