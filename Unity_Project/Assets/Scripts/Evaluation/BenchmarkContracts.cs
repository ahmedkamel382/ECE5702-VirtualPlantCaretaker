using System;
using System.Collections.Generic;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Selects between the 10-scenario controlled scientific suite (Phase 2B/2B.1)
    /// and the preserved 6-scenario legacy regression suite (Phase 1 / 2A).
    /// </summary>
    public enum BenchmarkSuiteMode
    {
        Scientific10 = 0,
        LegacyRegression6 = 1
    }

    /// <summary>
    /// Discrete direct simulation care actions scheduled deterministically by 1-based completed tick index.
    /// </summary>
    public enum BenchmarkCareActionType
    {
        Water = 0,
        Fertilize = 1,
        Prune = 2
    }

    /// <summary>
    /// Single precomputed external care intervention bound to an exact 1-based completed tick index
    /// so its physical timestamp (tickIndex * dt) is identical across compatible timesteps.
    /// </summary>
    [Serializable]
    public struct ScheduledCareAction
    {
        public int tickIndex;
        public float scheduledTimeSeconds;
        public BenchmarkCareActionType actionType;
        public float multiplier;
    }

    /// <summary>
    /// Forensic pre/post record for a single scheduled simulation care action.
    /// Differentiates clamping, soil saturation, already-healthy no-ops, and effective applications.
    /// </summary>
    [Serializable]
    public struct BenchmarkActionAuditRecord
    {
        public string scenarioId;
        public int completedTick;
        public float simTimeSeconds;
        public string actionType;
        public float requestedMultiplier;
        public bool actualReturnValue;
        public string classification;
        public string reason;
        public string preFsmState;
        public string postFsmState;
        public float preMoisture;
        public float postMoisture;
        public float preNutrients;
        public float postNutrients;
        public float preHealth;
        public float postHealth;
        public float deltaMoisture;
        public float deltaNutrients;
        public float deltaHealth;
    }

    /// <summary>
    /// Species configuration binding for multi-species benchmark matrix execution.
    /// </summary>
    [Serializable]
    public struct SpeciesConfigBinding
    {
        public string speciesId;
        public PlantConfig config;
    }

    /// <summary>
    /// Explicit provenance and deterministic parameter fingerprint for an executed PlantConfig.
    /// Distinguishes runtime-embedded configs, persistent default assets, and dedicated species assets.
    /// </summary>
    [Serializable]
    public struct ConfigProvenanceInfo
    {
        public string speciesId;
        public string configAssetName;
        public string configSourceType;
        public string configAssetRelativePath;
        public string parameterFingerprintSha256;
        public bool matchesPersistentDefaultAsset;
    }

    /// <summary>
    /// Records whether each planned species in the 3-species matrix was genuinely
    /// executed or remains BLOCKED awaiting real Member 1 ScriptableObject assets.
    /// </summary>
    [Serializable]
    public struct SpeciesEvaluationStatus
    {
        public string speciesId;
        public string status;
        public string configAssetName;
        public string configSourceType;
        public string configAssetRelativePath;
        public string configParameterFingerprintSha256;
        public bool matchesPersistentDefaultAsset;
        public string reason;
    }

    /// <summary>
    /// Automated enforcement proof that a Proposed vs. Baseline scenario pair received identical
    /// species/config parameters, initial conditions, requested action sequence, and schedule hash.
    /// </summary>
    [Serializable]
    public struct ScheduleEquivalenceRecord
    {
        public string pairName;
        public string proposedScenarioId;
        public string baselineScenarioId;
        public string proposedSpeciesId;
        public string baselineSpeciesId;
        public string proposedConfigFingerprint;
        public string baselineConfigFingerprint;
        public string proposedScheduleHash;
        public string baselineScheduleHash;
        public int proposedScheduledActions;
        public int baselineScheduledActions;
        public bool bothScenariosPresent;
        public bool speciesMatch;
        public bool configFingerprintsMatch;
        public bool initialConditionsMatch;
        public bool actionSequencesMatch;
        public bool hashesMatch;
        public bool comparisonValid;
        public string comparisonValidityStatus;
        public string mismatchReasons;
    }

    /// <summary>
    /// Structured evidence passed from a genuinely executed equal-duration diagnostic control
    /// (e.g., CTRL_05_Low_Light_Matched_Control) to its paired treatment scenario verifier.
    /// </summary>
    [Serializable]
    public struct MatchedControlReference
    {
        public bool provided;
        public string controlScenarioId;
        public string speciesId;
        public string configParameterFingerprintSha256;
        public float durationSimSeconds;
        public float stepSizeSimSeconds;
        public float controlExternalLight;
        public string nonLightScheduleSignature;
        public float controlFinalGrowth;
        public float controlFinalHealth;
        public float controlGrowthAt120s;
        public float controlHealthAt120s;
        public float controlMinMoisture;
        public string controlDroughtIntervalsSummary;
        public bool controlAllFiniteAndInBounds;
    }

    /// <summary>
    /// Numerical discrepancy metrics computed strictly on a common canonical 2-second grid
    /// comparing a coarse timestep trajectory against a finer numerical reference (dt=0.05s).
    /// Reports per-variable RMSE/SSE and aggregate RMSE/SSE over 5*K state components.
    /// </summary>
    [Serializable]
    public struct BenchmarkNumericalErrorMetrics
    {
        public bool available;
        public bool canonicalGridOnly;
        public string referenceLabel;
        public float referenceDtSeconds;
        public float comparisonDtSeconds;
        public int matchedSampleCount;
        public int aggregateDenominator;
        public float maxAbsError;
        public float rmse;
        public float sse;
        public float maxErrorMoisture;
        public float maxErrorLight;
        public float maxErrorNutrients;
        public float maxErrorHealth;
        public float maxErrorGrowth;
        public float rmseMoisture;
        public float rmseLight;
        public float rmseNutrients;
        public float rmseHealth;
        public float rmseGrowth;
        public float sseMoisture;
        public float sseLight;
        public float sseNutrients;
        public float sseHealth;
        public float sseGrowth;
    }

    /// <summary>
    /// Single trajectory sample exported to Results/timeseries_trajectories.csv.
    /// Explicitly tags canonical 2-second grid rows separately from non-grid event rows.
    /// </summary>
    [Serializable]
    public struct BenchmarkTrajectorySample
    {
        public string scenarioId;
        public string runId;
        public string suiteMode;
        public string modelType;
        public string speciesId;
        public string scheduleId;
        public string scheduleHash;
        public float dtSeconds;
        public float simTimeSeconds;
        public bool isCanonicalGrid;
        public string sampleKind;
        public float moisture;
        public float light;
        public float nutrients;
        public float health;
        public float growth;
        public string fsmState;
        public string careEvent;
        public string transitionEvent;
        public bool renderedFpsMeasured;
        public bool raycastInteractionMeasured;
    }

    /// <summary>
    /// Single row of a timestep numerical sensitivity sweep (e.g., 0.25s, 0.10s, 0.05s).
    /// </summary>
    [Serializable]
    public class TimestepSensitivityEntry
    {
        public string scenarioId;
        public string speciesId;
        public float durationSimSeconds;
        public float dtSeconds;
        public int totalSteps;
        public int expectedCanonicalSamples;
        public float finalMoisture;
        public float finalLight;
        public float finalNutrients;
        public float finalHealth;
        public float finalGrowth;
        public string finalState;
        public int transitionCount;
        public string transitionTimestamps;
        public string transitionTimeDeltasVsRef;
        public BenchmarkNumericalErrorMetrics errorVsFinest;
    }

    /// <summary>
    /// Aggregated numerical sensitivity comparison across compatible Euler timesteps.
    /// </summary>
    [Serializable]
    public class TimestepSensitivityReport
    {
        public string generatedUtc;
        public string unityVersion;
        public string speciesId;
        public float referenceDtSeconds;
        public string gridConvention = "canonical_2s_post_intervention";
        public string errorFormulaNote = "Local Euler truncation error O(dt^2), global O(dt) under smoothness; clamping/FSM discontinuities apply. dt=0.05s is a numerical reference, not analytical ground truth.";
        public List<TimestepSensitivityEntry> entries = new List<TimestepSensitivityEntry>();
        [NonSerialized] public List<BenchmarkTrajectorySample> rawTrajectories = new List<BenchmarkTrajectorySample>();
    }

    /// <summary>
    /// Side-by-side comparison between a treatment scenario and its equal-duration matched diagnostic control.
    /// </summary>
    [Serializable]
    public class MatchedControlComparisonRecord
    {
        public string comparisonName;
        public string treatmentScenarioId;
        public string controlScenarioId;
        public float durationSimSeconds;
        public float dtSeconds;
        public string manipulatedVariable;
        public float treatmentFinalMoisture;
        public float controlFinalMoisture;
        public float treatmentFinalNutrients;
        public float controlFinalNutrients;
        public float treatmentFinalHealth;
        public float controlFinalHealth;
        public float treatmentFinalGrowth;
        public float controlFinalGrowth;
        public string treatmentFinalState;
        public string controlFinalState;
        public float deltaGrowthTreatmentMinusControl;
        public float deltaHealthTreatmentMinusControl;
        public float growthRatioTreatmentOverControl;
        public string confoundingAssessment;
    }

    /// <summary>
    /// Container for the Phase 2B.1 matched diagnostic control experiments.
    /// </summary>
    [Serializable]
    public class MatchedControlsReport
    {
        public string generatedUtc;
        public string unityVersion;
        public string speciesId;
        public List<MatchedControlComparisonRecord> comparisons = new List<MatchedControlComparisonRecord>();
        public List<BenchmarkScenarioResult> controlResults = new List<BenchmarkScenarioResult>();
        public List<BenchmarkActionAuditRecord> actionAudits = new List<BenchmarkActionAuditRecord>();
        [NonSerialized] public List<BenchmarkTrajectorySample> trajectories = new List<BenchmarkTrajectorySample>();
    }

    /// <summary>
    /// Summary of real raycast/UI interaction tests collected by an optional
    /// Member 3 interaction benchmark adapter.
    /// </summary>
    [Serializable]
    public struct InteractionBenchmarkSummary
    {
        public bool measured;
        public int attempts;
        public int successfulApplications;
        public int correctRejections;
        public float accuracy;
        public float avgLatencyMs;
        public bool latencyAvailable;
    }

    /// <summary>
    /// Extension point for Member 3's deterministic SimulateInteraction(...) API.
    /// </summary>
    public interface IInteractionBenchmarkAdapter
    {
        string AdapterName { get; }
        InteractionBenchmarkSummary RunInteractionSuite(string scenarioName);
    }

    /// <summary>
    /// Optional execution parameters for BenchmarkRunner.RunAllScenarios.
    /// </summary>
    public sealed class BenchmarkRunOptions
    {
        public static BenchmarkRunOptions Default => new BenchmarkRunOptions();

        public BenchmarkSuiteMode SuiteMode { get; set; } = BenchmarkSuiteMode.Scientific10;
        public float ScientificStepSeconds { get; set; } = 0.05f;
        public float TrajectorySampleIntervalSeconds { get; set; } = 2.0f;
        public bool ExportResults { get; set; } = true;
        public bool ExportTrajectories { get; set; } = true;
        public bool? IncludeProceduralMeshOverride { get; set; }
        public string OutputDirectoryOverride { get; set; }
        public List<SpeciesConfigBinding> SpeciesConfigsOverride { get; set; }
        public Action<string, int> OnStepHook { get; set; }
        public Action<int, string> OnAfterExportFileCommitted { get; set; }
    }

    /// <summary>
    /// Quantitative metrics for one deterministic benchmark scenario.
    /// Explicitly separates execution success, hypothesis validation, and overall
    /// verificationStatus ("PASS", "FAIL", "PARTIAL", "BLOCKED").
    /// Owned by Member 5 (Evaluation, Baselines, Benchmarks &amp; HUD).
    /// </summary>
    [Serializable]
    public class BenchmarkScenarioResult
    {
        public string scenarioId;
        public string scenarioName;
        public string runId;
        public string suiteMode;
        public string modelType;
        public string speciesId;
        public string configAssetName;
        public string configSourceType;
        public string configParameterFingerprintSha256;
        public string scientificObjective;
        public string carePolicyMode;
        public string scheduleId;
        public string scheduleHash;
        public float durationSimSeconds;
        public float stepSizeSimSeconds;
        public int totalSteps;

        public float finalMoisture;
        public float finalLight;
        public float finalNutrients;
        public float finalHealth;
        public float finalGrowth;
        public string finalState;
        public int transitionCount;
        public string transitionSequence;

        // Separated execution vs. hypothesis validation vs. explicit status (PASS/FAIL/PARTIAL/BLOCKED)
        public bool executionSucceeded;
        public bool hypothesisValidated;
        public string verificationStatus;
        public bool stateVerificationPassed;
        public string verificationNote;
        public string failureReasons;
        public string diagnosticSummary;
        public string blockedSubtests;
        public bool pairedComparisonChecked;
        public bool pairedComparisonValid;
        public string pairedComparisonStatus;
        public bool matchedControlChecked;
        public bool matchedControlValid;
        public string matchedControlId;
        public string matchedControlSummary;
        public string moistureStressIntervalSummary;

        public int scheduledCareActions;
        public int executedSimCareActions;
        public int simCareEffectiveActions;
        public bool simCareEffectiveRateAvailable;
        public float simCareEffectiveRate;

        public bool raycastInteractionMeasured;
        public int raycastAttempts;
        public int raycastSuccessfulApplications;
        public int raycastCorrectRejections;
        public float raycastInteractionAccuracy;
        public bool raycastLatencyAvailable;
        public float avgRaycastLatencyMs;

        public float avgSimStepTimeMs;
        public int meshRebuildCount;
        public bool meshRebuildTimingAvailable;
        public float avgMeshRebuildTimeMs;
        public float avgTotalStepTimeMs;
        public float totalWallTimeMs;

        public bool renderedFpsMeasured;
        public float measuredRenderedFps;
        public float measuredRenderedFrameTimeMs;

        public BenchmarkNumericalErrorMetrics numericalError;

        public int finalMeshVertices;
        public int finalMeshTriangles;
        public int trajectorySampleCount;
        public int canonicalGridSampleCount;
    }

    [Serializable]
    public struct EulerVsRk4ComparisonRow
    {
        public string speciesId;
        public float maxSubStepSeconds;
        public string solverName;
        public string accelerationMode;
        public int canonicalSamples;
        public int scalarComparisons;
        public double moistureSse;
        public double lightSse;
        public double nutrientsSse;
        public double healthSse;
        public double growthSse;
        public double aggregateSse;
        public double moistureRmse;
        public double lightRmse;
        public double nutrientsRmse;
        public double healthRmse;
        public double growthRmse;
        public double aggregateRmse;
        public double maxAbsError;
        public string maxAbsErrorVariable;
        public float maxAbsErrorTimeSeconds;
        public float finalHealth;
        public float finalGrowth;
        public string fsmSequence;
        public string referenceFsmSequence;
        public bool fsmExactMatch;
        public float cpuWallTimeMs;
        public float referenceCpuWallTimeMs;
    }

    [Serializable]
    public sealed class EulerVsRk4StudyReport
    {
        public string generatedUtc;
        public string unityVersion;
        public float durationSeconds;
        public float canonicalStepSeconds;
        public float referenceSubStepSeconds;
        public string referenceMethod;
        public string methodology;
        public List<EulerVsRk4ComparisonRow> rows = new List<EulerVsRk4ComparisonRow>();
    }

    /// <summary>
    /// Structured summary report for a full automated benchmark execution.
    /// Preserves public fields consumed by GardenHUD and GardenSceneBuilder.
    /// </summary>
    [Serializable]
    public class BenchmarkSummaryReport
    {
        public string schemaVersion = "2.3-phase2b2";
        public string runId;
        public string suiteMode;
        public string generatedUtc;
        public string unityVersion;
        public string executionContext;
        public bool isolatedExecution = true;
        public string performanceMeasurementScope = "cpu_simulation_and_mesh_only";
        public int totalScenarios;
        public int executedScenarios;
        public int passedScenarios;
        public int partialScenarios;
        public int failedScenarios;
        public bool allControlledComparisonsValid = true;
        public string controlledComparisonStatus = "NOT_APPLICABLE";

        public bool renderedFpsMeasured;
        public float measuredRenderedFps;
        public float measuredRenderedFrameTimeMs;
        public bool raycastInteractionMeasured;
        public float totalBenchmarkWallTimeMs;
        public int totalTrajectorySamples;

        public string csvRelativePath = "Results/metrics.csv";
        public string jsonRelativePath = "Results/benchmark_summary.json";
        public string trajectoriesRelativePath = "Results/timeseries_trajectories.csv";

        [NonSerialized] public string csvOutputPath;
        [NonSerialized] public string jsonOutputPath;
        [NonSerialized] public string trajectoriesOutputPath;

        public List<ConfigProvenanceInfo> configProvenance = new List<ConfigProvenanceInfo>();
        public List<SpeciesEvaluationStatus> speciesMatrix = new List<SpeciesEvaluationStatus>();
        public List<ScheduleEquivalenceRecord> scheduleEquivalenceChecks = new List<ScheduleEquivalenceRecord>();
        public List<BenchmarkScenarioResult> diagnosticControls = new List<BenchmarkScenarioResult>();
        public List<BenchmarkScenarioResult> scenarios = new List<BenchmarkScenarioResult>();
        [NonSerialized] public List<BenchmarkTrajectorySample> trajectories = new List<BenchmarkTrajectorySample>();
        [NonSerialized] public List<BenchmarkActionAuditRecord> actionAudits = new List<BenchmarkActionAuditRecord>();
    }
}
