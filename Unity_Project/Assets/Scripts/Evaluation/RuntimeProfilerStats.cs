using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Optional post-merge adapter for Member 2's LOD telemetry and override controls
    /// (SetLodOverride(-1) Auto vs SetLodOverride(0) Forced LOD0, CurrentLodLevel, LastMeshRebuildMs).
    /// Keeps the active branch compile-safe without copying Member 2's code.
    /// </summary>
    public interface ILodControlAdapter
    {
        string AdapterName { get; }
        bool SupportsLodControl { get; }
        void SetLodOverride(Component proceduralMeshComponent, int lodOverride);
        int GetCurrentLodLevel(Component proceduralMeshComponent);
        bool TryGetLastMeshRebuildMs(Component proceduralMeshComponent, out float rebuildMs);
    }

    [Serializable]
    public struct RuntimeFrameSample
    {
        public int frameIndex;
        public double elapsedSeconds;
        public float unscaledDeltaMs;
        public bool cpuTimeValid;
        public float cpuFrameTimeMs;
        public bool gpuTimeValid;
        public float gpuFrameTimeMs;
        public bool meshRebuildValid;
        public float meshRebuildMs;
        public bool appFocused;
        public bool editorFocused;
        public bool runInBackground;
        public bool isLongFrameOver33ms;
        public bool sampleValid;
        public string rejectionReason;
    }

    [Serializable]
    public struct FrameTimingSummaryStats
    {
        public int validSampleCount;
        public int invalidSampleCount;
        public int totalSampleCount;
        public float validSampleCoverageRatio;
        public double totalValidDurationSeconds;
        public float meanFps;
        public float onePercentLowFps;
        public float meanFrameTimeMs;
        public float medianFrameTimeMs;
        public float p95FrameTimeMs;
        public float p99FrameTimeMs;
        public float minFrameTimeMs;
        public float maxFrameTimeMs;
        public int onePercentLowSampleCount;
        public int longFrameOver33msCount;

        public int unfocusedFrameCount;
        public int editorUnfocusedFrameCount;
        public int interruptionCount;
        public string interruptionTimestamps;

        public bool cpuTimingAvailable;
        public int cpuValidSampleCount;
        public float meanCpuFrameTimeMs;
        public bool gpuTimingAvailable;
        public int gpuValidSampleCount;
        public int gpuMissingSampleCount;
        public float meanGpuFrameTimeMs;
        public bool meshRebuildTimingAvailable;
        public float meanMeshRebuildTimeMs;
    }

    [Serializable]
    public struct RuntimeEnvironmentMetadata
    {
        public string cpuName;
        public int cpuLogicalCores;
        public int systemMemoryMb;
        public string gpuName;
        public int gpuMemoryMb;
        public string graphicsApi;
        public string renderPipeline;
        public string unityVersion;
        public int gameViewWidth;
        public int gameViewHeight;
        public int renderWidth;
        public int renderHeight;
        public string qualityLevel;
        public int vSyncCount;
        public int targetFrameRate;
        public double displayRefreshRateHz;
        public string executionMode;
        public bool applicationFocused;
        public bool editorWindowFocused;
        public bool runInBackground;
        public bool frameTimingManagerEnabled;
        public string batteryStatus;

        public static bool IsEditorWindowFocused()
        {
#if UNITY_EDITOR
            return UnityEditorInternal.InternalEditorUtility.isApplicationActive;
#else
            return Application.isFocused;
#endif
        }

        public static RuntimeEnvironmentMetadata CaptureCurrent()
        {
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            double refreshHz = Screen.currentResolution.refreshRateRatio.value;
            string execMode = Application.isEditor ? "Editor_PlayMode" : "Standalone_Player";
            return new RuntimeEnvironmentMetadata
            {
                cpuName = SystemInfo.processorType ?? "Unknown",
                cpuLogicalCores = SystemInfo.processorCount,
                systemMemoryMb = SystemInfo.systemMemorySize,
                gpuName = SystemInfo.graphicsDeviceName ?? "Unknown",
                gpuMemoryMb = SystemInfo.graphicsMemorySize,
                graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                renderPipeline = rp != null ? rp.name : "BuiltIn",
                unityVersion = Application.unityVersion,
                gameViewWidth = Screen.width,
                gameViewHeight = Screen.height,
                renderWidth = Camera.main != null ? Camera.main.pixelWidth : Screen.width,
                renderHeight = Camera.main != null ? Camera.main.pixelHeight : Screen.height,
                qualityLevel = QualitySettings.names != null && QualitySettings.GetQualityLevel() < QualitySettings.names.Length
                    ? QualitySettings.names[QualitySettings.GetQualityLevel()]
                    : QualitySettings.GetQualityLevel().ToString(CultureInfo.InvariantCulture),
                vSyncCount = QualitySettings.vSyncCount,
                targetFrameRate = Application.targetFrameRate,
                displayRefreshRateHz = double.IsNaN(refreshHz) || double.IsInfinity(refreshHz) ? 0.0 : refreshHz,
                executionMode = execMode,
                applicationFocused = Application.isFocused,
                editorWindowFocused = IsEditorWindowFocused(),
                runInBackground = Application.runInBackground,
                frameTimingManagerEnabled = FrameTimingManager.IsFeatureEnabled(),
                batteryStatus = SystemInfo.batteryStatus.ToString()
            };
        }
    }

    [Serializable]
    public class RuntimeScalingRunRecord
    {
        public string runId;
        public string conditionId;
        public string integrationStage;
        public string speciesConfigId;
        public int plantCount;
        public int cameraVisiblePlantCount;
        public string lodMode;
        public string actualLodDistribution;
        public int repetition;
        public float warmupDurationSeconds;
        public float plannedMeasureDurationSeconds;
        public float measurementDurationSeconds;
        public float validDurationCoverageRatio;
        public float simulationTimeScale;
        public bool simulationPaused;
        public FrameTimingSummaryStats stats;
        public int totalVertices;
        public int totalTriangles;
        public int plantVertices;
        public int plantTriangles;
        public int potVertices;
        public int potTriangles;
        public int soilVertices;
        public int soilTriangles;
        public int pottedCount;
        public string potPresentationMode;
        public string resolution;
        public string cameraPose;
        public string workloadDescription;
        public string measurementStatus;
        public string rejectionReason;
        public string limitations;
        public List<PotPlacementRecord> potPlacements = new List<PotPlacementRecord>();
        [NonSerialized] public List<RuntimeFrameSample> rawSamples = new List<RuntimeFrameSample>();
    }

    [Serializable]
    public class RuntimeScalingReport
    {
        public string schemaVersion = "1.2-phase10.2";
        public string generatedUtc;
        public string integrationStage = "PRE-INTEGRATION";
        public string statisticalDefinitions =
            "MeanFPS = validFrames / sum(dt_s); MeanFrameMs = 1000 * sum(dt_s) / validFrames; " +
            "P50/P95/P99 = linear-interpolated inclusive percentile on sorted valid frame times; " +
            "OnePercentLowFPS = 1000 / mean(slowest ceil(0.01 * N) valid frame times in ms).";
        public string acceptanceRule =
            "PASS requires: not cancelled, validDuration >= 90% plannedDuration, validSampleCoverage >= 95%, " +
            "validSampleCount >= max(30, floor(10 * plannedDuration)), and unfocusedFrameCount == 0. " +
            "Genuine slow focused frames (>33.33ms) are retained and counted, never silently dropped.";
        public string blockedMatrixItems =
            "LOD_Auto_vs_Forced_LOD0 (BLOCKED: awaiting Member 2 SetLodOverride/CurrentLodLevel merge from origin/feat/m2-geometry).";
        public RuntimeEnvironmentMetadata environment;
        public List<RuntimeScalingRunRecord> runs = new List<RuntimeScalingRunRecord>();
    }

    [Serializable]
    public struct RealTimeTrajectoryPoint
    {
        public float simTimeSeconds;
        public float wallTimeSeconds;
        public float moisture;
        public float light;
        public float nutrients;
        public float health;
        public float growth;
        public string fsmState;
        public string sampleKind; // "initial", "tick", "pre_care", "post_care", "canonical_1s"
    }

    [Serializable]
    public struct RealTimeCareAction
    {
        public float scheduledSimTimeSeconds;
        public string tool;
        public float multiplier;
    }

    [Serializable]
    public struct RealTimeCareExecutionRecord
    {
        public string mode;
        public int actionIndex;
        public string tool;
        public float scheduledSimTimeSeconds;
        public float actualSimTimeSeconds;
        public float overshootSeconds;
        public bool applied;
        public float preMoisture;
        public float preLight;
        public float preNutrients;
        public float preHealth;
        public float preGrowth;
        public string preFsmState;
        public float postMoisture;
        public float postLight;
        public float postNutrients;
        public float postHealth;
        public float postGrowth;
        public string postFsmState;
    }

    [Serializable]
    public class RealTime60xComparisonReport
    {
        public string schemaVersion = "1.2-phase10.2";
        public string testLabel;
        public string generatedUtc;
        public string speciesId;
        public string configAssetName;
        public string configParameterFingerprintSha256;
        public string samplingMethod =
            "Real PlantSimulation.Update() loop with SetTimeScale(1x) vs SetTimeScale(60x) subscribed to OnSimulationTicked; " +
            "3-frame paused warmup precedes wall-clock boundary; explicit pre_care and post_care snapshots are recorded at the exact " +
            "simulation timestamp of every care event. Event-aware piecewise resampling constructs the canonical 1.0s grid without " +
            "ever linearly interpolating across a discrete care impulse (right-continuous/cadlag convention at exact event timestamps; " +
            "left-continuous step function for FSM state).";
        public string acceptanceRationale =
            "PASS requires: all 5 state variables finite and within project bounds (M,L,N,H in [0,1], G in [0,maxGrowth]); " +
            "event snapshot integrity valid; every scheduled care action attempted and applied exactly once in both runs; " +
            "genuine pacing rates achievedSpeedup1x in [0.85, 1.15] and achievedSpeedup60x in [45.0, 75.0]; " +
            "identical FSM transition sequence; full canonical timestamp coverage; and strict maxAbsError < 0.05.";
        public float targetSimulatedDurationSeconds;
        public float startupOverhead1xSeconds;
        public float startupOverhead60xSeconds;
        public float actualSimDuration1xSeconds;
        public float actualWallDuration1xSeconds;
        public float achievedSpeedup1x;
        public bool achievedRate1xValid;
        public int tickCount1x;
        public float actualSimDuration60xSeconds;
        public float actualWallDuration60xSeconds;
        public float achievedSpeedup60x;
        public bool achievedRate60xValid;
        public int tickCount60x;
        public int scheduledCareActionCount;
        public int attemptedCareCount1x;
        public int appliedCareCount1x;
        public int attemptedCareCount60x;
        public int appliedCareCount60x;
        public bool careExecutionCountValid;
        public bool eventSnapshotIntegrityValid;
        public string eventSnapshotIntegrityNotes;
        public bool allValuesFiniteAndInBounds;
        public bool invalidStateTransitionDetected;
        public int transitionCount1x;
        public int transitionCount60x;
        public string transitionSequence1x;
        public string transitionSequence60x;
        public string transitionTimeDeltas;
        public float maxCareTimingOvershoot1xSeconds;
        public float maxCareTimingOvershoot60xSeconds;
        public BenchmarkNumericalErrorMetrics error60xVs1x;
        public string verificationStatus;
        public string failureReasons;
        public string blockedSubtests = "RK4_vs_Euler (BLOCKED: awaiting Member 1 RK4 solver).";
        public string limitations;
        public List<RealTimeCareExecutionRecord> careLog1x = new List<RealTimeCareExecutionRecord>();
        public List<RealTimeCareExecutionRecord> careLog60x = new List<RealTimeCareExecutionRecord>();
        [NonSerialized] public List<RealTimeTrajectoryPoint> points1x = new List<RealTimeTrajectoryPoint>();
        [NonSerialized] public List<RealTimeTrajectoryPoint> points60x = new List<RealTimeTrajectoryPoint>();
        [NonSerialized] public List<RealTimeTrajectoryPoint> canonicalGrid1x = new List<RealTimeTrajectoryPoint>();
        [NonSerialized] public List<RealTimeTrajectoryPoint> canonicalGrid60x = new List<RealTimeTrajectoryPoint>();
    }

    /// <summary>
    /// Pure, allocation-conscious statistical calculator and CSV/JSON exporter for RuntimeProfiler.
    /// Zero mutable static state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// Owned by Member 5 (Evaluation, Profiling, Split-Viewport &amp; UI).
    /// </summary>
    public static class RuntimeProfilerStats
    {
        private const string UnavailableToken = "N/A";
        public const float LongFrameThresholdMs = 33.333f;

        /// <summary>
        /// Computes exact summary statistics from an array/list of frame samples.
        /// Uses a caller-supplied scratch buffer when provided to avoid steady-state GC allocations.
        /// Genuine slow focused frames (>33.333ms) are retained and counted, never silently discarded.
        /// </summary>
        public static FrameTimingSummaryStats Compute(
            IReadOnlyList<RuntimeFrameSample> samples,
            List<float> reusableSortBuffer = null)
        {
            FrameTimingSummaryStats s = new FrameTimingSummaryStats
            {
                interruptionTimestamps = "none"
            };
            if (samples == null || samples.Count == 0)
            {
                return s;
            }

            List<float> sortedMs = reusableSortBuffer ?? new List<float>(samples.Count);
            sortedMs.Clear();

            double sumValidMs = 0.0;
            double sumCpuMs = 0.0;
            int cpuCount = 0;
            double sumGpuMs = 0.0;
            int gpuCount = 0;
            double sumRebuildMs = 0.0;
            int rebuildCount = 0;
            int invalidCount = 0;
            int longFrameCount = 0;
            int unfocusedCount = 0;
            int editorUnfocusedCount = 0;
            bool inInterruption = false;
            List<string> interruptionStarts = new List<string>();

            for (int i = 0; i < samples.Count; i++)
            {
                RuntimeFrameSample sample = samples[i];
                bool isUnfocused = !sample.appFocused || !sample.editorFocused;
                if (!sample.appFocused || !sample.editorFocused)
                {
                    if (!sample.sampleValid || isUnfocused)
                    {
                        if (!sample.appFocused) unfocusedCount++;
                        if (!sample.editorFocused) editorUnfocusedCount++;
                    }
                }

                bool invalid = !sample.sampleValid
                               || float.IsNaN(sample.unscaledDeltaMs)
                               || float.IsInfinity(sample.unscaledDeltaMs)
                               || sample.unscaledDeltaMs <= 0f;

                if (invalid)
                {
                    invalidCount++;
                    if (!inInterruption)
                    {
                        inInterruption = true;
                        if (interruptionStarts.Count < 16)
                        {
                            interruptionStarts.Add(sample.elapsedSeconds.ToString("F2", CultureInfo.InvariantCulture) + "s");
                        }
                    }
                    continue;
                }

                inInterruption = false;
                sortedMs.Add(sample.unscaledDeltaMs);
                sumValidMs += sample.unscaledDeltaMs;
                if (sample.unscaledDeltaMs > LongFrameThresholdMs)
                {
                    longFrameCount++;
                }

                if (sample.cpuTimeValid && !float.IsNaN(sample.cpuFrameTimeMs) && !float.IsInfinity(sample.cpuFrameTimeMs) && sample.cpuFrameTimeMs > 0f)
                {
                    sumCpuMs += sample.cpuFrameTimeMs;
                    cpuCount++;
                }

                if (sample.gpuTimeValid && !float.IsNaN(sample.gpuFrameTimeMs) && !float.IsInfinity(sample.gpuFrameTimeMs) && sample.gpuFrameTimeMs > 0f)
                {
                    sumGpuMs += sample.gpuFrameTimeMs;
                    gpuCount++;
                }

                if (sample.meshRebuildValid && !float.IsNaN(sample.meshRebuildMs) && !float.IsInfinity(sample.meshRebuildMs) && sample.meshRebuildMs >= 0f)
                {
                    sumRebuildMs += sample.meshRebuildMs;
                    rebuildCount++;
                }
            }

            int n = sortedMs.Count;
            s.validSampleCount = n;
            s.invalidSampleCount = invalidCount;
            s.totalSampleCount = samples.Count;
            s.validSampleCoverageRatio = samples.Count > 0 ? (float)n / samples.Count : 0f;
            s.longFrameOver33msCount = longFrameCount;
            s.unfocusedFrameCount = unfocusedCount;
            s.editorUnfocusedFrameCount = editorUnfocusedCount;
            s.interruptionCount = interruptionStarts.Count;
            s.interruptionTimestamps = interruptionStarts.Count > 0 ? string.Join(";", interruptionStarts) : "none";

            if (n == 0)
            {
                return s;
            }

            sortedMs.Sort();

            double totalValidSec = sumValidMs / 1000.0;
            double meanMs = sumValidMs / n;
            s.totalValidDurationSeconds = totalValidSec;
            s.meanFrameTimeMs = (float)meanMs;
            s.meanFps = totalValidSec > 0.0 ? (float)(n / totalValidSec) : 0f;
            s.minFrameTimeMs = sortedMs[0];
            s.maxFrameTimeMs = sortedMs[n - 1];
            s.medianFrameTimeMs = ComputeLinearPercentileSorted(sortedMs, 0.50);
            s.p95FrameTimeMs = ComputeLinearPercentileSorted(sortedMs, 0.95);
            s.p99FrameTimeMs = ComputeLinearPercentileSorted(sortedMs, 0.99);

            int slowestCount = Math.Max(1, (int)Math.Ceiling(0.01 * n));
            double sumSlowestMs = 0.0;
            for (int i = n - slowestCount; i < n; i++)
            {
                sumSlowestMs += sortedMs[i];
            }
            double meanSlowestMs = sumSlowestMs / slowestCount;
            s.onePercentLowSampleCount = slowestCount;
            s.onePercentLowFps = meanSlowestMs > 0.0 ? (float)(1000.0 / meanSlowestMs) : 0f;

            s.cpuTimingAvailable = cpuCount > 0;
            s.cpuValidSampleCount = cpuCount;
            s.meanCpuFrameTimeMs = cpuCount > 0 ? (float)(sumCpuMs / cpuCount) : 0f;

            s.gpuTimingAvailable = gpuCount > 0;
            s.gpuValidSampleCount = gpuCount;
            s.gpuMissingSampleCount = Math.Max(0, n - gpuCount);
            s.meanGpuFrameTimeMs = gpuCount > 0 ? (float)(sumGpuMs / gpuCount) : 0f;

            s.meshRebuildTimingAvailable = rebuildCount > 0;
            s.meanMeshRebuildTimeMs = rebuildCount > 0 ? (float)(sumRebuildMs / rebuildCount) : 0f;

            return s;
        }

        public static FrameTimingSummaryStats ComputeFromFrameTimesMs(IReadOnlyList<float> frameTimesMs)
        {
            List<RuntimeFrameSample> list = new List<RuntimeFrameSample>(frameTimesMs.Count);
            double elapsed = 0.0;
            for (int i = 0; i < frameTimesMs.Count; i++)
            {
                float ms = frameTimesMs[i];
                bool valid = !float.IsNaN(ms) && !float.IsInfinity(ms) && ms > 0f;
                if (valid) elapsed += ms / 1000.0;
                list.Add(new RuntimeFrameSample
                {
                    frameIndex = i,
                    elapsedSeconds = elapsed,
                    unscaledDeltaMs = ms,
                    appFocused = true,
                    editorFocused = true,
                    runInBackground = false,
                    isLongFrameOver33ms = valid && ms > LongFrameThresholdMs,
                    sampleValid = valid,
                    rejectionReason = valid ? string.Empty : "non_positive_or_non_finite"
                });
            }
            return Compute(list);
        }

        public static float ComputeLinearPercentileSorted(IReadOnlyList<float> sortedAscending, double p01)
        {
            int n = sortedAscending.Count;
            if (n == 0) return 0f;
            if (n == 1) return sortedAscending[0];

            double clamped = Math.Max(0.0, Math.Min(1.0, p01));
            double idx = clamped * (n - 1);
            int lo = (int)Math.Floor(idx);
            int hi = (int)Math.Ceiling(idx);
            if (lo == hi) return sortedAscending[lo];
            double frac = idx - lo;
            return (float)(sortedAscending[lo] + frac * (sortedAscending[hi] - sortedAscending[lo]));
        }

        public static void ExportScalingReport(RuntimeScalingReport report, string outputDirectory)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Output directory required.", nameof(outputDirectory));

            Directory.CreateDirectory(outputDirectory);
            UTF8Encoding utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

            StringBuilder csv = new StringBuilder(8192);
            csv.Append(
                "run_id,condition_id,integration_stage,species_config_id,plant_count,visible_plant_count,potted_count,pot_mode,lod_mode,actual_lod,repetition," +
                "warmup_s,planned_measure_s,measure_duration_s,valid_duration_s,valid_duration_coverage,valid_samples,invalid_samples,valid_sample_coverage," +
                "unfocused_frames,editor_unfocused_frames,interruption_count,interruption_timestamps,long_frames_over_33ms," +
                "mean_fps,one_percent_low_fps,mean_frame_ms,median_frame_ms,p95_frame_ms,p99_frame_ms,min_frame_ms,max_frame_ms," +
                "mesh_rebuild_available,mean_mesh_rebuild_ms,cpu_timing_available,mean_cpu_ms,gpu_timing_available,gpu_valid_samples,gpu_missing_samples,mean_gpu_ms," +
                "plant_vertices,plant_triangles,pot_vertices,pot_triangles,soil_vertices,soil_triangles,total_vertices,total_triangles,resolution,execution_mode,measurement_status,rejection_reason,limitations\n");

            for (int i = 0; i < report.runs.Count; i++)
            {
                RuntimeScalingRunRecord r = report.runs[i];
                FrameTimingSummaryStats st = r.stats;
                AppendCsv(csv, r.runId); csv.Append(',');
                AppendCsv(csv, r.conditionId); csv.Append(',');
                AppendCsv(csv, r.integrationStage); csv.Append(',');
                AppendCsv(csv, r.speciesConfigId ?? "DefaultPlantConfig"); csv.Append(',');
                csv.Append(r.plantCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.cameraVisiblePlantCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.pottedCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                AppendCsv(csv, r.potPresentationMode ?? "none"); csv.Append(',');
                AppendCsv(csv, r.lodMode); csv.Append(',');
                AppendCsv(csv, r.actualLodDistribution); csv.Append(',');
                csv.Append(r.repetition.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(F(r.warmupDurationSeconds, "F2")); csv.Append(',');
                csv.Append(F(r.plannedMeasureDurationSeconds, "F2")); csv.Append(',');
                csv.Append(F(r.measurementDurationSeconds, "F3")); csv.Append(',');
                csv.Append(st.totalValidDurationSeconds.ToString("F3", CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(F(r.validDurationCoverageRatio, "F4")); csv.Append(',');
                csv.Append(st.validSampleCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(st.invalidSampleCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(F(st.validSampleCoverageRatio, "F4")); csv.Append(',');
                csv.Append(st.unfocusedFrameCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(st.editorUnfocusedFrameCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(st.interruptionCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                AppendCsv(csv, st.interruptionTimestamps ?? "none"); csv.Append(',');
                csv.Append(st.longFrameOver33msCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.meanFps, "F3") : UnavailableToken); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.onePercentLowFps, "F3") : UnavailableToken); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.meanFrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.medianFrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.p95FrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.p99FrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.minFrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.validSampleCount > 0 ? F(st.maxFrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.meshRebuildTimingAvailable ? "true" : "false"); csv.Append(',');
                csv.Append(st.meshRebuildTimingAvailable ? F(st.meanMeshRebuildTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.cpuTimingAvailable ? "true" : "false"); csv.Append(',');
                csv.Append(st.cpuTimingAvailable ? F(st.meanCpuFrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(st.gpuTimingAvailable ? "true" : "false"); csv.Append(',');
                csv.Append(st.gpuValidSampleCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(st.gpuMissingSampleCount.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(st.gpuTimingAvailable ? F(st.meanGpuFrameTimeMs, "F4") : UnavailableToken); csv.Append(',');
                csv.Append(r.plantVertices.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.plantTriangles.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.potVertices.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.potTriangles.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.soilVertices.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.soilTriangles.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.totalVertices.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                csv.Append(r.totalTriangles.ToString(CultureInfo.InvariantCulture)); csv.Append(',');
                AppendCsv(csv, r.resolution); csv.Append(',');
                AppendCsv(csv, report.environment.executionMode); csv.Append(',');
                AppendCsv(csv, r.measurementStatus); csv.Append(',');
                AppendCsv(csv, r.rejectionReason ?? string.Empty); csv.Append(',');
                AppendCsv(csv, r.limitations ?? string.Empty);
                csv.Append('\n');

                if (r.rawSamples != null && r.rawSamples.Count > 0)
                {
                    StringBuilder rawCsv = new StringBuilder(r.rawSamples.Count * 96 + 220);
                    rawCsv.Append("frame_index,elapsed_s,unscaled_dt_ms,cpu_valid,cpu_ms,gpu_valid,gpu_ms,mesh_rebuild_valid,mesh_rebuild_ms,app_focused,editor_focused,run_in_background,long_frame_over_33ms,sample_valid,rejection_reason\n");
                    for (int k = 0; k < r.rawSamples.Count; k++)
                    {
                        RuntimeFrameSample fs = r.rawSamples[k];
                        rawCsv.Append(fs.frameIndex.ToString(CultureInfo.InvariantCulture)).Append(',');
                        rawCsv.Append(fs.elapsedSeconds.ToString("F6", CultureInfo.InvariantCulture)).Append(',');
                        rawCsv.Append(F(fs.unscaledDeltaMs, "F4")).Append(',');
                        rawCsv.Append(fs.cpuTimeValid ? "true" : "false").Append(',');
                        rawCsv.Append(fs.cpuTimeValid ? F(fs.cpuFrameTimeMs, "F4") : UnavailableToken).Append(',');
                        rawCsv.Append(fs.gpuTimeValid ? "true" : "false").Append(',');
                        rawCsv.Append(fs.gpuTimeValid ? F(fs.gpuFrameTimeMs, "F4") : UnavailableToken).Append(',');
                        rawCsv.Append(fs.meshRebuildValid ? "true" : "false").Append(',');
                        rawCsv.Append(fs.meshRebuildValid ? F(fs.meshRebuildMs, "F4") : UnavailableToken).Append(',');
                        rawCsv.Append(fs.appFocused ? "true" : "false").Append(',');
                        rawCsv.Append(fs.editorFocused ? "true" : "false").Append(',');
                        rawCsv.Append(fs.runInBackground ? "true" : "false").Append(',');
                        rawCsv.Append(fs.isLongFrameOver33ms ? "true" : "false").Append(',');
                        rawCsv.Append(fs.sampleValid ? "true" : "false").Append(',');
                        AppendCsv(rawCsv, fs.rejectionReason ?? string.Empty);
                        rawCsv.Append('\n');
                    }
                    File.WriteAllText(Path.Combine(outputDirectory, $"raw_frames_{r.runId}.csv"), rawCsv.ToString(), utf8NoBom);
                }
            }

            File.WriteAllText(Path.Combine(outputDirectory, "fps_scaling.csv"), csv.ToString(), utf8NoBom);
            File.WriteAllText(Path.Combine(outputDirectory, "fps_scaling_summary.json"), JsonUtility.ToJson(report, true) + "\n", utf8NoBom);
        }

        /// <summary>
        /// Event-aware piecewise resampling onto a canonical grid (0, stepSec, ..., durationSec).
        /// Rules:
        /// 1. Never linearly interpolates across an instantaneous care impulse (pre_care -> post_care pair at identical t_e).
        /// 2. Right-continuous (cadlag) convention at exact event timestamps: when |t_k - t_e| <= 1e-6s, selects the
        ///    LAST sample at t_e (the post-impulse state after all care actions at t_e), applied identically to both runs.
        /// 3. For any canonical t_k strictly between distinct raw timestamps, left endpoint 'a' is the LAST sample with
        ///    t < t_k (always post_care after any prior event) and right endpoint 'b' is the FIRST sample with t > t_k
        ///    (always pre_care before any future event).
        /// 4. FSM state uses a left-continuous step function (a.fsmState) when t_k < b.simTimeSeconds so a future
        ///    state transition at b is never prematurely assigned to t_k.
        /// </summary>
        public static List<RealTimeTrajectoryPoint> ResampleToCanonicalGridEventAware(
            IReadOnlyList<RealTimeTrajectoryPoint> raw,
            float durationSec,
            float stepSec)
        {
            const float ExactTimeEps = 1e-6f;
            int count = Mathf.RoundToInt(durationSec / stepSec) + 1;
            List<RealTimeTrajectoryPoint> grid = new List<RealTimeTrajectoryPoint>(count);
            if (raw == null || raw.Count == 0 || stepSec <= 0f) return grid;

            int n = raw.Count;
            for (int k = 0; k < count; k++)
            {
                float t = k * stepSec;

                // 1. Check for exact timestamp match (within ExactTimeEps).
                //    Right-continuous (cadlag) convention: pick the LAST sample at t (post_care if event at t).
                int exactLast = -1;
                for (int i = 0; i < n; i++)
                {
                    if (Mathf.Abs(raw[i].simTimeSeconds - t) <= ExactTimeEps)
                    {
                        exactLast = i;
                    }
                    else if (raw[i].simTimeSeconds > t + ExactTimeEps)
                    {
                        break;
                    }
                }

                if (exactLast >= 0)
                {
                    RealTimeTrajectoryPoint ex = raw[exactLast];
                    grid.Add(new RealTimeTrajectoryPoint
                    {
                        simTimeSeconds = t,
                        wallTimeSeconds = ex.wallTimeSeconds,
                        moisture = ex.moisture,
                        light = ex.light,
                        nutrients = ex.nutrients,
                        health = ex.health,
                        growth = ex.growth,
                        fsmState = ex.fsmState,
                        sampleKind = "canonical_1s"
                    });
                    continue;
                }

                // 2. Find LAST sample strictly before t (always post_care after any earlier impulse)
                //    and FIRST sample strictly after t (always pre_care before any later impulse).
                int leftIdx = -1;
                int rightIdx = -1;
                for (int i = 0; i < n; i++)
                {
                    if (raw[i].simTimeSeconds < t - ExactTimeEps)
                    {
                        leftIdx = i;
                    }
                    else if (raw[i].simTimeSeconds > t + ExactTimeEps)
                    {
                        rightIdx = i;
                        break;
                    }
                }

                if (leftIdx < 0)
                {
                    RealTimeTrajectoryPoint first = raw[0];
                    grid.Add(new RealTimeTrajectoryPoint
                    {
                        simTimeSeconds = t,
                        wallTimeSeconds = first.wallTimeSeconds,
                        moisture = first.moisture,
                        light = first.light,
                        nutrients = first.nutrients,
                        health = first.health,
                        growth = first.growth,
                        fsmState = first.fsmState,
                        sampleKind = "canonical_1s"
                    });
                    continue;
                }

                if (rightIdx < 0)
                {
                    RealTimeTrajectoryPoint last = raw[leftIdx];
                    grid.Add(new RealTimeTrajectoryPoint
                    {
                        simTimeSeconds = t,
                        wallTimeSeconds = last.wallTimeSeconds,
                        moisture = last.moisture,
                        light = last.light,
                        nutrients = last.nutrients,
                        health = last.health,
                        growth = last.growth,
                        fsmState = last.fsmState,
                        sampleKind = "canonical_1s"
                    });
                    continue;
                }

                RealTimeTrajectoryPoint a = raw[leftIdx];
                RealTimeTrajectoryPoint b = raw[rightIdx];
                float span = b.simTimeSeconds - a.simTimeSeconds;
                float alpha = span > 1e-6f ? Mathf.Clamp01((t - a.simTimeSeconds) / span) : 0f;

                grid.Add(new RealTimeTrajectoryPoint
                {
                    simTimeSeconds = t,
                    wallTimeSeconds = Mathf.Lerp(a.wallTimeSeconds, b.wallTimeSeconds, alpha),
                    moisture = Mathf.Lerp(a.moisture, b.moisture, alpha),
                    light = Mathf.Lerp(a.light, b.light, alpha),
                    nutrients = Mathf.Lerp(a.nutrients, b.nutrients, alpha),
                    health = Mathf.Lerp(a.health, b.health, alpha),
                    growth = Mathf.Lerp(a.growth, b.growth, alpha),
                    // Left-continuous FSM state: never assign a future transition at b prematurely to t < b.simTimeSeconds
                    fsmState = a.fsmState,
                    sampleKind = "canonical_1s"
                });
            }

            return grid;
        }

        /// <summary>
        /// Verifies that raw trajectory timestamps are monotonic and finite, and that every
        /// applied care event in careLog has matching pre_care and post_care snapshots at actualSimTimeSeconds.
        /// </summary>
        public static bool ValidateEventSnapshotIntegrity(
            IReadOnlyList<RealTimeTrajectoryPoint> raw,
            IReadOnlyList<RealTimeCareExecutionRecord> careLog,
            out string notes)
        {
            if (raw == null || raw.Count == 0)
            {
                notes = "raw_trajectory_empty";
                return false;
            }

            for (int i = 0; i < raw.Count; i++)
            {
                RealTimeTrajectoryPoint p = raw[i];
                if (float.IsNaN(p.simTimeSeconds) || float.IsInfinity(p.simTimeSeconds)
                    || float.IsNaN(p.moisture) || float.IsInfinity(p.moisture)
                    || float.IsNaN(p.light) || float.IsInfinity(p.light)
                    || float.IsNaN(p.nutrients) || float.IsInfinity(p.nutrients)
                    || float.IsNaN(p.health) || float.IsInfinity(p.health)
                    || float.IsNaN(p.growth) || float.IsInfinity(p.growth))
                {
                    notes = $"non_finite_value_at_index_{i}";
                    return false;
                }
                if (i > 0 && p.simTimeSeconds + 1e-6f < raw[i - 1].simTimeSeconds)
                {
                    notes = $"non_monotonic_timestamp_at_index_{i}({p.simTimeSeconds:F6}<{raw[i - 1].simTimeSeconds:F6})";
                    return false;
                }
            }

            if (careLog != null)
            {
                for (int c = 0; c < careLog.Count; c++)
                {
                    RealTimeCareExecutionRecord rec = careLog[c];
                    bool hasPre = false;
                    bool hasPost = false;
                    for (int i = 0; i < raw.Count; i++)
                    {
                        if (Mathf.Abs(raw[i].simTimeSeconds - rec.actualSimTimeSeconds) <= 1e-5f)
                        {
                            if (string.Equals(raw[i].sampleKind, "pre_care", StringComparison.Ordinal)) hasPre = true;
                            if (string.Equals(raw[i].sampleKind, "post_care", StringComparison.Ordinal)) hasPost = true;
                        }
                    }
                    if (!hasPre || !hasPost)
                    {
                        notes = $"missing_event_snapshot(action={rec.actionIndex},tool={rec.tool},t={rec.actualSimTimeSeconds:F4},hasPre={hasPre},hasPost={hasPost})";
                        return false;
                    }
                }
            }

            notes = "ok";
            return true;
        }

        public static void ExportRealTime60xReport(RealTime60xComparisonReport report, string outputDirectory)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            Directory.CreateDirectory(outputDirectory);
            UTF8Encoding utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

            File.WriteAllText(
                Path.Combine(outputDirectory, "realtime_60x_stability.json"),
                JsonUtility.ToJson(report, true) + "\n",
                utf8NoBom);

            StringBuilder csv = new StringBuilder(16384);
            csv.Append("mode,grid_kind,sample_kind,sim_time_s,wall_time_s,moisture,light,nutrients,health,growth,fsm_state\n");
            AppendRealTimePoints(csv, "1x_runtime", "canonical_1s", report.canonicalGrid1x);
            AppendRealTimePoints(csv, "60x_runtime", "canonical_1s", report.canonicalGrid60x);
            AppendRealTimePoints(csv, "1x_runtime", "raw_tick", report.points1x);
            AppendRealTimePoints(csv, "60x_runtime", "raw_tick", report.points60x);
            File.WriteAllText(Path.Combine(outputDirectory, "realtime_60x_trajectories.csv"), csv.ToString(), utf8NoBom);

            StringBuilder careCsv = new StringBuilder(2048);
            careCsv.Append(
                "mode,action_index,tool,scheduled_sim_s,actual_sim_s,overshoot_s,applied," +
                "pre_moisture,pre_light,pre_nutrients,pre_health,pre_growth,pre_fsm_state," +
                "post_moisture,post_light,post_nutrients,post_health,post_growth,post_fsm_state\n");
            AppendCareLog(careCsv, report.careLog1x);
            AppendCareLog(careCsv, report.careLog60x);
            File.WriteAllText(Path.Combine(outputDirectory, "realtime_60x_care_log.csv"), careCsv.ToString(), utf8NoBom);

            // Per-canonical-timestamp error breakdown table
            StringBuilder errCsv = new StringBuilder(8192);
            errCsv.Append(
                "sim_time_s,m_1x,m_60x,abs_err_m,l_1x,l_60x,abs_err_l,n_1x,n_60x,abs_err_n," +
                "h_1x,h_60x,abs_err_h,g_1x,g_60x,abs_err_g,max_abs_err,fsm_1x,fsm_60x,fsm_match\n");
            int nErr = Math.Min(
                report.canonicalGrid1x != null ? report.canonicalGrid1x.Count : 0,
                report.canonicalGrid60x != null ? report.canonicalGrid60x.Count : 0);
            for (int i = 0; i < nErr; i++)
            {
                RealTimeTrajectoryPoint r = report.canonicalGrid1x[i];
                RealTimeTrajectoryPoint c = report.canonicalGrid60x[i];
                float dm = Mathf.Abs(c.moisture - r.moisture);
                float dl = Mathf.Abs(c.light - r.light);
                float dn = Mathf.Abs(c.nutrients - r.nutrients);
                float dh = Mathf.Abs(c.health - r.health);
                float dg = Mathf.Abs(c.growth - r.growth);
                float mx = Mathf.Max(dm, Mathf.Max(dl, Mathf.Max(dn, Mathf.Max(dh, dg))));
                errCsv.Append(F(r.simTimeSeconds, "F4")).Append(',');
                errCsv.Append(F(r.moisture, "F6")).Append(',').Append(F(c.moisture, "F6")).Append(',').Append(F(dm, "F6")).Append(',');
                errCsv.Append(F(r.light, "F6")).Append(',').Append(F(c.light, "F6")).Append(',').Append(F(dl, "F6")).Append(',');
                errCsv.Append(F(r.nutrients, "F6")).Append(',').Append(F(c.nutrients, "F6")).Append(',').Append(F(dn, "F6")).Append(',');
                errCsv.Append(F(r.health, "F6")).Append(',').Append(F(c.health, "F6")).Append(',').Append(F(dh, "F6")).Append(',');
                errCsv.Append(F(r.growth, "F6")).Append(',').Append(F(c.growth, "F6")).Append(',').Append(F(dg, "F6")).Append(',');
                errCsv.Append(F(mx, "F6")).Append(',');
                AppendCsv(errCsv, r.fsmState ?? string.Empty); errCsv.Append(',');
                AppendCsv(errCsv, c.fsmState ?? string.Empty); errCsv.Append(',');
                errCsv.Append(string.Equals(r.fsmState, c.fsmState, StringComparison.Ordinal) ? "true" : "false").Append('\n');
            }
            File.WriteAllText(Path.Combine(outputDirectory, "realtime_60x_canonical_errors.csv"), errCsv.ToString(), utf8NoBom);
        }

        private static void AppendCareLog(StringBuilder sb, List<RealTimeCareExecutionRecord> log)
        {
            if (log == null) return;
            for (int i = 0; i < log.Count; i++)
            {
                RealTimeCareExecutionRecord c = log[i];
                AppendCsv(sb, c.mode); sb.Append(',');
                sb.Append(c.actionIndex.ToString(CultureInfo.InvariantCulture)).Append(',');
                AppendCsv(sb, c.tool); sb.Append(',');
                sb.Append(F(c.scheduledSimTimeSeconds, "F7")).Append(',');
                sb.Append(F(c.actualSimTimeSeconds, "F7")).Append(',');
                sb.Append(F(c.overshootSeconds, "F7")).Append(',');
                sb.Append(c.applied ? "true" : "false").Append(',');
                sb.Append(F(c.preMoisture, "F6")).Append(',');
                sb.Append(F(c.preLight, "F6")).Append(',');
                sb.Append(F(c.preNutrients, "F6")).Append(',');
                sb.Append(F(c.preHealth, "F6")).Append(',');
                sb.Append(F(c.preGrowth, "F6")).Append(',');
                AppendCsv(sb, c.preFsmState ?? string.Empty); sb.Append(',');
                sb.Append(F(c.postMoisture, "F6")).Append(',');
                sb.Append(F(c.postLight, "F6")).Append(',');
                sb.Append(F(c.postNutrients, "F6")).Append(',');
                sb.Append(F(c.postHealth, "F6")).Append(',');
                sb.Append(F(c.postGrowth, "F6")).Append(',');
                AppendCsv(sb, c.postFsmState ?? string.Empty); sb.Append('\n');
            }
        }

        private static void AppendRealTimePoints(StringBuilder sb, string mode, string kind, List<RealTimeTrajectoryPoint> pts)
        {
            if (pts == null) return;
            for (int i = 0; i < pts.Count; i++)
            {
                RealTimeTrajectoryPoint p = pts[i];
                sb.Append(mode).Append(',').Append(kind).Append(',');
                AppendCsv(sb, string.IsNullOrEmpty(p.sampleKind) ? kind : p.sampleKind); sb.Append(',');
                sb.Append(F(p.simTimeSeconds, "F7")).Append(',');
                sb.Append(F(p.wallTimeSeconds, "F7")).Append(',');
                sb.Append(F(p.moisture, "F6")).Append(',');
                sb.Append(F(p.light, "F6")).Append(',');
                sb.Append(F(p.nutrients, "F6")).Append(',');
                sb.Append(F(p.health, "F6")).Append(',');
                sb.Append(F(p.growth, "F6")).Append(',');
                AppendCsv(sb, p.fsmState ?? string.Empty);
                sb.Append('\n');
            }
        }

        private static string F(float val, string fmt)
        {
            if (float.IsNaN(val) || float.IsInfinity(val)) return UnavailableToken;
            return val.ToString(fmt, CultureInfo.InvariantCulture);
        }

        private static void AppendCsv(StringBuilder sb, string value)
        {
            string s = value ?? string.Empty;
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0)
            {
                sb.Append('"').Append(s.Replace("\"", "\"\"")).Append('"');
            }
            else
            {
                sb.Append(s);
            }
        }
    }
}
