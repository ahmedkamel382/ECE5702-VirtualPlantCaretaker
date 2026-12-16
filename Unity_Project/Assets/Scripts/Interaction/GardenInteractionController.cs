using System;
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
    /// Handles Unity 6 Input System mouse raycasts, smooth camera orbiting, procedural particle
    /// feedback (water droplets, nutrient sparkles, pruning flecks), soil moisture visuals,
    /// and quantitative interaction success/failure telemetry.
    /// Owned by Member 3 (Care Interactions, Day/Night Lighting &amp; Spatial Audio).
    /// </summary>
    public class GardenInteractionController : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private GardenAudioManager audioManager;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Transform orbitTarget;
        [SerializeField] private Renderer soilRenderer;

        [Header("Visual Feedback Particle Systems (Auto-created if unassigned)")]
        [SerializeField] private ParticleSystem waterDropletParticles;
        [SerializeField] private ParticleSystem nutrientSparkleParticles;
        [SerializeField] private ParticleSystem pruneLeafParticles;

        [Header("Interaction Settings")]
        [SerializeField] private CareTool activeTool = CareTool.Water;
        [SerializeField] private float orbitDistance = 3.2f;
        [SerializeField] private float minOrbitDistance = 1.6f;
        [SerializeField] private float maxOrbitDistance = 5.5f;
        [SerializeField] private float orbitYawDegrees = 32f;
        [SerializeField] private float orbitPitchDegrees = 22f;

        private MaterialPropertyBlock soilMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Func<Vector2, bool> pointerOverUiCheck;

        public CareTool ActiveTool => activeTool;
        public int TotalInteractionAttempts { get; private set; }
        public int SuccessfulInteractions { get; private set; }
        public int FailedInteractions { get; private set; }
        public float InteractionSuccessRate => TotalInteractionAttempts > 0
            ? (float)SuccessfulInteractions / TotalInteractionAttempts
            : 1f;
        public string LastFeedbackMessage { get; private set; } = "Click the plant/pot to care for it, or right-drag to orbit.";
        public float LastFeedbackTime { get; private set; }

        private void Awake()
        {
            ResolveReferences();
            EnsureParticleSystems();
            UpdateCameraOrbitTransform();
        }

        private void Update()
        {
            UpdateSoilVisuals();
            HandleKeyboardShortcuts();
            HandleCameraOrbitInput();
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
            UpdateCameraOrbitTransform();
        }

        public void RegisterPointerOverUICheck(Func<Vector2, bool> check)
        {
            pointerOverUiCheck = check;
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
            SetFeedback("Interaction telemetry reset.");
        }

        /// <summary>
        /// Executes the requested care tool directly (from HUD button, Spacebar, or BenchmarkRunner).
        /// </summary>
        public bool PerformToolAction(CareTool tool, Vector3? effectWorldPos = null)
        {
            ResolveReferences();
            TotalInteractionAttempts++;

            Vector3 burstPos = effectWorldPos ?? (orbitTarget != null ? orbitTarget.position + Vector3.up * 0.45f : Vector3.up * 0.5f);
            bool succeeded = false;

            switch (tool)
            {
                case CareTool.Water:
                    if (simulation != null)
                    {
                        succeeded = simulation.ApplyWater();
                        PlayBurst(waterDropletParticles, burstPos + Vector3.up * 0.35f, 26);
                        audioManager?.PlayWaterSfx();
                        SetFeedback(succeeded
                            ? $"Watered plant -> Moisture {simulation.Moisture * 100f:F0}%"
                            : "Soil is already fully saturated (overwatering risk)!");
                    }
                    break;

                case CareTool.Fertilize:
                    if (simulation != null)
                    {
                        succeeded = simulation.ApplyFertilizer();
                        PlayBurst(nutrientSparkleParticles, burstPos, 24);
                        audioManager?.PlayFertilizeSfx();
                        SetFeedback(succeeded
                            ? $"Applied fertilizer -> Nutrients {simulation.Nutrients * 100f:F0}%"
                            : "Nutrients already saturated!");
                    }
                    break;

                case CareTool.Prune:
                    if (simulation != null)
                    {
                        succeeded = simulation.ApplyPrune();
                        PlayBurst(pruneLeafParticles, burstPos + Vector3.up * 0.15f, 16);
                        audioManager?.PlayPruneSfx();
                        SetFeedback(succeeded
                            ? $"Pruned & aerated -> Health {simulation.Health * 100f:F0}%"
                            : "Plant is already healthy & well-aerated.");
                    }
                    break;

                case CareTool.ToggleGrowLamp:
                    if (dayNightCycle != null)
                    {
                        bool lampOn = dayNightCycle.ToggleGrowLamp();
                        succeeded = true;
                        audioManager?.PlayLampToggleSfx(lampOn);
                        SetFeedback(lampOn
                            ? "Grow Lamp ON (+supplementary photosynthetic light)"
                            : "Grow Lamp OFF (natural solar cycle only)");
                    }
                    break;
            }

            if (succeeded) SuccessfulInteractions++;
            else FailedInteractions++;

            return succeeded;
        }

        private void HandleKeyboardShortcuts()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame) SelectTool(CareTool.Water);
            if (kb.digit2Key.wasPressedThisFrame) SelectTool(CareTool.Fertilize);
            if (kb.digit3Key.wasPressedThisFrame) SelectTool(CareTool.Prune);
            if (kb.digit4Key.wasPressedThisFrame) PerformToolAction(CareTool.ToggleGrowLamp);
            if (kb.spaceKey.wasPressedThisFrame) PerformToolAction(activeTool);

            // Smooth Q/E keyboard orbit
            float yawDelta = 0f;
            if (kb.qKey.isPressed) yawDelta -= 65f * Time.unscaledDeltaTime;
            if (kb.eKey.isPressed) yawDelta += 65f * Time.unscaledDeltaTime;
            if (Mathf.Abs(yawDelta) > 0.001f)
            {
                orbitYawDegrees += yawDelta;
                UpdateCameraOrbitTransform();
            }
#endif
        }

        private void HandleCameraOrbitInput()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse == null || mainCamera == null) return;

            Vector2 mousePos = mouse.position.ReadValue();
            if (pointerOverUiCheck != null && pointerOverUiCheck(mousePos))
            {
                return;
            }

            bool updated = false;
            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                orbitYawDegrees += delta.x * 0.25f;
                orbitPitchDegrees = Mathf.Clamp(orbitPitchDegrees - delta.y * 0.20f, 8f, 68f);
                updated = true;
            }

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                orbitDistance = Mathf.Clamp(orbitDistance - scrollY * 0.002f, minOrbitDistance, maxOrbitDistance);
                updated = true;
            }

            if (updated)
            {
                UpdateCameraOrbitTransform();
            }
#endif
        }

        private void HandleMouseRaycastInteraction()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse == null || mainCamera == null) return;
            if (!mouse.leftButton.wasPressedThisFrame) return;

            Vector2 mousePos = mouse.position.ReadValue();
            if (pointerOverUiCheck != null && pointerOverUiCheck(mousePos))
            {
                return;
            }

            Ray ray = mainCamera.ScreenPointToRay(mousePos);
            if (Physics.Raycast(ray, out RaycastHit hit, 25f))
            {
                string hitName = hit.collider != null ? hit.collider.gameObject.name : string.Empty;
                bool hitLamp = hitName.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0;
                bool hitPlantOrPot = hitName.IndexOf("Plant", StringComparison.OrdinalIgnoreCase) >= 0
                                     || hitName.IndexOf("Pot", StringComparison.OrdinalIgnoreCase) >= 0
                                     || hitName.IndexOf("Soil", StringComparison.OrdinalIgnoreCase) >= 0;

                if (hitLamp)
                {
                    PerformToolAction(CareTool.ToggleGrowLamp, hit.point);
                    return;
                }

                if (hitPlantOrPot)
                {
                    PerformToolAction(activeTool, hit.point);
                    return;
                }
            }

            // Clicked empty ground/sky -> tracked as missed raycast attempt
            TotalInteractionAttempts++;
            FailedInteractions++;
            SetFeedback("Missed target — click directly on the plant, soil, pot, or grow lamp.");
#endif
        }

        private void UpdateCameraOrbitTransform()
        {
            if (mainCamera == null) return;
            Vector3 pivot = orbitTarget != null ? orbitTarget.position + Vector3.up * 0.55f : new Vector3(0f, 0.85f, 0f);
            Quaternion rot = Quaternion.Euler(orbitPitchDegrees, orbitYawDegrees, 0f);
            Vector3 offset = rot * new Vector3(0f, 0f, -orbitDistance);
            mainCamera.transform.position = pivot + offset;
            mainCamera.transform.LookAt(pivot);
        }

        private void UpdateSoilVisuals()
        {
            if (soilRenderer == null || simulation == null) return;
            soilMpb ??= new MaterialPropertyBlock();
            Color drySoil = new Color(0.49f, 0.37f, 0.25f);
            Color wetSoil = new Color(0.18f, 0.12f, 0.08f);
            Color current = Color.Lerp(drySoil, wetSoil, Mathf.Clamp01(simulation.Moisture));
            soilMpb.SetColor(BaseColorId, current);
            soilMpb.SetColor(ColorId, current);
            soilRenderer.SetPropertyBlock(soilMpb);
        }

        private void EnsureParticleSystems()
        {
            if (waterDropletParticles == null)
            {
                waterDropletParticles = CreateProceduralBurstParticles(
                    "WaterDropletParticles",
                    new Color(0.25f, 0.72f, 1.0f, 0.92f),
                    0.055f,
                    0.85f,
                    gravityModifier: 1.4f,
                    initialSpeed: 1.2f,
                    emitUpward: false);
            }

            if (nutrientSparkleParticles == null)
            {
                nutrientSparkleParticles = CreateProceduralBurstParticles(
                    "NutrientSparkleParticles",
                    new Color(0.95f, 0.84f, 0.24f, 0.95f),
                    0.05f,
                    1.05f,
                    gravityModifier: -0.25f,
                    initialSpeed: 0.95f,
                    emitUpward: true);
            }

            if (pruneLeafParticles == null)
            {
                pruneLeafParticles = CreateProceduralBurstParticles(
                    "PruneLeafParticles",
                    new Color(0.32f, 0.78f, 0.34f, 0.92f),
                    0.048f,
                    0.75f,
                    gravityModifier: 0.65f,
                    initialSpeed: 1.35f,
                    emitUpward: true);
            }
        }

        private ParticleSystem CreateProceduralBurstParticles(
            string objName,
            Color startColor,
            float particleSize,
            float lifetime,
            float gravityModifier,
            float initialSpeed,
            bool emitUpward)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = lifetime;
            main.startSpeed = initialSpeed;
            main.startSize = particleSize;
            main.startColor = startColor;
            main.gravityModifier = gravityModifier;
            main.maxParticles = 64;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.26f;
            if (!emitUpward)
            {
                shape.rotation = new Vector3(180f, 0f, 0f);
            }

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                                    ?? Shader.Find("Sprites/Default");
            if (particleShader != null)
            {
                Material mat = new Material(particleShader);
                mat.color = startColor;
                if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, startColor);
                psr.sharedMaterial = mat;
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static void PlayBurst(ParticleSystem ps, Vector3 worldPos, int count)
        {
            if (ps == null) return;
            ps.transform.position = worldPos;
            ps.Emit(count);
        }

        private void SetFeedback(string message)
        {
            LastFeedbackMessage = message;
            LastFeedbackTime = Time.unscaledTime;
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            if (dayNightCycle == null) dayNightCycle = FindAnyObjectByType<DayNightCycle>();
            if (audioManager == null) audioManager = FindAnyObjectByType<GardenAudioManager>();
            if (mainCamera == null) mainCamera = Camera.main;
            if (orbitTarget == null && simulation != null) orbitTarget = simulation.transform;
        }
    }
}
