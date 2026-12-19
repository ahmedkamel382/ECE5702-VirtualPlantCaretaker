using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Immutable, integer-tick-indexed experimental input schedule with canonical SHA-256 hashing.
    /// Uses 1-based completed tick indices (tickIndex in [1, TotalTicks]) so an action scheduled at
    /// physical time T executes at exact simTime = tickIndex * dt == T across all compatible timesteps
    /// (e.g., 0.25s, 0.10s, 0.05s) with consistent post-intervention canonical grid sampling.
    /// Owned by Member 5 (Evaluation, Baselines, Benchmarks &amp; HUD).
    /// </summary>
    public sealed class BenchmarkCareSchedule
    {
        public string ScheduleId { get; }
        public string SpeciesId { get; }
        public float DurationSimSeconds { get; }
        public float StepSizeSeconds { get; }
        public int TotalTicks { get; }
        public float InitialMoisture { get; }
        public float InitialLight { get; }
        public float InitialNutrients { get; }
        public float InitialHealth { get; }
        public float InitialGrowth { get; }
        public float ConstantAmbientLight { get; }
        public IReadOnlyList<ScheduledCareAction> Actions { get; }
        public string CanonicalSerialization { get; }
        public string ScheduleHash { get; }
        public string InitialConditionsSignature { get; }
        public string ActionSequenceSignature { get; }
        public string NonLightScheduleSignature { get; }

        public BenchmarkCareSchedule(
            string scheduleId,
            string speciesId,
            float durationSimSeconds,
            float stepSizeSeconds,
            float initialMoisture,
            float initialLight,
            float initialNutrients,
            float initialHealth,
            float initialGrowth,
            float constantAmbientLight,
            IReadOnlyList<ScheduledCareAction> actions)
        {
            ScheduleId = scheduleId ?? string.Empty;
            SpeciesId = speciesId ?? string.Empty;
            DurationSimSeconds = durationSimSeconds;
            StepSizeSeconds = stepSizeSeconds;
            InitialMoisture = initialMoisture;
            InitialLight = initialLight;
            InitialNutrients = initialNutrients;
            InitialHealth = initialHealth;
            InitialGrowth = initialGrowth;
            ConstantAmbientLight = constantAmbientLight;

            ValidateBasicParameters();

            TotalTicks = Mathf.RoundToInt(durationSimSeconds / stepSizeSeconds);
            if (TotalTicks < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(durationSimSeconds), "Schedule must contain at least 1 simulation tick.");
            }

            List<ScheduledCareAction> sorted = new List<ScheduledCareAction>(actions != null ? actions.Count : 0);
            if (actions != null)
            {
                for (int i = 0; i < actions.Count; i++)
                {
                    ScheduledCareAction a = actions[i];
                    if (a.tickIndex < 1 || a.tickIndex > TotalTicks)
                    {
                        throw new ArgumentOutOfRangeException(
                            nameof(actions),
                            $"Scheduled action completed tickIndex={a.tickIndex} is outside valid 1-based range [1, {TotalTicks}].");
                    }
                    if (float.IsNaN(a.multiplier) || float.IsInfinity(a.multiplier) || a.multiplier <= 0f)
                    {
                        throw new ArgumentOutOfRangeException(
                            nameof(actions),
                            $"Scheduled action multiplier must be finite and > 0 (got {a.multiplier}).");
                    }
                    sorted.Add(a);
                }
            }

            sorted.Sort((a, b) =>
            {
                int cmp = a.tickIndex.CompareTo(b.tickIndex);
                return cmp != 0 ? cmp : ((int)a.actionType).CompareTo((int)b.actionType);
            });

            Actions = sorted;
            InitialConditionsSignature = BuildInitialConditionsString();
            ActionSequenceSignature = BuildActionSequenceString();
            NonLightScheduleSignature = $"{DurationSimSeconds:F4}|{StepSizeSeconds:F4}|{TotalTicks}|{InitialConditionsSignature}|{ActionSequenceSignature}";
            CanonicalSerialization = BuildCanonicalString();
            ScheduleHash = ComputeSha256Hex(CanonicalSerialization);
        }

        private void ValidateBasicParameters()
        {
            if (string.IsNullOrWhiteSpace(ScheduleId))
            {
                throw new ArgumentException("ScheduleId cannot be null or whitespace.", nameof(ScheduleId));
            }

            ValidateFinitePositive(DurationSimSeconds, nameof(DurationSimSeconds));
            ValidateFinitePositive(StepSizeSeconds, nameof(StepSizeSeconds));
            if (StepSizeSeconds > 1.0f)
            {
                throw new ArgumentOutOfRangeException(nameof(StepSizeSeconds), $"StepSizeSeconds ({StepSizeSeconds}) exceeds safe maximum 1.0s.");
            }

            ValidateUnitInterval(InitialMoisture, nameof(InitialMoisture));
            ValidateUnitInterval(InitialLight, nameof(InitialLight));
            ValidateUnitInterval(InitialNutrients, nameof(InitialNutrients));
            ValidateUnitInterval(InitialHealth, nameof(InitialHealth));
            ValidateUnitInterval(ConstantAmbientLight, nameof(ConstantAmbientLight));

            if (float.IsNaN(InitialGrowth) || float.IsInfinity(InitialGrowth) || InitialGrowth < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(InitialGrowth), $"InitialGrowth must be finite and >= 0 (got {InitialGrowth}).");
            }
        }

        private static void ValidateFinitePositive(float val, string name)
        {
            if (float.IsNaN(val) || float.IsInfinity(val) || val <= 0f)
            {
                throw new ArgumentOutOfRangeException(name, $"{name} must be finite and > 0 (got {val}).");
            }
        }

        private static void ValidateUnitInterval(float val, string name)
        {
            if (float.IsNaN(val) || float.IsInfinity(val) || val < 0f || val > 1f)
            {
                throw new ArgumentOutOfRangeException(name, $"{name} must be finite and inside [0, 1] (got {val}).");
            }
        }

        private string BuildInitialConditionsString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "init=({0:F4},{1:F4},{2:F4},{3:F4},{4:F4})",
                InitialMoisture,
                InitialLight,
                InitialNutrients,
                InitialHealth,
                InitialGrowth);
        }

        private string BuildActionSequenceString()
        {
            StringBuilder sb = new StringBuilder(256);
            sb.Append("actions=[");
            for (int i = 0; i < Actions.Count; i++)
            {
                ScheduledCareAction a = Actions[i];
                if (i > 0) sb.Append(';');
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "{0}@{1:F3}s:{2}:{3:F4}",
                    a.tickIndex,
                    a.scheduledTimeSeconds,
                    a.actionType,
                    a.multiplier);
            }
            sb.Append(']');
            return sb.ToString();
        }

        private string BuildCanonicalString()
        {
            StringBuilder sb = new StringBuilder(512);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "id={0}|species={1}|dur={2:F4}|dt={3:F4}|ticks={4}|{5}|light={6:F4}|{7}",
                ScheduleId,
                SpeciesId,
                DurationSimSeconds,
                StepSizeSeconds,
                TotalTicks,
                InitialConditionsSignature,
                ConstantAmbientLight,
                ActionSequenceSignature);
            return sb.ToString();
        }

        private static string ComputeSha256Hex(string input)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(input);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return hex.ToString();
            }
        }

        /// <summary>
        /// Quantizes physical timestamps onto exact 1-based completed ticks (completedTick * dt == timeSec).
        /// </summary>
        public static List<ScheduledCareAction> BuildTickActions(
            float dtSeconds,
            params (float timeSec, BenchmarkCareActionType type, float multiplier)[] specs)
        {
            List<ScheduledCareAction> list = new List<ScheduledCareAction>(specs.Length);
            for (int i = 0; i < specs.Length; i++)
            {
                int completedTick = Mathf.RoundToInt(specs[i].timeSec / dtSeconds);
                list.Add(new ScheduledCareAction
                {
                    tickIndex = completedTick,
                    scheduledTimeSeconds = (float)((double)completedTick * dtSeconds),
                    actionType = specs[i].type,
                    multiplier = specs[i].multiplier
                });
            }
            return list;
        }
    }

    /// <summary>
    /// Computes deterministic PlantConfig parameter fingerprints and explicit provenance
    /// distinguishing runtime-embedded defaults, persistent assets, and species assets.
    /// </summary>
    public static class PlantConfigProvenance
    {
        public static string ComputeParameterFingerprintSha256(PlantConfig cfg)
        {
            if (cfg == null)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder(512);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "init=({0:F6},{1:F6},{2:F6},{3:F6},{4:F6})|" +
                "rates=({5:F6},{6:F6},{7:F6},{8:F6},{9:F6},{10:F6},{11:F6})|" +
                "stress=({12:F6},{13:F6},{14:F6},{15:F6})|" +
                "mBand=({16:F6},{17:F6},{18:F6},{19:F6})|" +
                "lBand=({20:F6},{21:F6},{22:F6})|" +
                "nBand=({23:F6},{24:F6},{25:F6})|" +
                "gThresh=({26:F6},{27:F6},{28:F6},{29:F6})|" +
                "hThresh=({30:F6},{31:F6},{32:F6})|" +
                "care=({33:F6},{34:F6},{35:F6},{36:F6})|scales=[",
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                cfg.baseGrowthRate, cfg.moistureEvaporationRate, cfg.nutrientConsumptionRate, cfg.overwaterNutrientLeachRate,
                cfg.lightAdaptationRate, cfg.healthRecoveryRate, cfg.healthDecayRate,
                cfg.droughtDecayMultiplier, cfg.overwaterDecayMultiplier, cfg.lowLightDecayMultiplier, cfg.lowNutrientDecayMultiplier,
                cfg.moistureOptimalMin, cfg.moistureOptimalMax, cfg.moistureCriticalLow, cfg.moistureOverwaterThreshold,
                cfg.lightOptimalMin, cfg.lightOptimalMax, cfg.lightCriticalLow,
                cfg.nutrientOptimalMin, cfg.nutrientOptimalMax, cfg.nutrientCriticalLow,
                cfg.vegetativeGrowthThreshold, cfg.buddingGrowthThreshold, cfg.bloomingGrowthThreshold, cfg.maxGrowth,
                cfg.wiltingHealthThreshold, cfg.recoveryHealthThreshold, cfg.dormantHealthThreshold,
                cfg.waterMoistureDelta, cfg.fertilizeNutrientDelta, cfg.pruneHealthDelta, cfg.pruneOverwaterRelief);

            if (cfg.timeScalePresets != null)
            {
                for (int i = 0; i < cfg.timeScalePresets.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0:F4}", cfg.timeScalePresets[i]);
                }
            }
            sb.Append(']');

            byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return hex.ToString();
            }
        }

        public static ConfigProvenanceInfo Inspect(PlantConfig cfg, string speciesId)
        {
            string fingerprint = ComputeParameterFingerprintSha256(cfg);
            string assetName = cfg != null ? cfg.name : "null";
            string relPath = "none (runtime_embedded)";
            string sourceType = "runtime_embedded";
            bool matchesPersistentDefault = false;

#if UNITY_EDITOR
            if (cfg != null && UnityEditor.AssetDatabase.Contains(cfg))
            {
                string path = UnityEditor.AssetDatabase.GetAssetPath(cfg);
                if (!string.IsNullOrWhiteSpace(path))
                {
                    relPath = path;
                    bool isDedicatedSpecies = !string.Equals(speciesId, "DefaultPlantConfig", StringComparison.OrdinalIgnoreCase)
                                              && !path.EndsWith("DefaultPlantConfig.asset", StringComparison.OrdinalIgnoreCase);
                    sourceType = isDedicatedSpecies ? "species_asset" : "persistent_asset";
                }
            }

            PlantConfig defaultAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<PlantConfig>("Assets/Config/DefaultPlantConfig.asset");
            if (defaultAsset != null)
            {
                string defaultFp = ComputeParameterFingerprintSha256(defaultAsset);
                matchesPersistentDefault = string.Equals(fingerprint, defaultFp, StringComparison.Ordinal);
            }
#endif

            return new ConfigProvenanceInfo
            {
                speciesId = speciesId ?? string.Empty,
                configAssetName = assetName,
                configSourceType = sourceType,
                configAssetRelativePath = relPath,
                parameterFingerprintSha256 = fingerprint,
                matchesPersistentDefaultAsset = matchesPersistentDefault
            };
        }
    }

    /// <summary>
    /// Diagnostic context captured during a scenario run and passed to its hypothesis verifier.
    /// </summary>
    public sealed class ScenarioExecutionContext
    {
        public PlantSimulation Simulation;
        public PlantConfig Config;
        public ConfigProvenanceInfo ConfigProvenance;
        public BenchmarkCareSchedule Schedule;
        public List<PlantState> OrderedStateSequence = new List<PlantState>(16);
        public HashSet<PlantState> VisitedStates = new HashSet<PlantState>();
        public List<StateTransitionRecord> Transitions = new List<StateTransitionRecord>(16);
        public float MinMoisture = 1f;
        public float MaxMoisture = 0f;
        public float MinHealth = 1f;
        public float MaxHealth = 0f;
        public float MinNutrients = 1f;
        public bool EnteredStressBeforeRecovery;
        public bool ExitedWiltingBelowRecoveryThreshold;
        public float FirstPruneHealthBefore = -1f;
        public float FirstPruneHealthAfter = -1f;
        public float FirstPruneMoistureBefore = -1f;
        public float FirstPruneMoistureAfter = -1f;
        public PlantState FirstPruneStage = PlantState.Seedling;
        public bool PruneExecuted;
        public bool AllValuesFiniteAndInBounds = true;
        public BenchmarkNumericalErrorMetrics NumericalError;
        public bool EulerVsRk4Checked;
        public double EulerComparisonAggregateSse;
        public double Rk4ComparisonAggregateSse;
        public double EulerComparisonMaxAbsError;
        public double Rk4ComparisonMaxAbsError;
        public MatchedControlReference MatchedControl;
        public bool Has120sCheckpoint;
        public float GrowthAt120s;
        public float HealthAt120s;
        public string MoistureStressIntervalSummary = "none";
    }

    /// <summary>
    /// Outcome returned by a scenario's biological hypothesis verifier.
    /// </summary>
    public sealed class ScenarioVerificationOutcome
    {
        public bool HypothesisValidated;
        public string Note;
        public List<string> FailureReasons = new List<string>();
        public string DiagnosticSummary;
        public bool MatchedControlChecked;
        public bool MatchedControlValid;
        public string MatchedControlId;
        public string MatchedControlSummary;
    }

    /// <summary>
    /// Self-contained specification for one deterministic benchmark scenario.
    /// </summary>
    public sealed class BenchmarkScenarioDefinition
    {
        public string ScenarioId { get; set; }
        public string ScenarioName { get; set; }
        public string ScientificObjective { get; set; }
        public bool UseBaselineModel { get; set; }
        public string CarePolicyMode { get; set; }
        public BenchmarkCareSchedule Schedule { get; set; }
        public Func<PlantSimulation, int, float, (int scheduled, int executed, int effective, string careEvent)> LegacyAdaptivePolicy { get; set; }
        public Func<ScenarioExecutionContext, ScenarioVerificationOutcome> Verifier { get; set; }
        public string BlockedSubtests { get; set; } = string.Empty;
        public bool HasBlockedRequiredSubtests { get; set; }
        public bool CompareAgainstAcceleratedStep { get; set; }
        public float AcceleratedComparisonDt { get; set; } = 0.25f;

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(ScenarioId))
            {
                throw new ArgumentException("ScenarioId cannot be null or whitespace.");
            }
            if (string.IsNullOrWhiteSpace(ScenarioName))
            {
                throw new ArgumentException("ScenarioName cannot be null or whitespace.");
            }
            if (Schedule == null)
            {
                throw new ArgumentNullException(nameof(Schedule), $"Scenario '{ScenarioId}' requires a valid BenchmarkCareSchedule.");
            }
            if (Verifier == null)
            {
                throw new ArgumentNullException(nameof(Verifier), $"Scenario '{ScenarioId}' requires a Verifier delegate.");
            }
            if (CompareAgainstAcceleratedStep && (AcceleratedComparisonDt <= 0f || AcceleratedComparisonDt > 1.0f || float.IsNaN(AcceleratedComparisonDt)))
            {
                throw new ArgumentOutOfRangeException(nameof(AcceleratedComparisonDt), "AcceleratedComparisonDt must be inside (0, 1.0].");
            }
        }
    }

    /// <summary>
    /// Authoritative catalog of the 10 mandatory scientific scenarios, 3 equal-duration matched
    /// diagnostic controls (Phase 2B.1), and the preserved 6 legacy regression scenarios.
    /// </summary>
    public static class BenchmarkScenarioCatalog
    {
        public static List<BenchmarkScenarioDefinition> BuildScientificSuite(
            PlantConfig config,
            string speciesId,
            float dtSeconds = 0.05f)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (float.IsNaN(dtSeconds) || float.IsInfinity(dtSeconds) || dtSeconds <= 0f || dtSeconds > 0.5f)
            {
                throw new ArgumentOutOfRangeException(nameof(dtSeconds), $"Scientific dtSeconds must be in (0, 0.5], got {dtSeconds}.");
            }

            BenchmarkCareSchedule optimalMatchedSchedule = BuildOptimalMatchedSchedule(config, speciesId, dtSeconds);
            BenchmarkCareSchedule overwaterMatchedSchedule = BuildOverwaterMatchedSchedule(config, speciesId, dtSeconds);
            BenchmarkCareSchedule droughtSchedule = BuildDroughtSchedule(config, speciesId, dtSeconds);
            BenchmarkCareSchedule droughtRecoverySchedule = BuildDroughtRecoverySchedule(config, speciesId, dtSeconds);
            BenchmarkCareSchedule lowLightSchedule = BuildLowLightSchedule(config, speciesId, dtSeconds);
            BenchmarkCareSchedule nutrientDepletionSchedule = BuildNutrientDepletionSchedule(config, speciesId, dtSeconds);
            BenchmarkCareSchedule pruningRecoverySchedule = BuildPruningRecoverySchedule(config, speciesId, dtSeconds);
            BenchmarkCareSchedule accel60xSchedule = BuildAccel60xSchedule(config, speciesId, dtSeconds);

            return new List<BenchmarkScenarioDefinition>(10)
            {
                // 01. Optimal Care — Proposed (matched schedule SCH_OPTIMAL_V1)
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "01_Optimal_Care_Proposed",
                    ScenarioName = "Optimal_Care_Proposed",
                    ScientificObjective = "Verify full healthy developmental lifecycle (Seedling->Vegetative->Budding->Blooming) under fixed open-loop optimal care.",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_matched",
                    Schedule = optimalMatchedSchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (!HasOrderedStates(ctx.OrderedStateSequence, PlantState.Seedling, PlantState.Vegetative, PlantState.Budding, PlantState.Blooming))
                            o.FailureReasons.Add("Did not progress in order Seedling->Vegetative->Budding->Blooming.");
                        if (ctx.Simulation.CurrentState != PlantState.Blooming)
                            o.FailureReasons.Add($"Final state was {ctx.Simulation.CurrentState}, expected Blooming.");
                        if (ctx.Simulation.Health < 0.70f)
                            o.FailureReasons.Add($"Final health {ctx.Simulation.Health:F3} < 0.70.");
                        if (ctx.Simulation.Growth < ctx.Config.bloomingGrowthThreshold)
                            o.FailureReasons.Add($"Final growth {ctx.Simulation.Growth:F3} < blooming threshold {ctx.Config.bloomingGrowthThreshold:F2}.");
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? "Verified healthy ordered lifecycle Seedling->Vegetative->Budding->Blooming under matched open-loop care."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"M_range=[{ctx.MinMoisture:F2},{ctx.MaxMoisture:F2}], H_final={ctx.Simulation.Health:F3}, G_final={ctx.Simulation.Growth:F3}";
                        return o;
                    }
                },

                // 02. Drought Neglect — Proposed
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "02_Drought_Neglect_Proposed",
                    ScenarioName = "Drought_Neglect_Proposed",
                    ScientificObjective = "Verify evapotranspiration moisture depletion, health degradation, and ordered stress transitions (Wilting->Dormant) with zero care.",
                    UseBaselineModel = false,
                    CarePolicyMode = "none",
                    Schedule = droughtSchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (ctx.Simulation.Moisture >= ctx.Schedule.InitialMoisture) o.FailureReasons.Add("Moisture did not decline from initial state.");
                        if (ctx.Simulation.Moisture >= ctx.Config.moistureCriticalLow) o.FailureReasons.Add($"Final moisture {ctx.Simulation.Moisture:F3} >= critical low {ctx.Config.moistureCriticalLow:F2}.");
                        if (ctx.Simulation.Health > ctx.Config.wiltingHealthThreshold) o.FailureReasons.Add($"Final health {ctx.Simulation.Health:F3} > wilting threshold {ctx.Config.wiltingHealthThreshold:F2}.");
                        if (!HasOrderedStates(ctx.OrderedStateSequence, PlantState.Wilting, PlantState.Dormant)) o.FailureReasons.Add("Did not observe ordered stress progression Wilting->Dormant.");
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? "Verified moisture depletion, health collapse, and ordered Wilting->Dormant transition."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"M_end={ctx.Simulation.Moisture:F3}, H_end={ctx.Simulation.Health:F3}, state={ctx.Simulation.CurrentState}";
                        return o;
                    }
                },

                // 03. Drought Recovery — Proposed
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "03_Drought_Recovery_Proposed",
                    ScenarioName = "Drought_Recovery_Proposed",
                    ScientificObjective = "Verify genuine Wilting stress entry, pre-Dormant water intervention, post-intervention recovery, and hysteresis compliance (H>=0.50 to exit Wilting).",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_scheduled",
                    Schedule = droughtRecoverySchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (!ctx.EnteredStressBeforeRecovery) o.FailureReasons.Add("Plant never entered Wilting stress before water intervention.");
                        if (ctx.VisitedStates.Contains(PlantState.Dormant)) o.FailureReasons.Add("Plant degraded into Dormant before recovery intervention.");
                        if (ctx.ExitedWiltingBelowRecoveryThreshold) o.FailureReasons.Add("FSM exited Wilting while H < recoveryHealthThreshold (hysteresis violation).");
                        if (ctx.Simulation.Health < ctx.Config.recoveryHealthThreshold) o.FailureReasons.Add($"Final health {ctx.Simulation.Health:F3} did not recover >= {ctx.Config.recoveryHealthThreshold:F2}.");
                        if (ctx.Simulation.CurrentState == PlantState.Wilting || ctx.Simulation.CurrentState == PlantState.Dormant) o.FailureReasons.Add($"Plant remained in stressed state {ctx.Simulation.CurrentState}.");
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? "Verified drought Wilting onset, timely water recovery, hysteresis-compliant exit (H>=0.50), and healthy restoration."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"M_min={ctx.MinMoisture:F3}, H_min={ctx.MinHealth:F3}, H_final={ctx.Simulation.Health:F3}, final={ctx.Simulation.CurrentState}";
                        return o;
                    }
                },

                // 04. Overwatering Stress — Proposed (matched schedule SCH_OVERWATER_V1)
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "04_Overwatering_Stress_Proposed",
                    ScenarioName = "Overwatering_Stress_Proposed",
                    ScientificObjective = "Verify sustained soil saturation, root-rot health collapse, nutrient leaching, and Wilting->Dormant transition under matched flooding schedule.",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_matched",
                    Schedule = overwaterMatchedSchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (ctx.Simulation.Moisture < ctx.Config.moistureOverwaterThreshold) o.FailureReasons.Add($"Final moisture {ctx.Simulation.Moisture:F3} < overwater threshold {ctx.Config.moistureOverwaterThreshold:F2}.");
                        if (ctx.Simulation.Health > ctx.Config.wiltingHealthThreshold) o.FailureReasons.Add($"Final health {ctx.Simulation.Health:F3} > wilting threshold {ctx.Config.wiltingHealthThreshold:F2}.");
                        if (!HasOrderedStates(ctx.OrderedStateSequence, PlantState.Wilting, PlantState.Dormant)) o.FailureReasons.Add("Did not observe ordered root-rot progression Wilting->Dormant.");
                        if (ctx.Simulation.Nutrients >= ctx.Schedule.InitialNutrients - 0.15f) o.FailureReasons.Add($"Nutrient leaching insufficient: N={ctx.Simulation.Nutrients:F3} vs init={ctx.Schedule.InitialNutrients:F2}.");
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? "Verified sustained saturation, root-rot collapse (Wilting->Dormant), and overwatering nutrient leaching."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"M_max={ctx.MaxMoisture:F3}, N_final={ctx.Simulation.Nutrients:F3}, H_final={ctx.Simulation.Health:F3}";
                        return o;
                    }
                },

                // 05. Low-Light Stress — Proposed (enforces genuine equal-duration 220s matched control from same config)
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "05_Low_Light_Stress_Proposed",
                    ScenarioName = "Low_Light_Stress_Proposed",
                    ScientificObjective = "Verify growth suppression and stress decline over 220s under L=0.04 relative to a genuinely executed equal-duration 220s matched control (L=0.72, identical config/watering/fertilizing), distinguishing the pre-drought 120s comparison from the confounded 220s endpoint.",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_scheduled",
                    Schedule = lowLightSchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome
                        {
                            MatchedControlChecked = true,
                            MatchedControlValid = false,
                            MatchedControlId = ctx.MatchedControl.provided ? ctx.MatchedControl.controlScenarioId : "MISSING"
                        };

                        if (ctx.Simulation.LightExposure >= ctx.Config.lightCriticalLow) o.FailureReasons.Add($"Final light {ctx.Simulation.LightExposure:F3} >= critical low {ctx.Config.lightCriticalLow:F2}.");
                        if (ctx.MinMoisture < ctx.Config.moistureCriticalLow) o.FailureReasons.Add($"Treatment moisture dropped below drought threshold ({ctx.MinMoisture:F3}), confounding low-light isolation.");
                        if (ctx.Simulation.Growth >= ctx.Config.vegetativeGrowthThreshold) o.FailureReasons.Add($"Low-light growth {ctx.Simulation.Growth:F3} was not stunted below vegetative threshold {ctx.Config.vegetativeGrowthThreshold:F2}.");
                        if (ctx.Simulation.Health > ctx.Config.wiltingHealthThreshold) o.FailureReasons.Add($"Final health {ctx.Simulation.Health:F3} did not degrade into stress.");
                        if (!ctx.VisitedStates.Contains(PlantState.Wilting)) o.FailureReasons.Add("Plant did not enter Wilting under sustained low light.");

                        // Strict matched-control enforcement (Phase 2B.2): cannot PASS without a genuinely matched valid control.
                        MatchedControlReference ctrl = ctx.MatchedControl;
                        List<string> ctrlErrors = new List<string>();
                        if (!ctrl.provided)
                        {
                            ctrlErrors.Add("Matched equal-duration low-light control was not provided.");
                        }
                        else
                        {
                            if (!ctrl.controlAllFiniteAndInBounds) ctrlErrors.Add("Matched control produced non-finite or out-of-bounds values.");
                            if (!string.Equals(ctrl.speciesId, ctx.Schedule.SpeciesId, StringComparison.Ordinal))
                                ctrlErrors.Add($"Control species '{ctrl.speciesId}' != treatment species '{ctx.Schedule.SpeciesId}'.");
                            if (!string.Equals(ctrl.configParameterFingerprintSha256, ctx.ConfigProvenance.parameterFingerprintSha256, StringComparison.Ordinal))
                                ctrlErrors.Add("Control PlantConfig parameter fingerprint does not match treatment configuration.");
                            if (Mathf.Abs(ctrl.durationSimSeconds - ctx.Schedule.DurationSimSeconds) > 1e-3f)
                                ctrlErrors.Add($"Control duration {ctrl.durationSimSeconds:F1}s != treatment duration {ctx.Schedule.DurationSimSeconds:F1}s.");
                            if (Mathf.Abs(ctrl.stepSizeSimSeconds - ctx.Schedule.StepSizeSeconds) > 1e-4f)
                                ctrlErrors.Add($"Control dt {ctrl.stepSizeSimSeconds:F4}s != treatment dt {ctx.Schedule.StepSizeSeconds:F4}s.");
                            if (!string.Equals(ctrl.nonLightScheduleSignature, ctx.Schedule.NonLightScheduleSignature, StringComparison.Ordinal))
                                ctrlErrors.Add("Control initial conditions or watering/fertilizer action schedule do not match treatment.");
                            if (ctrl.controlExternalLight <= ctx.Schedule.ConstantAmbientLight + 0.10f)
                                ctrlErrors.Add($"Control light {ctrl.controlExternalLight:F2} is not meaningfully higher than treatment light {ctx.Schedule.ConstantAmbientLight:F2}.");
                            if (float.IsNaN(ctrl.controlFinalGrowth) || float.IsInfinity(ctrl.controlFinalGrowth) || ctrl.controlFinalGrowth <= 0f)
                                ctrlErrors.Add("Control final growth is missing or non-positive.");
                            if (float.IsNaN(ctrl.controlGrowthAt120s) || float.IsInfinity(ctrl.controlGrowthAt120s) || ctrl.controlGrowthAt120s <= 0f)
                                ctrlErrors.Add("Control pre-drought 120s growth checkpoint is missing or non-positive.");
                        }

                        if (ctrlErrors.Count > 0)
                        {
                            string joined = string.Join(" ", ctrlErrors);
                            o.FailureReasons.Add($"Matched control validation failed: {joined}");
                            o.MatchedControlValid = false;
                            o.MatchedControlSummary = $"INVALID: {joined}";
                        }
                        else
                        {
                            o.MatchedControlValid = true;
                            if (!ctx.Has120sCheckpoint)
                            {
                                o.FailureReasons.Add("Treatment missing pre-drought 120s growth checkpoint.");
                            }
                            else if (ctx.GrowthAt120s >= 0.40f * ctrl.controlGrowthAt120s)
                            {
                                o.FailureReasons.Add($"Pre-drought 120s growth {ctx.GrowthAt120s:F3} was not strongly suppressed (<40% of 120s control {ctrl.controlGrowthAt120s:F3}).");
                            }

                            if (ctx.Simulation.Growth >= 0.40f * ctrl.controlFinalGrowth)
                            {
                                o.FailureReasons.Add($"Equal-duration 220s growth {ctx.Simulation.Growth:F3} was not strongly suppressed (<40% of 220s control {ctrl.controlFinalGrowth:F3}).");
                            }

                            o.MatchedControlSummary =
                                $"ctrl={ctrl.controlScenarioId}; preDrought_120s(treatG={ctx.GrowthAt120s:F4},ctrlG={ctrl.controlGrowthAt120s:F4},treatH={ctx.HealthAt120s:F4},ctrlH={ctrl.controlHealthAt120s:F4}); " +
                                $"final_220s_confounded(treatG={ctx.Simulation.Growth:F4},ctrlG={ctrl.controlFinalGrowth:F4},treatH={ctx.Simulation.Health:F4},ctrlH={ctrl.controlFinalHealth:F4}); " +
                                $"ctrlDroughtIntervals=[{ctrl.controlDroughtIntervalsSummary}]";
                        }

                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? $"Verified low-light growth suppression against genuine equal-duration control ({ctrl.controlScenarioId}): unconfounded pre-drought t=120s G={ctx.GrowthAt120s:F4} vs {ctrl.controlGrowthAt120s:F4}; final t=220s G={ctx.Simulation.Growth:F4} vs {ctrl.controlFinalGrowth:F4} (note: control experiences secondary moisture stress in [{ctrl.controlDroughtIntervalsSummary}], so final health delta is not light-only)."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = o.MatchedControlValid
                            ? $"L_final={ctx.Simulation.LightExposure:F3}, M_min={ctx.MinMoisture:F3}, G_120s={ctx.GrowthAt120s:F4} vs Ctrl_120s={ctrl.controlGrowthAt120s:F4}, G_220s={ctx.Simulation.Growth:F4} vs Ctrl_220s={ctrl.controlFinalGrowth:F4}, CtrlDrought=[{ctrl.controlDroughtIntervalsSummary}]"
                            : $"L_final={ctx.Simulation.LightExposure:F3}, M_min={ctx.MinMoisture:F3}, G_final={ctx.Simulation.Growth:F4} (MatchedControl=INVALID)";
                        return o;
                    }
                },

                // 06. Nutrient Depletion — Proposed
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "06_Nutrient_Depletion_Proposed",
                    ScenarioName = "Nutrient_Depletion_Proposed",
                    ScientificObjective = "Verify nutrient decline below critical threshold and nutrient-limited stress over 320s while moisture ([0.18,0.86]) and light (0.72) remain controlled.",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_scheduled",
                    Schedule = nutrientDepletionSchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (ctx.Simulation.Nutrients >= ctx.Config.nutrientCriticalLow) o.FailureReasons.Add($"Final nutrients {ctx.Simulation.Nutrients:F3} >= critical low {ctx.Config.nutrientCriticalLow:F2}.");
                        if (ctx.MinMoisture < ctx.Config.moistureCriticalLow || ctx.MaxMoisture > ctx.Config.moistureOverwaterThreshold)
                        {
                            o.FailureReasons.Add($"Moisture drifted outside non-stress control window [{ctx.Config.moistureCriticalLow:F2},{ctx.Config.moistureOverwaterThreshold:F2}]: observed [{ctx.MinMoisture:F3},{ctx.MaxMoisture:F3}].");
                        }
                        if (ctx.Simulation.Health >= 0.90f && !ctx.VisitedStates.Contains(PlantState.Wilting))
                        {
                            o.FailureReasons.Add($"Expected measurable nutrient-deficit stress (H<0.90 or Wilting); got H={ctx.Simulation.Health:F3}.");
                        }
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? "Verified isolated nutrient depletion below critical threshold with controlled moisture/light and nutrient-limited collapse."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"N_final={ctx.Simulation.Nutrients:F3}, M_range=[{ctx.MinMoisture:F3},{ctx.MaxMoisture:F3}], H_final={ctx.Simulation.Health:F3}, G_final={ctx.Simulation.Growth:F3}";
                        return o;
                    }
                },

                // 07. Pruning Recovery — Proposed
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "07_Pruning_Recovery_Proposed",
                    ScenarioName = "Pruning_Recovery_Proposed",
                    ScientificObjective = "Verify pruning during valid Vegetative stage under overwatering stress yields immediate health boost, moisture aeration relief, and sustained recovery.",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_scheduled",
                    Schedule = pruningRecoverySchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (!ctx.PruneExecuted) o.FailureReasons.Add("No prune intervention was executed.");
                        if (ctx.FirstPruneStage == PlantState.Seedling) o.FailureReasons.Add("Pruning occurred prematurely in Seedling stage.");
                        if (ctx.FirstPruneHealthAfter <= ctx.FirstPruneHealthBefore) o.FailureReasons.Add($"Health did not increase on prune ({ctx.FirstPruneHealthBefore:F3}->{ctx.FirstPruneHealthAfter:F3}).");
                        if (ctx.FirstPruneMoistureAfter >= ctx.FirstPruneMoistureBefore) o.FailureReasons.Add($"Overwatered moisture did not decrease on prune ({ctx.FirstPruneMoistureBefore:F3}->{ctx.FirstPruneMoistureAfter:F3}).");
                        if (ctx.Simulation.Health < 0.75f || ctx.Simulation.CurrentState == PlantState.Wilting || ctx.Simulation.CurrentState == PlantState.Dormant)
                        {
                            o.FailureReasons.Add($"Post-prune recovery incomplete: state={ctx.Simulation.CurrentState}, H={ctx.Simulation.Health:F3}.");
                        }
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? $"Verified valid-stage pruning ({ctx.FirstPruneStage}), immediate H gain ({ctx.FirstPruneHealthBefore:F2}->{ctx.FirstPruneHealthAfter:F2}), aeration relief ({ctx.FirstPruneMoistureBefore:F2}->{ctx.FirstPruneMoistureAfter:F2}), and recovery."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"PruneStage={ctx.FirstPruneStage}, H_prune={ctx.FirstPruneHealthBefore:F3}->{ctx.FirstPruneHealthAfter:F3}, M_prune={ctx.FirstPruneMoistureBefore:F3}->{ctx.FirstPruneMoistureAfter:F3}, H_final={ctx.Simulation.Health:F3}";
                        return o;
                    }
                },

                // 08. Accelerated 60x Stability — Proposed (Integrated M1 Euler vs. RK4 offline solver stability;
                // real-time Play-Mode Update() 1x vs. 60x stability is executed separately by RuntimeProfiler across all 3 species)
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "08_Accelerated_60x_Stability_Proposed",
                    ScenarioName = "Accelerated_60x_Stability_Proposed",
                    ScientificObjective = "Verify offline accelerated solver stability (60x StepSimulation with M1 RK4 vs. Explicit Euler against fine RK4 reference on canonical 2s grid; 91 matched timestamps). Real-time Update() 1x vs. 60x loop validation is evaluated separately by RuntimeProfiler.",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_matched",
                    Schedule = accel60xSchedule,
                    CompareAgainstAcceleratedStep = true,
                    AcceleratedComparisonDt = 0.25f,
                    HasBlockedRequiredSubtests = false,
                    BlockedSubtests = string.Empty,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (!ctx.AllValuesFiniteAndInBounds) o.FailureReasons.Add("Observed non-finite or out-of-bounds biological values.");
                        if (!ctx.NumericalError.available || ctx.NumericalError.matchedSampleCount != 91)
                            o.FailureReasons.Add($"Expected exactly 91 canonical 2s matched samples over 180s; got {ctx.NumericalError.matchedSampleCount}.");
                        if (ctx.NumericalError.maxAbsError >= 0.05f)
                            o.FailureReasons.Add($"MaxAbsError ({ctx.NumericalError.maxAbsError:F6}) exceeded strict stability bound 0.05.");
                        if (!ctx.EulerVsRk4Checked)
                            o.FailureReasons.Add("Integrated M1 Euler vs. RK4 comparison did not execute.");
                        else if (ctx.Rk4ComparisonAggregateSse > ctx.EulerComparisonAggregateSse + 1e-10)
                            o.FailureReasons.Add($"RK4 aggregate SSE ({ctx.Rk4ComparisonAggregateSse:E3}) exceeded Explicit Euler SSE ({ctx.EulerComparisonAggregateSse:E3}).");
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? $"PASS (Offline Accelerated Solver): 91 canonical points finite/bounded (RK4 MaxErr={ctx.NumericalError.maxAbsError:E3}, RK4 SSE={ctx.Rk4ComparisonAggregateSse:E3} vs Euler SSE={ctx.EulerComparisonAggregateSse:E3}). Real-time Play-Mode 1x vs 60x Update() stability is audited separately by RuntimeProfiler."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"Canonical91: RK4_MaxErr={ctx.NumericalError.maxAbsError:E3}, RK4_SSE={ctx.Rk4ComparisonAggregateSse:E3}, Euler_SSE={ctx.EulerComparisonAggregateSse:E3} [OfflineSolver=PASS; RealTimeUpdate60x=RuntimeProfiler]";
                        return o;
                    }
                },

                // 09. Optimal Care — Baseline (IDENTICAL schedule SCH_OPTIMAL_V1 & hash as Scenario 01)
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "09_Optimal_Care_Baseline",
                    ScenarioName = "Optimal_Care_Baseline",
                    ScientificObjective = "Controlled baseline comparison executing the exact SCH_OPTIMAL_V1 schedule as Scenario 01 to measure genuine Proposed vs. Baseline divergence.",
                    UseBaselineModel = true,
                    CarePolicyMode = "open_loop_matched",
                    Schedule = optimalMatchedSchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (!ctx.AllValuesFiniteAndInBounds) o.FailureReasons.Add("Baseline produced non-finite or out-of-bounds values.");
                        if (ctx.Simulation.Growth <= ctx.Schedule.InitialGrowth) o.FailureReasons.Add("Baseline did not advance growth under optimal schedule.");
                        if (ctx.Simulation.Health < 0.70f) o.FailureReasons.Add($"Baseline final health unexpectedly low ({ctx.Simulation.Health:F3}).");
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? "Verified controlled Baseline execution under identical SCH_OPTIMAL_V1 schedule."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"Baseline M={ctx.Simulation.Moisture:F3}, N={ctx.Simulation.Nutrients:F3}, H={ctx.Simulation.Health:F3}, G={ctx.Simulation.Growth:F3}, state={ctx.Simulation.CurrentState}";
                        return o;
                    }
                },

                // 10. Overwatering Stress — Baseline (IDENTICAL schedule SCH_OVERWATER_V1 & hash as Scenario 04)
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "10_Overwatering_Stress_Baseline",
                    ScenarioName = "Overwatering_Stress_Baseline",
                    ScientificObjective = "Controlled baseline comparison executing the exact SCH_OVERWATER_V1 flooding schedule as Scenario 04 to demonstrate Baseline's lack of root-rot toxicity.",
                    UseBaselineModel = true,
                    CarePolicyMode = "open_loop_matched",
                    Schedule = overwaterMatchedSchedule,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (!ctx.AllValuesFiniteAndInBounds) o.FailureReasons.Add("Baseline produced non-finite or out-of-bounds values.");
                        if (ctx.Simulation.Moisture < ctx.Config.moistureOverwaterThreshold) o.FailureReasons.Add($"Baseline moisture {ctx.Simulation.Moisture:F3} did not reach flooded regime.");
                        if (ctx.Simulation.Health <= 0.75f || ctx.Simulation.CurrentState == PlantState.Wilting || ctx.Simulation.CurrentState == PlantState.Dormant)
                        {
                            o.FailureReasons.Add($"Unexpected baseline overwater behavior: expected unregulated high health (>0.75) without Wilting/Dormant; got H={ctx.Simulation.Health:F3}, state={ctx.Simulation.CurrentState}.");
                        }
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated
                            ? "Confirmed Baseline unregulated contrast under identical flooding schedule (ignores root-rot toxicity; H remains high)."
                            : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"Baseline flooded M={ctx.Simulation.Moisture:F3}, N={ctx.Simulation.Nutrients:F3}, H={ctx.Simulation.Health:F3}, G={ctx.Simulation.Growth:F3}, state={ctx.Simulation.CurrentState}";
                        return o;
                    }
                }
            };
        }

        /// <summary>
        /// Builds the 3 equal-duration matched diagnostic controls (Phase 2B.1) kept strictly
        /// separate from the 10 mandatory scenario IDs.
        /// </summary>
        public static List<BenchmarkScenarioDefinition> BuildMatchedDiagnosticControls(
            PlantConfig config,
            string speciesId,
            float dtSeconds = 0.05f)
        {
            // CTRL_05: Identical to 05_Low_Light_Stress_Proposed (220s, Water at 80s & 160s, 0 Fert) EXCEPT L=0.72 vs L=0.04
            var ctrl05Actions = BenchmarkCareSchedule.BuildTickActions(dtSeconds,
                (80f, BenchmarkCareActionType.Water, 1.0f),
                (160f, BenchmarkCareActionType.Water, 1.0f));
            var ctrl05Sched = new BenchmarkCareSchedule(
                "CTRL_SCH_LOW_LIGHT_REF", speciesId, 220f, dtSeconds,
                config.initialMoisture, config.initialLight, config.initialNutrients, config.initialHealth, config.initialGrowth,
                0.72f, ctrl05Actions);

            // CTRL_06: Identical to 06_Nutrient_Depletion_Proposed (320s, L=0.72, Water every 46s) PLUS Fertilize at 60,140,220,280s
            var ctrl06Actions = BenchmarkCareSchedule.BuildTickActions(dtSeconds,
                (46f, BenchmarkCareActionType.Water, 1.0f),
                (60f, BenchmarkCareActionType.Fertilize, 1.0f),
                (92f, BenchmarkCareActionType.Water, 1.0f),
                (138f, BenchmarkCareActionType.Water, 1.0f),
                (140f, BenchmarkCareActionType.Fertilize, 1.0f),
                (184f, BenchmarkCareActionType.Water, 1.0f),
                (220f, BenchmarkCareActionType.Fertilize, 1.0f),
                (230f, BenchmarkCareActionType.Water, 1.0f),
                (276f, BenchmarkCareActionType.Water, 1.0f),
                (280f, BenchmarkCareActionType.Fertilize, 1.0f));
            var ctrl06Sched = new BenchmarkCareSchedule(
                "CTRL_SCH_NUTRIENT_SUFFICIENT", speciesId, 320f, dtSeconds,
                config.initialMoisture, config.initialLight, config.initialNutrients, config.initialHealth, config.initialGrowth,
                0.72f, ctrl06Actions);

            // CTRL_07: Identical to 07_Pruning_Recovery_Proposed (200s, L=0.65, flooding 48..64s, Fert 130s, Water 160s) OMITTING ONLY Prune(68s, 74s)
            var ctrl07Actions = BenchmarkCareSchedule.BuildTickActions(dtSeconds,
                (48f, BenchmarkCareActionType.Water, 1.2f),
                (52f, BenchmarkCareActionType.Water, 1.2f),
                (56f, BenchmarkCareActionType.Water, 1.2f),
                (60f, BenchmarkCareActionType.Water, 1.2f),
                (64f, BenchmarkCareActionType.Water, 1.2f),
                (130f, BenchmarkCareActionType.Fertilize, 1.0f),
                (160f, BenchmarkCareActionType.Water, 1.0f));
            var ctrl07Sched = new BenchmarkCareSchedule(
                "CTRL_SCH_UNPRUNED", speciesId, 200f, dtSeconds,
                config.initialMoisture, config.initialLight, config.initialNutrients, config.initialHealth, config.initialGrowth,
                0.65f, ctrl07Actions);

            return new List<BenchmarkScenarioDefinition>(3)
            {
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "CTRL_05_Low_Light_Matched_Control",
                    ScenarioName = "Low_Light_Matched_Control",
                    ScientificObjective = "Equal-duration (220s) matched control for Scenario 05: identical config, watering (80s, 160s), and 0 fertilizer; only L changes (0.72 vs 0.04).",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_matched_control",
                    Schedule = ctrl05Sched,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome
                        {
                            HypothesisValidated = ctx.AllValuesFiniteAndInBounds,
                            Note = "Matched 220s illumination control executed cleanly; includes secondary moisture stress intervals under high light.",
                            DiagnosticSummary = $"M_range=[{ctx.MinMoisture:F3},{ctx.MaxMoisture:F3}], N_min={ctx.MinNutrients:F3}, PreDrought_120s(G={ctx.GrowthAt120s:F4},H={ctx.HealthAt120s:F4}), Final_220s(G={ctx.Simulation.Growth:F4},H={ctx.Simulation.Health:F4}), MoistureStressIntervals=[{ctx.MoistureStressIntervalSummary}]"
                        };
                        return o;
                    }
                },
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "CTRL_06_Nutrient_Depletion_Matched_Control",
                    ScenarioName = "Nutrient_Depletion_Matched_Control",
                    ScientificObjective = "Equal-duration (320s) matched nutrient-sufficient control for Scenario 06: identical L=0.72 and 46s watering; adds scheduled fertilizer.",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_matched_control",
                    Schedule = ctrl06Sched,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome();
                        if (ctx.MinMoisture < ctx.Config.moistureCriticalLow || ctx.MaxMoisture > ctx.Config.moistureOverwaterThreshold)
                            o.FailureReasons.Add($"Control moisture left [0.18,0.86]: [{ctx.MinMoisture:F3},{ctx.MaxMoisture:F3}].");
                        if (ctx.Simulation.Health < 0.70f) o.FailureReasons.Add($"Control health dropped to {ctx.Simulation.Health:F3}.");
                        o.HypothesisValidated = o.FailureReasons.Count == 0;
                        o.Note = o.HypothesisValidated ? "Matched 320s nutrient-sufficient control remained healthy with controlled moisture." : string.Join(" ", o.FailureReasons);
                        o.DiagnosticSummary = $"M_range=[{ctx.MinMoisture:F3},{ctx.MaxMoisture:F3}], N_min={ctx.MinNutrients:F3}, H_final={ctx.Simulation.Health:F3}, G_final={ctx.Simulation.Growth:F3}";
                        return o;
                    }
                },
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "CTRL_07_Pruning_Recovery_Unpruned_Control",
                    ScenarioName = "Pruning_Recovery_Unpruned_Control",
                    ScientificObjective = "Equal-duration (200s) unpruned control for Scenario 07: identical overwatering burst (48..64s) and follow-up care; omits only Prune(68s, 74s).",
                    UseBaselineModel = false,
                    CarePolicyMode = "open_loop_matched_control",
                    Schedule = ctrl07Sched,
                    Verifier = ctx =>
                    {
                        var o = new ScenarioVerificationOutcome
                        {
                            HypothesisValidated = ctx.AllValuesFiniteAndInBounds,
                            Note = "Matched 200s unpruned control executed cleanly.",
                            DiagnosticSummary = $"H_min={ctx.MinHealth:F3}, H_final={ctx.Simulation.Health:F3}, G_final={ctx.Simulation.Growth:F3}, state={ctx.Simulation.CurrentState}"
                        };
                        return o;
                    }
                }
            };
        }

        /// <summary>
        /// Preserves the exact 6 Phase 1 / Phase 2A scenarios (dt=0.25s) as an explicitly
        /// selectable legacy regression suite.
        /// </summary>
        public static List<BenchmarkScenarioDefinition> BuildLegacyRegressionSuite(
            PlantConfig config,
            string speciesId)
        {
            const float legacyDt = 0.25f;

            BenchmarkCareSchedule MakeLegacySchedule(string id, float duration, float light) =>
                new BenchmarkCareSchedule(
                    id, speciesId, duration, legacyDt,
                    config.initialMoisture, config.initialLight, config.initialNutrients, config.initialHealth, config.initialGrowth,
                    light, null);

            return new List<BenchmarkScenarioDefinition>(6)
            {
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "LEGACY_01_Optimal_Care_Proposed",
                    ScenarioName = "Optimal_Care_Proposed",
                    ScientificObjective = "Legacy Phase 1/2A regression: Optimal care (closed-loop adaptive, dt=0.25s).",
                    UseBaselineModel = false,
                    CarePolicyMode = "closed_loop_adaptive",
                    Schedule = MakeLegacySchedule("LEGACY_OPT_PROPOSED", 260f, 0.72f),
                    LegacyAdaptivePolicy = (sim, stepIdx, t) =>
                    {
                        int s = 0, e = 0, eff = 0;
                        string ev = string.Empty;
                        if (sim.Moisture < 0.45f) { s++; e++; if (sim.ApplyWater()) eff++; ev = "Water(1.0)"; }
                        if (sim.Nutrients < 0.42f) { s++; e++; if (sim.ApplyFertilizer()) eff++; ev = string.IsNullOrEmpty(ev) ? "Fertilize(1.0)" : ev + "+Fertilize(1.0)"; }
                        return (s, e, eff, ev);
                    },
                    Verifier = ctx =>
                    {
                        bool ok = ctx.VisitedStates.Contains(PlantState.Vegetative)
                                  && ctx.VisitedStates.Contains(PlantState.Budding)
                                  && ctx.Simulation.CurrentState == PlantState.Blooming
                                  && ctx.Simulation.Health >= 0.70f;
                        return MakeLegacyOutcome(ok,
                            "Verified full lifecycle progression Seedling->Vegetative->Budding->Blooming.",
                            $"Expected Blooming with H>=0.70; got {ctx.Simulation.CurrentState} (H={ctx.Simulation.Health:F2}, G={ctx.Simulation.Growth:F2}).");
                    }
                },
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "LEGACY_02_Drought_Neglect_Proposed",
                    ScenarioName = "Drought_Neglect_Proposed",
                    ScientificObjective = "Legacy Phase 1/2A regression: Drought neglect (dt=0.25s).",
                    UseBaselineModel = false,
                    CarePolicyMode = "none",
                    Schedule = MakeLegacySchedule("LEGACY_DROUGHT_PROPOSED", 240f, 0.86f),
                    LegacyAdaptivePolicy = (sim, stepIdx, t) => (0, 0, 0, string.Empty),
                    Verifier = ctx =>
                    {
                        bool ok = (ctx.VisitedStates.Contains(PlantState.Wilting) || ctx.Simulation.CurrentState == PlantState.Dormant)
                                  && ctx.Simulation.Moisture < 0.15f
                                  && ctx.Simulation.Health <= 0.42f;
                        return MakeLegacyOutcome(ok,
                            "Verified drought evapotranspiration depletion and deterministic transition to Wilting/Dormant.",
                            $"Expected drought Wilting/Dormant; got {ctx.Simulation.CurrentState} (M={ctx.Simulation.Moisture:F2}, H={ctx.Simulation.Health:F2}).");
                    }
                },
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "LEGACY_03_Overwatering_Stress_Proposed",
                    ScenarioName = "Overwatering_Stress_Proposed",
                    ScientificObjective = "Legacy Phase 1/2A regression: Overwatering stress (dt=0.25s).",
                    UseBaselineModel = false,
                    CarePolicyMode = "fixed_interval_schedule",
                    Schedule = MakeLegacySchedule("LEGACY_OVERWATER_PROPOSED", 180f, 0.65f),
                    LegacyAdaptivePolicy = (sim, stepIdx, t) =>
                    {
                        if (stepIdx > 0 && stepIdx % Mathf.Max(1, Mathf.RoundToInt(8f / legacyDt)) == 0)
                        {
                            bool ok = sim.ApplyWater(1.2f);
                            return (1, 1, ok ? 1 : 0, "Water(1.2)");
                        }
                        return (0, 0, 0, string.Empty);
                    },
                    Verifier = ctx =>
                    {
                        bool ok = (ctx.VisitedStates.Contains(PlantState.Wilting) || ctx.Simulation.CurrentState == PlantState.Dormant)
                                  && ctx.Simulation.Moisture >= 0.86f
                                  && ctx.Simulation.Health <= 0.45f;
                        return MakeLegacyOutcome(ok,
                            "Verified overwatering saturation, nutrient leaching, and root-rot stress transition.",
                            $"Expected overwatering stress; got {ctx.Simulation.CurrentState} (M={ctx.Simulation.Moisture:F2}, H={ctx.Simulation.Health:F2}).");
                    }
                },
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "LEGACY_04_Low_Light_Stress_Proposed",
                    ScenarioName = "Low_Light_Stress_Proposed",
                    ScientificObjective = "Legacy Phase 1/2A regression: Low-light stress (dt=0.25s).",
                    UseBaselineModel = false,
                    CarePolicyMode = "closed_loop_adaptive",
                    Schedule = MakeLegacySchedule("LEGACY_LOWLIGHT_PROPOSED", 220f, 0.04f),
                    LegacyAdaptivePolicy = (sim, stepIdx, t) =>
                    {
                        if (sim.Moisture < 0.48f)
                        {
                            bool ok = sim.ApplyWater();
                            return (1, 1, ok ? 1 : 0, "Water(1.0)");
                        }
                        return (0, 0, 0, string.Empty);
                    },
                    Verifier = ctx =>
                    {
                        bool ok = (ctx.VisitedStates.Contains(PlantState.Wilting) || ctx.Simulation.CurrentState == PlantState.Dormant)
                                  && ctx.Simulation.Growth < 0.35f
                                  && ctx.Simulation.LightExposure < 0.12f;
                        return MakeLegacyOutcome(ok,
                            "Verified persistent low-light growth inhibition and stress decline without grow lamp.",
                            $"Expected stunted low-light stress; got {ctx.Simulation.CurrentState} (L={ctx.Simulation.LightExposure:F2}, G={ctx.Simulation.Growth:F2}).");
                    }
                },
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "LEGACY_05_Baseline_Comparison_Optimal",
                    ScenarioName = "Baseline_Comparison_Optimal",
                    ScientificObjective = "Legacy Phase 1/2A regression: Baseline optimal (closed-loop adaptive, dt=0.25s).",
                    UseBaselineModel = true,
                    CarePolicyMode = "closed_loop_adaptive",
                    Schedule = MakeLegacySchedule("LEGACY_OPT_BASELINE", 260f, 0.72f),
                    LegacyAdaptivePolicy = (sim, stepIdx, t) =>
                    {
                        int s = 0, e = 0, eff = 0;
                        string ev = string.Empty;
                        if (sim.Moisture < 0.45f) { s++; e++; if (sim.ApplyWater()) eff++; ev = "Water(1.0)"; }
                        if (sim.Nutrients < 0.42f) { s++; e++; if (sim.ApplyFertilizer()) eff++; ev = string.IsNullOrEmpty(ev) ? "Fertilize(1.0)" : ev + "+Fertilize(1.0)"; }
                        return (s, e, eff, ev);
                    },
                    Verifier = ctx =>
                    {
                        bool ok = ctx.Simulation.Growth > 0.50f;
                        return MakeLegacyOutcome(ok,
                            "Baseline fixed model completed optimal schedule for comparative evaluation.",
                            "Baseline model did not advance growth as expected.");
                    }
                },
                new BenchmarkScenarioDefinition
                {
                    ScenarioId = "LEGACY_06_Baseline_Comparison_Overwater",
                    ScenarioName = "Baseline_Comparison_Overwater",
                    ScientificObjective = "Legacy Phase 1/2A regression: Baseline overwater (dt=0.25s).",
                    UseBaselineModel = true,
                    CarePolicyMode = "fixed_interval_schedule",
                    Schedule = MakeLegacySchedule("LEGACY_OVERWATER_BASELINE", 180f, 0.65f),
                    LegacyAdaptivePolicy = (sim, stepIdx, t) =>
                    {
                        if (stepIdx > 0 && stepIdx % Mathf.Max(1, Mathf.RoundToInt(8f / legacyDt)) == 0)
                        {
                            bool ok = sim.ApplyWater(1.2f);
                            return (1, 1, ok ? 1 : 0, "Water(1.2)");
                        }
                        return (0, 0, 0, string.Empty);
                    },
                    Verifier = ctx =>
                    {
                        bool ok = ctx.Simulation.Health > 0.75f
                                  && ctx.Simulation.CurrentState != PlantState.Wilting
                                  && ctx.Simulation.CurrentState != PlantState.Dormant;
                        return MakeLegacyOutcome(ok,
                            "Confirmed baseline contrast: fixed model ignores root-rot toxicity (H remains high despite flooding).",
                            $"Unexpected baseline overwater behavior (H={ctx.Simulation.Health:F2}, state={ctx.Simulation.CurrentState}).");
                    }
                }
            };
        }

        private static BenchmarkCareSchedule BuildOptimalMatchedSchedule(PlantConfig cfg, string speciesId, float dt)
        {
            if (string.Equals(speciesId, "Succulent", StringComparison.OrdinalIgnoreCase))
            {
                // Desert Succulent: slower evaporation (0.0022/s, light-scaled at L=0.80 -> ~0.0033/s),
                // lower overwater threshold (0.75), slower growth rate (0.006/s); matched identically
                // between Proposed and Baseline.
                var succActions = BenchmarkCareSchedule.BuildTickActions(dt,
                    (60f, BenchmarkCareActionType.Water, 1.0f),
                    (120f, BenchmarkCareActionType.Water, 1.0f),
                    (120f, BenchmarkCareActionType.Fertilize, 1.0f),
                    (180f, BenchmarkCareActionType.Water, 1.0f),
                    (240f, BenchmarkCareActionType.Water, 1.0f),
                    (240f, BenchmarkCareActionType.Fertilize, 1.0f),
                    (300f, BenchmarkCareActionType.Water, 1.0f));
                return new BenchmarkCareSchedule(
                    "SCH_OPTIMAL_SUCCULENT_V1", speciesId, 340f, dt,
                    cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                    0.80f, succActions);
            }

            var actions = BenchmarkCareSchedule.BuildTickActions(dt,
                (40f, BenchmarkCareActionType.Water, 1.0f),
                (60f, BenchmarkCareActionType.Fertilize, 1.0f),
                (80f, BenchmarkCareActionType.Water, 1.0f),
                (120f, BenchmarkCareActionType.Water, 1.0f),
                (140f, BenchmarkCareActionType.Fertilize, 1.0f),
                (160f, BenchmarkCareActionType.Water, 1.0f),
                (200f, BenchmarkCareActionType.Water, 1.0f),
                (220f, BenchmarkCareActionType.Fertilize, 1.0f),
                (240f, BenchmarkCareActionType.Water, 1.0f));
            return new BenchmarkCareSchedule(
                "SCH_OPTIMAL_V1", speciesId, 260f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.72f, actions);
        }

        private static BenchmarkCareSchedule BuildOverwaterMatchedSchedule(PlantConfig cfg, string speciesId, float dt)
        {
            List<ScheduledCareAction> actions = new List<ScheduledCareAction>(24);
            for (int t = 8; t < 180; t += 8)
            {
                int completedTick = Mathf.RoundToInt(t / dt);
                actions.Add(new ScheduledCareAction
                {
                    tickIndex = completedTick,
                    scheduledTimeSeconds = (float)((double)completedTick * dt),
                    actionType = BenchmarkCareActionType.Water,
                    multiplier = 1.2f
                });
            }
            return new BenchmarkCareSchedule(
                "SCH_OVERWATER_V1", speciesId, 180f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.65f, actions);
        }

        private static BenchmarkCareSchedule BuildDroughtSchedule(PlantConfig cfg, string speciesId, float dt)
        {
            return new BenchmarkCareSchedule(
                "SCH_DROUGHT_V1", speciesId, 240f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.86f, null);
        }

        private static BenchmarkCareSchedule BuildDroughtRecoverySchedule(PlantConfig cfg, string speciesId, float dt)
        {
            if (string.Equals(speciesId, "Succulent", StringComparison.OrdinalIgnoreCase))
            {
                // Desert Succulent enters Wilting at 128.35s and Dormant at 136.50s under L=0.80;
                // rescue begins at 132s (mid-Wilting window) with 60s maintenance waterings.
                var succActions = BenchmarkCareSchedule.BuildTickActions(dt,
                    (132f, BenchmarkCareActionType.Water, 1.0f),
                    (136f, BenchmarkCareActionType.Water, 1.0f),
                    (150f, BenchmarkCareActionType.Fertilize, 1.0f),
                    (195f, BenchmarkCareActionType.Water, 1.0f),
                    (250f, BenchmarkCareActionType.Water, 1.0f));
                return new BenchmarkCareSchedule(
                    "SCH_DROUGHT_RECOVERY_SUCCULENT_V1", speciesId, 280f, dt,
                    cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                    0.80f, succActions);
            }

            if (string.Equals(speciesId, "Orchid", StringComparison.OrdinalIgnoreCase))
            {
                // Shade Orchid enters Wilting at ~112s and Dormant at ~121s under L=0.80;
                // rescue begins at 116s (mid-Wilting window) with 42s humid maintenance waterings.
                var orchidActions = BenchmarkCareSchedule.BuildTickActions(dt,
                    (116f, BenchmarkCareActionType.Water, 1.0f),
                    (120f, BenchmarkCareActionType.Water, 1.0f),
                    (136f, BenchmarkCareActionType.Fertilize, 1.0f),
                    (162f, BenchmarkCareActionType.Water, 1.0f),
                    (204f, BenchmarkCareActionType.Water, 1.0f),
                    (244f, BenchmarkCareActionType.Water, 1.0f));
                return new BenchmarkCareSchedule(
                    "SCH_DROUGHT_RECOVERY_ORCHID_V1", speciesId, 260f, dt,
                    cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                    0.80f, orchidActions);
            }

            var actions = BenchmarkCareSchedule.BuildTickActions(dt,
                (124f, BenchmarkCareActionType.Water, 1.0f),
                (128f, BenchmarkCareActionType.Water, 1.0f),
                (140f, BenchmarkCareActionType.Fertilize, 1.0f),
                (176f, BenchmarkCareActionType.Water, 1.0f),
                (220f, BenchmarkCareActionType.Water, 1.0f));
            return new BenchmarkCareSchedule(
                "SCH_DROUGHT_RECOVERY_V1", speciesId, 260f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.80f, actions);
        }

        private static BenchmarkCareSchedule BuildLowLightSchedule(PlantConfig cfg, string speciesId, float dt)
        {
            var actions = BenchmarkCareSchedule.BuildTickActions(dt,
                (80f, BenchmarkCareActionType.Water, 1.0f),
                (160f, BenchmarkCareActionType.Water, 1.0f));
            return new BenchmarkCareSchedule(
                "SCH_LOW_LIGHT_V1", speciesId, 220f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.04f, actions);
        }

        private static BenchmarkCareSchedule BuildNutrientDepletionSchedule(PlantConfig cfg, string speciesId, float dt)
        {
            if (string.Equals(speciesId, "Succulent", StringComparison.OrdinalIgnoreCase))
            {
                // Desert Succulent depletes nutrients slower (0.0014/s); watering every 60s at L=0.80
                // keeps moisture strictly inside non-stress window [0.06, 0.75] while nutrients deplete.
                var succActions = BenchmarkCareSchedule.BuildTickActions(dt,
                    (60f, BenchmarkCareActionType.Water, 1.0f),
                    (120f, BenchmarkCareActionType.Water, 1.0f),
                    (180f, BenchmarkCareActionType.Water, 1.0f),
                    (240f, BenchmarkCareActionType.Water, 1.0f),
                    (300f, BenchmarkCareActionType.Water, 1.0f),
                    (360f, BenchmarkCareActionType.Water, 1.0f),
                    (420f, BenchmarkCareActionType.Water, 1.0f));
                return new BenchmarkCareSchedule(
                    "SCH_NUTRIENT_DEPLETION_SUCCULENT_V1", speciesId, 480f, dt,
                    cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                    0.80f, succActions);
            }

            if (string.Equals(speciesId, "Orchid", StringComparison.OrdinalIgnoreCase))
            {
                // Shade Orchid requires 42s watering to stay strictly inside [0.30, 0.92] while nutrients deplete.
                var orchidActions = BenchmarkCareSchedule.BuildTickActions(dt,
                    (42f, BenchmarkCareActionType.Water, 1.0f),
                    (84f, BenchmarkCareActionType.Water, 1.0f),
                    (126f, BenchmarkCareActionType.Water, 1.0f),
                    (168f, BenchmarkCareActionType.Water, 1.0f),
                    (210f, BenchmarkCareActionType.Water, 1.0f),
                    (252f, BenchmarkCareActionType.Water, 1.0f),
                    (294f, BenchmarkCareActionType.Water, 1.0f));
                return new BenchmarkCareSchedule(
                    "SCH_NUTRIENT_DEPLETION_ORCHID_V1", speciesId, 320f, dt,
                    cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                    0.62f, orchidActions);
            }

            // Calibrated open-loop watering at 46s (40s peaked at M=0.880; 55s dipped to M=0.119; 46s stays in [0.379, 0.689])
            var actions = BenchmarkCareSchedule.BuildTickActions(dt,
                (46f, BenchmarkCareActionType.Water, 1.0f),
                (92f, BenchmarkCareActionType.Water, 1.0f),
                (138f, BenchmarkCareActionType.Water, 1.0f),
                (184f, BenchmarkCareActionType.Water, 1.0f),
                (230f, BenchmarkCareActionType.Water, 1.0f),
                (276f, BenchmarkCareActionType.Water, 1.0f));
            return new BenchmarkCareSchedule(
                "SCH_NUTRIENT_DEPLETION_V1", speciesId, 320f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.72f, actions);
        }

        private static BenchmarkCareSchedule BuildPruningRecoverySchedule(PlantConfig cfg, string speciesId, float dt)
        {
            if (string.Equals(speciesId, "Succulent", StringComparison.OrdinalIgnoreCase))
            {
                // Desert Succulent: 3 overwatering pulses push M > 0.75 (root rot), then 2 prunes relieve
                // excess moisture and restore health without re-flooding.
                var succActions = BenchmarkCareSchedule.BuildTickActions(dt,
                    (52f, BenchmarkCareActionType.Water, 1.2f),
                    (56f, BenchmarkCareActionType.Water, 1.2f),
                    (60f, BenchmarkCareActionType.Water, 1.2f),
                    (68f, BenchmarkCareActionType.Prune, 1.0f),
                    (76f, BenchmarkCareActionType.Prune, 1.0f),
                    (150f, BenchmarkCareActionType.Fertilize, 1.0f));
                return new BenchmarkCareSchedule(
                    "SCH_PRUNING_RECOVERY_SUCCULENT_V1", speciesId, 260f, dt,
                    cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                    0.80f, succActions);
            }

            var actions = BenchmarkCareSchedule.BuildTickActions(dt,
                (48f, BenchmarkCareActionType.Water, 1.2f),
                (52f, BenchmarkCareActionType.Water, 1.2f),
                (56f, BenchmarkCareActionType.Water, 1.2f),
                (60f, BenchmarkCareActionType.Water, 1.2f),
                (64f, BenchmarkCareActionType.Water, 1.2f),
                (68f, BenchmarkCareActionType.Prune, 1.0f),
                (74f, BenchmarkCareActionType.Prune, 1.0f),
                (130f, BenchmarkCareActionType.Fertilize, 1.0f),
                (160f, BenchmarkCareActionType.Water, 1.0f));
            return new BenchmarkCareSchedule(
                "SCH_PRUNING_RECOVERY_V1", speciesId, 200f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.65f, actions);
        }

        private static BenchmarkCareSchedule BuildAccel60xSchedule(PlantConfig cfg, string speciesId, float dt)
        {
            var actions = BenchmarkCareSchedule.BuildTickActions(dt,
                (40f, BenchmarkCareActionType.Water, 1.0f),
                (60f, BenchmarkCareActionType.Fertilize, 1.0f),
                (80f, BenchmarkCareActionType.Water, 1.0f),
                (120f, BenchmarkCareActionType.Water, 1.0f),
                (140f, BenchmarkCareActionType.Fertilize, 1.0f),
                (160f, BenchmarkCareActionType.Water, 1.0f));
            return new BenchmarkCareSchedule(
                "SCH_ACCEL_60X_V1", speciesId, 180f, dt,
                cfg.initialMoisture, cfg.initialLight, cfg.initialNutrients, cfg.initialHealth, cfg.initialGrowth,
                0.72f, actions);
        }

        private static bool HasOrderedStates(IReadOnlyList<PlantState> sequence, params PlantState[] expectedOrder)
        {
            int idx = 0;
            for (int i = 0; i < sequence.Count && idx < expectedOrder.Length; i++)
            {
                if (sequence[i] == expectedOrder[idx]) idx++;
            }
            return idx == expectedOrder.Length;
        }

        private static ScenarioVerificationOutcome MakeLegacyOutcome(bool passed, string passMsg, string failMsg)
        {
            var o = new ScenarioVerificationOutcome
            {
                HypothesisValidated = passed,
                Note = passed ? passMsg : failMsg
            };
            if (!passed) o.FailureReasons.Add(failMsg);
            return o;
        }
    }
}
