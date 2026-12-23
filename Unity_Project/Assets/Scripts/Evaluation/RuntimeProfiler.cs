using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using Object = UnityEngine.Object;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Real-time Unity Play-Mode performance profiler, controlled 1/3/9 procedural plant scaling
    /// benchmark, and genuine PlantSimulation.Update() 1x vs. 60x runtime stability harness.
    /// Features:
    /// - Unscaled frame-time measurement with zero per-frame GC allocations in steady-state Update().
    /// - Exact Mean FPS (N / sum(dt)), P50/P95/P99 frame times, and 1% low FPS.
    /// - FrameTimingManager CPU &amp; GPU timing capture with stale-frame deduplication.
    /// - Isolated scaling rig preventing mutation or double-counting of the live player plant.
    /// - Real Update() + SetTimeScale(1x vs 60x) runtime comparison cleanly separated from offline dt tests.
    /// Owned by Member 5 (Evaluation, Profiling, Split-Viewport &amp; UI).
    /// </summary>
    public class RuntimeProfiler : MonoBehaviour
    {
        private const int RollingBufferCapacity = 300;
        private const float StatsRecomputeIntervalSeconds = 0.25f;

        [Header("Scene References")]
        [SerializeField] private PlantSimulation liveSimulation;
        [SerializeField] private ProceduralPlantMesh liveProceduralMesh;
        [SerializeField] private Camera mainCamera;

        // Pre-allocated bounded ring buffer (zero steady-state GC allocations)
        private readonly RuntimeFrameSample[] rollingRing = new RuntimeFrameSample[RollingBufferCapacity];
        private readonly List<RuntimeFrameSample> rollingSnapshotList = new List<RuntimeFrameSample>(RollingBufferCapacity);
        private readonly List<float> sortScratchBuffer = new List<float>(4096);
        private readonly FrameTiming[] frameTimingBuffer = new FrameTiming[2];

        private int ringWriteIndex;
        private int ringFilledCount;
        private ulong lastCapturedCpuFrameComplete;
        private float lastStatsRecomputeUnscaledTime;
        private float liveTelemetryRefreshTime;
        private int cachedPlantCount;
        private int cachedTotalVertices;
        private int cachedTotalTriangles;
        private string cachedLodSummary = "N/A (Pre-M2)";

        private FrameTimingSummaryStats currentRollingStats;
        private float currentInstantFps;
        private bool gpuTimingSupportedFlag;
        private string gpuUnavailableReason = string.Empty;

        // Active benchmark session state
        private Coroutine activeCoroutine;
        private bool cancelRequested;
        private bool isRecordingSamples;
        private List<RuntimeFrameSample> activeRunSamples;
        private double activeRunStartTime;
        private int activeRunFrameIndex;
        private bool benchmarkInProgress;
        private string benchmarkStateLabel = "Idle";
        private float benchmarkProgress01;
        private string lastBenchmarkSummary = "No runtime scaling benchmark executed yet.";
        private ILodControlAdapter lodAdapter;

        // Public HUD telemetry APIs
        public float CurrentFps => currentInstantFps;
        public float RollingMeanFps => currentRollingStats.meanFps;
        public float MeanFrameTimeMs => currentRollingStats.meanFrameTimeMs;
        public float MedianFrameTimeMs => currentRollingStats.medianFrameTimeMs;
        public float P95FrameTimeMs => currentRollingStats.p95FrameTimeMs;
        public float P99FrameTimeMs => currentRollingStats.p99FrameTimeMs;
        public float OnePercentLowFps => currentRollingStats.onePercentLowFps;
        public float MinFrameTimeMs => currentRollingStats.minFrameTimeMs;
        public float MaxFrameTimeMs => currentRollingStats.maxFrameTimeMs;
        public int ValidSampleCount => currentRollingStats.validSampleCount;
        public int InvalidSampleCount => currentRollingStats.invalidSampleCount;
        public double MeasurementDurationSeconds => currentRollingStats.totalValidDurationSeconds;

        public int ActiveProceduralPlantCount => cachedPlantCount;
        public int TotalActiveVertices => cachedTotalVertices;
        public int TotalActiveTriangles => cachedTotalTriangles;
        public bool CurrentLodAvailable => lodAdapter != null && lodAdapter.SupportsLodControl;
        public string CurrentLodSummary => cachedLodSummary;
        public bool MeshRebuildTimingAvailable => currentRollingStats.meshRebuildTimingAvailable;
        public float MeanMeshRebuildTimeMs => currentRollingStats.meanMeshRebuildTimeMs;

        public bool CpuTimingAvailable => currentRollingStats.cpuTimingAvailable;
        public float MeanCpuFrameTimeMs => currentRollingStats.meanCpuFrameTimeMs;
        public bool GpuTimingAvailable => currentRollingStats.gpuTimingAvailable;
        public float MeanGpuFrameTimeMs => currentRollingStats.meanGpuFrameTimeMs;
        public string GpuTimingUnavailableReason => gpuUnavailableReason;

        public bool IsBenchmarkRunning => benchmarkInProgress;
        public string BenchmarkStateLabel => benchmarkStateLabel;
        public float BenchmarkProgress01 => benchmarkProgress01;
        public string LastBenchmarkSummary => lastBenchmarkSummary;
        public RuntimeScalingReport LastScalingReport { get; private set; }
        public RealTime60xComparisonReport LastRealTime60xReport { get; private set; }

        public event Action<RuntimeScalingReport> OnScalingBenchmarkCompleted;
        public event Action<RealTime60xComparisonReport> OnRealTime60xCompleted;

        private void Awake()
        {
            ResolveReferences();
            gpuTimingSupportedFlag = FrameTimingManager.IsFeatureEnabled();
            if (!gpuTimingSupportedFlag)
            {
                gpuUnavailableReason = "FrameTimingManager feature disabled on current platform/graphics API.";
            }
            RefreshSceneGeometryCounts();
        }

        // Active visual-preview session state (uses identical potted scaling rig & camera pose)
        private readonly List<GameObject> previewRigs = new List<GameObject>(32);
        private readonly List<PlantConfig> previewConfigs = new List<PlantConfig>(16);
        private bool previewActive;
        private GameObject previewLivePlantGo;
        private bool previewLiveWasActive;
        private bool previewLiveSimWasPaused;
        private GameObject previewOrigPotGo;
        private bool previewOrigPotWasActive;
        private GameObject previewOrigPedestalGo;
        private bool previewOrigPedestalWasActive;
        private GameObject previewOrigLampGo;
        private bool previewOrigLampWasActive;
        private Camera previewCam;
        private Vector3 previewSavedCamPos;
        private Quaternion previewSavedCamRot;
        private float previewSavedCamFov;

        public List<PotPlacementRecord> BeginScalingVisualPreview(int plantCount)
        {
            EndScalingVisualPreview();
            ResolveReferences();

            previewLivePlantGo = liveSimulation != null ? liveSimulation.gameObject : null;
            previewLiveWasActive = previewLivePlantGo != null && previewLivePlantGo.activeSelf;
            previewLiveSimWasPaused = liveSimulation != null && liveSimulation.IsPaused;

            previewOrigPotGo = GameObject.Find("TerracottaPot");
            previewOrigPedestalGo = GameObject.Find("GardenPedestal");
            previewOrigLampGo = GameObject.Find("GrowLampRig");
            previewOrigPotWasActive = previewOrigPotGo != null && previewOrigPotGo.activeSelf;
            previewOrigPedestalWasActive = previewOrigPedestalGo != null && previewOrigPedestalGo.activeSelf;
            previewOrigLampWasActive = previewOrigLampGo != null && previewOrigLampGo.activeSelf;

            FindScenePotAndSoilMaterials(out Material sharedPotMat, out Material sharedSoilMat);
            float groundY = ResolveGardenGroundSupportY();

            previewCam = mainCamera != null ? mainCamera : Camera.main;
            if (previewCam != null)
            {
                previewSavedCamPos = previewCam.transform.position;
                previewSavedCamRot = previewCam.transform.rotation;
                previewSavedCamFov = previewCam.fieldOfView;
            }

            if (liveSimulation != null) liveSimulation.SetPaused(true);
            if (previewLivePlantGo != null) previewLivePlantGo.SetActive(false);
            if (previewOrigPotGo != null) previewOrigPotGo.SetActive(false);
            if (previewOrigPedestalGo != null) previewOrigPedestalGo.SetActive(false);
            if (previewOrigLampGo != null) previewOrigLampGo.SetActive(false);

            ApplyCommonScalingCameraPose(previewCam);

            PlantConfig sourceCfg = liveSimulation != null && liveSimulation.Config != null
                ? liveSimulation.Config
                : PlantConfig.CreateRuntimeDefault();
            Material[] previewMats = liveProceduralMesh != null && liveProceduralMesh.GetComponent<MeshRenderer>() != null
                ? liveProceduralMesh.GetComponent<MeshRenderer>().sharedMaterials
                : null;
            var previewTemplates = new List<(PlantConfig cfg, SpeciesGeometryProfile profile, PlantSpeciesArchetype archetype, Material[] materials)>
            {
                (sourceCfg, liveProceduralMesh != null ? liveProceduralMesh.SpeciesProfile : null, liveProceduralMesh != null ? liveProceduralMesh.SpeciesArchetype : PlantSpeciesArchetype.SunburstHerb, previewMats)
            };

            SpawnScalingPlants(
                $"Preview_P{plantCount}",
                Mathf.Max(1, plantCount),
                "CurrentGeometry_PreM2",
                previewTemplates,
                sharedPotMat,
                sharedSoilMat,
                groundY,
                previewCam,
                previewRigs,
                previewConfigs,
                out _, out _, out _, out _, out _, out _, out _,
                out List<PotPlacementRecord> placements);

            previewActive = true;
            RefreshSceneGeometryCounts();
            return placements;
        }

        public void EndScalingVisualPreview()
        {
            if (!previewActive && previewRigs.Count == 0 && previewConfigs.Count == 0) return;
            CleanupSpawnedPlants(previewRigs, previewConfigs);

            if (previewCam != null)
            {
                previewCam.transform.position = previewSavedCamPos;
                previewCam.transform.rotation = previewSavedCamRot;
                previewCam.fieldOfView = previewSavedCamFov;
            }
            if (previewOrigPotGo != null) previewOrigPotGo.SetActive(previewOrigPotWasActive);
            if (previewOrigPedestalGo != null) previewOrigPedestalGo.SetActive(previewOrigPedestalWasActive);
            if (previewOrigLampGo != null) previewOrigLampGo.SetActive(previewOrigLampWasActive);
            if (previewLivePlantGo != null) previewLivePlantGo.SetActive(previewLiveWasActive);
            if (liveSimulation != null) liveSimulation.SetPaused(previewLiveSimWasPaused);

            previewActive = false;
            RefreshSceneGeometryCounts();
        }

        private void OnDisable()
        {
            CancelBenchmark();
            EndScalingVisualPreview();
        }

        private void OnDestroy()
        {
            CancelBenchmark();
            EndScalingVisualPreview();
        }

        public void ConfigureLinks(PlantSimulation targetSimulation, ProceduralPlantMesh targetMesh, Camera targetCamera = null)
        {
            liveSimulation = targetSimulation;
            liveProceduralMesh = targetMesh;
            if (targetCamera != null) mainCamera = targetCamera;
            RefreshSceneGeometryCounts();
        }

        public void RegisterLodAdapter(ILodControlAdapter adapter)
        {
            lodAdapter = adapter;
            RefreshSceneGeometryCounts();
        }

        public void CancelBenchmark()
        {
            if (benchmarkInProgress)
            {
                cancelRequested = true;
                benchmarkStateLabel = "Cancelling...";
            }
        }

        private void Update()
        {
            float dtSec = Time.unscaledDeltaTime;
            float dtMs = dtSec * 1000f;
            bool valid = !float.IsNaN(dtMs) && !float.IsInfinity(dtMs) && dtMs > 0f && dtMs < 5000f;
            string rejectReason = string.Empty;

            bool appFocused = Application.isFocused;
            bool editorFocused = RuntimeEnvironmentMetadata.IsEditorWindowFocused();
            bool runInBg = Application.runInBackground;

            if (!valid)
            {
                rejectReason = dtMs >= 5000f ? "frame_stall_over_5000ms" : "non_positive_or_non_finite_dt";
            }
            else if (!appFocused || !editorFocused)
            {
                // Explicit focus & interruption telemetry: NEVER silently hide unfocused frames behind runInBackground
                valid = false;
                rejectReason = !appFocused && !editorFocused
                    ? "app_and_editor_unfocused"
                    : (!appFocused ? "application_unfocused" : "editor_window_unfocused");
            }

            currentInstantFps = valid ? (1000f / dtMs) : 0f;

            // Capture FrameTimingManager CPU/GPU timings with deduplication of repeated frames
            bool cpuValid = false;
            float cpuMs = 0f;
            bool gpuValid = false;
            float gpuMs = 0f;

            if (gpuTimingSupportedFlag)
            {
                FrameTimingManager.CaptureFrameTimings();
                uint count = FrameTimingManager.GetLatestTimings(1, frameTimingBuffer);
                if (count > 0)
                {
                    FrameTiming ft = frameTimingBuffer[0];
                    if (ft.cpuTimeFrameComplete != 0 && ft.cpuTimeFrameComplete != lastCapturedCpuFrameComplete)
                    {
                        lastCapturedCpuFrameComplete = ft.cpuTimeFrameComplete;
                        if (ft.cpuFrameTime > 0.0 && ft.cpuFrameTime < 5000.0 && !double.IsNaN(ft.cpuFrameTime) && !double.IsInfinity(ft.cpuFrameTime))
                        {
                            cpuValid = true;
                            cpuMs = (float)ft.cpuFrameTime;
                        }
                        if (ft.gpuFrameTime > 0.0 && ft.gpuFrameTime < 5000.0 && !double.IsNaN(ft.gpuFrameTime) && !double.IsInfinity(ft.gpuFrameTime))
                        {
                            gpuValid = true;
                            gpuMs = (float)ft.gpuFrameTime;
                        }
                    }
                }
            }

            bool rebuildValid = false;
            float rebuildMs = 0f;
            if (lodAdapter != null && liveProceduralMesh != null && lodAdapter.TryGetLastMeshRebuildMs(liveProceduralMesh, out float m2Rebuild))
            {
                rebuildValid = true;
                rebuildMs = m2Rebuild;
            }

            RuntimeFrameSample sample = new RuntimeFrameSample
            {
                frameIndex = Time.frameCount,
                elapsedSeconds = Time.realtimeSinceStartupAsDouble,
                unscaledDeltaMs = dtMs,
                cpuTimeValid = cpuValid,
                cpuFrameTimeMs = cpuMs,
                gpuTimeValid = gpuValid,
                gpuFrameTimeMs = gpuMs,
                meshRebuildValid = rebuildValid,
                meshRebuildMs = rebuildMs,
                appFocused = appFocused,
                editorFocused = editorFocused,
                runInBackground = runInBg,
                isLongFrameOver33ms = valid && dtMs > RuntimeProfilerStats.LongFrameThresholdMs,
                sampleValid = valid,
                rejectionReason = rejectReason
            };

            rollingRing[ringWriteIndex] = sample;
            ringWriteIndex = (ringWriteIndex + 1) % RollingBufferCapacity;
            if (ringFilledCount < RollingBufferCapacity) ringFilledCount++;

            if (isRecordingSamples && activeRunSamples != null)
            {
                RuntimeFrameSample rec = sample;
                rec.frameIndex = activeRunFrameIndex++;
                rec.elapsedSeconds = Time.realtimeSinceStartupAsDouble - activeRunStartTime;
                activeRunSamples.Add(rec);
            }

            float now = Time.unscaledTime;
            if (now - lastStatsRecomputeUnscaledTime >= StatsRecomputeIntervalSeconds)
            {
                lastStatsRecomputeUnscaledTime = now;
                rollingSnapshotList.Clear();
                for (int i = 0; i < ringFilledCount; i++)
                {
                    rollingSnapshotList.Add(rollingRing[i]);
                }
                currentRollingStats = RuntimeProfilerStats.Compute(rollingSnapshotList, sortScratchBuffer);

                if (gpuTimingSupportedFlag && !currentRollingStats.gpuTimingAvailable)
                {
                    gpuUnavailableReason = "FrameTimingManager returned 0 valid GPU samples (Editor/driver timing unavailable).";
                }
                else if (currentRollingStats.gpuTimingAvailable)
                {
                    gpuUnavailableReason = string.Empty;
                }
            }

            if (now - liveTelemetryRefreshTime >= 0.5f)
            {
                liveTelemetryRefreshTime = now;
                RefreshSceneGeometryCounts();
            }
        }

        /// <summary>
        /// Starts the asynchronous Play-Mode 1/3/9 active procedural plant scaling benchmark.
        /// Temporarily hides the live player plant so active plant count is exact and restores
        /// the original scene completely upon completion, cancellation, or error.
        /// </summary>
        public bool StartScalingBenchmark(
            int[] plantCounts = null,
            int repetitions = 3,
            float warmupSeconds = 5.0f,
            float measureSeconds = 30.0f,
            string outputDirectoryOverride = null,
            bool forceRunInBackgroundDuringBenchmark = true)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[RuntimeProfiler] Scaling benchmark requires Play Mode for genuine rendered frames.");
                return false;
            }
            if (benchmarkInProgress)
            {
                Debug.LogWarning("[RuntimeProfiler] Another runtime benchmark is already running.");
                return false;
            }

            int[] counts = plantCounts != null && plantCounts.Length > 0 ? plantCounts : new[] { 1, 3, 9 };
            int reps = Mathf.Max(1, repetitions);
            float warm = Mathf.Max(0.5f, warmupSeconds);
            float meas = Mathf.Max(1.0f, measureSeconds);

            cancelRequested = false;
            benchmarkInProgress = true;
            benchmarkProgress01 = 0f;
            benchmarkStateLabel = "Initializing scaling rig...";
            activeCoroutine = StartCoroutine(ScalingBenchmarkRoutine(counts, reps, warm, meas, outputDirectoryOverride, forceRunInBackgroundDuringBenchmark));
            return true;
        }

        /// <summary>
        /// Starts the genuine PlantSimulation.Update() 1x vs. 60x runtime stability comparison
        /// using SetTimeScale(1f) and SetTimeScale(60f) on an isolated plant instance.
        /// Supports both the short 20s regression and extended >=180s lifecycle schedules.
        /// </summary>
        public bool StartRealTime60xBenchmark(
            float simulatedDurationSeconds = 20.0f,
            string outputDirectoryOverride = null,
            bool forceRunInBackgroundDuringBenchmark = true,
            List<RealTimeCareAction> careSchedule = null,
            string testLabel = null,
            PlantConfig configOverride = null,
            string speciesIdOverride = null)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[RuntimeProfiler] Real-time 60x benchmark requires Play Mode.");
                return false;
            }
            if (benchmarkInProgress)
            {
                Debug.LogWarning("[RuntimeProfiler] Another runtime benchmark is already running.");
                return false;
            }

            cancelRequested = false;
            benchmarkInProgress = true;
            benchmarkProgress01 = 0f;
            benchmarkStateLabel = "Initializing 1x vs 60x runtime test...";
            string label = !string.IsNullOrWhiteSpace(testLabel)
                ? testLabel
                : (careSchedule != null && careSchedule.Count > 0 ? $"Extended_{simulatedDurationSeconds:F0}s_Lifecycle" : $"Short_{simulatedDurationSeconds:F0}s_Regression");
            activeCoroutine = StartCoroutine(RealTime60xRoutine(
                Mathf.Max(5f, simulatedDurationSeconds),
                outputDirectoryOverride,
                forceRunInBackgroundDuringBenchmark,
                careSchedule,
                label,
                configOverride,
                speciesIdOverride));
            return true;
        }

        /// <summary>
        /// Builds a deterministic controlled care schedule designed to exercise genuine lifecycle
        /// transitions (Seedling -> Vegetative -> Budding -> Blooming) over 180 simulated seconds.
        /// </summary>
        public static List<RealTimeCareAction> CreateExtended180sOptimalSchedule()
        {
            return new List<RealTimeCareAction>
            {
                new RealTimeCareAction { scheduledSimTimeSeconds = 35f, tool = "Water", multiplier = 1f },
                new RealTimeCareAction { scheduledSimTimeSeconds = 60f, tool = "Fertilize", multiplier = 1f },
                new RealTimeCareAction { scheduledSimTimeSeconds = 85f, tool = "Water", multiplier = 1f },
                new RealTimeCareAction { scheduledSimTimeSeconds = 115f, tool = "Fertilize", multiplier = 1f },
                new RealTimeCareAction { scheduledSimTimeSeconds = 135f, tool = "Water", multiplier = 1f },
                new RealTimeCareAction { scheduledSimTimeSeconds = 165f, tool = "Water", multiplier = 1f }
            };
        }

        private IEnumerator ScalingBenchmarkRoutine(
            int[] plantCounts,
            int repetitions,
            float warmupSeconds,
            float measureSeconds,
            string outputDirectoryOverride,
            bool forceRunInBackground)
        {
            ResolveReferences();
            bool prevRunInBg = Application.runInBackground;
            int prevVSyncCount = QualitySettings.vSyncCount;
            int prevTargetFrameRate = Application.targetFrameRate;
            if (forceRunInBackground) Application.runInBackground = true;
            // Always run scaling throughput benchmarks uncapped regardless of user VSync/60 FPS preference
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            // Preserve ALL live scene plants (1-plant legacy OR 3-plant integrated greenhouse)
            // plus greenhouse rig and legacy single-plant props without mutating or double-counting them
            PlantSimulation[] allSceneSims = FindObjectsByType<PlantSimulation>();
            List<GameObject> hiddenSceneObjects = new List<GameObject>(16);
            List<bool> hiddenScenePrevActive = new List<bool>(16);
            List<(PlantSimulation sim, bool wasPaused)> pausedSceneSims = new List<(PlantSimulation, bool)>(4);

            // Capture distinct species templates (Config + M2 SpeciesProfile + M2 Materials) BEFORE hiding
            List<(PlantConfig cfg, SpeciesGeometryProfile profile, PlantSpeciesArchetype archetype, Material[] materials)> speciesTemplates =
                new List<(PlantConfig, SpeciesGeometryProfile, PlantSpeciesArchetype, Material[])>(4);

            for (int i = 0; i < allSceneSims.Length; i++)
            {
                PlantSimulation ps = allSceneSims[i];
                if (ps == null || ps.name.StartsWith("__ScalingBench", StringComparison.Ordinal)) continue;
                pausedSceneSims.Add((ps, ps.IsPaused));

                ProceduralPlantMesh pm = ps.GetComponent<ProceduralPlantMesh>();
                MeshRenderer pmr = ps.GetComponent<MeshRenderer>();
                PlantConfig pcfg = ps.Config != null ? ps.Config : PlantConfig.CreateRuntimeDefault();
                SpeciesGeometryProfile pprof = pm != null ? pm.SpeciesProfile : null;
                PlantSpeciesArchetype parch = pm != null ? pm.SpeciesArchetype : PlantSpeciesArchetype.SunburstHerb;
                Material[] pmats = pmr != null ? pmr.sharedMaterials : null;
                speciesTemplates.Add((pcfg, pprof, parch, pmats));

                if (ps.gameObject.activeSelf)
                {
                    hiddenSceneObjects.Add(ps.gameObject);
                    hiddenScenePrevActive.Add(true);
                }
            }

            // Capture shared terracotta, soil, and floor materials BEFORE hiding scene props
            FindScenePotAndSoilMaterials(out Material sharedPotMat, out Material sharedSoilMat);
            Material floorMat = FindSceneFloorMaterial();
            float groundSupportY = ResolveGardenGroundSupportY();

            // Hide legacy single-plant props, integrated GreenhouseEnvironmentRig, and all scene pots
            string[] hideNames = { "TerracottaPot", "TerracottaPot_Herb", "TerracottaPot_Succulent", "TerracottaPot_Orchid", "GardenPedestal", "GrowLampRig", "GreenhouseEnvironmentRig" };
            for (int i = 0; i < hideNames.Length; i++)
            {
                GameObject hgo = GameObject.Find(hideNames[i]);
                if (hgo != null && !hiddenSceneObjects.Contains(hgo))
                {
                    hiddenSceneObjects.Add(hgo);
                    hiddenScenePrevActive.Add(hgo.activeSelf);
                }
            }

            Camera cam = mainCamera != null ? mainCamera : Camera.main;
            CameraOrbitController orbitCtrl = FindAnyObjectByType<CameraOrbitController>();
            bool orbitWasEnabled = orbitCtrl != null && orbitCtrl.enabled;
            Vector3 savedCamPos = cam != null ? cam.transform.position : Vector3.zero;
            Quaternion savedCamRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            float savedCamFov = cam != null ? cam.fieldOfView : 45f;

            PlantConfig sourceCfg = liveSimulation != null && liveSimulation.Config != null
                ? liveSimulation.Config
                : PlantConfig.CreateRuntimeDefault();

            if (speciesTemplates.Count == 0)
            {
                Material[] fallbackMats = liveProceduralMesh != null && liveProceduralMesh.GetComponent<MeshRenderer>() != null
                    ? liveProceduralMesh.GetComponent<MeshRenderer>().sharedMaterials
                    : null;
                speciesTemplates.Add((sourceCfg, liveProceduralMesh != null ? liveProceduralMesh.SpeciesProfile : null, PlantSpeciesArchetype.SunburstHerb, fallbackMats));
            }

            bool hasLodAdapter = lodAdapter != null && lodAdapter.SupportsLodControl;
            string[] lodModes = hasLodAdapter ? new[] { "LOD_Auto", "LOD0_Forced" } : new[] { "CurrentGeometry_PreM2" };

            RuntimeScalingReport report = new RuntimeScalingReport
            {
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                integrationStage = hasLodAdapter ? "INTEGRATED_M2_LOD" : "PRE-INTEGRATION",
                blockedMatrixItems = hasLodAdapter
                    ? "none"
                    : "LOD_Auto_vs_Forced_LOD0 (BLOCKED: awaiting Member 2 SetLodOverride/CurrentLodLevel merge from origin/feat/m2-geometry).",
                environment = RuntimeEnvironmentMetadata.CaptureCurrent()
            };

            List<GameObject> spawnedRigs = new List<GameObject>(32);
            List<PlantConfig> clonedConfigs = new List<PlantConfig>(16);
            GameObject tempScalingFloor = null;

            try
            {
                for (int i = 0; i < pausedSceneSims.Count; i++)
                {
                    if (pausedSceneSims[i].sim != null) pausedSceneSims[i].sim.SetPaused(true);
                }
                for (int i = 0; i < hiddenSceneObjects.Count; i++)
                {
                    if (hiddenSceneObjects[i] != null) hiddenSceneObjects[i].SetActive(false);
                }

                // Ensure a clean ground plane exists at y=supportY when GreenhouseEnvironmentRig is hidden
                if (GameObject.Find("GardenGround") == null)
                {
                    tempScalingFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    tempScalingFloor.name = "__ScalingBenchFloor__";
                    tempScalingFloor.hideFlags = HideFlags.HideAndDontSave;
                    tempScalingFloor.transform.position = new Vector3(0f, groundSupportY - 0.05f, 0f);
                    tempScalingFloor.transform.localScale = new Vector3(16f, 0.10f, 16f);
                    Renderer flrRend = tempScalingFloor.GetComponent<Renderer>();
                    if (flrRend != null && floorMat != null) flrRend.sharedMaterial = floorMat;
                    Collider flrCol = tempScalingFloor.GetComponent<Collider>();
                    if (flrCol != null) Destroy(flrCol);
                }

                // ONE common camera pose keeping all 1/3/9 potted plants cleanly readable at 7.0-9.3m
                // (> 6.5m M2 LOD0 threshold so LOD_Auto genuinely switches to LOD1 vs LOD0_Forced at LOD0)
                if (orbitCtrl != null) orbitCtrl.enabled = false;
                if (cam != null)
                {
                    ApplyCommonScalingCameraPose(cam);
                }

                // Build balanced run order across repetitions to mitigate thermal drift bias
                List<(int rep, int count, string lodMode)> schedule = new List<(int, int, string)>();
                for (int rep = 1; rep <= repetitions; rep++)
                {
                    for (int l = 0; l < lodModes.Length; l++)
                    {
                        for (int cIdx = 0; cIdx < plantCounts.Length; cIdx++)
                        {
                            int rotatedIdx = (cIdx + (rep - 1)) % plantCounts.Length;
                            schedule.Add((rep, plantCounts[rotatedIdx], lodModes[l]));
                        }
                    }
                }

                int totalSteps = schedule.Count;
                for (int s = 0; s < totalSteps; s++)
                {
                    if (cancelRequested) break;

                    (int rep, int plantCount, string lodMode) item = schedule[s];
                    string condId = $"P{item.plantCount}_{item.lodMode}";
                    string runId = $"{condId}_Rep{item.rep}";
                    benchmarkStateLabel = $"Setup {runId} ({s + 1}/{totalSteps})";

                    CleanupSpawnedPlants(spawnedRigs, clonedConfigs);
                    yield return null; // Flush destroyed objects before spawning next set

                    SpawnScalingPlants(
                        runId,
                        item.plantCount,
                        item.lodMode,
                        speciesTemplates,
                        sharedPotMat,
                        sharedSoilMat,
                        groundSupportY,
                        cam,
                        spawnedRigs,
                        clonedConfigs,
                        out int plantVerts,
                        out int plantTris,
                        out int potVerts,
                        out int potTris,
                        out int soilVerts,
                        out int soilTris,
                        out string lodDist,
                        out List<PotPlacementRecord> placements);

                    int totalVerts = plantVerts + potVerts + soilVerts;
                    int totalTris = plantTris + potTris + soilTris;
                    int visiblePlants = CountVisibleSpawnedPlants(cam, spawnedRigs);
                    RefreshSceneGeometryCounts();

                    // Warm-up window (excluded from measurement)
                    benchmarkStateLabel = $"Warm-up {runId} ({warmupSeconds:F0}s)";
                    double warmStart = Time.realtimeSinceStartupAsDouble;
                    while (!cancelRequested && (Time.realtimeSinceStartupAsDouble - warmStart) < warmupSeconds)
                    {
                        float sub = (float)((Time.realtimeSinceStartupAsDouble - warmStart) / (warmupSeconds + measureSeconds));
                        benchmarkProgress01 = (s + Mathf.Clamp01(sub)) / totalSteps;
                        yield return null;
                    }
                    if (cancelRequested) break;

                    // Measurement window (capture every rendered Play-Mode frame)
                    benchmarkStateLabel = $"Measuring {runId} ({measureSeconds:F0}s)";
                    activeRunSamples = new List<RuntimeFrameSample>(Mathf.CeilToInt(measureSeconds * 180f));
                    activeRunStartTime = Time.realtimeSinceStartupAsDouble;
                    activeRunFrameIndex = 0;
                    isRecordingSamples = true;

                    double measStart = activeRunStartTime;
                    while (!cancelRequested && (Time.realtimeSinceStartupAsDouble - measStart) < measureSeconds)
                    {
                        float sub = (float)((warmupSeconds + (Time.realtimeSinceStartupAsDouble - measStart)) / (warmupSeconds + measureSeconds));
                        benchmarkProgress01 = (s + Mathf.Clamp01(sub)) / totalSteps;
                        yield return null;
                    }

                    isRecordingSamples = false;
                    double actualMeasDuration = Time.realtimeSinceStartupAsDouble - measStart;

                    FrameTimingSummaryStats runStats = RuntimeProfilerStats.Compute(activeRunSamples, sortScratchBuffer);

                    float validDurationCoverage = measureSeconds > 1e-4f
                        ? (float)(runStats.totalValidDurationSeconds / measureSeconds)
                        : 0f;
                    int minExpectedValidFrames = Mathf.Max(30, Mathf.FloorToInt(measureSeconds * 10f));

                    string status = "PASS";
                    string rejectReason = string.Empty;
                    if (cancelRequested)
                    {
                        status = "CANCELLED";
                        rejectReason = "user_or_system_cancelled";
                    }
                    else if (runStats.unfocusedFrameCount > 0 || runStats.editorUnfocusedFrameCount > 0)
                    {
                        status = "REJECTED_UNFOCUSED";
                        rejectReason = $"unfocused_interruption(appUnfocused={runStats.unfocusedFrameCount},editorUnfocused={runStats.editorUnfocusedFrameCount},at={runStats.interruptionTimestamps})";
                    }
                    else if (validDurationCoverage < 0.90f)
                    {
                        status = "REJECTED";
                        rejectReason = $"insufficient_valid_duration({runStats.totalValidDurationSeconds:F2}s < {measureSeconds * 0.90f:F2}s)";
                    }
                    else if (runStats.validSampleCoverageRatio < 0.95f)
                    {
                        status = "REJECTED";
                        rejectReason = $"low_valid_sample_coverage({runStats.validSampleCoverageRatio * 100f:F1}% < 95.0%)";
                    }
                    else if (runStats.validSampleCount < minExpectedValidFrames)
                    {
                        status = "REJECTED";
                        rejectReason = $"insufficient_valid_frames({runStats.validSampleCount} < {minExpectedValidFrames})";
                    }

                    string camPose = cam != null
                        ? $"pos=({cam.transform.position.x:F2},{cam.transform.position.y:F2},{cam.transform.position.z:F2}),fov={cam.fieldOfView:F1}"
                        : "no_camera";

                    RuntimeScalingRunRecord rec = new RuntimeScalingRunRecord
                    {
                        runId = runId,
                        conditionId = condId,
                        integrationStage = report.integrationStage,
                        speciesConfigId = sourceCfg != null ? sourceCfg.name : "DefaultPlantConfig",
                        plantCount = item.plantCount,
                        cameraVisiblePlantCount = visiblePlants,
                        pottedCount = placements.Count,
                        potPresentationMode = OpenPotPresentation.FallbackSourceName,
                        lodMode = item.lodMode,
                        actualLodDistribution = lodDist,
                        repetition = item.rep,
                        warmupDurationSeconds = warmupSeconds,
                        plannedMeasureDurationSeconds = measureSeconds,
                        measurementDurationSeconds = (float)actualMeasDuration,
                        validDurationCoverageRatio = validDurationCoverage,
                        simulationTimeScale = 1f,
                        simulationPaused = false,
                        stats = runStats,
                        plantVertices = plantVerts,
                        plantTriangles = plantTris,
                        potVertices = potVerts,
                        potTriangles = potTris,
                        soilVertices = soilVerts,
                        soilTriangles = soilTris,
                        totalVertices = totalVerts,
                        totalTriangles = totalTris,
                        resolution = $"{Screen.width}x{Screen.height}",
                        cameraPose = camPose,
                        workloadDescription = $"Potted Blooming stage (G=0.92,H=0.96), 1 open terracotta pot + recessed soil per plant on GardenGround (y={groundSupportY:F3}m), active PlantSimulation Update(1x), ProceduralPlantMesh, {visiblePlants}/{item.plantCount} in frustum",
                        measurementStatus = status,
                        rejectionReason = rejectReason,
                        limitations = $"{report.environment.executionMode}; {report.integrationStage}; Potted fallback ({OpenPotPresentation.FallbackSourceName}); " +
                                      (runStats.gpuTimingAvailable ? "GPU timing measured via FrameTimingManager." : gpuUnavailableReason),
                        potPlacements = placements,
                        rawSamples = activeRunSamples
                    };
                    report.runs.Add(rec);
                    activeRunSamples = null;

                    Debug.Log($"[RuntimeProfiler] {runId}: status={status}, valid={runStats.validSampleCount}, " +
                              $"meanFPS={runStats.meanFps:F2}, 1%low={runStats.onePercentLowFps:F2}, " +
                              $"meanMs={runStats.meanFrameTimeMs:F3}, P95={runStats.p95FrameTimeMs:F3}, " +
                              $"GPU={(runStats.gpuTimingAvailable ? runStats.meanGpuFrameTimeMs.ToString("F3", CultureInfo.InvariantCulture) + "ms" : "N/A")}, " +
                              $"plantTris={plantTris}, potTris={potTris}, soilTris={soilTris}, totalTris={totalTris}");
                }

                if (!string.IsNullOrWhiteSpace(outputDirectoryOverride))
                {
                    RuntimeProfilerStats.ExportScalingReport(report, outputDirectoryOverride);
                }

                LastScalingReport = report;
                lastBenchmarkSummary = $"Potted scaling complete ({report.runs.Count} runs, {report.integrationStage}).";
                benchmarkProgress01 = 1f;
                benchmarkStateLabel = cancelRequested ? "Cancelled" : "Complete";
                OnScalingBenchmarkCompleted?.Invoke(report);
            }
            finally
            {
                isRecordingSamples = false;
                activeRunSamples = null;
                CleanupSpawnedPlants(spawnedRigs, clonedConfigs);
                if (tempScalingFloor != null)
                {
                    Destroy(tempScalingFloor);
                    tempScalingFloor = null;
                }

                if (cam != null)
                {
                    cam.transform.position = savedCamPos;
                    cam.transform.rotation = savedCamRot;
                    cam.fieldOfView = savedCamFov;
                }
                if (orbitCtrl != null) orbitCtrl.enabled = orbitWasEnabled;
                for (int i = hiddenSceneObjects.Count - 1; i >= 0; i--)
                {
                    if (hiddenSceneObjects[i] != null) hiddenSceneObjects[i].SetActive(hiddenScenePrevActive[i]);
                }
                for (int i = 0; i < pausedSceneSims.Count; i++)
                {
                    if (pausedSceneSims[i].sim != null) pausedSceneSims[i].sim.SetPaused(pausedSceneSims[i].wasPaused);
                }
                Application.runInBackground = prevRunInBg;
                QualitySettings.vSyncCount = prevVSyncCount;
                Application.targetFrameRate = prevTargetFrameRate;

                benchmarkInProgress = false;
                activeCoroutine = null;
                RefreshSceneGeometryCounts();
            }
        }

        private IEnumerator RealTime60xRoutine(
            float simulatedDurationSeconds,
            string outputDirectoryOverride,
            bool forceRunInBackground,
            List<RealTimeCareAction> careSchedule,
            string testLabel,
            PlantConfig configOverride = null,
            string speciesIdOverride = null)
        {
            ResolveReferences();
            bool prevRunInBg = Application.runInBackground;
            int prevVSyncCount = QualitySettings.vSyncCount;
            int prevTargetFrameRate = Application.targetFrameRate;
            if (forceRunInBackground) Application.runInBackground = true;
            // Always run scaling throughput benchmarks uncapped regardless of user VSync/60 FPS preference
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            PlantConfig sourceCfg = configOverride != null
                ? configOverride
                : (liveSimulation != null && liveSimulation.Config != null
                    ? liveSimulation.Config
                    : PlantConfig.CreateRuntimeDefault());
            string resolvedSpeciesId = !string.IsNullOrWhiteSpace(speciesIdOverride)
                ? speciesIdOverride
                : (configOverride != null ? configOverride.name : "DefaultPlantConfig");
            ConfigProvenanceInfo prov = PlantConfigProvenance.Inspect(sourceCfg, resolvedSpeciesId);

            RealTime60xComparisonReport report = new RealTime60xComparisonReport
            {
                testLabel = testLabel,
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                speciesId = resolvedSpeciesId,
                configAssetName = prov.configAssetName,
                configParameterFingerprintSha256 = prov.parameterFingerprintSha256,
                targetSimulatedDurationSeconds = simulatedDurationSeconds
            };

            GameObject tempGo = null;
            PlantConfig clonedCfg = null;

            try
            {
                clonedCfg = Object.Instantiate(sourceCfg);
                clonedCfg.hideFlags = HideFlags.HideAndDontSave;

                tempGo = new GameObject("__Runtime60xIsolatedSim__");
                tempGo.hideFlags = HideFlags.HideAndDontSave;
                PlantSimulation isoSim = tempGo.AddComponent<PlantSimulation>();
                isoSim.SetConfig(clonedCfg, resetState: true);
                isoSim.SetBaselineMode(false);
                isoSim.SetExternalLight(0.72f);

                // Phase A: Real 1x Update() run
                benchmarkStateLabel = $"Real-time 1x Update() ({simulatedDurationSeconds:F0}s sim)";
                yield return RunSingleRealTimePass(isoSim, 1.0f, simulatedDurationSeconds, careSchedule, "1x_runtime",
                    report.points1x, report.careLog1x,
                    (startupOh, simDur, wallDur, ticks, transCount, transSeq, finiteOk, maxOvershoot) =>
                    {
                        report.startupOverhead1xSeconds = startupOh;
                        report.actualSimDuration1xSeconds = simDur;
                        report.actualWallDuration1xSeconds = wallDur;
                        report.achievedSpeedup1x = wallDur > 1e-4f ? simDur / wallDur : 0f;
                        report.tickCount1x = ticks;
                        report.transitionCount1x = transCount;
                        report.transitionSequence1x = transSeq;
                        report.allValuesFiniteAndInBounds = finiteOk;
                        report.maxCareTimingOvershoot1xSeconds = maxOvershoot;
                    }, 0f, 0.90f);

                if (!cancelRequested)
                {
                    // Phase B: Real 60x Update() run
                    benchmarkStateLabel = $"Real-time 60x Update() ({simulatedDurationSeconds:F0}s sim)";
                    yield return RunSingleRealTimePass(isoSim, 60.0f, simulatedDurationSeconds, careSchedule, "60x_runtime",
                        report.points60x, report.careLog60x,
                        (startupOh, simDur, wallDur, ticks, transCount, transSeq, finiteOk, maxOvershoot) =>
                        {
                            report.startupOverhead60xSeconds = startupOh;
                            report.actualSimDuration60xSeconds = simDur;
                            report.actualWallDuration60xSeconds = wallDur;
                            report.achievedSpeedup60x = wallDur > 1e-4f ? simDur / wallDur : 0f;
                            report.tickCount60x = ticks;
                            report.transitionCount60x = transCount;
                            report.transitionSequence60x = transSeq;
                            report.allValuesFiniteAndInBounds = report.allValuesFiniteAndInBounds && finiteOk;
                            report.maxCareTimingOvershoot60xSeconds = maxOvershoot;
                        }, 0.90f, 1.0f);
                }

                if (!cancelRequested)
                {
                    int gridCount = Mathf.RoundToInt(simulatedDurationSeconds) + 1; // 0, 1, ..., T
                    report.scheduledCareActionCount = careSchedule != null ? careSchedule.Count : 0;
                    report.attemptedCareCount1x = report.careLog1x.Count;
                    report.attemptedCareCount60x = report.careLog60x.Count;
                    report.appliedCareCount1x = CountAppliedCare(report.careLog1x);
                    report.appliedCareCount60x = CountAppliedCare(report.careLog60x);
                    report.careExecutionCountValid =
                        report.attemptedCareCount1x == report.scheduledCareActionCount
                        && report.appliedCareCount1x == report.scheduledCareActionCount
                        && report.attemptedCareCount60x == report.scheduledCareActionCount
                        && report.appliedCareCount60x == report.scheduledCareActionCount;

                    bool snapOk1x = RuntimeProfilerStats.ValidateEventSnapshotIntegrity(report.points1x, report.careLog1x, out string notes1x);
                    bool snapOk60x = RuntimeProfilerStats.ValidateEventSnapshotIntegrity(report.points60x, report.careLog60x, out string notes60x);
                    report.eventSnapshotIntegrityValid = snapOk1x && snapOk60x;
                    report.eventSnapshotIntegrityNotes = report.eventSnapshotIntegrityValid
                        ? "1x:ok; 60x:ok"
                        : $"1x:{notes1x}; 60x:{notes60x}";

                    // Event-aware piecewise resampling (never linearly interpolates across discrete care impulses!)
                    report.canonicalGrid1x = RuntimeProfilerStats.ResampleToCanonicalGridEventAware(report.points1x, simulatedDurationSeconds, 1.0f);
                    report.canonicalGrid60x = RuntimeProfilerStats.ResampleToCanonicalGridEventAware(report.points60x, simulatedDurationSeconds, 1.0f);
                    report.error60xVs1x = ComputeRealTimeGridError(report.canonicalGrid1x, report.canonicalGrid60x, gridCount);
                    report.transitionTimeDeltas = ComputeTransitionDeltas(isoSim, report.points1x, report.points60x);
                    report.invalidStateTransitionDetected = report.transitionSequence1x != report.transitionSequence60x;

                    // Genuine rate validation (stricter than >20x): 1x within [0.85, 1.15], 60x within [45.0, 75.0]
                    report.achievedRate1xValid = report.achievedSpeedup1x >= 0.85f && report.achievedSpeedup1x <= 1.15f;
                    report.achievedRate60xValid = report.achievedSpeedup60x >= 45.0f && report.achievedSpeedup60x <= 75.0f;

                    List<string> fails = new List<string>();
                    if (!report.allValuesFiniteAndInBounds) fails.Add("non_finite_or_out_of_bounds_state");
                    if (!report.eventSnapshotIntegrityValid) fails.Add($"event_snapshot_integrity({report.eventSnapshotIntegrityNotes})");
                    if (!report.careExecutionCountValid) fails.Add($"care_count_mismatch(sched={report.scheduledCareActionCount},1x={report.appliedCareCount1x}/{report.attemptedCareCount1x},60x={report.appliedCareCount60x}/{report.attemptedCareCount60x})");
                    if (report.invalidStateTransitionDetected) fails.Add($"fsm_sequence_mismatch(1x='{report.transitionSequence1x}',60x='{report.transitionSequence60x}')");
                    if (!report.achievedRate1xValid) fails.Add($"1x_rate_out_of_range({report.achievedSpeedup1x:F3}x not in [0.85,1.15])");
                    if (!report.achievedRate60xValid) fails.Add($"60x_rate_out_of_range({report.achievedSpeedup60x:F2}x not in [45.0,75.0])");
                    if (!report.error60xVs1x.available || report.error60xVs1x.matchedSampleCount != gridCount) fails.Add($"canonical_grid_incomplete({report.error60xVs1x.matchedSampleCount}/{gridCount})");
                    // Strict original maxAbsError < 0.05 threshold retained!
                    if (report.error60xVs1x.maxAbsError >= 0.05f) fails.Add($"maxAbsError_exceeded_0.05({report.error60xVs1x.maxAbsError:F6})");

                    bool ok = fails.Count == 0;
                    report.failureReasons = ok ? "none" : string.Join("; ", fails);
                    report.verificationStatus = ok ? "PASS" : "FAIL";
                    report.blockedSubtests = string.Empty;
                    report.limitations =
                        "Real-time 1x vs 60x uses PlantSimulation.Update() with Unity Time.deltaTime; 60x frames trigger internal " +
                        "sub-stepping at maxStep=0.25s while 1x steps at frame deltaTime (~0.005-0.016s). Scheduled care is dispatched " +
                        "inside OnSimulationTicked (overshoot bounded by maxStep=0.25s at 60x), recording explicit pre_care and post_care " +
                        "snapshots at identical sim timestamps for event-aware resampling. Offline Euler vs. RK4 solver accuracy is " +
                        "evaluated separately in Scientific 30 Scenario 08 and euler_vs_rk4_comparison.csv.";

                    if (!string.IsNullOrWhiteSpace(outputDirectoryOverride))
                    {
                        RuntimeProfilerStats.ExportRealTime60xReport(report, outputDirectoryOverride);
                    }

                    LastRealTime60xReport = report;
                    lastBenchmarkSummary = $"Real 1x vs 60x ({testLabel}) {report.verificationStatus}: 1x={report.achievedSpeedup1x:F2}x, 60x={report.achievedSpeedup60x:F1}x, MaxErr={report.error60xVs1x.maxAbsError:F5}, RMSE={report.error60xVs1x.rmse:F5}.";
                    OnRealTime60xCompleted?.Invoke(report);
                }
            }
            finally
            {
                if (tempGo != null) Destroy(tempGo);
                if (clonedCfg != null) Destroy(clonedCfg);
                Application.runInBackground = prevRunInBg;
                benchmarkInProgress = false;
                benchmarkStateLabel = cancelRequested ? "Cancelled" : "Complete";
                activeCoroutine = null;
            }
        }

        private IEnumerator RunSingleRealTimePass(
            PlantSimulation sim,
            float timeScale,
            float targetSimSeconds,
            List<RealTimeCareAction> careSchedule,
            string modeLabel,
            List<RealTimeTrajectoryPoint> outPoints,
            List<RealTimeCareExecutionRecord> outCareLog,
            Action<float, float, float, int, int, string, bool, float> onDone,
            float progressStart,
            float progressEnd)
        {
            outPoints.Clear();
            outCareLog.Clear();
            sim.SetPaused(true);
            sim.ResetSimulation(true);
            sim.SetExternalLight(0.72f);
            sim.SetTimeScale(timeScale);

            // Warm up 3 paused frames so startup / coroutine activation overhead is isolated from wallStart
            double startupBegin = Time.realtimeSinceStartupAsDouble;
            for (int w = 0; w < 3; w++)
            {
                yield return null;
            }
            float startupOverheadSec = (float)(Time.realtimeSinceStartupAsDouble - startupBegin);

            double wallStart = 0.0;
            bool wallStarted = false;
            bool allFinite = true;
            int ticks = 0;
            int nextCareIdx = 0;
            float maxOvershoot = 0f;
            bool dispatchingCare = false;

            float maxGrowthBound = sim.Config != null ? sim.Config.maxGrowth : 1.25f;

            outPoints.Add(new RealTimeTrajectoryPoint
            {
                simTimeSeconds = 0f,
                wallTimeSeconds = 0f,
                moisture = sim.Moisture,
                light = sim.LightExposure,
                nutrients = sim.Nutrients,
                health = sim.Health,
                growth = sim.Growth,
                fsmState = sim.CurrentState.ToString(),
                sampleKind = "initial"
            });

            Action<PlantStateSnapshot> onTick = snap =>
            {
                // ApplyWater/ApplyFertilizer/ApplyPrune synchronously re-emit OnSimulationTicked;
                // guard against re-entrancy so care dispatch never recurses or duplicates tick rows.
                if (dispatchingCare) return;

                if (!wallStarted)
                {
                    // Align wall clock strictly with the first simulated tick frame boundary
                    wallStart = Time.realtimeSinceStartupAsDouble - (Time.unscaledDeltaTime);
                    wallStarted = true;
                }

                ticks++;
                float wallNow = (float)Math.Max(0.0, Time.realtimeSinceStartupAsDouble - wallStart);

                if (!IsStateFiniteAndInProjectBounds(snap.moisture, snap.light, snap.nutrients, snap.health, snap.growth, maxGrowthBound))
                {
                    allFinite = false;
                }

                // Check whether one or more scheduled care actions fire on this exact simulation tick
                bool hasCareOnThisTick = careSchedule != null
                    && nextCareIdx < careSchedule.Count
                    && snap.simulationTime >= careSchedule[nextCareIdx].scheduledSimTimeSeconds;

                if (hasCareOnThisTick)
                {
                    // 1. Record explicit PRE-CARE snapshot at the exact simulation timestamp BEFORE any care impulse
                    outPoints.Add(new RealTimeTrajectoryPoint
                    {
                        simTimeSeconds = snap.simulationTime,
                        wallTimeSeconds = wallNow,
                        moisture = snap.moisture,
                        light = snap.light,
                        nutrients = snap.nutrients,
                        health = snap.health,
                        growth = snap.growth,
                        fsmState = snap.state.ToString(),
                        sampleKind = "pre_care"
                    });

                    dispatchingCare = true;
                    try
                    {
                        while (nextCareIdx < careSchedule.Count && snap.simulationTime >= careSchedule[nextCareIdx].scheduledSimTimeSeconds)
                        {
                            RealTimeCareAction act = careSchedule[nextCareIdx];
                            int actionNumber = nextCareIdx + 1;
                            nextCareIdx++; // Advance BEFORE calling Apply* to prevent any re-entrant loop

                            float preM = sim.Moisture;
                            float preL = sim.LightExposure;
                            float preN = sim.Nutrients;
                            float preH = sim.Health;
                            float preG = sim.Growth;
                            string preState = sim.CurrentState.ToString();

                            bool applied = false;
                            if (string.Equals(act.tool, "Water", StringComparison.OrdinalIgnoreCase))
                            {
                                applied = sim.ApplyWater(act.multiplier > 0f ? act.multiplier : 1f);
                            }
                            else if (string.Equals(act.tool, "Fertilize", StringComparison.OrdinalIgnoreCase))
                            {
                                applied = sim.ApplyFertilizer(act.multiplier > 0f ? act.multiplier : 1f);
                            }
                            else if (string.Equals(act.tool, "Prune", StringComparison.OrdinalIgnoreCase))
                            {
                                applied = sim.ApplyPrune();
                            }

                            float overshoot = Mathf.Max(0f, snap.simulationTime - act.scheduledSimTimeSeconds);
                            if (overshoot > maxOvershoot) maxOvershoot = overshoot;
                            outCareLog.Add(new RealTimeCareExecutionRecord
                            {
                                mode = modeLabel,
                                actionIndex = actionNumber,
                                tool = act.tool,
                                scheduledSimTimeSeconds = act.scheduledSimTimeSeconds,
                                actualSimTimeSeconds = snap.simulationTime,
                                overshootSeconds = overshoot,
                                applied = applied,
                                preMoisture = preM,
                                preLight = preL,
                                preNutrients = preN,
                                preHealth = preH,
                                preGrowth = preG,
                                preFsmState = preState,
                                postMoisture = sim.Moisture,
                                postLight = sim.LightExposure,
                                postNutrients = sim.Nutrients,
                                postHealth = sim.Health,
                                postGrowth = sim.Growth,
                                postFsmState = sim.CurrentState.ToString()
                            });
                        }
                    }
                    finally
                    {
                        dispatchingCare = false;
                    }

                    if (!IsStateFiniteAndInProjectBounds(sim.Moisture, sim.LightExposure, sim.Nutrients, sim.Health, sim.Growth, maxGrowthBound))
                    {
                        allFinite = false;
                    }

                    // 2. Record explicit POST-CARE snapshot at the EXACT SAME simulation timestamp AFTER care impulse
                    outPoints.Add(new RealTimeTrajectoryPoint
                    {
                        simTimeSeconds = snap.simulationTime,
                        wallTimeSeconds = wallNow,
                        moisture = sim.Moisture,
                        light = sim.LightExposure,
                        nutrients = sim.Nutrients,
                        health = sim.Health,
                        growth = sim.Growth,
                        fsmState = sim.CurrentState.ToString(),
                        sampleKind = "post_care"
                    });
                }
                else
                {
                    outPoints.Add(new RealTimeTrajectoryPoint
                    {
                        simTimeSeconds = snap.simulationTime,
                        wallTimeSeconds = wallNow,
                        moisture = snap.moisture,
                        light = snap.light,
                        nutrients = snap.nutrients,
                        health = snap.health,
                        growth = snap.growth,
                        fsmState = snap.state.ToString(),
                        sampleKind = "tick"
                    });
                }
            };

            sim.OnSimulationTicked += onTick;
            try
            {
                wallStart = Time.realtimeSinceStartupAsDouble;
                wallStarted = true;
                sim.SetPaused(false);
                while (!cancelRequested && sim.SimulationTime < targetSimSeconds)
                {
                    float frac = Mathf.Clamp01(sim.SimulationTime / targetSimSeconds);
                    benchmarkProgress01 = Mathf.Lerp(progressStart, progressEnd, frac);
                    yield return null;
                }
                sim.SetPaused(true);
            }
            finally
            {
                sim.OnSimulationTicked -= onTick;
            }

            float wallDur = (float)Math.Max(0.0, Time.realtimeSinceStartupAsDouble - wallStart);
            List<string> states = new List<string> { "Seedling" };
            for (int i = 0; i < sim.TransitionLog.Count; i++)
            {
                states.Add(sim.TransitionLog[i].toState.ToString());
            }
            onDone(startupOverheadSec, sim.SimulationTime, wallDur, ticks, sim.TransitionLog.Count, string.Join(" -> ", states), allFinite, maxOvershoot);
        }

        private static bool IsStateFiniteAndInProjectBounds(
            float moisture,
            float light,
            float nutrients,
            float health,
            float growth,
            float maxGrowthBound)
        {
            if (float.IsNaN(moisture) || float.IsInfinity(moisture)
                || float.IsNaN(light) || float.IsInfinity(light)
                || float.IsNaN(nutrients) || float.IsInfinity(nutrients)
                || float.IsNaN(health) || float.IsInfinity(health)
                || float.IsNaN(growth) || float.IsInfinity(growth))
            {
                return false;
            }

            // M, L, N, H are normalized [0, 1]; Growth may legitimately exceed 1.0 up to config.maxGrowth (1.25)
            if (moisture < -1e-4f || moisture > 1.0001f) return false;
            if (light < -1e-4f || light > 1.0001f) return false;
            if (nutrients < -1e-4f || nutrients > 1.0001f) return false;
            if (health < -1e-4f || health > 1.0001f) return false;
            if (growth < -1e-4f || growth > Mathf.Max(1.0f, maxGrowthBound) + 1e-3f) return false;
            return true;
        }

        private static int CountAppliedCare(List<RealTimeCareExecutionRecord> log)
        {
            if (log == null) return 0;
            int n = 0;
            for (int i = 0; i < log.Count; i++)
            {
                if (log[i].applied) n++;
            }
            return n;
        }

        private static List<RealTimeTrajectoryPoint> ResampleToCanonicalGrid(
            List<RealTimeTrajectoryPoint> raw,
            float durationSec,
            float stepSec)
        {
            return RuntimeProfilerStats.ResampleToCanonicalGridEventAware(raw, durationSec, stepSec);
        }

        private static BenchmarkNumericalErrorMetrics ComputeRealTimeGridError(
            List<RealTimeTrajectoryPoint> ref1x,
            List<RealTimeTrajectoryPoint> comp60x,
            int expectedCount)
        {
            int n = Math.Min(ref1x.Count, comp60x.Count);
            double sseM = 0, sseL = 0, sseN = 0, sseH = 0, sseG = 0;
            float maxM = 0, maxL = 0, maxN = 0, maxH = 0, maxG = 0, maxAbs = 0;

            for (int i = 0; i < n; i++)
            {
                RealTimeTrajectoryPoint r = ref1x[i];
                RealTimeTrajectoryPoint c = comp60x[i];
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
            }

            double totalSse = sseM + sseL + sseN + sseH + sseG;
            int denom = n * 5;
            return new BenchmarkNumericalErrorMetrics
            {
                available = n == expectedCount && n > 0,
                canonicalGridOnly = true,
                referenceLabel = "RealTime_1x_Update_Ref",
                referenceDtSeconds = 0f,
                comparisonDtSeconds = 0.25f,
                matchedSampleCount = n,
                aggregateDenominator = denom,
                maxAbsError = maxAbs,
                rmse = denom > 0 ? (float)Math.Sqrt(totalSse / denom) : 0f,
                sse = (float)totalSse,
                maxErrorMoisture = maxM,
                maxErrorLight = maxL,
                maxErrorNutrients = maxN,
                maxErrorHealth = maxH,
                maxErrorGrowth = maxG,
                rmseMoisture = n > 0 ? (float)Math.Sqrt(sseM / n) : 0f,
                rmseLight = n > 0 ? (float)Math.Sqrt(sseL / n) : 0f,
                rmseNutrients = n > 0 ? (float)Math.Sqrt(sseN / n) : 0f,
                rmseHealth = n > 0 ? (float)Math.Sqrt(sseH / n) : 0f,
                rmseGrowth = n > 0 ? (float)Math.Sqrt(sseG / n) : 0f,
                sseMoisture = (float)sseM,
                sseLight = (float)sseL,
                sseNutrients = (float)sseN,
                sseHealth = (float)sseH,
                sseGrowth = (float)sseG
            };
        }

        private static string ComputeTransitionDeltas(
            PlantSimulation _,
            List<RealTimeTrajectoryPoint> pts1x,
            List<RealTimeTrajectoryPoint> pts60x)
        {
            Dictionary<string, float> first1x = ExtractFirstStateTimes(pts1x);
            Dictionary<string, float> first60x = ExtractFirstStateTimes(pts60x);
            List<string> deltas = new List<string>();
            foreach (KeyValuePair<string, float> kv in first1x)
            {
                if (kv.Key == "Seedling") continue;
                if (first60x.TryGetValue(kv.Key, out float t60))
                {
                    float diff = t60 - kv.Value;
                    deltas.Add($"{kv.Key}:{diff:+0.000;-0.000;0.000}s(1x@{kv.Value:F2}s,60x@{t60:F2}s)");
                }
            }
            return deltas.Count > 0 ? string.Join("; ", deltas) : "none";
        }

        private static Dictionary<string, float> ExtractFirstStateTimes(List<RealTimeTrajectoryPoint> pts)
        {
            Dictionary<string, float> map = new Dictionary<string, float>();
            for (int i = 0; i < pts.Count; i++)
            {
                if (!map.ContainsKey(pts[i].fsmState))
                {
                    map[pts[i].fsmState] = pts[i].simTimeSeconds;
                }
            }
            return map;
        }

        public static void ApplyCommonScalingCameraPose(Camera cam)
        {
            if (cam == null) return;
            cam.fieldOfView = 42f;
            cam.transform.position = new Vector3(0f, 4.15f, -7.25f);
            cam.transform.LookAt(new Vector3(0f, 0.55f, 0.0f));
        }

        private static Material FindSceneFloorMaterial()
        {
            string[] candidates = { "GreenhouseFloor", "GardenGround" };
            for (int i = 0; i < candidates.Length; i++)
            {
                GameObject go = GameObject.Find(candidates[i]);
                if (go != null)
                {
                    Renderer r = go.GetComponent<Renderer>();
                    if (r != null && r.sharedMaterial != null) return r.sharedMaterial;
                }
            }
            return null;
        }

        private static float ResolveGardenGroundSupportY()
        {
            GameObject ground = GameObject.Find("GardenGround");
            if (ground != null)
            {
                Renderer r = ground.GetComponent<Renderer>();
                if (r != null) return r.bounds.max.y;
            }
            GameObject ghFloor = GameObject.Find("GreenhouseFloor");
            if (ghFloor != null)
            {
                Renderer r = ghFloor.GetComponent<Renderer>();
                if (r != null) return r.bounds.max.y;
            }
            return 0.0f;
        }

        private static void FindScenePotAndSoilMaterials(out Material potMat, out Material soilMat)
        {
            potMat = null;
            soilMat = null;
            GameObject pb = GameObject.Find("PotBody");
            if (pb != null)
            {
                Renderer r = pb.GetComponent<Renderer>();
                if (r != null) potMat = r.sharedMaterial;
            }
            GameObject ps = GameObject.Find("PlantSoil");
            if (ps != null)
            {
                Renderer r = ps.GetComponent<Renderer>();
                if (r != null) soilMat = r.sharedMaterial;
            }
        }

        private void SpawnScalingPlants(
            string runId,
            int count,
            string lodMode,
            List<(PlantConfig cfg, SpeciesGeometryProfile profile, PlantSpeciesArchetype archetype, Material[] materials)> speciesTemplates,
            Material potMaterial,
            Material soilMaterial,
            float supportY,
            Camera cam,
            List<GameObject> spawnedRigs,
            List<PlantConfig> clonedConfigs,
            out int plantVertices,
            out int plantTriangles,
            out int potVertices,
            out int potTriangles,
            out int soilVertices,
            out int soilTriangles,
            out string lodDistribution,
            out List<PotPlacementRecord> placements)
        {
            plantVertices = 0;
            plantTriangles = 0;
            potVertices = 0;
            potTriangles = 0;
            soilVertices = 0;
            soilTriangles = 0;
            placements = new List<PotPlacementRecord>(count);

            int cols = count <= 1 ? 1 : 3;
            int rows = Mathf.CeilToInt((float)count / cols);
            const float spacingX = 1.25f;
            const float spacingZ = 1.25f;
            float rimClearance = count > 1 ? (spacingX - 2f * OpenPotPresentation.DefaultOuterRimRadius) : -1f;

            Dictionary<int, int> lodCounts = new Dictionary<int, int>();

            for (int i = 0; i < count; i++)
            {
                int r = i / cols;
                int c = i % cols;
                float x = (c - (cols - 1) * 0.5f) * spacingX;
                float z = (r - (rows - 1) * 0.5f) * spacingZ;

                var tpl = speciesTemplates[i % speciesTemplates.Count];

                // 1. Spawn dedicated open terracotta pot + recessed soil seated flush on GardenGround (supportY)
                Vector3 potSupportPos = new Vector3(x, supportY, z);
                GameObject potRoot = OpenPotPresentation.CreateOpenPotAssembly(
                    $"__ScalingBenchPot_{i}__",
                    null,
                    potSupportPos,
                    potMaterial,
                    soilMaterial,
                    addColliders: false,
                    out Renderer soilRenderer,
                    out float soilSurfaceY,
                    out _,
                    out string potSourceType);
                potRoot.hideFlags = HideFlags.HideAndDontSave;
                spawnedRigs.Add(potRoot);

                // 2. Spawn procedural plant rooted directly on the pot's recessed soil center
                PlantConfig cfgClone = Object.Instantiate(tpl.cfg);
                cfgClone.hideFlags = HideFlags.HideAndDontSave;
                clonedConfigs.Add(cfgClone);

                GameObject go = new GameObject($"__ScalingBenchPlant_{i}__");
                go.hideFlags = HideFlags.None;
                go.transform.position = new Vector3(x, soilSurfaceY, z);

                go.AddComponent<MeshFilter>();
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                if (tpl.materials != null && tpl.materials.Length > 0)
                {
                    mr.sharedMaterials = tpl.materials;
                }

                PlantSimulation sim = go.AddComponent<PlantSimulation>();
                sim.SetConfig(cfgClone, resetState: true);
                sim.SetBaselineMode(false);
                // Comparable full Blooming developmental stage across all plants so geometry workload is rich and consistent
                sim.ConfigureScenarioState(0.60f, 0.72f, 0.65f, 0.96f, 0.92f);
                sim.SetExternalLight(0.72f);
                sim.SetTimeScale(1f);
                sim.SetPaused(false);

                ProceduralPlantMesh mesh = go.AddComponent<ProceduralPlantMesh>();
                mesh.SetSimulation(sim);
                if (tpl.profile != null)
                {
                    mesh.SetSpeciesProfile(tpl.profile);
                }
                else
                {
                    mesh.SetSpecies(tpl.archetype);
                }

                if (lodAdapter != null && lodAdapter.SupportsLodControl)
                {
                    lodAdapter.SetLodOverride(mesh, lodMode == "LOD0_Forced" ? 0 : -1);
                }

                mesh.RebuildMeshNow();

                Transform potBodyTf = potRoot.transform.Find("PotBody");
                GameObject potBodyGo = potBodyTf != null ? potBodyTf.gameObject : potRoot;
                GameObject soilGo = soilRenderer != null ? soilRenderer.gameObject : null;

                PotPlacementRecord placement = OpenPotPresentation.EvaluatePlacement(
                    runId,
                    $"Scaling_{count}p",
                    go,
                    potBodyGo,
                    soilGo,
                    supportY,
                    rimClearance,
                    cam,
                    potSourceType);
                placements.Add(placement);

                plantVertices += placement.plantVertices;
                plantTriangles += placement.plantTriangles;
                potVertices += placement.potVertices;
                potTriangles += placement.potTriangles;
                soilVertices += placement.soilVertices;
                soilTriangles += placement.soilTriangles;

                if (lodAdapter != null && lodAdapter.SupportsLodControl)
                {
                    int lvl = lodAdapter.GetCurrentLodLevel(mesh);
                    lodCounts[lvl] = lodCounts.TryGetValue(lvl, out int cur) ? cur + 1 : 1;
                }

                spawnedRigs.Add(go);
            }

            if (lodCounts.Count == 0)
            {
                lodDistribution = "N/A (CurrentGeometry_PreM2)";
            }
            else
            {
                List<string> parts = new List<string>();
                foreach (KeyValuePair<int, int> kv in lodCounts)
                {
                    parts.Add($"LOD{kv.Key}:{kv.Value}");
                }
                lodDistribution = string.Join(";", parts);
            }
        }

        private static int CountVisibleSpawnedPlants(Camera cam, List<GameObject> spawnedRigs)
        {
            if (cam == null || spawnedRigs == null || spawnedRigs.Count == 0) return 0;
            Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
            int visible = 0;
            for (int i = 0; i < spawnedRigs.Count; i++)
            {
                GameObject go = spawnedRigs[i];
                if (go == null || go.GetComponent<ProceduralPlantMesh>() == null) continue;
                Renderer mr = go.GetComponent<Renderer>();
                if (mr != null && GeometryUtility.TestPlanesAABB(planes, mr.bounds))
                {
                    visible++;
                }
            }
            return visible;
        }

        private static void CleanupSpawnedPlants(List<GameObject> spawnedRigs, List<PlantConfig> clonedConfigs)
        {
            for (int i = 0; i < spawnedRigs.Count; i++)
            {
                GameObject go = spawnedRigs[i];
                if (go == null) continue;
                // Only destroy owned procedural plant meshes here; OpenPotRuntimeMeshBinder releases its own meshes in OnDestroy
                if (go.GetComponent<ProceduralPlantMesh>() != null)
                {
                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        Mesh m = mf.sharedMesh;
                        mf.sharedMesh = null;
                        if (Application.isPlaying) Destroy(m);
                        else DestroyImmediate(m);
                    }
                }
                go.SetActive(false);
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }
            spawnedRigs.Clear();

            for (int i = 0; i < clonedConfigs.Count; i++)
            {
                if (clonedConfigs[i] == null) continue;
                if (Application.isPlaying) Destroy(clonedConfigs[i]);
                else DestroyImmediate(clonedConfigs[i]);
            }
            clonedConfigs.Clear();
        }

        private void RefreshSceneGeometryCounts()
        {
            ProceduralPlantMesh[] meshes = FindObjectsByType<ProceduralPlantMesh>();
            int activeCount = 0;
            int verts = 0;
            int tris = 0;
            for (int i = 0; i < meshes.Length; i++)
            {
                ProceduralPlantMesh m = meshes[i];
                if (m == null || !m.isActiveAndEnabled) continue;
                activeCount++;
                verts += m.VertexCount;
                tris += m.TriangleCount;
            }
            cachedPlantCount = activeCount;
            cachedTotalVertices = verts;
            cachedTotalTriangles = tris;
            cachedLodSummary = lodAdapter != null && lodAdapter.SupportsLodControl && liveProceduralMesh != null
                ? $"LOD{lodAdapter.GetCurrentLodLevel(liveProceduralMesh)}"
                : "N/A (Pre-M2)";
        }

        private void ResolveReferences()
        {
            if (liveSimulation == null) liveSimulation = FindAnyObjectByType<PlantSimulation>();
            if (liveProceduralMesh == null) liveProceduralMesh = FindAnyObjectByType<ProceduralPlantMesh>();
            if (mainCamera == null) mainCamera = Camera.main;
        }
    }
}
