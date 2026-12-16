using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using Debug = UnityEngine.Debug;

namespace VirtualPlantCaretaker.Evaluation
{
    [Serializable]
    public class BenchmarkScenarioResult
    {
        public string scenarioName;
        public string modelType;
        public float durationSimSeconds;
        public int totalSteps;
        public float finalMoisture;
        public float finalLight;
        public float finalNutrients;
        public float finalHealth;
        public float finalGrowth;
        public string finalState;
        public int transitionCount;
        public string transitionSequence;
        public bool stateVerificationPassed;
        public string verificationNote;
        public int careActionsAttempted;
        public int careActionsSucceeded;
        public float interactionSuccessRate;
        public float avgStepTimeMs;
        public float estimatedFps;
        public int finalMeshVertices;
        public int finalMeshTriangles;
    }

    [Serializable]
    public class BenchmarkSummaryReport
    {
        public string generatedUtc;
        public string unityVersion;
        public int totalScenarios;
        public int passedScenarios;
        public float measuredLiveFps;
        public float measuredLiveFrameTimeMs;
        public string csvOutputPath;
        public string jsonOutputPath;
        public List<BenchmarkScenarioResult> scenarios = new List<BenchmarkScenarioResult>();
    }

    /// <summary>
    /// Automated multi-scenario evaluation harness that executes scripted biological tests
    /// (Optimal Care, Drought/Neglect, Overwatering, Low-Light, and Baseline Comparisons),
    /// verifies deterministic FSM transitions, records frame-time/FPS &amp; interaction telemetry,
    /// and exports Results/metrics.csv and Results/benchmark_summary.json automatically.
    /// Owned by Member 4 (Baseline Mode &amp; Automated Benchmark Harness).
    /// </summary>
    public class BenchmarkRunner : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private BaselinePlantModel baselineModel;
        [SerializeField] private ProceduralPlantMesh proceduralMesh;
        [SerializeField] private DayNightCycle dayNightCycle;

        [Header("Benchmark Parameters")]
        [SerializeField] private float fixedStepSeconds = 0.25f;
        [SerializeField] private bool rebuildMeshDuringBenchmark = true;

        private float smoothedFrameTimeMs = 16.67f;

        public bool IsRunning { get; private set; }
        public BenchmarkSummaryReport LastReport { get; private set; }
        public string LastStatusMessage { get; private set; } = "Ready to run automated benchmark.";

        private void Awake()
        {
            ResolveReferences();
        }

        private void Update()
        {
            float dtMs = Time.unscaledDeltaTime * 1000f;
            if (dtMs > 0.01f && dtMs < 500f)
            {
                smoothedFrameTimeMs = Mathf.Lerp(smoothedFrameTimeMs, dtMs, 0.08f);
            }
        }

        public float LiveFrameTimeMs => smoothedFrameTimeMs;
        public float LiveFps => smoothedFrameTimeMs > 0.001f ? 1000f / smoothedFrameTimeMs : 0f;

        public void ConfigureLinks(
            PlantSimulation targetSimulation,
            BaselinePlantModel targetBaseline,
            ProceduralPlantMesh targetMesh,
            DayNightCycle targetDayNight)
        {
            simulation = targetSimulation;
            baselineModel = targetBaseline;
            proceduralMesh = targetMesh;
            dayNightCycle = targetDayNight;
        }

        /// <summary>
        /// Runs all automated evaluation scenarios, restores the live plant state afterward,
        /// and exports Results/metrics.csv and Results/benchmark_summary.json.
        /// </summary>
        [ContextMenu("Run Automated Benchmark Suite")]
        public BenchmarkSummaryReport RunAllScenarios()
        {
            ResolveReferences();
            if (simulation == null)
            {
                LastStatusMessage = "Benchmark failed: PlantSimulation not found.";
                Debug.LogError(LastStatusMessage);
                return null;
            }

            if (baselineModel == null)
            {
                baselineModel = simulation.GetComponent<BaselinePlantModel>()
                                ?? simulation.gameObject.AddComponent<BaselinePlantModel>();
            }
            simulation.RegisterBaselineModel(baselineModel);

            IsRunning = true;

            // Preserve current live runtime state so running benchmarks is non-destructive
            PlantStateSnapshot savedSnapshot = simulation.GetSnapshot();
            bool savedBaselineFlag = simulation.UseBaselineMode;
            float savedTimeScale = simulation.TimeScale;
            bool savedPause = simulation.IsPaused;

            if (dayNightCycle != null) dayNightCycle.SetBenchmarkOverride(true);
            simulation.SetPaused(true);

            BenchmarkSummaryReport report = new BenchmarkSummaryReport
            {
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                measuredLiveFrameTimeMs = Application.isPlaying ? smoothedFrameTimeMs : 0f,
                measuredLiveFps = Application.isPlaying ? LiveFps : 0f
            };

            try
            {
                // 1. Optimal Care (Proposed Coupled Model) -> must progress Seedling -> Vegetative -> Budding -> Blooming
                report.scenarios.Add(RunScenario(
                    scenarioName: "Optimal_Care_Proposed",
                    useBaseline: false,
                    durationSimSeconds: 260f,
                    ambientLight: 0.72f,
                    carePolicy: (sim, stepIdx, t) =>
                    {
                        int attempted = 0;
                        int succeeded = 0;
                        if (sim.Moisture < 0.45f)
                        {
                            attempted++;
                            if (sim.ApplyWater()) succeeded++;
                        }
                        if (sim.Nutrients < 0.42f)
                        {
                            attempted++;
                            if (sim.ApplyFertilizer()) succeeded++;
                        }
                        return (attempted, succeeded);
                    },
                    verifier: (sim, visitedStates) =>
                    {
                        bool progressedAll = visitedStates.Contains(PlantState.Vegetative)
                                             && visitedStates.Contains(PlantState.Budding)
                                             && sim.CurrentState == PlantState.Blooming
                                             && sim.Health >= 0.70f;
                        string note = progressedAll
                            ? "Verified full lifecycle progression Seedling->Vegetative->Budding->Blooming."
                            : $"Expected Blooming with H>=0.70; got {sim.CurrentState} (H={sim.Health:F2}, G={sim.Growth:F2}).";
                        return (progressedAll, note);
                    }));

                // 2. Drought / Neglect (Proposed Coupled Model) -> must transition to Wilting / Dormant
                report.scenarios.Add(RunScenario(
                    scenarioName: "Drought_Neglect_Proposed",
                    useBaseline: false,
                    durationSimSeconds: 240f,
                    ambientLight: 0.86f,
                    carePolicy: (sim, stepIdx, t) => (0, 0),
                    verifier: (sim, visitedStates) =>
                    {
                        bool stressed = (visitedStates.Contains(PlantState.Wilting) || sim.CurrentState == PlantState.Dormant)
                                        && sim.Moisture < 0.15f
                                        && sim.Health <= 0.42f;
                        string note = stressed
                            ? "Verified drought evapotranspiration depletion and deterministic transition to Wilting/Dormant."
                            : $"Expected drought Wilting/Dormant; got {sim.CurrentState} (M={sim.Moisture:F2}, H={sim.Health:F2}).";
                        return (stressed, note);
                    }));

                // 3. Overwatering Stress (Proposed Coupled Model) -> excessive watering induces root-rot Wilting
                report.scenarios.Add(RunScenario(
                    scenarioName: "Overwatering_Stress_Proposed",
                    useBaseline: false,
                    durationSimSeconds: 180f,
                    ambientLight: 0.65f,
                    carePolicy: (sim, stepIdx, t) =>
                    {
                        // Water excessively every 8 simulated seconds
                        if (stepIdx > 0 && stepIdx % Mathf.Max(1, Mathf.RoundToInt(8f / fixedStepSeconds)) == 0)
                        {
                            bool ok = sim.ApplyWater(1.2f);
                            return (1, ok ? 1 : 0);
                        }
                        return (0, 0);
                    },
                    verifier: (sim, visitedStates) =>
                    {
                        bool rootRotDetected = (visitedStates.Contains(PlantState.Wilting) || sim.CurrentState == PlantState.Dormant)
                                               && sim.Moisture >= 0.86f
                                               && sim.Health <= 0.45f;
                        string note = rootRotDetected
                            ? "Verified overwatering saturation, nutrient leaching, and root-rot stress transition."
                            : $"Expected overwatering stress; got {sim.CurrentState} (M={sim.Moisture:F2}, H={sim.Health:F2}).";
                        return (rootRotDetected, note);
                    }));

                // 4. Low-Light Stress (Proposed Coupled Model) -> dark environment stunts growth & induces wilting
                report.scenarios.Add(RunScenario(
                    scenarioName: "Low_Light_Stress_Proposed",
                    useBaseline: false,
                    durationSimSeconds: 220f,
                    ambientLight: 0.04f,
                    carePolicy: (sim, stepIdx, t) =>
                    {
                        int attempted = 0;
                        int succeeded = 0;
                        if (sim.Moisture < 0.48f)
                        {
                            attempted++;
                            if (sim.ApplyWater()) succeeded++;
                        }
                        return (attempted, succeeded);
                    },
                    verifier: (sim, visitedStates) =>
                    {
                        bool lowLightVerified = (visitedStates.Contains(PlantState.Wilting) || sim.CurrentState == PlantState.Dormant)
                                                && sim.Growth < 0.35f
                                                && sim.LightExposure < 0.12f;
                        string note = lowLightVerified
                            ? "Verified persistent low-light growth inhibition and stress decline without grow lamp."
                            : $"Expected stunted low-light stress; got {sim.CurrentState} (L={sim.LightExposure:F2}, G={sim.Growth:F2}).";
                        return (lowLightVerified, note);
                    }));

                // 5. Baseline Comparison — Optimal Schedule (Unregulated Fixed Baseline)
                report.scenarios.Add(RunScenario(
                    scenarioName: "Baseline_Comparison_Optimal",
                    useBaseline: true,
                    durationSimSeconds: 260f,
                    ambientLight: 0.72f,
                    carePolicy: (sim, stepIdx, t) =>
                    {
                        int attempted = 0;
                        int succeeded = 0;
                        if (sim.Moisture < 0.45f)
                        {
                            attempted++;
                            if (sim.ApplyWater()) succeeded++;
                        }
                        if (sim.Nutrients < 0.42f)
                        {
                            attempted++;
                            if (sim.ApplyFertilizer()) succeeded++;
                        }
                        return (attempted, succeeded);
                    },
                    verifier: (sim, visitedStates) =>
                    {
                        bool baselineRan = sim.Growth > 0.50f;
                        string note = baselineRan
                            ? "Baseline fixed model completed optimal schedule for comparative evaluation."
                            : "Baseline model did not advance growth as expected.";
                        return (baselineRan, note);
                    }));

                // 6. Baseline Comparison — Overwatering Schedule (Demonstrates Baseline's lack of coupling)
                report.scenarios.Add(RunScenario(
                    scenarioName: "Baseline_Comparison_Overwater",
                    useBaseline: true,
                    durationSimSeconds: 180f,
                    ambientLight: 0.65f,
                    carePolicy: (sim, stepIdx, t) =>
                    {
                        if (stepIdx > 0 && stepIdx % Mathf.Max(1, Mathf.RoundToInt(8f / fixedStepSeconds)) == 0)
                        {
                            bool ok = sim.ApplyWater(1.2f);
                            return (1, ok ? 1 : 0);
                        }
                        return (0, 0);
                    },
                    verifier: (sim, visitedStates) =>
                    {
                        // Baseline lacks overwatering toxicity coupling, so health stays unrealistically high (>0.75)
                        bool showsContrast = sim.Health > 0.75f && sim.CurrentState != PlantState.Wilting && sim.CurrentState != PlantState.Dormant;
                        string note = showsContrast
                            ? "Confirmed baseline contrast: fixed model ignores root-rot toxicity (H remains high despite flooding)."
                            : $"Unexpected baseline overwater behavior (H={sim.Health:F2}, state={sim.CurrentState}).";
                        return (showsContrast, note);
                    }));

                report.totalScenarios = report.scenarios.Count;
                int passed = 0;
                for (int i = 0; i < report.scenarios.Count; i++)
                {
                    if (report.scenarios[i].stateVerificationPassed) passed++;
                }
                report.passedScenarios = passed;

                ExportResults(report);
                LastReport = report;
                LastStatusMessage = $"Benchmark complete: {passed}/{report.totalScenarios} verified. Exported to Results/metrics.csv & benchmark_summary.json.";
                Debug.Log($"[BenchmarkRunner] {LastStatusMessage}\nCSV: {report.csvOutputPath}\nJSON: {report.jsonOutputPath}");
            }
            finally
            {
                // Restore original live state cleanly
                simulation.SetBaselineMode(savedBaselineFlag);
                simulation.ConfigureScenarioState(
                    savedSnapshot.moisture,
                    savedSnapshot.light,
                    savedSnapshot.nutrients,
                    savedSnapshot.health,
                    savedSnapshot.growth);
                simulation.SetTimeScale(savedTimeScale);
                simulation.SetPaused(savedPause);
                if (dayNightCycle != null) dayNightCycle.SetBenchmarkOverride(false);
                if (proceduralMesh != null) proceduralMesh.RebuildMeshNow();
                IsRunning = false;
            }

            return report;
        }

        private BenchmarkScenarioResult RunScenario(
            string scenarioName,
            bool useBaseline,
            float durationSimSeconds,
            float ambientLight,
            Func<PlantSimulation, int, float, (int attempted, int succeeded)> carePolicy,
            Func<PlantSimulation, HashSet<PlantState>, (bool passed, string note)> verifier)
        {
            simulation.SetBaselineMode(useBaseline);
            simulation.ResetSimulation(applyInitialValues: true);
            simulation.SetExternalLight(ambientLight);

            HashSet<PlantState> visitedStates = new HashSet<PlantState> { simulation.CurrentState };
            List<string> stateSequence = new List<string> { simulation.CurrentState.ToString() };
            PlantState lastSeen = simulation.CurrentState;

            int steps = Mathf.Max(1, Mathf.RoundToInt(durationSimSeconds / Mathf.Max(0.05f, fixedStepSeconds)));
            int totalAttempted = 0;
            int totalSucceeded = 0;

            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < steps; i++)
            {
                float t = i * fixedStepSeconds;
                simulation.SetExternalLight(ambientLight);
                simulation.StepSimulation(fixedStepSeconds);

                if (carePolicy != null)
                {
                    (int attempted, int succeeded) = carePolicy(simulation, i, t);
                    totalAttempted += attempted;
                    totalSucceeded += succeeded;
                }

                if (rebuildMeshDuringBenchmark && proceduralMesh != null && (i % 4 == 0 || i == steps - 1))
                {
                    proceduralMesh.RebuildMeshNow();
                }

                if (simulation.CurrentState != lastSeen)
                {
                    lastSeen = simulation.CurrentState;
                    visitedStates.Add(lastSeen);
                    stateSequence.Add(lastSeen.ToString());
                }
            }
            sw.Stop();

            if (proceduralMesh != null)
            {
                proceduralMesh.RebuildMeshNow();
            }

            (bool passed, string note) = verifier(simulation, visitedStates);
            float avgStepMs = (float)(sw.Elapsed.TotalMilliseconds / steps);
            float effectiveFrameMs = Application.isPlaying && smoothedFrameTimeMs > 0.1f
                ? smoothedFrameTimeMs
                : Mathf.Max(0.01f, avgStepMs);
            float estFps = effectiveFrameMs > 0.001f ? Mathf.Min(1000f / effectiveFrameMs, 10000f) : 0f;

            return new BenchmarkScenarioResult
            {
                scenarioName = scenarioName,
                modelType = useBaseline ? "Baseline" : "Proposed",
                durationSimSeconds = durationSimSeconds,
                totalSteps = steps,
                finalMoisture = simulation.Moisture,
                finalLight = simulation.LightExposure,
                finalNutrients = simulation.Nutrients,
                finalHealth = simulation.Health,
                finalGrowth = simulation.Growth,
                finalState = simulation.CurrentState.ToString(),
                transitionCount = simulation.TransitionLog.Count,
                transitionSequence = string.Join(" -> ", stateSequence),
                stateVerificationPassed = passed,
                verificationNote = note,
                careActionsAttempted = totalAttempted,
                careActionsSucceeded = totalSucceeded,
                interactionSuccessRate = totalAttempted > 0 ? (float)totalSucceeded / totalAttempted : 1f,
                avgStepTimeMs = avgStepMs,
                estimatedFps = estFps,
                finalMeshVertices = proceduralMesh != null ? proceduralMesh.VertexCount : 0,
                finalMeshTriangles = proceduralMesh != null ? proceduralMesh.TriangleCount : 0
            };
        }

        private static void ExportResults(BenchmarkSummaryReport report)
        {
            string resultsDir = ResolveResultsDirectory();
            Directory.CreateDirectory(resultsDir);

            string csvPath = Path.Combine(resultsDir, "metrics.csv");
            string jsonPath = Path.Combine(resultsDir, "benchmark_summary.json");
            report.csvOutputPath = csvPath;
            report.jsonOutputPath = jsonPath;

            // Write RFC-4180 clean CSV
            StringBuilder csv = new StringBuilder(2048);
            csv.AppendLine("scenario_name,model_type,duration_sim_s,total_steps,final_moisture,final_light,final_nutrients,final_health,final_growth,final_state,transition_count,transition_sequence,verification_passed,care_attempted,care_succeeded,interaction_success_rate,avg_step_time_ms,estimated_fps,mesh_vertices,mesh_triangles");

            for (int i = 0; i < report.scenarios.Count; i++)
            {
                BenchmarkScenarioResult r = report.scenarios[i];
                csv.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "{0},{1},{2:F1},{3},{4:F4},{5:F4},{6:F4},{7:F4},{8:F4},{9},{10},\"{11}\",{12},{13},{14},{15:F4},{16:F4},{17:F2},{18},{19}\n",
                    r.scenarioName,
                    r.modelType,
                    r.durationSimSeconds,
                    r.totalSteps,
                    r.finalMoisture,
                    r.finalLight,
                    r.finalNutrients,
                    r.finalHealth,
                    r.finalGrowth,
                    r.finalState,
                    r.transitionCount,
                    r.transitionSequence.Replace("\"", "'"),
                    r.stateVerificationPassed ? "PASS" : "FAIL",
                    r.careActionsAttempted,
                    r.careActionsSucceeded,
                    r.interactionSuccessRate,
                    r.avgStepTimeMs,
                    r.estimatedFps,
                    r.finalMeshVertices,
                    r.finalMeshTriangles);
            }

            File.WriteAllText(csvPath, csv.ToString(), Encoding.UTF8);

            // Write formatted JSON summary
            string json = JsonUtility.ToJson(report, true);
            File.WriteAllText(jsonPath, json, Encoding.UTF8);
        }

        /// <summary>
        /// Resolves VirtualPlantCaretaker/Results/ (sibling of Unity_Project/) when running inside
        /// the repository layout, falling back to persistentDataPath in standalone builds.
        /// </summary>
        public static string ResolveResultsDirectory()
        {
            try
            {
                DirectoryInfo assetsDir = new DirectoryInfo(Application.dataPath);
                DirectoryInfo unityProjectDir = assetsDir.Parent;
                DirectoryInfo submissionRoot = unityProjectDir != null ? unityProjectDir.Parent : null;
                if (submissionRoot != null && submissionRoot.Exists)
                {
                    return Path.Combine(submissionRoot.FullName, "Results");
                }
            }
            catch (Exception)
            {
                // Fall back safely in sandboxed standalone builds
            }

            return Path.Combine(Application.persistentDataPath, "Results");
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            if (baselineModel == null) baselineModel = FindAnyObjectByType<BaselinePlantModel>();
            if (proceduralMesh == null) proceduralMesh = FindAnyObjectByType<ProceduralPlantMesh>();
            if (dayNightCycle == null) dayNightCycle = FindAnyObjectByType<DayNightCycle>();
        }
    }
}
