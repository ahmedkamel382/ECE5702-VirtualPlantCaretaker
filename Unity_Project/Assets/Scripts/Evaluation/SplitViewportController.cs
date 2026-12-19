using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using Object = UnityEngine.Object;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Machine-readable care synchronization record proving identical requested care actions,
    /// matched simulation timestamps, and independent model responses in Split View.
    /// </summary>
    [Serializable]
    public struct SplitCareSyncEvent
    {
        public int eventIndex;
        public string source;
        public string tool;
        public float requestedMultiplier;
        public float simTimeProposed;
        public float simTimeBaseline;
        public float wallTimeUnscaled;
        public bool proposedApplied;
        public bool baselineApplied;
        public float proposedMoistureAfter;
        public float baselineMoistureAfter;
        public float proposedHealthAfter;
        public float baselineHealthAfter;
        public float proposedLightTarget;
        public float baselineLightTarget;
        public string notes;
    }

    /// <summary>
    /// Synchronized Lecture-6 Camera.rect side-by-side comparison mode:
    ///   LEFT  viewport [0.0, 0.5] : Proposed Coupled ODE Plant Model
    ///   RIGHT viewport [0.5, 1.0] : Controlled Fixed/Unregulated Baseline Model
    /// Guarantees matched starting conditions, identical external care &amp; lighting inputs
    /// (across HUD buttons, Spacebar, Left-viewport direct clicks, Right-viewport direct clicks,
    /// and Grow Lamp toggles), equivalent environmental visuals (pot, soil wetness MPB, grow lamp),
    /// synced camera orbit/zoom/FOV, zero audio/lighting duplication, zero cross-contamination,
    /// and complete state restoration on disable, destroy, or repeated toggling.
    /// Owned by Member 5 (Evaluation, Split-Viewport &amp; UI).
    /// </summary>
    public class SplitViewportController : MonoBehaviour
    {
        private static readonly Vector3 BaselineRigOffset = new Vector3(40f, 0f, 0f);
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Scene Links")]
        [SerializeField] private PlantSimulation proposedSimulation;
        [SerializeField] private ProceduralPlantMesh proposedMesh;
        [SerializeField] private Camera primaryCamera;
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private GardenInteractionController interactionController;
        [SerializeField] private GardenAudioManager audioManager;

        private bool isSplitActive;

        // Saved single-view restoration state
        private Rect savedCameraRect;
        private float savedCameraFov;
        private Vector3 savedCameraPos;
        private Quaternion savedCameraRot;
        private bool savedProposedBaselineMode;
        private bool savedProposedPaused;
        private float savedProposedTimeScale;

        // Runtime-owned right-viewport comparison rig (destroyed cleanly on disable)
        private GameObject comparisonRoot;
        private Camera baselineCamera;
        private PlantSimulation baselineSimulation;
        private BaselinePlantModel baselineModel;
        private ProceduralPlantMesh baselineMesh;
        private PlantConfig clonedBaselineConfig;
        private Renderer baselineSoilRenderer;
        private MaterialPropertyBlock baselineSoilMpb;
        private Renderer sourceLampBulbRenderer;
        private Renderer baselineLampBulbRenderer;
        private MaterialPropertyBlock baselineLampBulbMpb;
        private Light sourceGrowLampLight;
        private Light baselineGrowLampLight;
        private bool hasSavedCameraState;

        // Interaction mirroring & audit telemetry
        private int lastObservedInteractionAttempts;
        private bool suppressDirectMirrorOnce;
        private Func<Vector2, bool> pointerOverUiCheck;
        private readonly List<SplitCareSyncEvent> careEventLog = new List<SplitCareSyncEvent>(64);

        public bool IsSplitActive => isSplitActive;
        public PlantSimulation ProposedSimulation => proposedSimulation;
        public PlantSimulation BaselineSimulation => baselineSimulation;
        public ProceduralPlantMesh ProposedMesh => proposedMesh;
        public ProceduralPlantMesh BaselineMesh => baselineMesh;
        public Camera ProposedCamera => primaryCamera;
        public Camera BaselineCamera => baselineCamera;
        public IReadOnlyList<SplitCareSyncEvent> CareEventLog => careEventLog;

        public event Action<bool> OnSplitViewChanged;
        public event Action<SplitCareSyncEvent> OnSynchronizedCareLogged;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnDisable()
        {
            if (isSplitActive)
            {
                DisableSplitView();
            }
            else
            {
                CleanupComparisonRig();
            }
        }

        private void OnDestroy()
        {
            if (isSplitActive)
            {
                DisableSplitView();
            }
            else
            {
                CleanupComparisonRig();
            }
        }

        public void ConfigureLinks(
            PlantSimulation targetProposedSim,
            ProceduralPlantMesh targetProposedMesh,
            Camera targetPrimaryCamera,
            DayNightCycle targetDayNight)
        {
            proposedSimulation = targetProposedSim;
            proposedMesh = targetProposedMesh;
            primaryCamera = targetPrimaryCamera;
            dayNightCycle = targetDayNight;
        }

        public void ConfigureInteractionLinks(
            GardenInteractionController targetInteraction,
            GardenAudioManager targetAudio,
            Func<Vector2, bool> targetUiCheck = null)
        {
            interactionController = targetInteraction;
            audioManager = targetAudio;
            if (targetUiCheck != null) pointerOverUiCheck = targetUiCheck;
        }

        public void RegisterPointerOverUICheck(Func<Vector2, bool> check)
        {
            pointerOverUiCheck = check;
        }

        public void ClearCareEventLog()
        {
            careEventLog.Clear();
        }

        public bool ToggleSplitView()
        {
            if (isSplitActive)
            {
                DisableSplitView();
                return false;
            }
            return EnableSplitView();
        }

        public bool EnableSplitView()
        {
            if (isSplitActive)
            {
                return true;
            }

            ResolveReferences();
            if (interactionController != null && interactionController.SelectedPlant != null)
            {
                proposedSimulation = interactionController.SelectedPlant;
                proposedMesh = proposedSimulation.GetComponent<ProceduralPlantMesh>();
            }
            if (proposedSimulation == null || primaryCamera == null)
            {
                Debug.LogWarning("[SplitViewportController] Cannot enable split-viewport: missing PlantSimulation or Main Camera.");
                return false;
            }

            try
            {
                // Save original single-view state for exact restoration
                savedCameraRect = primaryCamera.rect;
                savedCameraFov = primaryCamera.fieldOfView;
                savedCameraPos = primaryCamera.transform.position;
                savedCameraRot = primaryCamera.transform.rotation;
                hasSavedCameraState = true;

                savedProposedBaselineMode = proposedSimulation.UseBaselineMode;
                savedProposedPaused = proposedSimulation.IsPaused;
                savedProposedTimeScale = proposedSimulation.TimeScale;

                // Ensure left plant runs the Proposed ODE model
                proposedSimulation.SetBaselineMode(false);

                BuildIsolatedBaselineRig();

                // Configure Lecture 6 dual viewports: Left [0.0, 0.5], Right [0.5, 1.0]
                primaryCamera.rect = new Rect(0f, 0f, 0.5f, 1f);
                baselineCamera.rect = new Rect(0.5f, 0f, 0.5f, 1f);
                SyncCameraTransformAndProjection();
                SyncSimulationEnvironment();
                SyncBaselineVisuals();

                lastObservedInteractionAttempts = interactionController != null ? interactionController.TotalInteractionAttempts : 0;
                suppressDirectMirrorOnce = false;

                isSplitActive = true;
                OnSplitViewChanged?.Invoke(true);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SplitViewportController] Failed to enable split view; restoring state: {ex.Message}");
                DisableSplitView();
                return false;
            }
        }

        public void DisableSplitView()
        {
            bool wasActive = isSplitActive;
            isSplitActive = false;

            CleanupComparisonRig();

            if (primaryCamera != null && hasSavedCameraState)
            {
                primaryCamera.rect = savedCameraRect;
                primaryCamera.fieldOfView = savedCameraFov;
                primaryCamera.transform.position = savedCameraPos;
                primaryCamera.transform.rotation = savedCameraRot;
            }
            else if (primaryCamera != null)
            {
                primaryCamera.rect = new Rect(0f, 0f, 1f, 1f);
            }

            if (proposedSimulation != null && hasSavedCameraState)
            {
                proposedSimulation.SetBaselineMode(savedProposedBaselineMode);
                proposedSimulation.SetTimeScale(savedProposedTimeScale);
                proposedSimulation.SetPaused(savedProposedPaused);
            }

            hasSavedCameraState = false;
            if (wasActive)
            {
                OnSplitViewChanged?.Invoke(false);
            }
        }

        /// <summary>
        /// Resets both Proposed (left) and Baseline (right) plants to identical deterministic
        /// starting biological conditions from their shared PlantConfig parameters.
        /// </summary>
        public void ResetBothToMatchedInitialState()
        {
            if (proposedSimulation != null)
            {
                proposedSimulation.SetBaselineMode(false);
                proposedSimulation.ResetSimulation(true);
            }
            if (baselineSimulation != null)
            {
                baselineSimulation.SetBaselineMode(true);
                baselineSimulation.ResetSimulation(true);
            }
            SyncSimulationEnvironment();
            SyncBaselineVisuals();
            proposedMesh?.RebuildMeshNow();
            baselineMesh?.RebuildMeshNow();
        }

        /// <summary>
        /// Unified synchronized care dispatcher guaranteeing identical requested actions,
        /// matched simulation timestamps, single audio feedback (zero duplication), and
        /// machine-readable event logging for both Proposed and Baseline models.
        /// </summary>
        public (bool proposedApplied, bool baselineApplied) ApplySynchronizedCare(
            CareTool tool,
            string source = "HUD",
            float multiplier = 1f,
            bool playAudioFeedback = true)
        {
            ResolveReferences();
            bool pApplied = false;
            bool bApplied = false;
            string note = string.Empty;

            switch (tool)
            {
                case CareTool.Water:
                    pApplied = proposedSimulation != null && proposedSimulation.ApplyWater(multiplier);
                    bApplied = isSplitActive && baselineSimulation != null && baselineSimulation.ApplyWater(multiplier);
                    if (playAudioFeedback) audioManager?.PlayWaterSfx();
                    break;

                case CareTool.Fertilize:
                    pApplied = proposedSimulation != null && proposedSimulation.ApplyFertilizer(multiplier);
                    bApplied = isSplitActive && baselineSimulation != null && baselineSimulation.ApplyFertilizer(multiplier);
                    if (playAudioFeedback) audioManager?.PlayFertilizeSfx();
                    break;

                case CareTool.Prune:
                    pApplied = proposedSimulation != null && proposedSimulation.ApplyPrune();
                    bApplied = isSplitActive && baselineSimulation != null && baselineSimulation.ApplyPrune();
                    if (playAudioFeedback) audioManager?.PlayPruneSfx();
                    break;

                case CareTool.ToggleGrowLamp:
                    if (dayNightCycle != null)
                    {
                        bool lampOn = dayNightCycle.ToggleGrowLamp();
                        SyncSimulationEnvironment();
                        SyncBaselineVisuals();
                        pApplied = true;
                        bApplied = isSplitActive;
                        if (playAudioFeedback) audioManager?.PlayLampToggleSfx(lampOn);
                        note = lampOn ? "GrowLamp=ON" : "GrowLamp=OFF";
                    }
                    break;
            }

            if (interactionController != null)
            {
                lastObservedInteractionAttempts = interactionController.TotalInteractionAttempts;
            }

            RecordCareSyncEvent(source, tool, multiplier, pApplied, bApplied, note);
            SyncBaselineVisuals();
            return (pApplied, bApplied);
        }

        public (bool proposedApplied, bool baselineApplied) ApplySynchronizedWater(float multiplier = 1f)
            => ApplySynchronizedCare(CareTool.Water, "HUD", multiplier, playAudioFeedback: true);

        public (bool proposedApplied, bool baselineApplied) ApplySynchronizedFertilize(float multiplier = 1f)
            => ApplySynchronizedCare(CareTool.Fertilize, "HUD", multiplier, playAudioFeedback: true);

        public (bool proposedApplied, bool baselineApplied) ApplySynchronizedPrune()
            => ApplySynchronizedCare(CareTool.Prune, "HUD", 1f, playAudioFeedback: true);

        public (bool proposedApplied, bool baselineApplied) ApplySynchronizedGrowLampToggle()
            => ApplySynchronizedCare(CareTool.ToggleGrowLamp, "HUD", 1f, playAudioFeedback: true);

        public void SetSynchronizedTimeScale(float scale)
        {
            proposedSimulation?.SetTimeScale(scale);
            if (isSplitActive) baselineSimulation?.SetTimeScale(scale);
        }

        public void SetSynchronizedPaused(bool paused)
        {
            proposedSimulation?.SetPaused(paused);
            if (isSplitActive) baselineSimulation?.SetPaused(paused);
        }

        public void SetSynchronizedExternalLight(float light01)
        {
            proposedSimulation?.SetExternalLight(light01);
            if (isSplitActive) baselineSimulation?.SetExternalLight(light01);
        }

        /// <summary>
        /// Advances both simulations by an identical deterministic step dt (useful for automated
        /// side-by-side overwatering divergence verification).
        /// </summary>
        public void StepBothDeterministically(float dtSeconds)
        {
            if (proposedSimulation != null) proposedSimulation.StepSimulation(dtSeconds);
            if (isSplitActive && baselineSimulation != null) baselineSimulation.StepSimulation(dtSeconds);
            SyncBaselineVisuals();
        }

        /// <summary>
        /// Synchronizes a click inside the Right Viewport (x >= Screen.width * 0.5f) by raycasting
        /// baselineCamera against the isolated baseline rig and routing any valid plant/pot/soil/lamp
        /// hit to BOTH compared models identically. Returns true if a valid right-viewport hit occurred.
        /// </summary>
        public bool TryHandleRightViewportClick(Vector2 screenPosition, string source = "RightViewportClick")
        {
            if (!isSplitActive || baselineCamera == null) return false;
            if (screenPosition.x < Screen.width * 0.5f) return false;
            if (pointerOverUiCheck != null && pointerOverUiCheck(screenPosition)) return false;

            Ray ray = baselineCamera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 35f))
            {
                string hitName = hit.collider != null ? hit.collider.gameObject.name : string.Empty;
                bool hitLamp = hitName.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hitPlantOrPot = hitName.IndexOf("Plant", StringComparison.OrdinalIgnoreCase) >= 0
                                     || hitName.IndexOf("Pot", StringComparison.OrdinalIgnoreCase) >= 0
                                     || hitName.IndexOf("Soil", StringComparison.OrdinalIgnoreCase) >= 0;

                if (hitLamp)
                {
                    ApplySynchronizedCare(CareTool.ToggleGrowLamp, source, 1f, playAudioFeedback: true);
                    return true;
                }
                if (hitPlantOrPot)
                {
                    CareTool tool = interactionController != null ? interactionController.ActiveTool : CareTool.Water;
                    ApplySynchronizedCare(tool, source, 1f, playAudioFeedback: true);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Same-frame mirror inspecting Member 3's public GardenInteractionController telemetry
        /// (TotalInteractionAttempts &amp; LastFeedbackMessage) without modifying Member 3's script.
        /// Whenever Spacebar, Digit4, or a Left-viewport mouse raycast applies a tool to Proposed,
        /// the identical care request is applied to Baseline on the exact same frame &amp; sim time.
        /// </summary>
        public void SynchronizeDirectInteractionMirror(string sourceOverride = "DirectInteractionMirror")
        {
            if (!isSplitActive || interactionController == null || baselineSimulation == null)
            {
                return;
            }

            int currentAttempts = interactionController.TotalInteractionAttempts;
            if (currentAttempts <= lastObservedInteractionAttempts)
            {
                return;
            }

            lastObservedInteractionAttempts = currentAttempts;
            if (suppressDirectMirrorOnce)
            {
                suppressDirectMirrorOnce = false;
                return;
            }

            string msg = interactionController.LastFeedbackMessage ?? string.Empty;
            if (msg.IndexOf("Missed target", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return; // Missed click on sky/ground -> neither model receives care
            }

            if (msg.IndexOf("Watered plant", StringComparison.OrdinalIgnoreCase) >= 0
                || msg.IndexOf("saturated (overwatering", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool bApplied = baselineSimulation.ApplyWater(1f);
                bool pApplied = msg.IndexOf("Watered plant", StringComparison.OrdinalIgnoreCase) >= 0;
                RecordCareSyncEvent(sourceOverride, CareTool.Water, 1f, pApplied, bApplied, "Mirrored from GardenInteractionController (same frame, 0 dup audio/VFX)");
                return;
            }

            if (msg.IndexOf("Applied fertilizer", StringComparison.OrdinalIgnoreCase) >= 0
                || msg.IndexOf("Nutrients already saturated", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool bApplied = baselineSimulation.ApplyFertilizer(1f);
                bool pApplied = msg.IndexOf("Applied fertilizer", StringComparison.OrdinalIgnoreCase) >= 0;
                RecordCareSyncEvent(sourceOverride, CareTool.Fertilize, 1f, pApplied, bApplied, "Mirrored from GardenInteractionController (same frame, 0 dup audio/VFX)");
                return;
            }

            if (msg.IndexOf("Pruned", StringComparison.OrdinalIgnoreCase) >= 0
                || msg.IndexOf("already healthy", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool bApplied = baselineSimulation.ApplyPrune();
                bool pApplied = msg.IndexOf("Pruned", StringComparison.OrdinalIgnoreCase) >= 0;
                RecordCareSyncEvent(sourceOverride, CareTool.Prune, 1f, pApplied, bApplied, "Mirrored from GardenInteractionController (same frame, 0 dup audio/VFX)");
                return;
            }

            if (msg.IndexOf("Grow Lamp", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SyncSimulationEnvironment();
                SyncBaselineVisuals();
                RecordCareSyncEvent(sourceOverride, CareTool.ToggleGrowLamp, 1f, true, true, msg);
            }
        }

        private void LateUpdate()
        {
            if (!isSplitActive || primaryCamera == null || baselineCamera == null)
            {
                return;
            }

            // Enforce stable viewport boundaries even after runtime window resizes
            if (primaryCamera.rect != new Rect(0f, 0f, 0.5f, 1f))
            {
                primaryCamera.rect = new Rect(0f, 0f, 0.5f, 1f);
            }
            if (baselineCamera.rect != new Rect(0.5f, 0f, 0.5f, 1f))
            {
                baselineCamera.rect = new Rect(0.5f, 0f, 0.5f, 1f);
            }

            // Mirror any same-frame direct GardenInteractionController care action (Spacebar / Left-viewport click / Digit4)
            SynchronizeDirectInteractionMirror("DirectInteractionMirror");

#if ENABLE_INPUT_SYSTEM
            // Support direct clicking on the Right Viewport's Baseline plant/pot/lamp -> applies synced care to BOTH
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Vector2 mousePos = mouse.position.ReadValue();
                if (mousePos.x >= Screen.width * 0.5f)
                {
                    TryHandleRightViewportClick(mousePos, "RightViewportClick");
                }
            }
#endif

            SyncCameraTransformAndProjection();
            SyncSimulationEnvironment();
            SyncBaselineVisuals();
        }

        private void RecordCareSyncEvent(
            string source,
            CareTool tool,
            float multiplier,
            bool proposedApplied,
            bool baselineApplied,
            string notes)
        {
            SplitCareSyncEvent evt = new SplitCareSyncEvent
            {
                eventIndex = careEventLog.Count + 1,
                source = source ?? string.Empty,
                tool = tool.ToString(),
                requestedMultiplier = multiplier,
                simTimeProposed = proposedSimulation != null ? proposedSimulation.SimulationTime : 0f,
                simTimeBaseline = baselineSimulation != null ? baselineSimulation.SimulationTime : 0f,
                wallTimeUnscaled = Time.unscaledTime,
                proposedApplied = proposedApplied,
                baselineApplied = baselineApplied,
                proposedMoistureAfter = proposedSimulation != null ? proposedSimulation.Moisture : 0f,
                baselineMoistureAfter = baselineSimulation != null ? baselineSimulation.Moisture : 0f,
                proposedHealthAfter = proposedSimulation != null ? proposedSimulation.Health : 0f,
                baselineHealthAfter = baselineSimulation != null ? baselineSimulation.Health : 0f,
                proposedLightTarget = proposedSimulation != null ? proposedSimulation.TargetExternalLight : 0f,
                baselineLightTarget = baselineSimulation != null ? baselineSimulation.TargetExternalLight : 0f,
                notes = notes ?? string.Empty
            };
            careEventLog.Add(evt);
            OnSynchronizedCareLogged?.Invoke(evt);
        }

        private void BuildIsolatedBaselineRig()
        {
            CleanupComparisonRig();

            comparisonRoot = new GameObject("__SplitViewportBaselineRig__");
            comparisonRoot.hideFlags = HideFlags.DontSave;
            comparisonRoot.transform.position = BaselineRigOffset;

            // Duplicate ground & pedestal/bench visuals cleanly using shared existing materials
            CloneVisualPrimitive("GardenGround", comparisonRoot.transform, addBoxCollider: false);
            CloneVisualPrimitive("GreenhouseFloor", comparisonRoot.transform, addBoxCollider: false);
            CloneVisualPrimitive("GardenPedestal", comparisonRoot.transform, addBoxCollider: false);
            CloneVisualPrimitive("BenchTop", comparisonRoot.transform, addBoxCollider: false);

            // Build genuine open hollow terracotta planter + recessed soil on Right Viewport
            // matching the active plant's support surface (BenchTop in integrated greenhouse OR GardenPedestal in legacy)
            float supportY = 0.160f;
            float potHeight = OpenPotPresentation.DefaultPotHeight;
            float soilRecess = OpenPotPresentation.DefaultSoilRecess;
            float radiusScale = 1.0f;

            GameObject srcBench = GameObject.Find("BenchTop");
            GameObject srcPed = GameObject.Find("GardenPedestal");
            if (srcBench != null && srcBench.GetComponent<Renderer>() != null)
            {
                supportY = srcBench.GetComponent<Renderer>().bounds.max.y;
                potHeight = 0.44f;
                soilRecess = 0.025f;
                radiusScale = 0.80f;
            }
            else if (srcPed != null && srcPed.GetComponent<Renderer>() != null)
            {
                supportY = srcPed.GetComponent<Renderer>().bounds.max.y;
            }
            Material potMat = FindSharedMaterial("PotBody");
            Material soilMat = FindSharedMaterial("PlantSoil");
            Vector3 plantXZ = proposedSimulation != null ? new Vector3(proposedSimulation.transform.position.x, 0f, proposedSimulation.transform.position.z) : Vector3.zero;
            Vector3 potWorldSupport = comparisonRoot.transform.position + new Vector3(plantXZ.x, supportY, plantXZ.z);

            OpenPotPresentation.CreateOpenPotAssembly(
                "TerracottaPot_BaselineVisual",
                comparisonRoot.transform,
                potWorldSupport,
                potMat,
                soilMat,
                addColliders: true,
                out baselineSoilRenderer,
                out float baseSoilSurfaceY,
                out _,
                out _,
                potHeight: potHeight,
                soilRecess: soilRecess,
                radiusScale: radiusScale);

            // Clone Grow Lamp visual rig so BOTH viewports have equivalent visual & illumination cues
            CloneVisualPrimitive("GrowLampBase", comparisonRoot.transform, addBoxCollider: true);
            CloneVisualPrimitive("GrowLampStand", comparisonRoot.transform, addBoxCollider: false);
            CloneVisualPrimitive("GrowLampArm", comparisonRoot.transform, addBoxCollider: false);
            CloneVisualPrimitive("GrowLampShade", comparisonRoot.transform, addBoxCollider: true);
            GameObject bulbCopy = CloneVisualPrimitive("GrowLampBulb", comparisonRoot.transform, addBoxCollider: false);
            baselineLampBulbRenderer = bulbCopy != null ? bulbCopy.GetComponent<Renderer>() : null;
            GameObject srcBulbGo = GameObject.Find("GrowLampBulb");
            sourceLampBulbRenderer = srcBulbGo != null ? srcBulbGo.GetComponent<Renderer>() : null;

            GameObject srcSpotGo = GameObject.Find("GrowLampSpotLight");
            sourceGrowLampLight = srcSpotGo != null ? srcSpotGo.GetComponent<Light>() : null;
            if (sourceGrowLampLight != null)
            {
                GameObject copySpot = new GameObject("GrowLampSpotLight_BaselineVisual");
                copySpot.transform.SetParent(comparisonRoot.transform, false);
                copySpot.transform.localPosition = srcSpotGo.transform.position;
                copySpot.transform.localRotation = srcSpotGo.transform.rotation;
                baselineGrowLampLight = copySpot.AddComponent<Light>();
                baselineGrowLampLight.type = sourceGrowLampLight.type;
                baselineGrowLampLight.spotAngle = sourceGrowLampLight.spotAngle;
                baselineGrowLampLight.range = sourceGrowLampLight.range;
                baselineGrowLampLight.color = sourceGrowLampLight.color;
                baselineGrowLampLight.intensity = sourceGrowLampLight.intensity;
                baselineGrowLampLight.enabled = sourceGrowLampLight.enabled;
            }

            // Isolated Baseline plant seated directly on open-pot soil surface
            GameObject basePlantObj = new GameObject("VirtualPlant_Baseline");
            basePlantObj.transform.SetParent(comparisonRoot.transform, false);
            basePlantObj.transform.position = new Vector3(potWorldSupport.x, baseSoilSurfaceY, potWorldSupport.z);

            basePlantObj.AddComponent<MeshFilter>();
            MeshRenderer baseMr = basePlantObj.AddComponent<MeshRenderer>();
            if (proposedMesh != null)
            {
                MeshRenderer propMr = proposedMesh.GetComponent<MeshRenderer>();
                if (propMr != null) baseMr.sharedMaterials = propMr.sharedMaterials;
            }

            CapsuleCollider basePlantCol = basePlantObj.AddComponent<CapsuleCollider>();
            basePlantCol.center = new Vector3(0f, 0.55f, 0f);
            basePlantCol.radius = 0.42f;
            basePlantCol.height = 1.35f;

            PlantConfig srcCfg = proposedSimulation.Config != null ? proposedSimulation.Config : PlantConfig.CreateRuntimeDefault();
            clonedBaselineConfig = Object.Instantiate(srcCfg);
            clonedBaselineConfig.name = $"{srcCfg.name}_SplitBaselineClone";
            clonedBaselineConfig.hideFlags = HideFlags.DontSave;

            baselineSimulation = basePlantObj.AddComponent<PlantSimulation>();
            baselineSimulation.SetConfig(clonedBaselineConfig, resetState: true);

            baselineModel = basePlantObj.AddComponent<BaselinePlantModel>();
            BaselinePlantModel srcBaseline = FindAnyObjectByType<BaselinePlantModel>();
            if (srcBaseline != null)
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(srcBaseline), baselineModel);
            }
            baselineSimulation.RegisterBaselineModel(baselineModel);
            baselineSimulation.SetBaselineMode(true);

            // Match starting state of proposedSimulation exactly
            baselineSimulation.ConfigureScenarioState(
                proposedSimulation.Moisture,
                proposedSimulation.LightExposure,
                proposedSimulation.Nutrients,
                proposedSimulation.Health,
                proposedSimulation.Growth);
            baselineSimulation.SetExternalLight(proposedSimulation.TargetExternalLight);
            baselineSimulation.SetTimeScale(proposedSimulation.TimeScale);
            baselineSimulation.SetPaused(proposedSimulation.IsPaused);

            baselineMesh = basePlantObj.AddComponent<ProceduralPlantMesh>();
            if (proposedMesh != null)
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(proposedMesh), baselineMesh);
                if (proposedMesh.SpeciesProfile != null)
                {
                    baselineMesh.SetSpeciesProfile(proposedMesh.SpeciesProfile);
                }
                else
                {
                    baselineMesh.SetSpecies(proposedMesh.SpeciesArchetype);
                }
            }
            baselineMesh.SetSimulation(baselineSimulation);
            baselineMesh.EnsureVisualControllerForRuntime();
            baselineMesh.RebuildMeshNow();

            // Right viewport camera (NO AudioListener to prevent duplicate audio!)
            GameObject camObj = new GameObject("BaselineComparisonCamera");
            camObj.transform.SetParent(comparisonRoot.transform, false);
            baselineCamera = camObj.AddComponent<Camera>();
            baselineCamera.clearFlags = primaryCamera.clearFlags;
            baselineCamera.backgroundColor = primaryCamera.backgroundColor;
            baselineCamera.fieldOfView = primaryCamera.fieldOfView;
            baselineCamera.nearClipPlane = primaryCamera.nearClipPlane;
            baselineCamera.farClipPlane = primaryCamera.farClipPlane;
            baselineCamera.cullingMask = primaryCamera.cullingMask & ~(1 << 5);
            baselineCamera.depth = primaryCamera.depth + 1f;

            UniversalAdditionalCameraData urpData = camObj.AddComponent<UniversalAdditionalCameraData>();
            urpData.renderPostProcessing = false;
        }

        private static Material FindSharedMaterial(string sourceObjectName)
        {
            GameObject src = GameObject.Find(sourceObjectName);
            if (src == null) return null;
            Renderer r = src.GetComponent<Renderer>();
            return r != null ? r.sharedMaterial : null;
        }

        private static GameObject CloneVisualPrimitive(string sourceName, Transform parent, bool addBoxCollider)
        {
            GameObject src = GameObject.Find(sourceName);
            if (src == null) return null;

            MeshFilter srcMf = src.GetComponent<MeshFilter>();
            MeshRenderer srcMr = src.GetComponent<MeshRenderer>();
            if (srcMf == null || srcMr == null || srcMf.sharedMesh == null) return null;

            GameObject copy = new GameObject($"{sourceName}_BaselineVisual");
            copy.transform.SetParent(parent, false);
            copy.transform.localPosition = src.transform.position;
            copy.transform.localRotation = src.transform.rotation;
            copy.transform.localScale = src.transform.lossyScale;

            MeshFilter mf = copy.AddComponent<MeshFilter>();
            mf.sharedMesh = srcMf.sharedMesh; // Shared built-in primitive mesh (never destroyed by cleanup!)
            MeshRenderer mr = copy.AddComponent<MeshRenderer>();
            mr.sharedMaterials = srcMr.sharedMaterials;
            if (addBoxCollider)
            {
                copy.AddComponent<BoxCollider>();
            }
            return copy;
        }

        private void SyncCameraTransformAndProjection()
        {
            if (primaryCamera == null || baselineCamera == null || proposedSimulation == null || baselineSimulation == null)
            {
                return;
            }

            Vector3 relOffset = primaryCamera.transform.position - proposedSimulation.transform.position;
            baselineCamera.transform.position = baselineSimulation.transform.position + relOffset;
            baselineCamera.transform.rotation = primaryCamera.transform.rotation;
            baselineCamera.fieldOfView = primaryCamera.fieldOfView;
            baselineCamera.nearClipPlane = primaryCamera.nearClipPlane;
            baselineCamera.farClipPlane = primaryCamera.farClipPlane;
            baselineCamera.backgroundColor = primaryCamera.backgroundColor;
        }

        private void SyncSimulationEnvironment()
        {
            if (proposedSimulation == null || baselineSimulation == null) return;
            proposedSimulation.SetBaselineMode(false);
            baselineSimulation.SetBaselineMode(true);
            baselineSimulation.SetTimeScale(proposedSimulation.TimeScale);
            baselineSimulation.SetPaused(proposedSimulation.IsPaused);
            // Match exact external target light input so both ODEs integrate identical illumination
            baselineSimulation.SetExternalLight(proposedSimulation.TargetExternalLight);
        }

        private void SyncBaselineVisuals()
        {
            if (baselineSoilRenderer != null && baselineSimulation != null)
            {
                baselineSoilMpb ??= new MaterialPropertyBlock();
                baselineSoilRenderer.GetPropertyBlock(baselineSoilMpb);
                Color drySoil = new Color(0.49f, 0.37f, 0.25f);
                Color wetSoil = new Color(0.18f, 0.12f, 0.08f);
                Color current = Color.Lerp(drySoil, wetSoil, Mathf.Clamp01(baselineSimulation.Moisture));
                baselineSoilMpb.SetColor(BaseColorId, current);
                baselineSoilMpb.SetColor(ColorId, current);
                baselineSoilRenderer.SetPropertyBlock(baselineSoilMpb);
            }

            if (sourceGrowLampLight != null && baselineGrowLampLight != null)
            {
                baselineGrowLampLight.enabled = sourceGrowLampLight.enabled;
                baselineGrowLampLight.intensity = sourceGrowLampLight.intensity;
                baselineGrowLampLight.color = sourceGrowLampLight.color;
            }

            if (baselineLampBulbRenderer != null && dayNightCycle != null)
            {
                baselineLampBulbMpb ??= new MaterialPropertyBlock();
                baselineLampBulbRenderer.GetPropertyBlock(baselineLampBulbMpb);
                bool lampOn = dayNightCycle.GrowLampEnabled;
                Color baseCol = lampOn ? new Color(1.0f, 0.78f, 0.96f) : new Color(0.30f, 0.30f, 0.32f);
                Color emCol = lampOn ? new Color(1.0f, 0.72f, 0.94f) * 2.0f : Color.black;
                baselineLampBulbMpb.SetColor(BaseColorId, baseCol);
                baselineLampBulbMpb.SetColor(ColorId, baseCol);
                baselineLampBulbMpb.SetColor(EmissionColorId, emCol);
                baselineLampBulbRenderer.SetPropertyBlock(baselineLampBulbMpb);
            }
        }

        private void CleanupComparisonRig()
        {
            if (baselineMesh != null)
            {
                MeshFilter mf = baselineMesh.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Mesh runtimeMesh = mf.sharedMesh;
                    mf.sharedMesh = null;
#if UNITY_EDITOR
                    bool isAsset = UnityEditor.AssetDatabase.Contains(runtimeMesh);
#else
                    bool isAsset = false;
#endif
                    if (!isAsset)
                    {
                        if (Application.isPlaying) Destroy(runtimeMesh);
                        else DestroyImmediate(runtimeMesh);
                    }
                }
                baselineMesh = null;
            }

            if (clonedBaselineConfig != null)
            {
                if (Application.isPlaying) Destroy(clonedBaselineConfig);
                else DestroyImmediate(clonedBaselineConfig);
                clonedBaselineConfig = null;
            }

            if (comparisonRoot != null)
            {
                // Deactivate immediately so zero duplicate cameras/colliders exist even before end-of-frame Destroy
                comparisonRoot.SetActive(false);
                if (Application.isPlaying) Destroy(comparisonRoot);
                else DestroyImmediate(comparisonRoot);
                comparisonRoot = null;
            }

            baselineCamera = null;
            baselineSimulation = null;
            baselineModel = null;
            baselineSoilRenderer = null;
            baselineLampBulbRenderer = null;
            baselineGrowLampLight = null;
        }

        private void ResolveReferences()
        {
            if (proposedSimulation == null) proposedSimulation = FindAnyObjectByType<PlantSimulation>();
            if (proposedMesh == null) proposedMesh = FindAnyObjectByType<ProceduralPlantMesh>();
            if (primaryCamera == null) primaryCamera = Camera.main;
            if (dayNightCycle == null) dayNightCycle = FindAnyObjectByType<DayNightCycle>();
            if (interactionController == null) interactionController = FindAnyObjectByType<GardenInteractionController>();
            if (audioManager == null) audioManager = FindAnyObjectByType<GardenAudioManager>();
        }
    }
}
