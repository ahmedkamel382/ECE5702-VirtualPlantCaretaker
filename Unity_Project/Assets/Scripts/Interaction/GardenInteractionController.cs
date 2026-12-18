using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Simulation;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Interactive plant care tools available via mouse raycast, keyboard shortcuts, or HUD buttons.
    /// </summary>
    public enum CareTool
    {
        Water = 0,
        Fertilize = 1,
        Prune = 2,
        ToggleGrowLamp = 3
    }

    /// <summary>
    /// Structured reason explaining why an interaction attempt was rejected.
    /// </summary>
    public enum InteractionRejectionReason
    {
        None = 0,
        PointerOverUI = 1,
        NoTargetHit = 2,
        InvalidTarget = 3,
        NoPlantSelected = 4,
        Cooldown = 5,
        InvalidStage = 6,
        NoEffect = 7,
        ToolUnavailable = 8
    }

    /// <summary>
    /// Immutable telemetry record emitted for every counted interaction attempt
    /// (Member 5 consumes <c>OnInteractionLogged</c> for success-rate/latency metrics).
    /// </summary>
    [Serializable]
    public struct InteractionEvent
    {
        public CareTool tool;
        public string targetPlantName;
        public string hitObjectName;
        public Vector2 screenPosition;
        public bool hitSuccess;
        public bool applied;
        public InteractionRejectionReason rejectionReason;
        public float latencyMs;
        public float unscaledTime;
        public string feedbackMessage;
    }

    /// <summary>
    /// Handles Unity 6 New Input System mouse raycasts across multiple potted plants, care-tool validation
    /// with cooldowns, damped orbit/focus camera delegation, procedural particle feedback, soil moisture
    /// visuals, and quantitative interaction telemetry.
    /// Owned by Member 3 (Interactive Care Mechanics, 3D Raycasting, Particle Feedback &amp; Camera Controller).
    /// </summary>
    public class GardenInteractionController : MonoBehaviour
    {
        private const float SaturatedThreshold = 0.98f;

        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private GardenAudioManager audioManager;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Transform orbitTarget;
        [SerializeField] private Renderer soilRenderer;

        [Header("Visual Feedback Particle Systems (Legacy refs, forwarded to CareFeedbackVFX)")]
        [SerializeField] private ParticleSystem waterDropletParticles;
        [SerializeField] private ParticleSystem nutrientSparkleParticles;
        [SerializeField] private ParticleSystem pruneLeafParticles;

        [Header("Feedback VFX (auto-resolved or created at runtime if unassigned)")]
        [SerializeField] private CareFeedbackVFX feedbackVfx;

        [Header("Interaction Settings")]
        [SerializeField] private CareTool activeTool = CareTool.Water;
        [SerializeField] private float cooldownSeconds = 0.35f;
        [SerializeField] private float maxRayDistance = 25f;
        [SerializeField] private float potPickMaxDistance = 3.0f;
        [SerializeField] private bool rejectPruningSeedling = true;
        [SerializeField] private bool focusOnPlantClick = true;
        [SerializeField] private bool autoRegisterScenePlants = true;

        [Header("Legacy Orbit Settings (forwarded to CameraOrbitController)")]
        [SerializeField] private float orbitDistance = 3.2f;
        [SerializeField] private float minOrbitDistance = 1.6f;
        [SerializeField] private float maxOrbitDistance = 5.5f;
        [SerializeField] private float orbitYawDegrees = 32f;
        [SerializeField] private float orbitPitchDegrees = 22f;

        private MaterialPropertyBlock soilMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Func<Vector2, bool> pointerOverUiCheck;
        private readonly List<PlantSimulation> registeredPlants = new List<PlantSimulation>();
        private readonly List<Transform> overviewTransformBuffer = new List<Transform>();
        private PlantSimulation selectedPlant;
        private CameraOrbitController orbitController;
        private bool orbitControllerCreatedAtRuntime;
        private readonly float[] toolCooldownReadyTime = new float[4];

        public CareTool ActiveTool => activeTool;
        public PlantSimulation SelectedPlant => selectedPlant != null ? selectedPlant : simulation;
        public IReadOnlyList<PlantSimulation> RegisteredPlants => registeredPlants;
        public int RegisteredPlantCount => registeredPlants.Count;
        public CameraOrbitController OrbitController => orbitController;
        public CareFeedbackVFX FeedbackVfx => feedbackVfx;
        public CameraViewMode CameraMode => orbitController != null ? orbitController.CurrentMode : CameraViewMode.CloseUp;
        public InteractionEvent LastInteraction { get; private set; }

        public int TotalInteractionAttempts { get; private set; }
        public int SuccessfulInteractions { get; private set; }
        public int FailedInteractions { get; private set; }
        public float InteractionSuccessRate => TotalInteractionAttempts > 0
            ? (float)SuccessfulInteractions / TotalInteractionAttempts
            : 1f;
        public string LastFeedbackMessage { get; private set; } = "Click the plant/pot to care for it, or right-drag to orbit.";
        public float LastFeedbackTime { get; private set; }

        /// <summary>Fired when the active plant changes (M5 HUD target refresh).</summary>
        public event Action<PlantSimulation> OnPlantSelected;

        /// <summary>Fired for every counted interaction attempt, including rejections (M5 metrics).</summary>
        public event Action<InteractionEvent> OnInteractionLogged;

        /// <summary>Fired when a care action is successfully applied (M4 audio/VFX hooks).</summary>
        public event Action<InteractionEvent> OnCareFeedbackTriggered;

        private void Awake()
        {
            ResolveReferences();
            EnsureOrbitController();
            RegisterScenePlantsIfNeeded();
            EnsureFeedbackVfx();
            ConfigureOrbitController();
        }

        private void Update()
        {
            EnsureRuntimeLinks();
            UpdateSoilVisuals();
            HandleKeyboardShortcuts();
            UpdateHoverFeedback();
            HandleMouseRaycastInteraction();
        }

        public void ConfigureLinks(
            PlantSimulation targetSimulation,
            DayNightCycle targetDayNight,
            GardenAudioManager targetAudio,
            Camera targetCam,
            Transform targetOrbitCenter,
            Renderer targetSoilRenderer)
        {
            simulation = targetSimulation;
            dayNightCycle = targetDayNight;
            audioManager = targetAudio;
            mainCamera = targetCam;
            orbitTarget = targetOrbitCenter;
            soilRenderer = targetSoilRenderer;

            EnsureOrbitController();
            if (simulation != null)
            {
                if (orbitTarget == null)
                {
                    orbitTarget = simulation.transform;
                }

                RegisterPlant(simulation);
                if (selectedPlant == null)
                {
                    selectedPlant = simulation;
                }
            }

            ConfigureOrbitController();
            EnsureFeedbackVfx();
        }

        /// <summary>
        /// Assigns the <see cref="CareFeedbackVFX"/> instance (e.g. an instantiated
        /// <c>Assets/Prefabs/Interaction/InteractionFeedbackRig.prefab</c>) used for bursts and rings.
        /// </summary>
        public void ConfigureFeedbackVfx(CareFeedbackVFX vfx)
        {
            feedbackVfx = vfx;
            if (feedbackVfx == null)
            {
                return;
            }

            feedbackVfx.ConfigureExternalEffects(
                waterDropletParticles,
                nutrientSparkleParticles,
                pruneLeafParticles);

            if (Application.isPlaying)
            {
                feedbackVfx.EnsureInitialized();
                feedbackVfx.SetSelectedPlant(selectedPlant);
            }
        }

        public void RegisterPointerOverUICheck(Func<Vector2, bool> check)
        {
            pointerOverUiCheck = check;
            EnsureOrbitController();
            orbitController?.SetPointerOverUICheck(check);
        }

        public void SelectTool(CareTool tool)
        {
            activeTool = tool;
            SetFeedback($"Selected tool: {tool}");
        }

        public void ResetTelemetry()
        {
            TotalInteractionAttempts = 0;
            SuccessfulInteractions = 0;
            FailedInteractions = 0;
            if (toolCooldownReadyTime.Length > 0)
            {
                Array.Clear(toolCooldownReadyTime, 0, toolCooldownReadyTime.Length);
            }

            LastInteraction = default;
            SetFeedback("Interaction telemetry reset.");
        }

        #region Multi-plant registry & selection

        public void RegisterPlant(PlantSimulation plant)
        {
            if (plant == null || registeredPlants.Contains(plant))
            {
                return;
            }

            registeredPlants.Add(plant);
            PushOverviewTargets();
        }

        public void RegisterPlants(IEnumerable<PlantSimulation> plants)
        {
            if (plants == null)
            {
                return;
            }

            foreach (PlantSimulation plant in plants)
            {
                RegisterPlant(plant);
            }
        }

        public void ClearRegisteredPlants()
        {
            registeredPlants.Clear();
            PushOverviewTargets();
        }

        /// <summary>
        /// Makes <paramref name="plant"/> the active care target. When <paramref name="focusCamera"/> is true
        /// the orbit camera smoothly transitions to Close-Up framing on that plant.
        /// </summary>
        public void SelectPlant(PlantSimulation plant, bool focusCamera = true)
        {
            if (plant == null)
            {
                return;
            }

            if (!registeredPlants.Contains(plant))
            {
                RegisterPlant(plant);
            }

            PlantSimulation previous = selectedPlant;
            selectedPlant = plant;
            simulation = plant;
            orbitTarget = plant.transform;
            soilRenderer = FindSoilRenderer(plant);

            if (orbitController != null)
            {
                if (focusCamera)
                {
                    orbitController.FocusOn(plant.transform, true);
                }
                else
                {
                    orbitController.SetOrbitTarget(plant.transform);
                }
            }

            if (Application.isPlaying && feedbackVfx != null)
            {
                feedbackVfx.SetSelectedPlant(plant);
            }

            if (previous != plant)
            {
                OnPlantSelected?.Invoke(plant);
                SetFeedback($"Selected {plant.name}");
            }
        }

        public void SetCameraMode(CameraViewMode mode)
        {
            EnsureOrbitController();
            orbitController?.SetMode(mode);
        }

        public void ToggleCameraMode()
        {
            EnsureOrbitController();
            if (orbitController == null)
            {
                return;
            }

            orbitController.ToggleViewMode();
            SetFeedback(orbitController.CurrentMode == CameraViewMode.Overview
                ? "Camera: Overview mode (all plants)"
                : $"Camera: Close-up on {SelectedPlant?.name ?? "plant"}");
        }

        public bool IsToolOnCooldown(CareTool tool)
        {
            return Time.unscaledTime < toolCooldownReadyTime[(int)tool];
        }

        public float GetRemainingCooldown(CareTool tool)
        {
            return Mathf.Max(0f, toolCooldownReadyTime[(int)tool] - Time.unscaledTime);
        }

        #endregion

        /// <summary>
        /// Executes the requested care tool directly against the selected plant (from HUD button, Spacebar, or tests).
        /// </summary>
        public bool PerformToolAction(CareTool tool, Vector3? effectWorldPos = null)
        {
            EnsureRuntimeLinks();
            double startTime = Time.realtimeSinceStartupAsDouble;
            PlantSimulation plant = SelectedPlant;
            Vector3 burstPos = effectWorldPos ?? (plant != null
                ? plant.transform.position + Vector3.up * 0.45f
                : (orbitTarget != null ? orbitTarget.position + Vector3.up * 0.45f : Vector3.up * 0.5f));

            bool hitSuccess;
            InteractionRejectionReason rejection = InteractionRejectionReason.None;

            if (tool == CareTool.ToggleGrowLamp)
            {
                hitSuccess = dayNightCycle != null;
                rejection = ValidateCooldown(tool, false);
                if (rejection == InteractionRejectionReason.None)
                {
                    rejection = ToggleLampInternal(burstPos);
                }
            }
            else if (plant == null)
            {
                hitSuccess = false;
                rejection = InteractionRejectionReason.NoPlantSelected;
            }
            else
            {
                hitSuccess = true;
                rejection = ValidateCooldown(tool, false);
                if (rejection == InteractionRejectionReason.None)
                {
                    rejection = ApplyToolToPlant(plant, tool, burstPos);
                }
            }

            Vector2 screenPos = mainCamera != null ? (Vector2)mainCamera.WorldToScreenPoint(burstPos) : Vector2.zero;
            string targetPlantName = tool == CareTool.ToggleGrowLamp ? string.Empty : (plant != null ? plant.name : string.Empty);
            InteractionEvent evt = LogAndFinalize(tool, screenPos, string.Empty, hitSuccess, targetPlantName, rejection, startTime, false);
            return evt.applied;
        }

        /// <summary>
        /// Deterministic programmatic raycast interaction for Member 5's benchmark harness and automated tests.
        /// Casts a ray from the main camera through <paramref name="screenPos"/> and validates/applies
        /// <paramref name="tool"/> with structured telemetry. Pure world raycast: HUD occlusion is ignored by default.
        /// </summary>
        public InteractionEvent SimulateInteraction(CareTool tool, Vector2 screenPos, bool bypassCooldown = false)
        {
            return SimulateInteraction(tool, screenPos, bypassCooldown, true);
        }

        /// <summary>
        /// Full overload allowing callers/tests to exercise the pointer-over-UI guard explicitly.
        /// </summary>
        public InteractionEvent SimulateInteraction(CareTool tool, Vector2 screenPos, bool bypassCooldown, bool ignoreUiGuard)
        {
            EnsureRuntimeLinks();
            double startTime = Time.realtimeSinceStartupAsDouble;

            if (!ignoreUiGuard && pointerOverUiCheck != null && pointerOverUiCheck(screenPos))
            {
                return new InteractionEvent
                {
                    tool = tool,
                    screenPosition = screenPos,
                    hitSuccess = false,
                    applied = false,
                    rejectionReason = InteractionRejectionReason.PointerOverUI,
                    latencyMs = 0f,
                    unscaledTime = Time.unscaledTime,
                    feedbackMessage = LastFeedbackMessage
                };
            }

            bool hitSuccess = false;
            bool hitLamp = false;
            string hitObjectName = string.Empty;
            string targetPlantName = string.Empty;
            PlantSimulation targetPlant = null;
            Vector3 hitPoint = Vector3.zero;
            InteractionRejectionReason rejection = InteractionRejectionReason.None;

            if (mainCamera == null)
            {
                rejection = InteractionRejectionReason.ToolUnavailable;
            }
            else
            {
                // Ensure colliders created/moved this frame are up to date (edit-mode benchmark safety).
                Physics.SyncTransforms();
                Ray ray = mainCamera.ScreenPointToRay(screenPos);
                if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance))
                {
                    hitPoint = hit.point;
                    hitObjectName = hit.collider != null ? hit.collider.gameObject.name : string.Empty;
                    hitLamp = IsLampHierarchy(hit.collider != null ? hit.collider.transform : null);

                    if (hitLamp)
                    {
                        hitSuccess = true;
                        tool = CareTool.ToggleGrowLamp;
                    }
                    else
                    {
                        targetPlant = ResolvePlantFromHit(hit);
                        if (targetPlant != null)
                        {
                            hitSuccess = true;
                            targetPlantName = targetPlant.name;
                        }
                        else
                        {
                            rejection = InteractionRejectionReason.InvalidTarget;
                        }
                    }
                }
                else
                {
                    rejection = InteractionRejectionReason.NoTargetHit;
                }
            }

            if (hitSuccess)
            {
                if (hitLamp)
                {
                    rejection = ValidateCooldown(tool, bypassCooldown);
                    if (rejection == InteractionRejectionReason.None)
                    {
                        rejection = ToggleLampInternal(hitPoint);
                    }
                }
                else
                {
                    SelectPlant(targetPlant, focusOnPlantClick && Application.isPlaying);
                    rejection = ValidateCooldown(tool, bypassCooldown);
                    if (rejection == InteractionRejectionReason.None)
                    {
                        rejection = ApplyToolToPlant(targetPlant, tool, hitPoint);
                    }
                }
            }

            return LogAndFinalize(tool, screenPos, hitObjectName, hitSuccess, targetPlantName, rejection, startTime, bypassCooldown);
        }

        private void HandleKeyboardShortcuts()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (kb.digit1Key.wasPressedThisFrame) SelectTool(CareTool.Water);
            if (kb.digit2Key.wasPressedThisFrame) SelectTool(CareTool.Fertilize);
            if (kb.digit3Key.wasPressedThisFrame) SelectTool(CareTool.Prune);
            if (kb.digit4Key.wasPressedThisFrame) PerformToolAction(CareTool.ToggleGrowLamp);
            if (kb.spaceKey.wasPressedThisFrame) PerformToolAction(activeTool);
#endif
        }

        private void HandleMouseRaycastInteraction()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse == null || mainCamera == null)
            {
                return;
            }

            if (!mouse.leftButton.wasPressedThisFrame)
            {
                return;
            }

            Vector2 mousePos = mouse.position.ReadValue();
            if (pointerOverUiCheck != null && pointerOverUiCheck(mousePos))
            {
                return;
            }

            SimulateInteraction(activeTool, mousePos, false, true);
#endif
        }

        private InteractionRejectionReason ValidateCooldown(CareTool tool, bool bypassCooldown)
        {
            if (!bypassCooldown && IsToolOnCooldown(tool))
            {
                return InteractionRejectionReason.Cooldown;
            }

            return InteractionRejectionReason.None;
        }

        private InteractionRejectionReason ApplyToolToPlant(PlantSimulation plant, CareTool tool, Vector3 effectPos)
        {
            if (plant == null)
            {
                return InteractionRejectionReason.NoPlantSelected;
            }

            switch (tool)
            {
                case CareTool.Water:
                    if (plant.Moisture >= SaturatedThreshold)
                    {
                        return InteractionRejectionReason.NoEffect;
                    }

                    if (!plant.ApplyWater())
                    {
                        return InteractionRejectionReason.NoEffect;
                    }

                    TriggerWaterFeedback(effectPos);
                    audioManager?.PlayWaterSfx();
                    SetFeedback($"Watered {plant.name} -> Moisture {plant.Moisture * 100f:F0}%");
                    return InteractionRejectionReason.None;

                case CareTool.Fertilize:
                    if (plant.Nutrients >= SaturatedThreshold)
                    {
                        return InteractionRejectionReason.NoEffect;
                    }

                    if (!plant.ApplyFertilizer())
                    {
                        return InteractionRejectionReason.NoEffect;
                    }

                    TriggerFertilizerFeedback(effectPos);
                    audioManager?.PlayFertilizeSfx();
                    SetFeedback($"Applied fertilizer to {plant.name} -> Nutrients {plant.Nutrients * 100f:F0}%");
                    return InteractionRejectionReason.None;

                case CareTool.Prune:
                    if (rejectPruningSeedling && plant.CurrentState == PlantState.Seedling)
                    {
                        return InteractionRejectionReason.InvalidStage;
                    }

                    float overwaterThreshold = plant.Config != null ? plant.Config.moistureOptimalMax : 0.75f;
                    bool beneficial = plant.Health < 0.96f || plant.Moisture > overwaterThreshold;
                    if (!beneficial)
                    {
                        return InteractionRejectionReason.NoEffect;
                    }

                    if (!plant.ApplyPrune())
                    {
                        return InteractionRejectionReason.NoEffect;
                    }

                    TriggerPruneFeedback(effectPos);
                    audioManager?.PlayPruneSfx();
                    SetFeedback($"Pruned & aerated {plant.name} -> Health {plant.Health * 100f:F0}%");
                    return InteractionRejectionReason.None;

                case CareTool.ToggleGrowLamp:
                    return ToggleLampInternal(effectPos);
            }

            return InteractionRejectionReason.ToolUnavailable;
        }

        private InteractionRejectionReason ToggleLampInternal(Vector3 effectPos)
        {
            if (dayNightCycle == null)
            {
                return InteractionRejectionReason.ToolUnavailable;
            }

            bool lampOn = dayNightCycle.ToggleGrowLamp();
            audioManager?.PlayLampToggleSfx(lampOn);
            SetFeedback(lampOn
                ? "Grow Lamp ON (+supplementary photosynthetic light)"
                : "Grow Lamp OFF (natural solar cycle only)");
            return InteractionRejectionReason.None;
        }

        private InteractionEvent LogAndFinalize(
            CareTool tool,
            Vector2 screenPos,
            string hitObjectName,
            bool hitSuccess,
            string targetPlantName,
            InteractionRejectionReason rejection,
            double startTime,
            bool bypassCooldown)
        {
            bool applied = rejection == InteractionRejectionReason.None;
            if (!applied)
            {
                string message = DescribeRejection(rejection, tool);
                if (!string.IsNullOrEmpty(message))
                {
                    SetFeedback(message);
                }
            }

            if (applied)
            {
                SuccessfulInteractions++;
                if (!bypassCooldown)
                {
                    SetCooldown(tool);
                }
            }
            else
            {
                FailedInteractions++;
            }

            TotalInteractionAttempts++;

            InteractionEvent evt = new InteractionEvent
            {
                tool = tool,
                targetPlantName = targetPlantName ?? string.Empty,
                hitObjectName = hitObjectName ?? string.Empty,
                screenPosition = screenPos,
                hitSuccess = hitSuccess,
                applied = applied,
                rejectionReason = rejection,
                latencyMs = (float)((Time.realtimeSinceStartupAsDouble - startTime) * 1000.0),
                unscaledTime = Time.unscaledTime,
                feedbackMessage = LastFeedbackMessage
            };

            LastInteraction = evt;
            OnInteractionLogged?.Invoke(evt);
            if (applied)
            {
                OnCareFeedbackTriggered?.Invoke(evt);
            }

            return evt;
        }

        private static string DescribeRejection(InteractionRejectionReason reason, CareTool tool)
        {
            switch (reason)
            {
                case InteractionRejectionReason.Cooldown:
                    return $"{tool} is cooling down — wait a moment.";
                case InteractionRejectionReason.NoTargetHit:
                    return "Missed target — click directly on the plant, soil, pot, or grow lamp.";
                case InteractionRejectionReason.InvalidTarget:
                    return "That object cannot be cared for — target the plant, soil, pot, or grow lamp.";
                case InteractionRejectionReason.NoPlantSelected:
                    return "Select a plant first.";
                case InteractionRejectionReason.InvalidStage:
                    return tool == CareTool.Prune
                        ? "Cannot prune a Seedling — wait until it reaches Vegetative stage."
                        : $"{tool} is not valid for the current growth stage.";
                case InteractionRejectionReason.NoEffect:
                    if (tool == CareTool.Water) return "Soil is already fully saturated (overwatering risk)!";
                    if (tool == CareTool.Fertilize) return "Nutrients already saturated!";
                    if (tool == CareTool.Prune) return "Plant is already healthy & well-aerated.";
                    return "No effect.";
                case InteractionRejectionReason.ToolUnavailable:
                    return "Grow Lamp is not available in this scene.";
                default:
                    return string.Empty;
            }
        }

        private void SetCooldown(CareTool tool)
        {
            if (cooldownSeconds > 0f)
            {
                toolCooldownReadyTime[(int)tool] = Time.unscaledTime + cooldownSeconds;
            }
        }

        private static bool IsLampHierarchy(Transform t)
        {
            for (int depth = 0; depth < 5 && t != null; depth++)
            {
                if (t.name.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                t = t.parent;
            }

            return false;
        }

        private PlantSimulation ResolvePlantFromHit(RaycastHit hit)
        {
            if (hit.collider == null)
            {
                return null;
            }

            PlantSimulation direct = hit.collider.GetComponentInParent<PlantSimulation>();
            if (direct != null)
            {
                return direct;
            }

            Transform t = hit.collider.transform;
            bool looksLikePlantTarget = false;
            for (int depth = 0; depth < 4 && t != null; depth++)
            {
                string objectName = t.name;
                if (objectName.IndexOf("Plant", StringComparison.OrdinalIgnoreCase) >= 0
                    || objectName.IndexOf("Pot", StringComparison.OrdinalIgnoreCase) >= 0
                    || objectName.IndexOf("Soil", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    looksLikePlantTarget = true;
                    break;
                }

                t = t.parent;
            }

            if (!looksLikePlantTarget)
            {
                return null;
            }

            if (registeredPlants.Count == 0)
            {
                if (simulation != null)
                {
                    RegisterPlant(simulation);
                }
                else
                {
                    return null;
                }
            }

            if (registeredPlants.Count == 1)
            {
                return registeredPlants[0];
            }

            PlantSimulation nearest = null;
            float bestSqrDistance = potPickMaxDistance * potPickMaxDistance;
            Vector3 point = hit.point;
            for (int i = 0; i < registeredPlants.Count; i++)
            {
                PlantSimulation candidate = registeredPlants[i];
                if (candidate == null)
                {
                    continue;
                }

                float sqrDistance = (candidate.transform.position - point).sqrMagnitude;
                if (sqrDistance <= bestSqrDistance)
                {
                    bestSqrDistance = sqrDistance;
                    nearest = candidate;
                }
            }

            return nearest;
        }

        private void UpdateSoilVisuals()
        {
            PlantSimulation plant = SelectedPlant;
            if (soilRenderer == null || plant == null)
            {
                return;
            }

            soilMpb ??= new MaterialPropertyBlock();
            soilRenderer.GetPropertyBlock(soilMpb);
            Color drySoil = new Color(0.49f, 0.37f, 0.25f);
            Color wetSoil = new Color(0.18f, 0.12f, 0.08f);
            Color current = Color.Lerp(drySoil, wetSoil, Mathf.Clamp01(plant.Moisture));
            soilMpb.SetColor(BaseColorId, current);
            soilMpb.SetColor(ColorId, current);
            soilRenderer.SetPropertyBlock(soilMpb);
        }

        private void TriggerWaterFeedback(Vector3 hitPos)
        {
            if (Application.isPlaying && feedbackVfx != null)
            {
                feedbackVfx.PlayWaterBurst(hitPos);
                return;
            }

            PlayBurst(waterDropletParticles, hitPos + Vector3.up * 0.35f, 26);
        }

        private void TriggerFertilizerFeedback(Vector3 hitPos)
        {
            if (Application.isPlaying && feedbackVfx != null)
            {
                feedbackVfx.PlayFertilizerBurst(hitPos);
                return;
            }

            PlayBurst(nutrientSparkleParticles, hitPos, 24);
        }

        private void TriggerPruneFeedback(Vector3 hitPos)
        {
            if (Application.isPlaying && feedbackVfx != null)
            {
                feedbackVfx.PlayPruneBurst(hitPos);
                return;
            }

            PlayBurst(pruneLeafParticles, hitPos + Vector3.up * 0.15f, 16);
        }

        private static void PlayBurst(ParticleSystem ps, Vector3 worldPos, int count)
        {
            if (ps == null)
            {
                return;
            }

            ps.transform.position = worldPos;
            ps.Play(false);
            ps.Emit(count);
        }

        private void EnsureFeedbackVfx()
        {
            if (feedbackVfx == null)
            {
                feedbackVfx = GetComponent<CareFeedbackVFX>();
                if (feedbackVfx == null && Application.isPlaying)
                {
                    feedbackVfx = FindAnyObjectByType<CareFeedbackVFX>();
                    if (feedbackVfx == null)
                    {
                        feedbackVfx = gameObject.AddComponent<CareFeedbackVFX>();
                    }
                }
            }

            if (feedbackVfx == null)
            {
                return;
            }

            feedbackVfx.ConfigureExternalEffects(
                waterDropletParticles,
                nutrientSparkleParticles,
                pruneLeafParticles);

            if (Application.isPlaying)
            {
                feedbackVfx.EnsureInitialized();
                feedbackVfx.SetSelectedPlant(selectedPlant);
            }
        }

        private void UpdateHoverFeedback()
        {
#if ENABLE_INPUT_SYSTEM
            if (!Application.isPlaying || mainCamera == null)
            {
                return;
            }

            if (feedbackVfx == null)
            {
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                feedbackVfx.SetHoveredPlant(null, activeTool);
                return;
            }

            Vector2 mousePos = mouse.position.ReadValue();
            if (pointerOverUiCheck != null && pointerOverUiCheck(mousePos))
            {
                feedbackVfx.SetHoveredPlant(null, activeTool);
                return;
            }

            PlantSimulation hoveredPlant = null;
            Ray ray = mainCamera.ScreenPointToRay(mousePos);
            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance))
            {
                Transform hitTransform = hit.collider != null ? hit.collider.transform : null;
                if (!IsLampHierarchy(hitTransform))
                {
                    hoveredPlant = ResolvePlantFromHit(hit);
                }
            }

            feedbackVfx.SetHoveredPlant(hoveredPlant, activeTool);
#endif
        }

        private void SetFeedback(string message)
        {
            LastFeedbackMessage = message;
            LastFeedbackTime = Time.unscaledTime;
        }

        private void RegisterScenePlantsIfNeeded()
        {
            if (simulation != null)
            {
                RegisterPlant(simulation);
            }

            if (autoRegisterScenePlants)
            {
                PlantSimulation[] scenePlants = FindObjectsByType<PlantSimulation>();
                for (int i = 0; i < scenePlants.Length; i++)
                {
                    RegisterPlant(scenePlants[i]);
                }
            }

            if (selectedPlant == null)
            {
                if (simulation != null)
                {
                    selectedPlant = simulation;
                }
                else if (registeredPlants.Count > 0)
                {
                    selectedPlant = registeredPlants[0];
                }
            }

            if (orbitTarget == null && selectedPlant != null)
            {
                orbitTarget = selectedPlant.transform;
            }
        }

        private Renderer FindSoilRenderer(PlantSimulation plant)
        {
            if (plant == null)
            {
                return soilRenderer;
            }

            Renderer[] renderers = plant.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer != null && renderer.gameObject.name.IndexOf("Soil", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return renderer;
                }
            }

            return registeredPlants.Count <= 1 ? soilRenderer : null;
        }

        private void EnsureOrbitController()
        {
            if (orbitController == null)
            {
                orbitController = GetComponent<CameraOrbitController>();
                if (orbitController == null && Application.isPlaying)
                {
                    orbitController = gameObject.AddComponent<CameraOrbitController>();
                    orbitControllerCreatedAtRuntime = true;
                }
            }

            if (orbitController != null)
            {
                orbitController.SetPointerOverUICheck(pointerOverUiCheck);
            }
        }

        private void ConfigureOrbitController()
        {
            if (orbitController == null)
            {
                return;
            }

            if (orbitControllerCreatedAtRuntime || orbitController.TargetCamera == null || orbitController.OrbitTarget == null)
            {
                orbitController.Configure(mainCamera, orbitTarget, orbitYawDegrees, orbitPitchDegrees, orbitDistance, minOrbitDistance, maxOrbitDistance);
            }

            orbitController.SetPointerOverUICheck(pointerOverUiCheck);
            PushOverviewTargets();
        }

        private void PushOverviewTargets()
        {
            if (orbitController == null)
            {
                return;
            }

            overviewTransformBuffer.Clear();
            for (int i = 0; i < registeredPlants.Count; i++)
            {
                PlantSimulation plant = registeredPlants[i];
                if (plant != null)
                {
                    overviewTransformBuffer.Add(plant.transform);
                }
            }

            orbitController.SetOverviewTargets(overviewTransformBuffer);
        }

        private void EnsureRuntimeLinks()
        {
            if (simulation == null)
            {
                simulation = FindAnyObjectByType<PlantSimulation>();
            }

            if (dayNightCycle == null)
            {
                dayNightCycle = FindAnyObjectByType<DayNightCycle>();
            }

            if (audioManager == null)
            {
                audioManager = FindAnyObjectByType<GardenAudioManager>();
            }

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            if (selectedPlant == null && simulation != null)
            {
                selectedPlant = simulation;
                if (!registeredPlants.Contains(simulation))
                {
                    RegisterPlant(simulation);
                }
            }

            if (orbitTarget == null && selectedPlant != null)
            {
                orbitTarget = selectedPlant.transform;
            }

            if (orbitController == null)
            {
                EnsureOrbitController();
            }

            if (feedbackVfx == null && Application.isPlaying)
            {
                EnsureFeedbackVfx();
            }
        }

        private void ResolveReferences()
        {
            if (simulation == null)
            {
                simulation = FindAnyObjectByType<PlantSimulation>();
            }

            if (dayNightCycle == null)
            {
                dayNightCycle = FindAnyObjectByType<DayNightCycle>();
            }

            if (audioManager == null)
            {
                audioManager = FindAnyObjectByType<GardenAudioManager>();
            }

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            if (selectedPlant == null && simulation != null)
            {
                selectedPlant = simulation;
            }

            if (orbitTarget == null && selectedPlant != null)
            {
                orbitTarget = selectedPlant.transform;
            }
        }
    }
}
