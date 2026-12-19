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
    /// <summary>
    /// Automated multi-scenario scientific evaluation harness and legacy regression runner.
    /// Phase 2B.1 corrections:
    /// - Canonical 2-second grid strictly separated from event rows (exact 131 samples @ 260s, 91 @ 180s).
    /// - Physical intervention times aligned identically across timesteps via 1-based completed ticks.
    /// - Per-variable RMSE/SSE + aggregate RMSE/SSE and transition time deltas.
    /// - Matched diagnostic control runner (Low-Light 220s, Nutrient Depletion 320s, Pruning Unpruned 200s).
    /// - Explicit Action Audit log differentiating clamping/saturation from invalid actions.
    /// - Explicit PARTIAL status for 08_Accelerated_60x_Stability_Proposed (Runtime 60x &amp; RK4 BLOCKED).
    /// Owned by Member 5 (Evaluation, Baselines, Benchmarks &amp; HUD).
    /// </summary>
    public class BenchmarkRunner : MonoBehaviour
    {
        [Header("Scene Links (Read-Only Config/Settings Sources)")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private BaselinePlantModel baselineModel;
        [SerializeField] private ProceduralPlantMesh proceduralMesh;
        [SerializeField] private DayNightCycle dayNightCycle;

        [Header("Multi-Species Configurations (Optional; Auto-Discovers Genuine Assets)")]
        [SerializeField] private List<SpeciesConfigBinding> speciesConfigs = new List<SpeciesConfigBinding>();

        [Header("Benchmark Parameters")]
        [SerializeField] private float scientificStepSeconds = 0.05f;
        [SerializeField] private float trajectorySampleIntervalSeconds = 2.0f;
        [SerializeField] private bool rebuildMeshDuringBenchmark = true;

        private float smoothedFrameTimeMs = 16.67f;
        private IInteractionBenchmarkAdapter interactionAdapter;

        public bool IsRunning { get; private set; }
        public BenchmarkSummaryReport LastReport { get; private set; }
        public string LastStatusMessage { get; private set; } = "Ready to run automated benchmark.";

        public float LiveFrameTimeMs => smoothedFrameTimeMs;
        public float LiveFps => smoothedFrameTimeMs > 0.001f ? 1000f / smoothedFrameTimeMs : 0f;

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

        public void RegisterInteractionAdapter(IInteractionBenchmarkAdapter adapter)
        {
            interactionAdapter = adapter;
        }

        /// <summary>
        /// Backward-compatible parameterless entry point consumed by team CI and legacy callers.
        /// Always executes exactly the original six legacy regression scenarios on a single
        /// default PlantConfig, even when multiple species configs exist in the project.
        /// Use RunScientific10Suite() or RunAllScenarios(BenchmarkRunOptions) for Scientific10.
        /// </summary>
        [ContextMenu("Run Automated Benchmark Suite (Legacy 6-Scenario Regression)")]
        public BenchmarkSummaryReport RunAllScenarios()
        {
            return RunAllScenarios(new BenchmarkRunOptions
            {
                SuiteMode = BenchmarkSuiteMode.LegacyRegression6,
                TrajectorySampleIntervalSeconds = trajectorySampleIntervalSeconds,
                ExportResults = true,
                ExportTrajectories = false
            });
        }

        [ContextMenu("Run Scientific 10-Scenario Suite")]
        public BenchmarkSummaryReport RunScientific10Suite(string outputDirectoryOverride = null, bool exportResults = true)
        {
            return RunAllScenarios(new BenchmarkRunOptions
            {
                SuiteMode = BenchmarkSuiteMode.Scientific10,
                ScientificStepSeconds = scientificStepSeconds,
                TrajectorySampleIntervalSeconds = trajectorySampleIntervalSeconds,
                ExportResults = exportResults,
                ExportTrajectories = exportResults,
                OutputDirectoryOverride = outputDirectoryOverride
            });
        }

        [ContextMenu("Run Legacy 6-Scenario Regression Suite")]
        public BenchmarkSummaryReport RunLegacyRegressionSuite(string outputDirectoryOverride = null, bool exportResults = true)
        {
            return RunAllScenarios(new BenchmarkRunOptions
            {
                SuiteMode = BenchmarkSuiteMode.LegacyRegression6,
                TrajectorySampleIntervalSeconds = trajectorySampleIntervalSeconds,
                ExportResults = exportResults,
                ExportTrajectories = exportResults,
                OutputDirectoryOverride = outputDirectoryOverride
            });
        }

        public BenchmarkSummaryReport RunAllScenarios(BenchmarkRunOptions options)
        {
            BenchmarkRunOptions effectiveOptions = options ?? BenchmarkRunOptions.Default;

            if (IsRunning)
            {
                LastStatusMessage = "Benchmark rejected: another run is already in progress.";
                Debug.LogWarning($"[BenchmarkRunner] {LastStatusMessage}");
                return LastReport;
            }

            ResolveReferences();

            List<SpeciesConfigBinding> activeSpecies = ResolveActiveSpecies(effectiveOptions, out List<SpeciesEvaluationStatus> speciesMatrix);
            if (activeSpecies.Count == 0)
            {
                throw new InvalidOperationException("No valid PlantConfig available to execute benchmarks.");
            }

            IsRunning = true;
            Stopwatch totalSw = Stopwatch.StartNew();
            string runId = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", CultureInfo.InvariantCulture);

            BenchmarkSummaryReport report = new BenchmarkSummaryReport
            {
                schemaVersion = "2.3-phase2b2",
                runId = runId,
                suiteMode = effectiveOptions.SuiteMode.ToString(),
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                executionContext = Application.isPlaying ? "PlayMode" : "EditMode",
                isolatedExecution = true,
                performanceMeasurementScope = "cpu_simulation_and_mesh_only",
                renderedFpsMeasured = false,
                measuredRenderedFps = 0f,
                measuredRenderedFrameTimeMs = 0f,
                raycastInteractionMeasured = false,
                csvRelativePath = "Results/metrics.csv",
                jsonRelativePath = "Results/benchmark_summary.json",
                trajectoriesRelativePath = "Results/timeseries_trajectories.csv",
                speciesMatrix = speciesMatrix,
                allControlledComparisonsValid = true,
                controlledComparisonStatus = effectiveOptions.SuiteMode == BenchmarkSuiteMode.Scientific10 ? "PASS" : "NOT_APPLICABLE"
            };

            bool includeMesh = effectiveOptions.IncludeProceduralMeshOverride ?? rebuildMeshDuringBenchmark;
            bool rebuildMeshEvery4Ticks = effectiveOptions.SuiteMode == BenchmarkSuiteMode.LegacyRegression6;

            try
            {
                for (int sIdx = 0; sIdx < activeSpecies.Count; sIdx++)
                {
                    SpeciesConfigBinding binding = activeSpecies[sIdx];
                    ConfigProvenanceInfo provenance = PlantConfigProvenance.Inspect(binding.config, binding.speciesId);
                    report.configProvenance.Add(provenance);

                    List<BenchmarkScenarioDefinition> defs = effectiveOptions.SuiteMode == BenchmarkSuiteMode.Scientific10
                        ? BenchmarkScenarioCatalog.BuildScientificSuite(binding.config, binding.speciesId, effectiveOptions.ScientificStepSeconds)
                        : BenchmarkScenarioCatalog.BuildLegacyRegressionSuite(binding.config, binding.speciesId);

                    for (int i = 0; i < defs.Count; i++) defs[i].Validate();

                    using (BenchmarkIsolationRig rig = BenchmarkIsolationRig.Create(
                               binding.config,
                               baselineModel,
                               proceduralMesh,
                               includeProceduralMesh: includeMesh))
                    {
                        Dictionary<string, BenchmarkScenarioResult> byId = new Dictionary<string, BenchmarkScenarioResult>(defs.Count);
                        Dictionary<string, BenchmarkScenarioDefinition> defById = new Dictionary<string, BenchmarkScenarioDefinition>(defs.Count);
                        Dictionary<string, ConfigProvenanceInfo> provById = new Dictionary<string, ConfigProvenanceInfo>(defs.Count);

                        // In Scientific10 mode, execute the genuine equal-duration CTRL_05 control on the exact
                        // same rig & PlantConfig so Scenario 05 validates against an actual control while keeping
                        // diagnosticControls strictly separate from the 10 mandatory scenarios.
                        MatchedControlReference lowLightControlRef = default;
                        if (effectiveOptions.SuiteMode == BenchmarkSuiteMode.Scientific10)
                        {
                            List<BenchmarkScenarioDefinition> diagCtrls = BenchmarkScenarioCatalog.BuildMatchedDiagnosticControls(
                                binding.config, binding.speciesId, effectiveOptions.ScientificStepSeconds);
                            BenchmarkScenarioDefinition ctrl05Def = diagCtrls.Find(c => c.ScenarioId == "CTRL_05_Low_Light_Matched_Control");
                            if (ctrl05Def != null)
                            {
                                ctrl05Def.Validate();
                                BenchmarkScenarioResult ctrl05Res = ExecuteScenarioDefinition(
                                    rig,
                                    ctrl05Def,
                                    runId,
                                    effectiveOptions,
                                    provenance,
                                    rebuildMeshEvery4Ticks: false,
                                    matchedControl: default,
                                    outTrajectories: null,
                                    outActionAudits: null,
                                    outControlRef: out lowLightControlRef);
                                report.diagnosticControls.Add(ctrl05Res);
                            }
                        }

                        for (int i = 0; i < defs.Count; i++)
                        {
                            BenchmarkScenarioDefinition def = defs[i];
                            MatchedControlReference ctrlForDef = def.ScenarioId == "05_Low_Light_Stress_Proposed"
                                ? lowLightControlRef
                                : default;

                            BenchmarkScenarioResult res = ExecuteScenarioDefinition(
                                rig,
                                def,
                                runId,
                                effectiveOptions,
                                provenance,
                                rebuildMeshEvery4Ticks,
                                matchedControl: ctrlForDef,
                                outTrajectories: report.trajectories,
                                outActionAudits: report.actionAudits,
                                outControlRef: out _);

                            report.scenarios.Add(res);
                            byId[def.ScenarioId] = res;
                            defById[def.ScenarioId] = def;
                            provById[def.ScenarioId] = provenance;
                        }

                        if (effectiveOptions.SuiteMode == BenchmarkSuiteMode.Scientific10)
                        {
                            EvaluateAndEnforceEquivalencePair(
                                report, "Optimal_Care_Matched_Pair",
                                byId, defById, provById,
                                "01_Optimal_Care_Proposed", "09_Optimal_Care_Baseline");
                            EvaluateAndEnforceEquivalencePair(
                                report, "Overwatering_Matched_Pair",
                                byId, defById, provById,
                                "04_Overwatering_Stress_Proposed", "10_Overwatering_Stress_Baseline");
                        }
                    }
                }

                totalSw.Stop();
                report.totalBenchmarkWallTimeMs = (float)totalSw.Elapsed.TotalMilliseconds;
                report.totalScenarios = report.scenarios.Count;
                report.totalTrajectorySamples = report.trajectories.Count;

                int executed = 0, passed = 0, partial = 0, failed = 0;
                bool anyRaycast = false;
                for (int i = 0; i < report.scenarios.Count; i++)
                {
                    BenchmarkScenarioResult r = report.scenarios[i];
                    if (r.executionSucceeded) executed++;
                    if (r.verificationStatus == "PASS") passed++;
                    else if (r.verificationStatus == "PARTIAL") partial++;
                    else failed++;
                    if (r.raycastInteractionMeasured) anyRaycast = true;
                }
                report.executedScenarios = executed;
                report.passedScenarios = passed;
                report.partialScenarios = partial;
                report.failedScenarios = failed;
                report.raycastInteractionMeasured = anyRaycast;

                if (effectiveOptions.ExportResults)
                {
                    string targetDir = string.IsNullOrWhiteSpace(effectiveOptions.OutputDirectoryOverride)
                        ? ResolveResultsDirectory()
                        : effectiveOptions.OutputDirectoryOverride;

                    BenchmarkExporter.ExportAll(
                        report,
                        targetDir,
                        exportTrajectories: effectiveOptions.ExportTrajectories,
                        onAfterFileCommitted: effectiveOptions.OnAfterExportFileCommitted);

                    LastStatusMessage = $"Benchmark complete ({effectiveOptions.SuiteMode}, isolated): {passed} PASS, {partial} PARTIAL, {failed} FAIL ({report.totalTrajectorySamples} trajectory samples).";
                }
                else
                {
                    LastStatusMessage = $"Benchmark complete ({effectiveOptions.SuiteMode}, dry-run): {passed} PASS, {partial} PARTIAL, {failed} FAIL.";
                }

                LastReport = report;
                Debug.Log($"[BenchmarkRunner] {LastStatusMessage}");
                return report;
            }
            catch (Exception ex)
            {
                LastStatusMessage = $"Benchmark aborted cleanly: {ex.Message}";
                Debug.LogError($"[BenchmarkRunner] {LastStatusMessage}");
                throw;
            }
            finally
            {
                IsRunning = false;
            }
        }

        public BenchmarkScenarioResult RunCustomScenarioForTesting(
            BenchmarkScenarioDefinition definition,
            PlantConfig configOverride = null,
            BenchmarkRunOptions options = null,
            MatchedControlReference? matchedControlOverride = null)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            definition.Validate();
            if (IsRunning) throw new InvalidOperationException("Cannot execute custom test scenario while another benchmark run is active.");

            ResolveReferences();
            PlantConfig cfg = configOverride != null ? configOverride : (simulation != null ? simulation.Config : PlantConfig.CreateRuntimeDefault());
            BenchmarkRunOptions opts = options ?? new BenchmarkRunOptions { ExportResults = false, ExportTrajectories = false };
            ConfigProvenanceInfo provenance = PlantConfigProvenance.Inspect(cfg, definition.Schedule.SpeciesId);

            IsRunning = true;
            try
            {
                using (BenchmarkIsolationRig rig = BenchmarkIsolationRig.Create(cfg, baselineModel, proceduralMesh, includeProceduralMesh: false))
                {
                    return ExecuteScenarioDefinition(
                        rig, definition, "TEST_CUSTOM", opts, provenance, false,
                        matchedControlOverride ?? default, null, null, out _);
                }
            }
            finally
            {
                IsRunning = false;
            }
        }

        /// <summary>
        /// Controlled testing entry point to verify paired Proposed vs. Baseline schedule equivalence
        /// enforcement (including deliberate schedule mismatches, initial-condition mismatches,
        /// missing paired scenarios, and species/config mismatches).
        /// </summary>
        public BenchmarkSummaryReport RunCustomControlledPairForTesting(
            string pairName,
            BenchmarkScenarioDefinition proposedDef,
            BenchmarkScenarioDefinition baselineDef,
            PlantConfig proposedConfigOverride = null,
            PlantConfig baselineConfigOverride = null)
        {
            if (IsRunning) throw new InvalidOperationException("Cannot execute custom controlled pair while another benchmark run is active.");
            ResolveReferences();

            PlantConfig defaultCfg = simulation != null && simulation.Config != null ? simulation.Config : PlantConfig.CreateRuntimeDefault();
            PlantConfig propCfg = proposedConfigOverride != null ? proposedConfigOverride : defaultCfg;
            PlantConfig baseCfg = baselineConfigOverride != null ? baselineConfigOverride : defaultCfg;

            BenchmarkRunOptions opts = new BenchmarkRunOptions
            {
                SuiteMode = BenchmarkSuiteMode.Scientific10,
                ExportResults = false,
                ExportTrajectories = false
            };

            BenchmarkSummaryReport report = new BenchmarkSummaryReport
            {
                schemaVersion = "2.3-phase2b2",
                runId = "TEST_PAIR",
                suiteMode = "ControlledPairTest",
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                executionContext = Application.isPlaying ? "PlayMode" : "EditMode",
                isolatedExecution = true,
                allControlledComparisonsValid = true,
                controlledComparisonStatus = "PASS"
            };

            IsRunning = true;
            try
            {
                Dictionary<string, BenchmarkScenarioResult> byId = new Dictionary<string, BenchmarkScenarioResult>(2);
                Dictionary<string, BenchmarkScenarioDefinition> defById = new Dictionary<string, BenchmarkScenarioDefinition>(2);
                Dictionary<string, ConfigProvenanceInfo> provById = new Dictionary<string, ConfigProvenanceInfo>(2);

                string propId = proposedDef != null ? proposedDef.ScenarioId : "MISSING_PROPOSED";
                string baseId = baselineDef != null ? baselineDef.ScenarioId : "MISSING_BASELINE";

                if (proposedDef != null)
                {
                    proposedDef.Validate();
                    ConfigProvenanceInfo propProv = PlantConfigProvenance.Inspect(propCfg, proposedDef.Schedule.SpeciesId);
                    using (BenchmarkIsolationRig rig = BenchmarkIsolationRig.Create(propCfg, baselineModel, proceduralMesh, includeProceduralMesh: false))
                    {
                        BenchmarkScenarioResult res = ExecuteScenarioDefinition(rig, proposedDef, "TEST_PAIR", opts, propProv, false, default, null, null, out _);
                        report.scenarios.Add(res);
                        byId[proposedDef.ScenarioId] = res;
                        defById[proposedDef.ScenarioId] = proposedDef;
                        provById[proposedDef.ScenarioId] = propProv;
                    }
                }

                if (baselineDef != null)
                {
                    baselineDef.Validate();
                    ConfigProvenanceInfo baseProv = PlantConfigProvenance.Inspect(baseCfg, baselineDef.Schedule.SpeciesId);
                    using (BenchmarkIsolationRig rig = BenchmarkIsolationRig.Create(baseCfg, baselineModel, proceduralMesh, includeProceduralMesh: false))
                    {
                        BenchmarkScenarioResult res = ExecuteScenarioDefinition(rig, baselineDef, "TEST_PAIR", opts, baseProv, false, default, null, null, out _);
                        report.scenarios.Add(res);
                        byId[baselineDef.ScenarioId] = res;
                        defById[baselineDef.ScenarioId] = baselineDef;
                        provById[baselineDef.ScenarioId] = baseProv;
                    }
                }

                EvaluateAndEnforceEquivalencePair(report, pairName, byId, defById, provById, propId, baseId);

                report.totalScenarios = report.scenarios.Count;
                int executed = 0, passed = 0, partial = 0, failed = 0;
                for (int i = 0; i < report.scenarios.Count; i++)
                {
                    BenchmarkScenarioResult r = report.scenarios[i];
                    if (r.executionSucceeded) executed++;
                    if (r.verificationStatus == "PASS") passed++;
                    else if (r.verificationStatus == "PARTIAL") partial++;
                    else failed++;
                }
                report.executedScenarios = executed;
                report.passedScenarios = passed;
                report.partialScenarios = partial;
                report.failedScenarios = failed;

                return report;
            }
            finally
            {
                IsRunning = false;
            }
        }

        /// <summary>
        /// Runs the corrected Phase 2B.1 Euler timestep sensitivity study (0.25s, 0.10s, 0.05s)
        /// strictly on the canonical 2-second grid (exact 131 samples @ 260s, 91 samples @ 180s),
        /// exporting both summary metrics and raw trajectories for independent Python recalculation.
        /// </summary>
        public TimestepSensitivityReport RunTimestepSensitivityStudy(
            float[] timesteps = null,
            string outputDirectoryOverride = null)
        {
            if (IsRunning) throw new InvalidOperationException("Cannot execute sensitivity study while another benchmark run is active.");

            ResolveReferences();
            float[] dts = timesteps != null && timesteps.Length > 0 ? timesteps : new[] { 0.25f, 0.10f, 0.05f };
            float finestDt = float.MaxValue;
            for (int i = 0; i < dts.Length; i++)
            {
                if (dts[i] <= 0f || float.IsNaN(dts[i])) throw new ArgumentOutOfRangeException(nameof(timesteps));
                if (dts[i] < finestDt) finestDt = dts[i];
            }

            PlantConfig cfg = simulation != null && simulation.Config != null ? simulation.Config : PlantConfig.CreateRuntimeDefault();
            string speciesId = "DefaultPlantConfig";

            TimestepSensitivityReport study = new TimestepSensitivityReport
            {
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                speciesId = speciesId,
                referenceDtSeconds = finestDt
            };

            string[] scenarioIds = { "01_Optimal_Care_Proposed", "04_Overwatering_Stress_Proposed" };

            IsRunning = true;
            try
            {
                using (BenchmarkIsolationRig rig = BenchmarkIsolationRig.Create(cfg, baselineModel, proceduralMesh, includeProceduralMesh: false))
                {
                    BenchmarkRunOptions dryOpts = new BenchmarkRunOptions
                    {
                        SuiteMode = BenchmarkSuiteMode.Scientific10,
                        ExportResults = false,
                        ExportTrajectories = true,
                        TrajectorySampleIntervalSeconds = 2.0f
                    };

                    ConfigProvenanceInfo sensProv = PlantConfigProvenance.Inspect(cfg, speciesId);
                    for (int sc = 0; sc < scenarioIds.Length; sc++)
                    {
                        string targetId = scenarioIds[sc];
                        Dictionary<float, List<BenchmarkTrajectorySample>> trajByDt = new Dictionary<float, List<BenchmarkTrajectorySample>>();
                        Dictionary<float, TimestepSensitivityEntry> entryByDt = new Dictionary<float, TimestepSensitivityEntry>();
                        Dictionary<float, Dictionary<string, float>> transTimesByDt = new Dictionary<float, Dictionary<string, float>>();

                        for (int d = 0; d < dts.Length; d++)
                        {
                            float dt = dts[d];
                            List<BenchmarkScenarioDefinition> suite = BenchmarkScenarioCatalog.BuildScientificSuite(cfg, speciesId, dt);
                            BenchmarkScenarioDefinition def = suite.Find(x => x.ScenarioId == targetId);

                            List<BenchmarkTrajectorySample> traj = new List<BenchmarkTrajectorySample>(256);
                            BenchmarkScenarioResult res = ExecuteScenarioDefinition(rig, def, $"SENS_dt{dt:F2}", dryOpts, sensProv, false, default, traj, null, out _);

                            // Tag scenarioId with dt in rawTrajectories so Python can load all timesteps from one CSV cleanly
                            for (int k = 0; k < traj.Count; k++)
                            {
                                study.rawTrajectories.Add(traj[k]);
                            }

                            List<string> transStrings = new List<string>();
                            Dictionary<string, float> transMap = new Dictionary<string, float>();
                            for (int k = 0; k < rig.Simulation.TransitionLog.Count; k++)
                            {
                                StateTransitionRecord rec = rig.Simulation.TransitionLog[k];
                                string key = rec.toState.ToString();
                                // Exact tick time from transition record snapped to dt grid
                                int transTick = Mathf.RoundToInt(rec.simulationTime / dt);
                                float exactTransTime = (float)((double)transTick * dt);
                                transStrings.Add($"{key}@{exactTransTime:F2}s");
                                if (!transMap.ContainsKey(key)) transMap[key] = exactTransTime;
                            }

                            int expectedCanonical = Mathf.RoundToInt(def.Schedule.DurationSimSeconds / 2.0f) + 1;
                            TimestepSensitivityEntry entry = new TimestepSensitivityEntry
                            {
                                scenarioId = targetId,
                                speciesId = speciesId,
                                durationSimSeconds = def.Schedule.DurationSimSeconds,
                                dtSeconds = dt,
                                totalSteps = res.totalSteps,
                                expectedCanonicalSamples = expectedCanonical,
                                finalMoisture = res.finalMoisture,
                                finalLight = res.finalLight,
                                finalNutrients = res.finalNutrients,
                                finalHealth = res.finalHealth,
                                finalGrowth = res.finalGrowth,
                                finalState = res.finalState,
                                transitionCount = res.transitionCount,
                                transitionTimestamps = string.Join("; ", transStrings)
                            };

                            trajByDt[dt] = traj;
                            entryByDt[dt] = entry;
                            transTimesByDt[dt] = transMap;
                        }

                        List<BenchmarkTrajectorySample> refTraj = trajByDt[finestDt];
                        Dictionary<string, float> refTrans = transTimesByDt[finestDt];

                        for (int d = 0; d < dts.Length; d++)
                        {
                            float dt = dts[d];
                            TimestepSensitivityEntry entry = entryByDt[dt];
                            entry.errorVsFinest = ComputeCanonicalGridError(
                                refTraj,
                                trajByDt[dt],
                                entry.expectedCanonicalSamples,
                                $"Euler_dt={finestDt:F2}s_Ref",
                                finestDt,
                                dt);

                            List<string> deltas = new List<string>();
                            foreach (KeyValuePair<string, float> kv in refTrans)
                            {
                                if (transTimesByDt[dt].TryGetValue(kv.Key, out float compT))
                                {
                                    float diff = compT - kv.Value;
                                    deltas.Add($"{kv.Key}:{diff:+0.00;-0.00;0.00}s");
                                }
                            }
                            entry.transitionTimeDeltasVsRef = string.Join("; ", deltas);
                            study.entries.Add(entry);
                        }
                    }
                }

                if (!string.IsNullOrWhiteSpace(outputDirectoryOverride))
                {
                    BenchmarkExporter.ExportSensitivityReport(study, outputDirectoryOverride);
                }

                return study;
            }
            finally
            {
                IsRunning = false;
            }
        }

        /// <summary>
        /// Executes the 3 equal-duration matched diagnostic control experiments (Phase 2B.1):
        /// - 05_Low_Light_Stress_Proposed vs CTRL_05_Low_Light_Matched_Control (220s, L=0.04 vs 0.72)
        /// - 06_Nutrient_Depletion_Proposed vs CTRL_06_Nutrient_Depletion_Matched_Control (320s, 0 vs 4 fert)
        /// - 07_Pruning_Recovery_Proposed vs CTRL_07_Pruning_Recovery_Unpruned_Control (200s, Prune vs Unpruned)
        /// </summary>
        public MatchedControlsReport RunMatchedControlExperiments(string outputDirectoryOverride = null)
        {
            if (IsRunning) throw new InvalidOperationException("Cannot execute matched control experiments while another benchmark run is active.");

            ResolveReferences();
            PlantConfig cfg = simulation != null && simulation.Config != null ? simulation.Config : PlantConfig.CreateRuntimeDefault();
            string speciesId = "DefaultPlantConfig";
            float dt = scientificStepSeconds;

            MatchedControlsReport report = new MatchedControlsReport
            {
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                speciesId = speciesId
            };

            IsRunning = true;
            try
            {
                List<BenchmarkScenarioDefinition> sci = BenchmarkScenarioCatalog.BuildScientificSuite(cfg, speciesId, dt);
                List<BenchmarkScenarioDefinition> ctrls = BenchmarkScenarioCatalog.BuildMatchedDiagnosticControls(cfg, speciesId, dt);

                BenchmarkRunOptions opts = new BenchmarkRunOptions
                {
                    SuiteMode = BenchmarkSuiteMode.Scientific10,
                    ScientificStepSeconds = dt,
                    TrajectorySampleIntervalSeconds = 2.0f,
                    ExportResults = false,
                    ExportTrajectories = true
                };

                ConfigProvenanceInfo ctrlProv = PlantConfigProvenance.Inspect(cfg, speciesId);
                using (BenchmarkIsolationRig rig = BenchmarkIsolationRig.Create(cfg, baselineModel, proceduralMesh, includeProceduralMesh: false))
                {
                    // 1. Low-Light (220s) vs CTRL_05 (220s)
                    BenchmarkScenarioDefinition def05 = sci.Find(x => x.ScenarioId == "05_Low_Light_Stress_Proposed");
                    BenchmarkScenarioDefinition ctrl05 = ctrls.Find(x => x.ScenarioId == "CTRL_05_Low_Light_Matched_Control");
                    BenchmarkScenarioResult resCtrl05 = ExecuteScenarioDefinition(rig, ctrl05, "CTRL_RUN", opts, ctrlProv, false, default, report.trajectories, null, out MatchedControlReference ctrl05Ref);
                    BenchmarkScenarioResult res05 = ExecuteScenarioDefinition(rig, def05, "CTRL_RUN", opts, ctrlProv, false, ctrl05Ref, report.trajectories, null, out _);
                    report.controlResults.Add(resCtrl05);
                    report.comparisons.Add(new MatchedControlComparisonRecord
                    {
                        comparisonName = "LowLight_vs_EqualDurationControl_220s",
                        treatmentScenarioId = res05.scenarioId,
                        controlScenarioId = resCtrl05.scenarioId,
                        durationSimSeconds = 220f,
                        dtSeconds = dt,
                        manipulatedVariable = "ExternalLight (0.04 vs 0.72)",
                        treatmentFinalMoisture = res05.finalMoisture,
                        controlFinalMoisture = resCtrl05.finalMoisture,
                        treatmentFinalNutrients = res05.finalNutrients,
                        controlFinalNutrients = resCtrl05.finalNutrients,
                        treatmentFinalHealth = res05.finalHealth,
                        controlFinalHealth = resCtrl05.finalHealth,
                        treatmentFinalGrowth = res05.finalGrowth,
                        controlFinalGrowth = resCtrl05.finalGrowth,
                        treatmentFinalState = res05.finalState,
                        controlFinalState = resCtrl05.finalState,
                        deltaGrowthTreatmentMinusControl = res05.finalGrowth - resCtrl05.finalGrowth,
                        deltaHealthTreatmentMinusControl = res05.finalHealth - resCtrl05.finalHealth,
                        growthRatioTreatmentOverControl = resCtrl05.finalGrowth > 1e-5f ? res05.finalGrowth / resCtrl05.finalGrowth : 0f,
                        confoundingAssessment = resCtrl05.diagnosticSummary
                    });

                    // 2. Nutrient Depletion (320s) vs CTRL_06 (320s)
                    BenchmarkScenarioDefinition def06 = sci.Find(x => x.ScenarioId == "06_Nutrient_Depletion_Proposed");
                    BenchmarkScenarioDefinition ctrl06 = ctrls.Find(x => x.ScenarioId == "CTRL_06_Nutrient_Depletion_Matched_Control");
                    BenchmarkScenarioResult resCtrl06 = ExecuteScenarioDefinition(rig, ctrl06, "CTRL_RUN", opts, ctrlProv, false, default, report.trajectories, null, out MatchedControlReference ctrl06Ref);
                    BenchmarkScenarioResult res06 = ExecuteScenarioDefinition(rig, def06, "CTRL_RUN", opts, ctrlProv, false, ctrl06Ref, report.trajectories, null, out _);
                    report.controlResults.Add(resCtrl06);
                    report.comparisons.Add(new MatchedControlComparisonRecord
                    {
                        comparisonName = "NutrientDepletion_vs_NutrientSufficientControl_320s",
                        treatmentScenarioId = res06.scenarioId,
                        controlScenarioId = resCtrl06.scenarioId,
                        durationSimSeconds = 320f,
                        dtSeconds = dt,
                        manipulatedVariable = "Fertilizer (0 vs 4 scheduled applications)",
                        treatmentFinalMoisture = res06.finalMoisture,
                        controlFinalMoisture = resCtrl06.finalMoisture,
                        treatmentFinalNutrients = res06.finalNutrients,
                        controlFinalNutrients = resCtrl06.finalNutrients,
                        treatmentFinalHealth = res06.finalHealth,
                        controlFinalHealth = resCtrl06.finalHealth,
                        treatmentFinalGrowth = res06.finalGrowth,
                        controlFinalGrowth = resCtrl06.finalGrowth,
                        treatmentFinalState = res06.finalState,
                        controlFinalState = resCtrl06.finalState,
                        deltaGrowthTreatmentMinusControl = res06.finalGrowth - resCtrl06.finalGrowth,
                        deltaHealthTreatmentMinusControl = res06.finalHealth - resCtrl06.finalHealth,
                        growthRatioTreatmentOverControl = resCtrl06.finalGrowth > 1e-5f ? res06.finalGrowth / resCtrl06.finalGrowth : 0f,
                        confoundingAssessment = $"Treatment: {res06.diagnosticSummary} | Control: {resCtrl06.diagnosticSummary}"
                    });

                    // 3. Pruning Recovery (200s) vs CTRL_07 Unpruned (200s) + Full Action Audit
                    BenchmarkScenarioDefinition def07 = sci.Find(x => x.ScenarioId == "07_Pruning_Recovery_Proposed");
                    BenchmarkScenarioDefinition ctrl07 = ctrls.Find(x => x.ScenarioId == "CTRL_07_Pruning_Recovery_Unpruned_Control");
                    BenchmarkScenarioResult res07 = ExecuteScenarioDefinition(rig, def07, "CTRL_RUN", opts, ctrlProv, false, default, report.trajectories, report.actionAudits, out _);
                    BenchmarkScenarioResult resCtrl07 = ExecuteScenarioDefinition(rig, ctrl07, "CTRL_RUN", opts, ctrlProv, false, default, report.trajectories, report.actionAudits, out _);
                    report.controlResults.Add(resCtrl07);
                    report.comparisons.Add(new MatchedControlComparisonRecord
                    {
                        comparisonName = "PruningRecovery_vs_UnprunedControl_200s",
                        treatmentScenarioId = res07.scenarioId,
                        controlScenarioId = resCtrl07.scenarioId,
                        durationSimSeconds = 200f,
                        dtSeconds = dt,
                        manipulatedVariable = "Prune interventions at t=68s & t=74s (present vs omitted)",
                        treatmentFinalMoisture = res07.finalMoisture,
                        controlFinalMoisture = resCtrl07.finalMoisture,
                        treatmentFinalNutrients = res07.finalNutrients,
                        controlFinalNutrients = resCtrl07.finalNutrients,
                        treatmentFinalHealth = res07.finalHealth,
                        controlFinalHealth = resCtrl07.finalHealth,
                        treatmentFinalGrowth = res07.finalGrowth,
                        controlFinalGrowth = resCtrl07.finalGrowth,
                        treatmentFinalState = res07.finalState,
                        controlFinalState = resCtrl07.finalState,
                        deltaGrowthTreatmentMinusControl = res07.finalGrowth - resCtrl07.finalGrowth,
                        deltaHealthTreatmentMinusControl = res07.finalHealth - resCtrl07.finalHealth,
                        growthRatioTreatmentOverControl = resCtrl07.finalGrowth > 1e-5f ? res07.finalGrowth / resCtrl07.finalGrowth : 0f,
                        confoundingAssessment = $"Pruned: {res07.diagnosticSummary} | Unpruned: {resCtrl07.diagnosticSummary}"
                    });
                }

                if (!string.IsNullOrWhiteSpace(outputDirectoryOverride))
                {
                    BenchmarkExporter.ExportMatchedControlsReport(report, outputDirectoryOverride);
                }

                return report;
            }
            finally
            {
                IsRunning = false;
            }
        }

        private BenchmarkScenarioResult ExecuteScenarioDefinition(
            BenchmarkIsolationRig rig,
            BenchmarkScenarioDefinition def,
            string runId,
            BenchmarkRunOptions options,
            ConfigProvenanceInfo provenance,
            bool rebuildMeshEvery4Ticks,
            MatchedControlReference matchedControl,
            List<BenchmarkTrajectorySample> outTrajectories,
            List<BenchmarkActionAuditRecord> outActionAudits,
            out MatchedControlReference outControlRef)
        {
            PlantSimulation isolatedSim = rig.Simulation;
            ProceduralPlantMesh isolatedMesh = rig.ProceduralMesh;
            BenchmarkCareSchedule schedule = def.Schedule;

            List<BenchmarkTrajectorySample> referenceTraj = null;
            List<BenchmarkTrajectorySample> eulerAccelTraj = null;
            if (def.CompareAgainstAcceleratedStep)
            {
                // 1. Fine 1x RK4 numerical reference (dt=0.01s) over exact scenario schedule
                isolatedSim.SetIntegrationMethod(IntegrationMethod.RK4);
                referenceTraj = RunReferenceTrajectory(rig, def, 0.01f, options.TrajectorySampleIntervalSeconds);

                // 2. Explicit Euler accelerated pass (dt=execDt) for controlled Euler vs. RK4 comparison
                isolatedSim.SetIntegrationMethod(IntegrationMethod.Euler);
                eulerAccelTraj = RunReferenceTrajectory(rig, def, def.AcceleratedComparisonDt, options.TrajectorySampleIntervalSeconds);

                // 3. Execute main Scenario 08 trajectory with M1 RK4 integrator
                isolatedSim.SetIntegrationMethod(IntegrationMethod.RK4);
            }

            float execDt = def.CompareAgainstAcceleratedStep ? def.AcceleratedComparisonDt : schedule.StepSizeSeconds;
            BenchmarkCareSchedule execSchedule = def.CompareAgainstAcceleratedStep
                ? RequantizeScheduleForTimestep(schedule, execDt)
                : schedule;

            isolatedSim.SetBaselineMode(def.UseBaselineModel);
            isolatedSim.ConfigureScenarioState(
                execSchedule.InitialMoisture,
                execSchedule.InitialLight,
                execSchedule.InitialNutrients,
                execSchedule.InitialHealth,
                execSchedule.InitialGrowth);
            isolatedSim.SetExternalLight(execSchedule.ConstantAmbientLight);

            int totalSteps = execSchedule.TotalTicks;
            int sampleStride = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(execDt, options.TrajectorySampleIntervalSeconds) / execDt));

            ScenarioExecutionContext ctx = new ScenarioExecutionContext
            {
                Simulation = isolatedSim,
                Config = isolatedSim.Config,
                ConfigProvenance = provenance,
                Schedule = execSchedule,
                MatchedControl = matchedControl
            };

            PlantState lastState = isolatedSim.CurrentState;
            ctx.VisitedStates.Add(lastState);
            ctx.OrderedStateSequence.Add(lastState);
            UpdateMinMaxAndBounds(ctx, isolatedSim);

            // Track exact moisture-stress intervals (M < config.moistureCriticalLow) directly from simulation ticks
            float droughtThreshold = isolatedSim.Config != null ? isolatedSim.Config.moistureCriticalLow : 0.18f;
            List<string> droughtIntervals = new List<string>(4);
            bool inDrought = isolatedSim.Moisture < droughtThreshold;
            float droughtStart = inDrought ? 0f : -1f;
            float droughtEnd = inDrought ? 0f : -1f;
            float droughtMinM = inDrought ? isolatedSim.Moisture : 1f;
            float droughtMinT = inDrought ? 0f : -1f;

            // Keyed by 1-based completedTick so action at time T fires when completedTick * dt == T
            Dictionary<int, List<ScheduledCareAction>> actionsByCompletedTick = null;
            if (def.LegacyAdaptivePolicy == null && execSchedule.Actions.Count > 0)
            {
                actionsByCompletedTick = new Dictionary<int, List<ScheduledCareAction>>();
                for (int a = 0; a < execSchedule.Actions.Count; a++)
                {
                    ScheduledCareAction act = execSchedule.Actions[a];
                    if (!actionsByCompletedTick.TryGetValue(act.tickIndex, out List<ScheduledCareAction> bucket))
                    {
                        bucket = new List<ScheduledCareAction>(2);
                        actionsByCompletedTick[act.tickIndex] = bucket;
                    }
                    bucket.Add(act);
                }
            }

            List<BenchmarkTrajectorySample> localTraj = new List<BenchmarkTrajectorySample>(totalSteps / sampleStride + 16);
            int canonicalCount = 0;

            // Initial canonical grid sample at t = 0.000s
            localTraj.Add(CreateTrajectorySample(def, runId, options.SuiteMode.ToString(), execSchedule, execDt, 0f, true, "periodic", isolatedSim, string.Empty, string.Empty));
            canonicalCount++;

            int totalScheduled = 0, totalExecuted = 0, totalEffective = 0, meshRebuilds = 0;
            Stopwatch scenarioSw = Stopwatch.StartNew();
            Stopwatch simStepSw = new Stopwatch();
            Stopwatch meshSw = new Stopwatch();

            for (int tick = 0; tick < totalSteps; tick++)
            {
                options.OnStepHook?.Invoke(def.ScenarioName, tick);

                int completedTick = tick + 1;
                float exactSimTime = (float)((double)completedTick * execDt);
                float legacyTime = tick * execDt;
                string careEvent = string.Empty;
                string transitionEvent = string.Empty;

                simStepSw.Start();
                isolatedSim.SetExternalLight(execSchedule.ConstantAmbientLight);
                isolatedSim.StepSimulation(execDt);

                if (def.LegacyAdaptivePolicy != null)
                {
                    (int sch, int exe, int eff, string ev) = def.LegacyAdaptivePolicy(isolatedSim, tick, legacyTime);
                    totalScheduled += sch;
                    totalExecuted += exe;
                    totalEffective += eff;
                    careEvent = ev;
                }
                else if (actionsByCompletedTick != null && actionsByCompletedTick.TryGetValue(completedTick, out List<ScheduledCareAction> dueActions))
                {
                    for (int a = 0; a < dueActions.Count; a++)
                    {
                        ScheduledCareAction act = dueActions[a];
                        totalScheduled++;
                        totalExecuted++;

                        if (act.actionType == BenchmarkCareActionType.Water && isolatedSim.CurrentState == PlantState.Wilting)
                        {
                            ctx.EnteredStressBeforeRecovery = true;
                        }

                        bool ok = ExecuteScheduledActionWithAudit(def.ScenarioId, completedTick, exactSimTime, isolatedSim, act, ctx, outActionAudits);
                        if (ok) totalEffective++;

                        string token = $"{act.actionType}({act.multiplier.ToString("F1", CultureInfo.InvariantCulture)})";
                        careEvent = string.IsNullOrEmpty(careEvent) ? token : careEvent + "+" + token;
                    }
                }
                simStepSw.Stop();

                UpdateMinMaxAndBounds(ctx, isolatedSim);

                // Record exact pre-drought 120s checkpoint if within scenario duration
                if (!ctx.Has120sCheckpoint && Mathf.Abs(exactSimTime - 120f) <= execDt * 0.51f)
                {
                    ctx.Has120sCheckpoint = true;
                    ctx.GrowthAt120s = isolatedSim.Growth;
                    ctx.HealthAt120s = isolatedSim.Health;
                }

                // Track exact moisture-stress intervals (M < droughtThreshold)
                if (isolatedSim.Moisture < droughtThreshold)
                {
                    if (!inDrought)
                    {
                        inDrought = true;
                        droughtStart = exactSimTime;
                        droughtEnd = exactSimTime;
                        droughtMinM = isolatedSim.Moisture;
                        droughtMinT = exactSimTime;
                    }
                    else
                    {
                        droughtEnd = exactSimTime;
                        if (isolatedSim.Moisture < droughtMinM)
                        {
                            droughtMinM = isolatedSim.Moisture;
                            droughtMinT = exactSimTime;
                        }
                    }
                }
                else if (inDrought)
                {
                    droughtIntervals.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0:F2}s..{1:F2}s(minM={2:F4}@{3:F2}s)",
                        droughtStart, droughtEnd, droughtMinM, droughtMinT));
                    inDrought = false;
                }

                if (isolatedSim.CurrentState != lastState)
                {
                    PlantState prior = lastState;
                    PlantState next = isolatedSim.CurrentState;
                    if (prior == PlantState.Wilting && next != PlantState.Dormant && isolatedSim.Health < isolatedSim.Config.recoveryHealthThreshold)
                    {
                        ctx.ExitedWiltingBelowRecoveryThreshold = true;
                    }
                    lastState = next;
                    ctx.VisitedStates.Add(next);
                    ctx.OrderedStateSequence.Add(next);
                    transitionEvent = $"{prior}->{next}";
                    if (isolatedSim.TransitionLog.Count > 0)
                    {
                        ctx.Transitions.Add(isolatedSim.TransitionLog[isolatedSim.TransitionLog.Count - 1]);
                    }
                }

                if (rebuildMeshEvery4Ticks && isolatedMesh != null && (tick % 4 == 0 || tick == totalSteps - 1))
                {
                    meshSw.Start();
                    isolatedMesh.RebuildMeshNow();
                    meshSw.Stop();
                    meshRebuilds++;
                }

                bool isCanonical = (completedTick % sampleStride == 0) || (completedTick == totalSteps);
                bool hasEvent = !string.IsNullOrEmpty(careEvent) || !string.IsNullOrEmpty(transitionEvent);

                if (isCanonical || hasEvent)
                {
                    string kind = isCanonical && hasEvent ? "periodic+event" : (isCanonical ? "periodic" : "event");
                    localTraj.Add(CreateTrajectorySample(def, runId, options.SuiteMode.ToString(), execSchedule, execDt, exactSimTime, isCanonical, kind, isolatedSim, careEvent, transitionEvent));
                    if (isCanonical) canonicalCount++;
                }
            }

            if (inDrought)
            {
                droughtIntervals.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:F2}s..{1:F2}s(minM={2:F4}@{3:F2}s)",
                    droughtStart, droughtEnd, droughtMinM, droughtMinT));
                inDrought = false;
            }
            ctx.MoistureStressIntervalSummary = droughtIntervals.Count > 0 ? string.Join("; ", droughtIntervals) : "none";

            if (isolatedMesh != null)
            {
                meshSw.Start();
                isolatedMesh.RebuildMeshNow();
                meshSw.Stop();
                meshRebuilds++;
            }

            scenarioSw.Stop();

            if (referenceTraj != null)
            {
                int expectedCanonical = Mathf.RoundToInt(execSchedule.DurationSimSeconds / Mathf.Max(execDt, options.TrajectorySampleIntervalSeconds)) + 1;
                ctx.NumericalError = ComputeCanonicalGridError(
                    referenceTraj,
                    localTraj,
                    expectedCanonical,
                    "RK4_dt=0.01s_Ref",
                    0.01f,
                    execDt);

                if (eulerAccelTraj != null)
                {
                    BenchmarkNumericalErrorMetrics eulerErr = ComputeCanonicalGridError(
                        referenceTraj,
                        eulerAccelTraj,
                        expectedCanonical,
                        "RK4_dt=0.01s_Ref",
                        0.01f,
                        execDt);
                    ctx.EulerVsRk4Checked = ctx.NumericalError.available && eulerErr.available;
                    ctx.Rk4ComparisonAggregateSse = ctx.NumericalError.sse;
                    ctx.Rk4ComparisonMaxAbsError = ctx.NumericalError.maxAbsError;
                    ctx.EulerComparisonAggregateSse = eulerErr.sse;
                    ctx.EulerComparisonMaxAbsError = eulerErr.maxAbsError;
                }
            }

            ScenarioVerificationOutcome outcome = def.Verifier(ctx);

            bool careRateAvailable = totalExecuted > 0;
            float careEffectiveRate = careRateAvailable ? (float)totalEffective / totalExecuted : 0f;

            InteractionBenchmarkSummary interactionSummary = interactionAdapter != null
                ? interactionAdapter.RunInteractionSuite(def.ScenarioName)
                : default;

            float totalWallMs = (float)scenarioSw.Elapsed.TotalMilliseconds;
            float avgSimMs = (float)(simStepSw.Elapsed.TotalMilliseconds / totalSteps);
            float avgTotalMs = totalWallMs / totalSteps;
            bool meshTimingAvailable = meshRebuilds > 0;
            float avgMeshMs = meshTimingAvailable ? (float)(meshSw.Elapsed.TotalMilliseconds / meshRebuilds) : 0f;

            if (outTrajectories != null) outTrajectories.AddRange(localTraj);

            string[] seqNames = new string[ctx.OrderedStateSequence.Count];
            for (int i = 0; i < ctx.OrderedStateSequence.Count; i++) seqNames[i] = ctx.OrderedStateSequence[i].ToString();

            bool execOk = ctx.AllValuesFiniteAndInBounds;
            string status;
            if (!execOk || !outcome.HypothesisValidated) status = "FAIL";
            else if (def.HasBlockedRequiredSubtests) status = "PARTIAL";
            else status = "PASS";

            outControlRef = new MatchedControlReference
            {
                provided = true,
                controlScenarioId = def.ScenarioId,
                speciesId = execSchedule.SpeciesId,
                configParameterFingerprintSha256 = provenance.parameterFingerprintSha256,
                durationSimSeconds = execSchedule.DurationSimSeconds,
                stepSizeSimSeconds = execDt,
                controlExternalLight = execSchedule.ConstantAmbientLight,
                nonLightScheduleSignature = execSchedule.NonLightScheduleSignature,
                controlFinalGrowth = isolatedSim.Growth,
                controlFinalHealth = isolatedSim.Health,
                controlGrowthAt120s = ctx.Has120sCheckpoint ? ctx.GrowthAt120s : float.NaN,
                controlHealthAt120s = ctx.Has120sCheckpoint ? ctx.HealthAt120s : float.NaN,
                controlMinMoisture = ctx.MinMoisture,
                controlDroughtIntervalsSummary = ctx.MoistureStressIntervalSummary,
                controlAllFiniteAndInBounds = ctx.AllValuesFiniteAndInBounds
            };

            return new BenchmarkScenarioResult
            {
                scenarioId = def.ScenarioId,
                scenarioName = def.ScenarioName,
                runId = runId,
                suiteMode = options.SuiteMode.ToString(),
                modelType = def.UseBaselineModel ? "Baseline" : "Proposed",
                speciesId = execSchedule.SpeciesId,
                configAssetName = provenance.configAssetName,
                configSourceType = provenance.configSourceType,
                configParameterFingerprintSha256 = provenance.parameterFingerprintSha256,
                scientificObjective = def.ScientificObjective,
                carePolicyMode = def.CarePolicyMode,
                scheduleId = schedule.ScheduleId,
                scheduleHash = schedule.ScheduleHash,
                durationSimSeconds = execSchedule.DurationSimSeconds,
                stepSizeSimSeconds = execDt,
                totalSteps = totalSteps,

                finalMoisture = isolatedSim.Moisture,
                finalLight = isolatedSim.LightExposure,
                finalNutrients = isolatedSim.Nutrients,
                finalHealth = isolatedSim.Health,
                finalGrowth = isolatedSim.Growth,
                finalState = isolatedSim.CurrentState.ToString(),
                transitionCount = isolatedSim.TransitionLog.Count,
                transitionSequence = string.Join(" -> ", seqNames),

                executionSucceeded = execOk,
                hypothesisValidated = outcome.HypothesisValidated,
                verificationStatus = status,
                stateVerificationPassed = status == "PASS",
                verificationNote = outcome.Note,
                failureReasons = outcome.FailureReasons.Count > 0 ? string.Join(" | ", outcome.FailureReasons) : string.Empty,
                diagnosticSummary = outcome.DiagnosticSummary ?? string.Empty,
                blockedSubtests = def.BlockedSubtests ?? string.Empty,
                pairedComparisonChecked = false,
                pairedComparisonValid = true,
                pairedComparisonStatus = "NOT_APPLICABLE",
                matchedControlChecked = outcome.MatchedControlChecked,
                matchedControlValid = outcome.MatchedControlChecked ? outcome.MatchedControlValid : true,
                matchedControlId = outcome.MatchedControlId ?? string.Empty,
                matchedControlSummary = outcome.MatchedControlSummary ?? string.Empty,
                moistureStressIntervalSummary = ctx.MoistureStressIntervalSummary,

                scheduledCareActions = totalScheduled,
                executedSimCareActions = totalExecuted,
                simCareEffectiveActions = totalEffective,
                simCareEffectiveRateAvailable = careRateAvailable,
                simCareEffectiveRate = careEffectiveRate,

                raycastInteractionMeasured = interactionSummary.measured,
                raycastAttempts = interactionSummary.attempts,
                raycastSuccessfulApplications = interactionSummary.successfulApplications,
                raycastCorrectRejections = interactionSummary.correctRejections,
                raycastInteractionAccuracy = interactionSummary.accuracy,
                raycastLatencyAvailable = interactionSummary.latencyAvailable,
                avgRaycastLatencyMs = interactionSummary.avgLatencyMs,

                avgSimStepTimeMs = avgSimMs,
                meshRebuildCount = meshRebuilds,
                meshRebuildTimingAvailable = meshTimingAvailable,
                avgMeshRebuildTimeMs = avgMeshMs,
                avgTotalStepTimeMs = avgTotalMs,
                totalWallTimeMs = totalWallMs,

                renderedFpsMeasured = false,
                measuredRenderedFps = 0f,
                measuredRenderedFrameTimeMs = 0f,

                numericalError = ctx.NumericalError,

                finalMeshVertices = isolatedMesh != null ? isolatedMesh.VertexCount : 0,
                finalMeshTriangles = isolatedMesh != null ? isolatedMesh.TriangleCount : 0,
                trajectorySampleCount = localTraj.Count,
                canonicalGridSampleCount = canonicalCount
            };
        }

        private static bool ExecuteScheduledActionWithAudit(
            string scenarioId,
            int completedTick,
            float simTimeSeconds,
            PlantSimulation sim,
            ScheduledCareAction action,
            ScenarioExecutionContext ctx,
            List<BenchmarkActionAuditRecord> outAudits)
        {
            float preM = sim.Moisture;
            float preN = sim.Nutrients;
            float preH = sim.Health;
            PlantState preState = sim.CurrentState;
            bool ok = false;

            switch (action.actionType)
            {
                case BenchmarkCareActionType.Water:
                    ok = sim.ApplyWater(action.multiplier);
                    break;
                case BenchmarkCareActionType.Fertilize:
                    ok = sim.ApplyFertilizer(action.multiplier);
                    break;
                case BenchmarkCareActionType.Prune:
                    if (!ctx.PruneExecuted)
                    {
                        ctx.FirstPruneStage = preState;
                        ctx.FirstPruneHealthBefore = preH;
                        ctx.FirstPruneMoistureBefore = preM;
                    }
                    ok = sim.ApplyPrune();
                    if (!ctx.PruneExecuted)
                    {
                        ctx.FirstPruneHealthAfter = sim.Health;
                        ctx.FirstPruneMoistureAfter = sim.Moisture;
                        ctx.PruneExecuted = true;
                    }
                    break;
            }

            if (outAudits != null)
            {
                string classification = "effective";
                string reason = "Action accepted by PlantSimulation and returned true.";
                if (!ok)
                {
                    if (action.actionType == BenchmarkCareActionType.Water && preM >= 0.98f)
                    {
                        classification = "ineffective_saturated_clamped";
                        reason = $"PlantSimulation.ApplyWater returned false because pre-action moisture ({preM:F4}) >= 0.98 saturation threshold; moisture clamped to 1.0 while root-oxygen penalty still applied.";
                    }
                    else if (action.actionType == BenchmarkCareActionType.Fertilize && preN >= 0.98f)
                    {
                        classification = "ineffective_saturated_clamped";
                        reason = $"PlantSimulation.ApplyFertilizer returned false because pre-action nutrients ({preN:F4}) >= 0.98 saturation threshold.";
                    }
                    else if (action.actionType == BenchmarkCareActionType.Prune)
                    {
                        classification = "ineffective_already_healthy";
                        reason = $"PlantSimulation.ApplyPrune returned false because plant was already healthy (H={preH:F4} >= 0.96) and not overwatered (M={preM:F4}).";
                    }
                    else
                    {
                        classification = "ineffective_other";
                        reason = "PlantSimulation care method returned false.";
                    }
                }

                outAudits.Add(new BenchmarkActionAuditRecord
                {
                    scenarioId = scenarioId,
                    completedTick = completedTick,
                    simTimeSeconds = simTimeSeconds,
                    actionType = action.actionType.ToString(),
                    requestedMultiplier = action.multiplier,
                    actualReturnValue = ok,
                    classification = classification,
                    reason = reason,
                    preFsmState = preState.ToString(),
                    postFsmState = sim.CurrentState.ToString(),
                    preMoisture = preM,
                    postMoisture = sim.Moisture,
                    preNutrients = preN,
                    postNutrients = sim.Nutrients,
                    preHealth = preH,
                    postHealth = sim.Health,
                    deltaMoisture = sim.Moisture - preM,
                    deltaNutrients = sim.Nutrients - preN,
                    deltaHealth = sim.Health - preH
                });
            }

            return ok;
        }

        private static List<BenchmarkTrajectorySample> RunReferenceTrajectory(
            BenchmarkIsolationRig rig,
            BenchmarkScenarioDefinition def,
            float refDt,
            float sampleIntervalSec)
        {
            PlantSimulation sim = rig.Simulation;
            BenchmarkCareSchedule sched = Mathf.Approximately(def.Schedule.StepSizeSeconds, refDt)
                ? def.Schedule
                : RequantizeScheduleForTimestep(def.Schedule, refDt);

            sim.SetBaselineMode(def.UseBaselineModel);
            sim.ConfigureScenarioState(
                sched.InitialMoisture,
                sched.InitialLight,
                sched.InitialNutrients,
                sched.InitialHealth,
                sched.InitialGrowth);
            sim.SetExternalLight(sched.ConstantAmbientLight);

            Dictionary<int, List<ScheduledCareAction>> actionsByCompletedTick = new Dictionary<int, List<ScheduledCareAction>>();
            for (int i = 0; i < sched.Actions.Count; i++)
            {
                ScheduledCareAction a = sched.Actions[i];
                if (!actionsByCompletedTick.TryGetValue(a.tickIndex, out List<ScheduledCareAction> bucket))
                {
                    bucket = new List<ScheduledCareAction>(2);
                    actionsByCompletedTick[a.tickIndex] = bucket;
                }
                bucket.Add(a);
            }

            int stride = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(refDt, sampleIntervalSec) / refDt));
            List<BenchmarkTrajectorySample> list = new List<BenchmarkTrajectorySample>(sched.TotalTicks / stride + 4);
            list.Add(CreateTrajectorySample(def, "REF", "Reference", sched, refDt, 0f, true, "periodic", sim, string.Empty, string.Empty));

            for (int tick = 0; tick < sched.TotalTicks; tick++)
            {
                int completedTick = tick + 1;
                sim.SetExternalLight(sched.ConstantAmbientLight);
                sim.StepSimulation(refDt);

                if (actionsByCompletedTick.TryGetValue(completedTick, out List<ScheduledCareAction> due))
                {
                    for (int a = 0; a < due.Count; a++)
                    {
                        switch (due[a].actionType)
                        {
                            case BenchmarkCareActionType.Water: sim.ApplyWater(due[a].multiplier); break;
                            case BenchmarkCareActionType.Fertilize: sim.ApplyFertilizer(due[a].multiplier); break;
                            case BenchmarkCareActionType.Prune: sim.ApplyPrune(); break;
                        }
                    }
                }

                bool isCanonical = (completedTick % stride == 0) || (completedTick == sched.TotalTicks);
                if (isCanonical)
                {
                    float exactRefTime = (float)((double)completedTick * refDt);
                    list.Add(CreateTrajectorySample(def, "REF", "Reference", sched, refDt, exactRefTime, true, "periodic", sim, string.Empty, string.Empty));
                }
            }

            return list;
        }

        private static BenchmarkCareSchedule RequantizeScheduleForTimestep(BenchmarkCareSchedule baseSchedule, float newDt)
        {
            List<ScheduledCareAction> mapped = new List<ScheduledCareAction>(baseSchedule.Actions.Count);
            for (int i = 0; i < baseSchedule.Actions.Count; i++)
            {
                ScheduledCareAction a = baseSchedule.Actions[i];
                int newCompletedTick = Mathf.RoundToInt(a.scheduledTimeSeconds / newDt);
                mapped.Add(new ScheduledCareAction
                {
                    tickIndex = newCompletedTick,
                    scheduledTimeSeconds = (float)((double)newCompletedTick * newDt),
                    actionType = a.actionType,
                    multiplier = a.multiplier
                });
            }

            return new BenchmarkCareSchedule(
                baseSchedule.ScheduleId,
                baseSchedule.SpeciesId,
                baseSchedule.DurationSimSeconds,
                newDt,
                baseSchedule.InitialMoisture,
                baseSchedule.InitialLight,
                baseSchedule.InitialNutrients,
                baseSchedule.InitialHealth,
                baseSchedule.InitialGrowth,
                baseSchedule.ConstantAmbientLight,
                mapped);
        }

        /// <summary>
        /// Computes per-variable RMSE/SSE and aggregate RMSE/SSE strictly across the canonical 2-second
        /// time grid (isCanonicalGrid == true). Throws if duplicate or missing grid timestamps occur.
        /// </summary>
        private static BenchmarkNumericalErrorMetrics ComputeCanonicalGridError(
            IReadOnlyList<BenchmarkTrajectorySample> reference,
            IReadOnlyList<BenchmarkTrajectorySample> comparison,
            int expectedGridCount,
            string referenceLabel,
            float refDt,
            float compDt)
        {
            Dictionary<int, BenchmarkTrajectorySample> refGrid = ExtractCanonicalGrid(reference, "reference");
            Dictionary<int, BenchmarkTrajectorySample> compGrid = ExtractCanonicalGrid(comparison, "comparison");

            if (refGrid.Count != expectedGridCount || compGrid.Count != expectedGridCount)
            {
                throw new InvalidOperationException(
                    $"Canonical 2s grid count mismatch: expected={expectedGridCount}, ref={refGrid.Count}, comp={compGrid.Count}.");
            }

            double sseM = 0.0, sseL = 0.0, sseN = 0.0, sseH = 0.0, sseG = 0.0;
            float maxM = 0f, maxL = 0f, maxN = 0f, maxH = 0f, maxG = 0f, maxAbs = 0f;
            int matched = 0;

            foreach (KeyValuePair<int, BenchmarkTrajectorySample> kv in refGrid)
            {
                if (!compGrid.TryGetValue(kv.Key, out BenchmarkTrajectorySample c))
                {
                    throw new InvalidOperationException($"Missing canonical timestamp key={kv.Key} in comparison trajectory.");
                }

                BenchmarkTrajectorySample r = kv.Value;
                float dm = Mathf.Abs(c.moisture - r.moisture);
                float dl = Mathf.Abs(c.light - r.light);
                float dn = Mathf.Abs(c.nutrients - r.nutrients);
                float dh = Mathf.Abs(c.health - r.health);
                float dg = Mathf.Abs(c.growth - r.growth);

                if (dm > maxM) maxM = dm;
                if (dl > maxL) maxL = dl;
                if (dn > maxN) maxN = dn;
                if (dh > maxH) maxH = dh;
                if (dg > maxG) maxG = dg;

                float ptMax = Mathf.Max(dm, Mathf.Max(dl, Mathf.Max(dn, Mathf.Max(dh, dg))));
                if (ptMax > maxAbs) maxAbs = ptMax;

                sseM += (double)dm * dm;
                sseL += (double)dl * dl;
                sseN += (double)dn * dn;
                sseH += (double)dh * dh;
                sseG += (double)dg * dg;
                matched++;
            }

            double totalSse = sseM + sseL + sseN + sseH + sseG;
            int aggDenom = matched * 5;

            return new BenchmarkNumericalErrorMetrics
            {
                available = matched > 0,
                canonicalGridOnly = true,
                referenceLabel = referenceLabel,
                referenceDtSeconds = refDt,
                comparisonDtSeconds = compDt,
                matchedSampleCount = matched,
                aggregateDenominator = aggDenom,
                maxAbsError = maxAbs,
                rmse = aggDenom > 0 ? (float)Math.Sqrt(totalSse / aggDenom) : 0f,
                sse = (float)totalSse,
                maxErrorMoisture = maxM,
                maxErrorLight = maxL,
                maxErrorNutrients = maxN,
                maxErrorHealth = maxH,
                maxErrorGrowth = maxG,
                rmseMoisture = matched > 0 ? (float)Math.Sqrt(sseM / matched) : 0f,
                rmseLight = matched > 0 ? (float)Math.Sqrt(sseL / matched) : 0f,
                rmseNutrients = matched > 0 ? (float)Math.Sqrt(sseN / matched) : 0f,
                rmseHealth = matched > 0 ? (float)Math.Sqrt(sseH / matched) : 0f,
                rmseGrowth = matched > 0 ? (float)Math.Sqrt(sseG / matched) : 0f,
                sseMoisture = (float)sseM,
                sseLight = (float)sseL,
                sseNutrients = (float)sseN,
                sseHealth = (float)sseH,
                sseGrowth = (float)sseG
            };
        }

        private static Dictionary<int, BenchmarkTrajectorySample> ExtractCanonicalGrid(
            IReadOnlyList<BenchmarkTrajectorySample> samples,
            string label)
        {
            Dictionary<int, BenchmarkTrajectorySample> map = new Dictionary<int, BenchmarkTrajectorySample>(samples.Count);
            for (int i = 0; i < samples.Count; i++)
            {
                if (!samples[i].isCanonicalGrid) continue;
                int key = Mathf.RoundToInt(samples[i].simTimeSeconds * 100f);
                if (map.ContainsKey(key))
                {
                    throw new InvalidOperationException($"Duplicate canonical timestamp {samples[i].simTimeSeconds:F3}s in {label} trajectory.");
                }
                map[key] = samples[i];
            }
            return map;
        }

        private static BenchmarkTrajectorySample CreateTrajectorySample(
            BenchmarkScenarioDefinition def,
            string runId,
            string suiteMode,
            BenchmarkCareSchedule schedule,
            float dt,
            float exactSimTimeSeconds,
            bool isCanonicalGrid,
            string sampleKind,
            PlantSimulation sim,
            string careEvent,
            string transitionEvent)
        {
            return new BenchmarkTrajectorySample
            {
                scenarioId = def.ScenarioId,
                runId = runId,
                suiteMode = suiteMode,
                modelType = def.UseBaselineModel ? "Baseline" : "Proposed",
                speciesId = schedule.SpeciesId,
                scheduleId = schedule.ScheduleId,
                scheduleHash = schedule.ScheduleHash,
                dtSeconds = dt,
                simTimeSeconds = exactSimTimeSeconds,
                isCanonicalGrid = isCanonicalGrid,
                sampleKind = sampleKind,
                moisture = sim.Moisture,
                light = sim.LightExposure,
                nutrients = sim.Nutrients,
                health = sim.Health,
                growth = sim.Growth,
                fsmState = sim.CurrentState.ToString(),
                careEvent = careEvent ?? string.Empty,
                transitionEvent = transitionEvent ?? string.Empty,
                renderedFpsMeasured = false,
                raycastInteractionMeasured = false
            };
        }

        private static void UpdateMinMaxAndBounds(ScenarioExecutionContext ctx, PlantSimulation sim)
        {
            float m = sim.Moisture, l = sim.LightExposure, n = sim.Nutrients, h = sim.Health, g = sim.Growth;
            float maxG = sim.Config != null ? sim.Config.maxGrowth : 1.25f;

            if (m < ctx.MinMoisture) ctx.MinMoisture = m;
            if (m > ctx.MaxMoisture) ctx.MaxMoisture = m;
            if (h < ctx.MinHealth) ctx.MinHealth = h;
            if (h > ctx.MaxHealth) ctx.MaxHealth = h;
            if (n < ctx.MinNutrients) ctx.MinNutrients = n;

            bool finite = !float.IsNaN(m) && !float.IsInfinity(m) && !float.IsNaN(l) && !float.IsInfinity(l)
                          && !float.IsNaN(n) && !float.IsInfinity(n) && !float.IsNaN(h) && !float.IsInfinity(h)
                          && !float.IsNaN(g) && !float.IsInfinity(g);

            bool inBounds = m >= -1e-4f && m <= 1.0001f && l >= -1e-4f && l <= 1.0001f
                            && n >= -1e-4f && n <= 1.0001f && h >= -1e-4f && h <= 1.0001f
                            && g >= -1e-4f && g <= maxG + 1e-4f;

            if (!finite || !inBounds) ctx.AllValuesFiniteAndInBounds = false;
        }

        private static void EvaluateAndEnforceEquivalencePair(
            BenchmarkSummaryReport report,
            string pairName,
            Dictionary<string, BenchmarkScenarioResult> byId,
            Dictionary<string, BenchmarkScenarioDefinition> defById,
            Dictionary<string, ConfigProvenanceInfo> provById,
            string proposedId,
            string baselineId)
        {
            BenchmarkScenarioResult prop = null;
            BenchmarkScenarioResult bas = null;
            BenchmarkScenarioDefinition propDef = null;
            BenchmarkScenarioDefinition baseDef = null;
            bool hasProp = byId.TryGetValue(proposedId, out prop) && defById.TryGetValue(proposedId, out propDef);
            bool hasBase = byId.TryGetValue(baselineId, out bas) && defById.TryGetValue(baselineId, out baseDef);

            List<string> reasons = new List<string>();
            bool bothPresent = hasProp && hasBase;
            if (!hasProp) reasons.Add($"Missing proposed scenario '{proposedId}'.");
            if (!hasBase) reasons.Add($"Missing baseline scenario '{baselineId}'.");

            bool speciesMatch = false;
            bool configFpMatch = false;
            bool initMatch = false;
            bool actionsMatch = false;
            bool hashesMatch = false;

            string propSpecies = hasProp ? prop.speciesId : string.Empty;
            string baseSpecies = hasBase ? bas.speciesId : string.Empty;
            string propFp = hasProp && provById.TryGetValue(proposedId, out ConfigProvenanceInfo pProv) ? pProv.parameterFingerprintSha256 : string.Empty;
            string baseFp = hasBase && provById.TryGetValue(baselineId, out ConfigProvenanceInfo bProv) ? bProv.parameterFingerprintSha256 : string.Empty;

            if (bothPresent)
            {
                speciesMatch = string.Equals(propSpecies, baseSpecies, StringComparison.Ordinal);
                if (!speciesMatch) reasons.Add($"Species mismatch ('{propSpecies}' vs '{baseSpecies}').");

                configFpMatch = string.Equals(propFp, baseFp, StringComparison.Ordinal) && !string.IsNullOrEmpty(propFp);
                if (!configFpMatch) reasons.Add("PlantConfig parameter fingerprints differ between paired scenarios.");

                BenchmarkCareSchedule ps = propDef.Schedule;
                BenchmarkCareSchedule bs = baseDef.Schedule;

                initMatch = string.Equals(ps.InitialConditionsSignature, bs.InitialConditionsSignature, StringComparison.Ordinal)
                            && Mathf.Abs(ps.DurationSimSeconds - bs.DurationSimSeconds) < 1e-3f
                            && Mathf.Abs(ps.StepSizeSeconds - bs.StepSizeSeconds) < 1e-4f
                            && Mathf.Abs(ps.ConstantAmbientLight - bs.ConstantAmbientLight) < 1e-4f;
                if (!initMatch) reasons.Add($"Initial conditions, duration, dt, or ambient light differ ({ps.InitialConditionsSignature}, L={ps.ConstantAmbientLight:F2} vs {bs.InitialConditionsSignature}, L={bs.ConstantAmbientLight:F2}).");

                actionsMatch = string.Equals(ps.ActionSequenceSignature, bs.ActionSequenceSignature, StringComparison.Ordinal)
                               && prop.scheduledCareActions == bas.scheduledCareActions;
                if (!actionsMatch) reasons.Add($"Requested intervention sequences differ ({ps.Actions.Count} vs {bs.Actions.Count} actions).");

                hashesMatch = string.Equals(prop.scheduleHash, bas.scheduleHash, StringComparison.Ordinal)
                              && prop.scheduledCareActions == bas.scheduledCareActions;
                if (!hashesMatch) reasons.Add("Canonical schedule SHA-256 hashes do not match.");
            }

            bool valid = bothPresent && speciesMatch && configFpMatch && initMatch && actionsMatch && hashesMatch;
            string reasonJoined = reasons.Count > 0 ? string.Join(" ", reasons) : string.Empty;
            string validityStatus = valid ? "VALID" : $"INVALID: {reasonJoined}";

            report.scheduleEquivalenceChecks.Add(new ScheduleEquivalenceRecord
            {
                pairName = pairName,
                proposedScenarioId = proposedId,
                baselineScenarioId = baselineId,
                proposedSpeciesId = propSpecies,
                baselineSpeciesId = baseSpecies,
                proposedConfigFingerprint = propFp,
                baselineConfigFingerprint = baseFp,
                proposedScheduleHash = hasProp ? prop.scheduleHash : string.Empty,
                baselineScheduleHash = hasBase ? bas.scheduleHash : string.Empty,
                proposedScheduledActions = hasProp ? prop.scheduledCareActions : 0,
                baselineScheduledActions = hasBase ? bas.scheduledCareActions : 0,
                bothScenariosPresent = bothPresent,
                speciesMatch = speciesMatch,
                configFingerprintsMatch = configFpMatch,
                initialConditionsMatch = initMatch,
                actionSequencesMatch = actionsMatch,
                hashesMatch = hashesMatch,
                comparisonValid = valid,
                comparisonValidityStatus = validityStatus,
                mismatchReasons = reasonJoined
            });

            if (!valid)
            {
                report.allControlledComparisonsValid = false;
                report.controlledComparisonStatus = "FAIL";
            }

            void ApplyToScenario(BenchmarkScenarioResult target)
            {
                if (target == null) return;
                target.pairedComparisonChecked = true;
                target.pairedComparisonValid = valid;
                target.pairedComparisonStatus = validityStatus;
                if (!valid)
                {
                    string tag = $"Controlled comparison '{pairName}' invalid: {reasonJoined}";
                    target.failureReasons = string.IsNullOrEmpty(target.failureReasons) ? tag : target.failureReasons + " | " + tag;
                    // Preserve target.executionSucceeded & target.hypothesisValidated for individual audit,
                    // while strictly preventing paired comparison failure from reporting PASS.
                    if (target.verificationStatus == "PASS")
                    {
                        target.verificationStatus = "FAIL";
                        target.stateVerificationPassed = false;
                    }
                }
            }

            ApplyToScenario(prop);
            ApplyToScenario(bas);
        }

        private List<SpeciesConfigBinding> ResolveActiveSpecies(
            BenchmarkRunOptions options,
            out List<SpeciesEvaluationStatus> matrix)
        {
            matrix = new List<SpeciesEvaluationStatus>();
            List<SpeciesConfigBinding> active = new List<SpeciesConfigBinding>();

            // LegacyRegression6 without an explicit SpeciesConfigsOverride MUST always run
            // strictly the original 6 legacy scenarios on the actual intended DefaultPlantConfig,
            // even when a species-specific plant (Herb/Succulent/Orchid) is currently selected.
            // Never relabel a species-specific PlantConfig as DefaultPlantConfig!
            bool hasExplicitOverride = options.SpeciesConfigsOverride != null && options.SpeciesConfigsOverride.Count > 0;
            if (options.SuiteMode == BenchmarkSuiteMode.LegacyRegression6 && !hasExplicitOverride)
            {
                PlantConfig legacyCfg = null;
#if UNITY_EDITOR
                legacyCfg = UnityEditor.AssetDatabase.LoadAssetAtPath<PlantConfig>("Assets/Config/DefaultPlantConfig.asset");
#endif
                if (legacyCfg == null && simulation != null && simulation.Config != null)
                {
                    ConfigProvenanceInfo simProv = PlantConfigProvenance.Inspect(simulation.Config, simulation.Config.name);
                    bool isGenuineDefault = simProv.matchesPersistentDefaultAsset
                        || string.Equals(simulation.Config.name, "DefaultPlantConfig", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(simulation.Config.name, "RuntimeDefaultPlantConfig", StringComparison.OrdinalIgnoreCase);
                    if (isGenuineDefault)
                    {
                        legacyCfg = simulation.Config;
                    }
                }
                if (legacyCfg == null)
                {
                    legacyCfg = PlantConfig.CreateRuntimeDefault();
                }

                ConfigProvenanceInfo legacyProv = PlantConfigProvenance.Inspect(legacyCfg, "DefaultPlantConfig");
                active.Add(new SpeciesConfigBinding { speciesId = "DefaultPlantConfig", config = legacyCfg });
                matrix.Add(new SpeciesEvaluationStatus
                {
                    speciesId = "DefaultPlantConfig",
                    status = "EXECUTED",
                    configAssetName = legacyProv.configAssetName,
                    configSourceType = legacyProv.configSourceType,
                    configAssetRelativePath = legacyProv.configAssetRelativePath,
                    configParameterFingerprintSha256 = legacyProv.parameterFingerprintSha256,
                    matchesPersistentDefaultAsset = legacyProv.matchesPersistentDefaultAsset,
                    reason = $"Legacy 6-scenario regression suite locked to genuine DefaultPlantConfig ({legacyProv.configSourceType}: '{legacyProv.configAssetName}')."
                });
                return active;
            }

            List<SpeciesConfigBinding> configured = hasExplicitOverride
                ? options.SpeciesConfigsOverride
                : speciesConfigs;

            Dictionary<string, PlantConfig> discoveredByKey = new Dictionary<string, PlantConfig>(StringComparer.OrdinalIgnoreCase);

            if (configured != null)
            {
                for (int i = 0; i < configured.Count; i++)
                {
                    if (configured[i].config != null && !string.IsNullOrWhiteSpace(configured[i].speciesId))
                        discoveredByKey[configured[i].speciesId] = configured[i].config;
                }
            }

#if UNITY_EDITOR
            string[] plannedNames = { "Herb", "Succulent", "Orchid" };
            string[] assetPaths = { "Assets/Config/HerbConfig.asset", "Assets/Config/SucculentConfig.asset", "Assets/Config/OrchidConfig.asset" };
            for (int i = 0; i < plannedNames.Length; i++)
            {
                if (!discoveredByKey.ContainsKey(plannedNames[i]))
                {
                    PlantConfig loaded = UnityEditor.AssetDatabase.LoadAssetAtPath<PlantConfig>(assetPaths[i]);
                    if (loaded != null) discoveredByKey[plannedNames[i]] = loaded;
                }
            }
#endif

            string[] requiredSpecies = { "Herb", "Succulent", "Orchid" };
            for (int i = 0; i < requiredSpecies.Length; i++)
            {
                string sp = requiredSpecies[i];
                if (discoveredByKey.TryGetValue(sp, out PlantConfig spCfg))
                {
                    ConfigProvenanceInfo spProv = PlantConfigProvenance.Inspect(spCfg, sp);
                    active.Add(new SpeciesConfigBinding { speciesId = sp, config = spCfg });
                    matrix.Add(new SpeciesEvaluationStatus
                    {
                        speciesId = sp,
                        status = "EXECUTED",
                        configAssetName = spProv.configAssetName,
                        configSourceType = spProv.configSourceType,
                        configAssetRelativePath = spProv.configAssetRelativePath,
                        configParameterFingerprintSha256 = spProv.parameterFingerprintSha256,
                        matchesPersistentDefaultAsset = spProv.matchesPersistentDefaultAsset,
                        reason = $"Genuine PlantConfig loaded ({spProv.configSourceType}: {spProv.configAssetRelativePath})."
                    });
                }
                else
                {
                    matrix.Add(new SpeciesEvaluationStatus
                    {
                        speciesId = sp,
                        status = "BLOCKED",
                        configAssetName = string.Empty,
                        configSourceType = "unavailable",
                        configAssetRelativePath = string.Empty,
                        configParameterFingerprintSha256 = string.Empty,
                        matchesPersistentDefaultAsset = false,
                        reason = $"Genuine Assets/Config/{sp}Config.asset not yet provided by Member 1."
                    });
                }
            }

            if (active.Count == 0)
            {
                PlantConfig fallback = simulation != null && simulation.Config != null ? simulation.Config : null;
#if UNITY_EDITOR
                if (fallback == null) fallback = UnityEditor.AssetDatabase.LoadAssetAtPath<PlantConfig>("Assets/Config/DefaultPlantConfig.asset");
#endif
                if (fallback == null) fallback = PlantConfig.CreateRuntimeDefault();

                ConfigProvenanceInfo fbProv = PlantConfigProvenance.Inspect(fallback, "DefaultPlantConfig");
                active.Add(new SpeciesConfigBinding { speciesId = "DefaultPlantConfig", config = fallback });
                matrix.Add(new SpeciesEvaluationStatus
                {
                    speciesId = "DefaultPlantConfig",
                    status = "EXECUTED",
                    configAssetName = fbProv.configAssetName,
                    configSourceType = fbProv.configSourceType,
                    configAssetRelativePath = fbProv.configAssetRelativePath,
                    configParameterFingerprintSha256 = fbProv.parameterFingerprintSha256,
                    matchesPersistentDefaultAsset = fbProv.matchesPersistentDefaultAsset,
                    reason = $"Executed using active {fbProv.configSourceType} '{fbProv.configAssetName}' (parameter fingerprint matches Assets/Config/DefaultPlantConfig.asset: {fbProv.matchesPersistentDefaultAsset}) while 3 species assets await Member 1."
                });
            }

            return active;
        }

        /// <summary>
        /// Phase 12.2 Genuine M1 Euler vs. RK4 Numerical Integration Study.
        /// Compares a fine 1x reference trajectory (dt = 0.01 s RK4) against 60x Euler and 60x RK4
        /// (StepSimulation(1.0f) per simulated second = 60x at 60 FPS) across all active species and
        /// multiple valid maxSubStep values (e.g., normal 0.05 s and larger 0.25 s).
        /// Preserves event-aware pre-care and post-care snapshots without interpolating through jumps,
        /// explicitly exports Health SSE and Growth SSE, and separates accuracy from CPU wall-clock cost.
        /// </summary>
        public EulerVsRk4StudyReport RunEulerVsRk4Study(
            string outputDirectory,
            float[] maxSubSteps = null,
            float durationSeconds = 180f)
        {
            ResolveReferences();
            float[] substeps = (maxSubSteps != null && maxSubSteps.Length > 0) ? maxSubSteps : new[] { 0.05f, 0.25f };
            List<SpeciesConfigBinding> activeSpecies = ResolveActiveSpecies(
                new BenchmarkRunOptions { SuiteMode = BenchmarkSuiteMode.Scientific10 },
                out _);

            EulerVsRk4StudyReport study = new EulerVsRk4StudyReport
            {
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                unityVersion = Application.unityVersion,
                durationSeconds = durationSeconds,
                canonicalStepSeconds = 1.0f,
                referenceSubStepSeconds = 0.01f,
                referenceMethod = "RK4_dt0.01s_1xReference",
                methodology = "Event-aware canonical sampling at integer seconds t=0..T with explicit pre_care and post_care snapshots at exact care timestamps (35,60,85,115,135,165s); zero interpolation across discrete care impulses."
            };

            // Matched care schedule at exact integer simulated seconds (identical across 1x ref, 60x Euler, 60x RK4)
            Dictionary<int, BenchmarkCareActionType> careBySecond = new Dictionary<int, BenchmarkCareActionType>
            {
                { 35, BenchmarkCareActionType.Water },
                { 60, BenchmarkCareActionType.Fertilize },
                { 85, BenchmarkCareActionType.Water },
                { 115, BenchmarkCareActionType.Fertilize },
                { 135, BenchmarkCareActionType.Water },
                { 165, BenchmarkCareActionType.Water }
            };

            int totalSecs = Mathf.RoundToInt(durationSeconds);
            StringBuilder trajCsv = new StringBuilder(65536);
            trajCsv.AppendLine("species_id,max_substep_s,solver_mode,sim_time_s,sample_kind,moisture,light,nutrients,health,growth,fsm_state");

            for (int sIdx = 0; sIdx < activeSpecies.Count; sIdx++)
            {
                SpeciesConfigBinding sp = activeSpecies[sIdx];
                if (sp.config == null) continue;

                // 1. Run 1x fine reference (RK4 with maxSubStep = 0.01 s, stepped at dt = 0.01 s -> 100 steps/s)
                var refSeries = ExecuteSingleSolverPass(sp.config, sp.speciesId, 0.01f, IntegrationMethod.RK4, 0.01f, totalSecs, careBySecond, out float refWallMs, out string refFsmSeq, trajCsv, "Ref1x_RK4_0.01");

                for (int dtIdx = 0; dtIdx < substeps.Length; dtIdx++)
                {
                    float subDt = Mathf.Clamp(substeps[dtIdx], 0.005f, 0.25f);

                    // 2. 60x Euler (each StepSimulation(1.0f) mirrors one 60x frame at 60 FPS -> internal substeps of subDt)
                    var eulerSeries = ExecuteSingleSolverPass(sp.config, sp.speciesId, subDt, IntegrationMethod.Euler, 1.0f, totalSecs, careBySecond, out float eulerWallMs, out string eulerFsmSeq, trajCsv, "Euler60x");
                    study.rows.Add(CompareSolverAgainstReference(sp.speciesId, subDt, "Euler", "60x_Step1.0s", refSeries, eulerSeries, eulerWallMs, refWallMs, refFsmSeq, eulerFsmSeq));

                    // 3. 60x RK4 (identical 1.0 s frame step -> internal RK4 substeps of subDt)
                    var rk4Series = ExecuteSingleSolverPass(sp.config, sp.speciesId, subDt, IntegrationMethod.RK4, 1.0f, totalSecs, careBySecond, out float rk4WallMs, out string rk4FsmSeq, trajCsv, "RK4_60x");
                    study.rows.Add(CompareSolverAgainstReference(sp.speciesId, subDt, "RK4", "60x_Step1.0s", refSeries, rk4Series, rk4WallMs, refWallMs, refFsmSeq, rk4FsmSeq));
                }
            }

            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
                UTF8Encoding utf8 = new UTF8Encoding(false);

                StringBuilder csv = new StringBuilder();
                csv.AppendLine("species_id,max_substep_s,solver,acceleration_mode,canonical_samples,scalar_comparisons,moisture_sse,light_sse,nutrients_sse,health_sse,growth_sse,aggregate_sse,moisture_rmse,light_rmse,nutrients_rmse,health_rmse,growth_rmse,aggregate_rmse,max_abs_error,max_abs_var,max_abs_time_s,final_health,final_growth,fsm_sequence,ref_fsm_sequence,fsm_exact_match,cpu_wall_ms,ref_wall_ms");
                for (int i = 0; i < study.rows.Count; i++)
                {
                    var r = study.rows[i];
                    csv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0},{1:F3},{2},{3},{4},{5},{6:E6},{7:E6},{8:E6},{9:E6},{10:E6},{11:E6},{12:E6},{13:E6},{14:E6},{15:E6},{16:E6},{17:E6},{18:E6},{19},{20:F1},{21:F6},{22:F6},\"{23}\",\"{24}\",{25},{26:F3},{27:F3}",
                        r.speciesId, r.maxSubStepSeconds, r.solverName, r.accelerationMode, r.canonicalSamples, r.scalarComparisons,
                        r.moistureSse, r.lightSse, r.nutrientsSse, r.healthSse, r.growthSse, r.aggregateSse,
                        r.moistureRmse, r.lightRmse, r.nutrientsRmse, r.healthRmse, r.growthRmse, r.aggregateRmse,
                        r.maxAbsError, r.maxAbsErrorVariable, r.maxAbsErrorTimeSeconds,
                        r.finalHealth, r.finalGrowth, r.fsmSequence, r.referenceFsmSequence,
                        r.fsmExactMatch ? "true" : "false", r.cpuWallTimeMs, r.referenceCpuWallTimeMs));
                }

                File.WriteAllText(Path.Combine(outputDirectory, "euler_vs_rk4_comparison.csv"), csv.ToString(), utf8);
                File.WriteAllText(Path.Combine(outputDirectory, "euler_vs_rk4_trajectories.csv"), trajCsv.ToString(), utf8);
                File.WriteAllText(Path.Combine(outputDirectory, "euler_vs_rk4_summary.json"), JsonUtility.ToJson(study, true), utf8);
            }

            Debug.Log($"[BenchmarkRunner] Euler vs RK4 study complete: {study.rows.Count} solver rows across {activeSpecies.Count} species.");
            return study;
        }

        private List<PlantStateSnapshot> ExecuteSingleSolverPass(
            PlantConfig sourceConfig,
            string speciesId,
            float maxSubStepS,
            IntegrationMethod method,
            float callStepSeconds,
            int totalSeconds,
            Dictionary<int, BenchmarkCareActionType> careBySecond,
            out float wallTimeMs,
            out string fsmSequence,
            StringBuilder trajCsv,
            string solverTag)
        {
            PlantConfig clonedCfg = UnityEngine.Object.Instantiate(sourceConfig);
            clonedCfg.name = $"{sourceConfig.name}_SolverClone";
            clonedCfg.hideFlags = HideFlags.DontSave;
            clonedCfg.maxSubStep = maxSubStepS;

            List<PlantStateSnapshot> canonical = new List<PlantStateSnapshot>(totalSeconds + 1);
            List<string> statesSeen = new List<string>(8);
            Stopwatch sw = Stopwatch.StartNew();

            try
            {
                using (BenchmarkIsolationRig rig = BenchmarkIsolationRig.Create(clonedCfg, baselineModel, proceduralMesh, includeProceduralMesh: false))
                {
                    PlantSimulation sim = rig.Simulation;
                    sim.SetBaselineMode(false);
                    sim.SetIntegrationMethod(method);
                    sim.ConfigureScenarioState(
                        clonedCfg.initialMoisture,
                        clonedCfg.initialLight,
                        clonedCfg.initialNutrients,
                        clonedCfg.initialHealth,
                        clonedCfg.initialGrowth);
                    sim.SetExternalLight(Mathf.Clamp((clonedCfg.lightOptimalMin + clonedCfg.lightOptimalMax) * 0.5f, 0.45f, 0.75f));

                    PlantStateSnapshot s0 = sim.GetSnapshot();
                    canonical.Add(s0);
                    statesSeen.Add(s0.state.ToString());
                    AppendSolverTrajRow(trajCsv, speciesId, maxSubStepS, solverTag, 0f, "canonical", s0);

                    int callsPerSec = Mathf.Max(1, Mathf.RoundToInt(1.0f / callStepSeconds));
                    float stepDt = 1.0f / callsPerSec;

                    for (int sec = 1; sec <= totalSeconds; sec++)
                    {
                        for (int k = 0; k < callsPerSec; k++)
                        {
                            sim.StepSimulation(stepDt);
                        }

                        if (careBySecond.TryGetValue(sec, out BenchmarkCareActionType action))
                        {
                            // Event-aware pre_care snapshot before applying care impulse at exact second sec
                            PlantStateSnapshot pre = sim.GetSnapshot();
                            AppendSolverTrajRow(trajCsv, speciesId, maxSubStepS, solverTag, sec, "pre_care", pre);

                            if (action == BenchmarkCareActionType.Water) sim.ApplyWater(1f);
                            else if (action == BenchmarkCareActionType.Fertilize) sim.ApplyFertilizer(1f);
                            else if (action == BenchmarkCareActionType.Prune) sim.ApplyPrune();

                            // Post-care cadlag snapshot at exact second sec (used as canonical sample so both runs align identically!)
                            PlantStateSnapshot post = sim.GetSnapshot();
                            AppendSolverTrajRow(trajCsv, speciesId, maxSubStepS, solverTag, sec, "post_care", post);
                            canonical.Add(post);
                            string stName = post.state.ToString();
                            if (statesSeen.Count == 0 || statesSeen[statesSeen.Count - 1] != stName) statesSeen.Add(stName);
                        }
                        else
                        {
                            PlantStateSnapshot sn = sim.GetSnapshot();
                            canonical.Add(sn);
                            AppendSolverTrajRow(trajCsv, speciesId, maxSubStepS, solverTag, sec, "canonical", sn);
                            string stName = sn.state.ToString();
                            if (statesSeen.Count == 0 || statesSeen[statesSeen.Count - 1] != stName) statesSeen.Add(stName);
                        }
                    }
                }
            }
            finally
            {
                sw.Stop();
                if (Application.isPlaying) UnityEngine.Object.Destroy(clonedCfg);
                else UnityEngine.Object.DestroyImmediate(clonedCfg);
            }

            wallTimeMs = (float)sw.Elapsed.TotalMilliseconds;
            fsmSequence = string.Join("->", statesSeen);
            return canonical;
        }

        private static void AppendSolverTrajRow(StringBuilder sb, string sp, float subDt, string tag, float t, string kind, PlantStateSnapshot s)
        {
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1:F3},{2},{3:F2},{4},{5:F7},{6:F7},{7:F7},{8:F7},{9:F7},{10}",
                sp, subDt, tag, t, kind, s.moisture, s.light, s.nutrients, s.health, s.growth, s.state));
        }

        private static EulerVsRk4ComparisonRow CompareSolverAgainstReference(
            string speciesId,
            float maxSubStepS,
            string solverName,
            string accelMode,
            List<PlantStateSnapshot> refSeries,
            List<PlantStateSnapshot> testSeries,
            float cpuWallMs,
            float refWallMs,
            string refFsmSeq,
            string testFsmSeq)
        {
            int k = Math.Min(refSeries.Count, testSeries.Count);
            double sseM = 0, sseL = 0, sseN = 0, sseH = 0, sseG = 0;
            double maxAbs = 0;
            string maxVar = "none";
            float maxT = 0f;

            for (int i = 0; i < k; i++)
            {
                var r = refSeries[i];
                var t = testSeries[i];
                double dm = Math.Abs(t.moisture - r.moisture);
                double dl = Math.Abs(t.light - r.light);
                double dn = Math.Abs(t.nutrients - r.nutrients);
                double dh = Math.Abs(t.health - r.health);
                double dg = Math.Abs(t.growth - r.growth);
                sseM += dm * dm; sseL += dl * dl; sseN += dn * dn; sseH += dh * dh; sseG += dg * dg;

                void CheckMax(double d, string vn) { if (d > maxAbs) { maxAbs = d; maxVar = vn; maxT = i; } }
                CheckMax(dm, "moisture"); CheckMax(dl, "light"); CheckMax(dn, "nutrients"); CheckMax(dh, "health"); CheckMax(dg, "growth");
            }

            double aggSse = sseM + sseL + sseN + sseH + sseG;
            var last = testSeries[k - 1];
            return new EulerVsRk4ComparisonRow
            {
                speciesId = speciesId,
                maxSubStepSeconds = maxSubStepS,
                solverName = solverName,
                accelerationMode = accelMode,
                canonicalSamples = k,
                scalarComparisons = k * 5,
                moistureSse = sseM,
                lightSse = sseL,
                nutrientsSse = sseN,
                healthSse = sseH,
                growthSse = sseG,
                aggregateSse = aggSse,
                moistureRmse = Math.Sqrt(sseM / k),
                lightRmse = Math.Sqrt(sseL / k),
                nutrientsRmse = Math.Sqrt(sseN / k),
                healthRmse = Math.Sqrt(sseH / k),
                growthRmse = Math.Sqrt(sseG / k),
                aggregateRmse = Math.Sqrt(aggSse / (5.0 * k)),
                maxAbsError = maxAbs,
                maxAbsErrorVariable = maxVar,
                maxAbsErrorTimeSeconds = maxT,
                finalHealth = last.health,
                finalGrowth = last.growth,
                fsmSequence = testFsmSeq,
                referenceFsmSequence = refFsmSeq,
                fsmExactMatch = string.Equals(testFsmSeq, refFsmSeq, StringComparison.Ordinal),
                cpuWallTimeMs = cpuWallMs,
                referenceCpuWallTimeMs = refWallMs
            };
        }

        public static string ResolveResultsDirectory()
        {
            try
            {
                DirectoryInfo assetsDir = new DirectoryInfo(Application.dataPath);
                DirectoryInfo unityProjectDir = assetsDir.Parent;
                DirectoryInfo submissionRoot = unityProjectDir != null ? unityProjectDir.Parent : null;
                if (submissionRoot != null && submissionRoot.Exists) return Path.Combine(submissionRoot.FullName, "Results");
            }
            catch (Exception) { }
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
