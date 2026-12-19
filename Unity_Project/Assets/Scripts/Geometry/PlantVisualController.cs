using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Geometry
{
    /// <summary>
    /// Bridges biological simulation state (<see cref="PlantSimulation"/>), environmental lighting/wind
    /// (<see cref="DayNightCycle"/>), and interactive care impulses (Member 3) to <see cref="ProceduralPlantMesh"/>
    /// and the custom URP foliage shader (<c>VirtualPlantCaretaker/URP/FoliageWindLit</c>).
    /// Uses frame-rate-independent Exponential Moving Average (EMA) smoothing (Lecture 1) and
    /// conflict-safe <see cref="MaterialPropertyBlock"/> updates (always reading existing properties first).
    /// Owned by Member 2 (Procedural FSPM Geometry, Dynamic Mesh Optimization &amp; URP Foliage Shader).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlantVisualController : MonoBehaviour
    {
        public const string FoliageShaderName = "VirtualPlantCaretaker/URP/FoliageWindLit";

        private static readonly int WindStrengthId = Shader.PropertyToID("_WindStrength");
        private static readonly int WindDirectionId = Shader.PropertyToID("_WindDirection");
        private static readonly int WindFrequencyId = Shader.PropertyToID("_WindFrequency");
        private static readonly int WindTurbulenceId = Shader.PropertyToID("_WindTurbulence");
        private static readonly int CareImpulseStrengthId = Shader.PropertyToID("_CareImpulseStrength");
        private static readonly int CareImpulseDirectionId = Shader.PropertyToID("_CareImpulseDirection");
        private static readonly int HealthFactorId = Shader.PropertyToID("_HealthFactor");
        private static readonly int MoistureFactorId = Shader.PropertyToID("_MoistureFactor");
        private static readonly int SubsurfaceIntensityId = Shader.PropertyToID("_SubsurfaceIntensity");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int SubsurfaceColorId = Shader.PropertyToID("_SubsurfaceColor");

        [Header("Scene Links (Auto-Discovered If Unassigned)")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private ProceduralPlantMesh plantMesh;
        [SerializeField] private MeshRenderer meshRenderer;
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private Light dominantSunLight;

        [Header("EMA Visual Smoothing (Lecture 1)")]
        [Tooltip("EMA time constant tau (seconds) for moisture, health, nutrients, and growth visual transitions.")]
        [SerializeField, Range(0.05f, 3.0f)] private float smoothingTauSeconds = 0.35f;
        [Tooltip("Exponential decay rate (1/s) for momentary care-action foliage rustle impulses.")]
        [SerializeField, Range(0.5f, 12.0f)] private float careImpulseDecayRate = 3.2f;
        [SerializeField] private bool autoTriggerRustleOnSimulationSpikes = true;

        [Header("URP Foliage Wind Parameters")]
        [SerializeField, Range(0f, 0.30f)] private float baseWindStrength = 0.045f;
        [SerializeField, Range(0.2f, 6.0f)] private float windFrequency = 1.65f;
        [SerializeField, Range(0f, 1.5f)] private float windTurbulence = 0.45f;
        [SerializeField] private Vector3 windDirection = new Vector3(0.85f, 0f, 0.52f);
        [SerializeField, Range(0f, 1.5f)] private float baseSubsurfaceIntensity = 0.45f;

        [Header("Custom URP Foliage Materials")]
        [SerializeField] private bool autoApplyFoliageMaterials = true;
        [SerializeField] private Material stemFoliageMaterial;
        [SerializeField] private Material leafFoliageMaterial;
        [SerializeField] private Material petalFoliageMaterial;

        private MaterialPropertyBlock propertyBlock;
        private readonly List<Material> runtimeOwnedMaterials = new List<Material>(3);

        // Smoothed EMA biological visual state
        private bool emaInitialized;
        private float displayedMoisture = 0.60f;
        private float displayedHealth = 0.85f;
        private float displayedNutrients = 0.62f;
        private float displayedNormalizedGrowth = 0.15f;
        private float displayedRawGrowth = 0.15f;
        private float displayedBloomFactor;

        // Spike detection for auto care-impulse rustle
        private float prevSimMoisture = -1f;
        private float prevSimNutrients = -1f;
        private float prevSimHealth = -1f;

        // Momentary care impulse state
        private float careImpulseStrength;
        private Vector3 careImpulseDirection = new Vector3(0.2f, -0.35f, 0.92f).normalized;

        // Optional external phototropism override from M1 / M4
        private Vector3? phototropismOverrideWorldDir;
        private Vector3 currentDominantLightDir = new Vector3(0.30f, 0.90f, 0.30f).normalized;

        // Public Read-Only Introspection
        public float DisplayedMoisture => displayedMoisture;
        public float DisplayedHealth => displayedHealth;
        public float DisplayedNutrients => displayedNutrients;
        public float DisplayedNormalizedGrowth => displayedNormalizedGrowth;
        public float DisplayedRawGrowth => displayedRawGrowth;
        public float DisplayedBloomFactor => displayedBloomFactor;
        public float CurrentCareImpulseStrength => careImpulseStrength;
        public Vector3 CurrentDominantLightDir => currentDominantLightDir;
        public float WindStrength => baseWindStrength;
        public Vector3 WindDirection => windDirection;
        public ProceduralPlantMesh PlantMesh => plantMesh;
        public PlantSimulation Simulation => simulation;

        private void Awake()
        {
            ResolveReferences();
            if (autoApplyFoliageMaterials && Application.isPlaying)
            {
                EnsureFoliageMaterialsApplied();
            }

            SnapVisualsToSimulation();
        }

        private void OnEnable()
        {
            ResolveReferences();
            SubscribeToSimulation();
        }

        private void OnDisable()
        {
            UnsubscribeFromSimulation();
            if (plantMesh != null)
            {
                plantMesh.ClearExternalVisualState();
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < runtimeOwnedMaterials.Count; i++)
            {
                Material mat = runtimeOwnedMaterials[i];
                if (mat == null) continue;
                if (Application.isPlaying)
                {
                    Destroy(mat);
                }
                else
                {
                    DestroyImmediate(mat);
                }
            }

            runtimeOwnedMaterials.Clear();
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            StepVisuals(Time.deltaTime);
        }

        /// <summary>
        /// Explicit wiring method for Member 5 (<c>GardenSceneBuilder</c>) or runtime setup scripts.
        /// Any null argument preserves the auto-discovered reference.
        /// </summary>
        public void ConfigureLinks(
            PlantSimulation targetSimulation,
            ProceduralPlantMesh targetPlantMesh,
            DayNightCycle targetDayNight = null,
            Light targetSunLight = null)
        {
            UnsubscribeFromSimulation();
            if (targetSimulation != null) simulation = targetSimulation;
            if (targetPlantMesh != null) plantMesh = targetPlantMesh;
            if (targetDayNight != null) dayNightCycle = targetDayNight;
            if (targetSunLight != null) dominantSunLight = targetSunLight;

            ResolveReferences();
            SubscribeToSimulation();
            SnapVisualsToSimulation();
        }

        /// <summary>
        /// Switches species archetype on the managed <see cref="ProceduralPlantMesh"/>.
        /// </summary>
        public void SetSpecies(PlantSpeciesArchetype archetype)
        {
            ResolveReferences();
            if (plantMesh != null)
            {
                plantMesh.SetSpecies(archetype);
            }
        }

        /// <summary>
        /// Assigns a specific <see cref="SpeciesGeometryProfile"/> asset on the managed <see cref="ProceduralPlantMesh"/>.
        /// </summary>
        public void SetSpeciesProfile(SpeciesGeometryProfile profile)
        {
            ResolveReferences();
            if (plantMesh != null)
            {
                plantMesh.SetSpeciesProfile(profile);
            }
        }

        /// <summary>
        /// Sets wind amplitude and horizontal world direction for <c>FoliageWindURP</c> (called by M4 weather/wind system).
        /// </summary>
        public void SetWindParameters(float strength, Vector3 direction)
        {
            baseWindStrength = Mathf.Clamp(strength, 0f, 0.35f);
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude > 1e-5f)
            {
                windDirection = flat.normalized;
            }

            PushShaderUniforms();
        }

        /// <summary>
        /// Overrides or clears the phototropism light direction (null restores automatic Sun/DayNightCycle tracking).
        /// </summary>
        public void SetPhototropismOverride(Vector3? worldLightDir)
        {
            if (worldLightDir.HasValue && worldLightDir.Value.sqrMagnitude > 1e-5f)
            {
                phototropismOverrideWorldDir = worldLightDir.Value.normalized;
            }
            else
            {
                phototropismOverrideWorldDir = null;
            }
        }

        /// <summary>
        /// Triggers a decaying organic foliage rustle impulse in <c>FoliageWindURP</c>.
        /// Exposed directly for Member 3 (<c>GardenInteractionController</c>) on Water/Fertilize/Prune actions.
        /// </summary>
        public void TriggerCareImpulse(float intensity, Vector3 worldDirection)
        {
            float clamped = Mathf.Clamp01(intensity);
            careImpulseStrength = Mathf.Clamp01(Mathf.Max(careImpulseStrength, clamped));
            if (worldDirection.sqrMagnitude > 1e-5f)
            {
                careImpulseDirection = worldDirection.normalized;
            }

            PushShaderUniforms();
        }

        /// <summary>
        /// Convenience 1-line adapter for M3/M5 event wiring (e.g. <c>GardenInteractionController.OnCareFeedbackTriggered</c>).
        /// Accepts either a world-space direction vector or a world-space hit point and converts it into a
        /// clean decaying foliage rustle impulse.
        /// </summary>
        public void HandleExternalCareImpulse(Vector3 worldHitOrDir, float intensity = 0.75f)
        {
            Vector3 pushDir = worldHitOrDir;
            if (pushDir.sqrMagnitude > 1.25f)
            {
                // Treat as a world hit point; push canopy gently away from impact point + slight downward dip
                Vector3 fromHit = (transform.position + Vector3.up * 0.45f) - worldHitOrDir;
                pushDir = fromHit.sqrMagnitude > 1e-4f
                    ? (fromHit.normalized + Vector3.down * 0.25f).normalized
                    : new Vector3(0.2f, -0.35f, 0.92f).normalized;
            }
            else if (pushDir.sqrMagnitude < 1e-5f)
            {
                pushDir = new Vector3(0.2f, -0.35f, 0.92f).normalized;
            }

            TriggerCareImpulse(intensity, pushDir);
        }

        /// <summary>
        /// Binds custom URP foliage materials onto submeshes 0 (Stem), 1 (Leaves), and 2 (Petals).
        /// Clears stale per-submesh property blocks so renderer-level shader uniforms apply cleanly to all 3 submeshes.
        /// </summary>
        public void ApplyFoliageShaderMaterials(Material stem, Material leaf, Material petal)
        {
            ResolveReferences();
            if (stem != null) stemFoliageMaterial = stem;
            if (leaf != null) leafFoliageMaterial = leaf;
            if (petal != null) petalFoliageMaterial = petal;

            if (meshRenderer == null || stemFoliageMaterial == null || leafFoliageMaterial == null || petalFoliageMaterial == null)
            {
                return;
            }

            meshRenderer.sharedMaterials = new[] { stemFoliageMaterial, leafFoliageMaterial, petalFoliageMaterial };

            // Clear legacy per-submesh color blocks so renderer-level MaterialPropertyBlock governs all 3 submeshes
            for (int i = 0; i < 3; i++)
            {
                meshRenderer.SetPropertyBlock(null, i);
            }

            PushShaderUniforms();
        }

        /// <summary>
        /// Auto-provisions runtime <c>FoliageWindURP</c> materials if explicit Inspector assets are unassigned.
        /// Safe to call repeatedly without leaking runtime material instances.
        /// </summary>
        public bool EnsureFoliageMaterialsApplied()
        {
            ResolveReferences();
            if (meshRenderer == null)
            {
                return false;
            }

            if (stemFoliageMaterial != null && leafFoliageMaterial != null && petalFoliageMaterial != null)
            {
                ApplyFoliageShaderMaterials(stemFoliageMaterial, leafFoliageMaterial, petalFoliageMaterial);
                return true;
            }

            // Already bound with 3 valid FoliageWindLit materials -> just refresh uniforms without allocating new mats
            Material[] currentMats = meshRenderer.sharedMaterials;
            if (currentMats != null && currentMats.Length >= 3
                && currentMats[0] != null && currentMats[0].shader != null && currentMats[0].shader.name == FoliageShaderName
                && currentMats[1] != null && currentMats[1].shader != null && currentMats[1].shader.name == FoliageShaderName
                && currentMats[2] != null && currentMats[2].shader != null && currentMats[2].shader.name == FoliageShaderName)
            {
                PushShaderUniforms();
                return true;
            }

            Shader foliageShader = Shader.Find(FoliageShaderName);
            if (foliageShader == null)
            {
                return false;
            }

            Material stem = stemFoliageMaterial ?? CreateRuntimeFoliageMaterial(foliageShader, "RuntimeFoliageStemURP", smoothness: 0.20f, subsurface: new Color(0.32f, 0.56f, 0.20f, 1f), subsurfaceIntensity: 0.18f);
            Material leaf = leafFoliageMaterial ?? CreateRuntimeFoliageMaterial(foliageShader, "RuntimeFoliageLeafURP", smoothness: 0.30f, subsurface: new Color(0.54f, 0.90f, 0.28f, 1f), subsurfaceIntensity: 0.48f);
            Material petal = petalFoliageMaterial ?? CreateRuntimeFoliageMaterial(foliageShader, "RuntimeFoliagePetalURP", smoothness: 0.36f, subsurface: new Color(1.0f, 0.72f, 0.80f, 1f), subsurfaceIntensity: 0.56f);

            ApplyFoliageShaderMaterials(stem, leaf, petal);
            return true;
        }

        /// <summary>
        /// Immediately snaps EMA visual state to current <see cref="PlantSimulation"/> values (for deterministic tests/screenshots).
        /// </summary>
        public void SnapVisualsToSimulation()
        {
            ResolveReferences();
            ReadSimulationTargets(out float targetM, out float targetH, out float targetN, out float targetNormG, out float targetRawG);

            displayedMoisture = targetM;
            displayedHealth = targetH;
            displayedNutrients = targetN;
            displayedNormalizedGrowth = targetNormG;
            displayedRawGrowth = targetRawG;
            emaInitialized = true;

            prevSimMoisture = targetM;
            prevSimNutrients = targetN;
            prevSimHealth = targetH;

            UpdatePhototropismVector();
            if (plantMesh != null)
            {
                plantMesh.ApplyVisualState(displayedNormalizedGrowth, displayedRawGrowth, displayedMoisture, displayedHealth, displayedNutrients, forceRebuild: true);
                displayedBloomFactor = plantMesh.CurrentBloomFactor;
            }

            PushShaderUniforms();
        }

        /// <summary>
        /// Advances EMA visual smoothing, care-impulse decay, phototropism, mesh update, and shader MPB by <paramref name="deltaTime"/> seconds.
        /// Called automatically in Play mode; exposed publicly for deterministic verification tests.
        /// </summary>
        public void StepVisuals(float deltaTime)
        {
            ResolveReferences();
            float dt = Mathf.Clamp(deltaTime, 0.0001f, 0.5f);

            ReadSimulationTargets(out float targetM, out float targetH, out float targetN, out float targetNormG, out float targetRawG);

            if (!emaInitialized)
            {
                SnapVisualsToSimulation();
                return;
            }

            // Detect sudden care impulses (watering, fertilizing, pruning) when M3 is not wired directly yet
            if (autoTriggerRustleOnSimulationSpikes)
            {
                DetectAndTriggerSimulationSpikes(targetM, targetN, targetH);
            }

            // Exponential Moving Average (EMA) smoothing: alpha = 1 - exp(-dt / tau) (Lecture 1)
            float tau = Mathf.Max(0.02f, smoothingTauSeconds);
            float alpha = 1f - Mathf.Exp(-dt / tau);

            displayedMoisture = Mathf.Lerp(displayedMoisture, targetM, alpha);
            displayedHealth = Mathf.Lerp(displayedHealth, targetH, alpha);
            displayedNutrients = Mathf.Lerp(displayedNutrients, targetN, alpha);
            displayedNormalizedGrowth = Mathf.Lerp(displayedNormalizedGrowth, targetNormG, alpha);
            displayedRawGrowth = Mathf.Lerp(displayedRawGrowth, targetRawG, alpha);

            // Smooth exponential decay of momentary care-impulse rustle
            if (careImpulseStrength > 0f)
            {
                careImpulseStrength *= Mathf.Exp(-Mathf.Max(0.2f, careImpulseDecayRate) * dt);
                if (careImpulseStrength < 0.001f)
                {
                    careImpulseStrength = 0f;
                }
            }

            UpdatePhototropismVector();

            if (plantMesh != null)
            {
                plantMesh.ApplyVisualState(
                    displayedNormalizedGrowth,
                    displayedRawGrowth,
                    displayedMoisture,
                    displayedHealth,
                    displayedNutrients,
                    forceRebuild: false);
                displayedBloomFactor = Mathf.Lerp(displayedBloomFactor, plantMesh.CurrentBloomFactor, alpha);
            }

            PushShaderUniforms();
        }

        private void DetectAndTriggerSimulationSpikes(float curM, float curN, float curH)
        {
            if (prevSimMoisture >= 0f)
            {
                if (curM - prevSimMoisture > 0.08f)
                {
                    TriggerCareImpulse(0.72f, new Vector3(0.15f, -0.85f, 0.50f));
                }
                else if (curN - prevSimNutrients > 0.08f)
                {
                    TriggerCareImpulse(0.45f, new Vector3(0.45f, 0.35f, 0.82f));
                }
                else if (curH - prevSimHealth > 0.06f)
                {
                    TriggerCareImpulse(0.65f, new Vector3(0.85f, 0.15f, 0.50f));
                }
            }

            prevSimMoisture = curM;
            prevSimNutrients = curN;
            prevSimHealth = curH;
        }

        private void UpdatePhototropismVector()
        {
            if (phototropismOverrideWorldDir.HasValue)
            {
                currentDominantLightDir = phototropismOverrideWorldDir.Value;
            }
            else
            {
                Light sun = ResolveSunLight();
                if (sun != null)
                {
                    // Directional light shines along sun.transform.forward; plants bend TOWARD -forward
                    Vector3 toSun = -sun.transform.forward;
                    if (toSun.y < 0.05f)
                    {
                        // At night, lean gently upward (or toward grow lamp if active)
                        toSun = dayNightCycle != null && dayNightCycle.GrowLampEnabled
                            ? new Vector3(-0.12f, 0.98f, -0.04f).normalized
                            : Vector3.up;
                    }

                    currentDominantLightDir = toSun.normalized;
                }
                else
                {
                    currentDominantLightDir = new Vector3(0.25f, 0.94f, 0.22f).normalized;
                }
            }

            if (plantMesh != null)
            {
                plantMesh.SetPhototropismDirection(currentDominantLightDir);
            }
        }

        private void PushShaderUniforms()
        {
            if (meshRenderer == null)
            {
                return;
            }

            propertyBlock ??= new MaterialPropertyBlock();

            // CONFLICT-SAFE MPB PATTERN: Always read existing properties before writing
            meshRenderer.GetPropertyBlock(propertyBlock);

            float solarBoost = dayNightCycle != null ? Mathf.Lerp(0.75f, 1.15f, dayNightCycle.CurrentEffectiveLight) : 1.0f;
            Vector3 flatWind = new Vector3(windDirection.x, 0f, windDirection.z);
            if (flatWind.sqrMagnitude < 1e-5f) flatWind = new Vector3(0.85f, 0f, 0.52f);
            flatWind.Normalize();

            propertyBlock.SetFloat(WindStrengthId, baseWindStrength * solarBoost);
            propertyBlock.SetVector(WindDirectionId, new Vector4(flatWind.x, 0f, flatWind.z, 0f));
            propertyBlock.SetFloat(WindFrequencyId, windFrequency);
            propertyBlock.SetFloat(WindTurbulenceId, windTurbulence);
            propertyBlock.SetFloat(CareImpulseStrengthId, careImpulseStrength);
            propertyBlock.SetVector(CareImpulseDirectionId, new Vector4(careImpulseDirection.x, careImpulseDirection.y, careImpulseDirection.z, 0f));
            propertyBlock.SetFloat(HealthFactorId, Mathf.Clamp01(displayedHealth));
            propertyBlock.SetFloat(MoistureFactorId, Mathf.Clamp01(displayedMoisture));
            propertyBlock.SetFloat(SubsurfaceIntensityId, baseSubsurfaceIntensity * solarBoost);

            meshRenderer.SetPropertyBlock(propertyBlock);
        }

        private Material CreateRuntimeFoliageMaterial(
            Shader shader,
            string matName,
            float smoothness,
            Color subsurface,
            float subsurfaceIntensity)
        {
            Material mat = new Material(shader) { name = matName };
            mat.SetColor(BaseColorId, Color.white);
            mat.SetFloat(SmoothnessId, smoothness);
            mat.SetColor(SubsurfaceColorId, subsurface);
            mat.SetFloat(SubsurfaceIntensityId, subsurfaceIntensity);
            runtimeOwnedMaterials.Add(mat);
            return mat;
        }

        private void ReadSimulationTargets(
            out float moisture,
            out float health,
            out float nutrients,
            out float normGrowth,
            out float rawGrowth)
        {
            if (simulation != null)
            {
                moisture = Mathf.Clamp01(simulation.Moisture);
                health = Mathf.Clamp01(simulation.Health);
                nutrients = Mathf.Clamp01(simulation.Nutrients);
                normGrowth = Mathf.Clamp01(simulation.NormalizedGrowth);
                rawGrowth = Mathf.Max(0f, simulation.Growth);
            }
            else
            {
                moisture = 0.60f;
                health = 0.85f;
                nutrients = 0.62f;
                normGrowth = 0.45f;
                rawGrowth = 0.45f;
            }
        }

        private void HandleSimulationTicked(PlantStateSnapshot snapshot)
        {
            if (!autoTriggerRustleOnSimulationSpikes || !emaInitialized)
            {
                return;
            }

            DetectAndTriggerSimulationSpikes(snapshot.moisture, snapshot.nutrients, snapshot.health);
        }

        private void SubscribeToSimulation()
        {
            if (simulation != null)
            {
                simulation.OnSimulationTicked -= HandleSimulationTicked;
                simulation.OnSimulationTicked += HandleSimulationTicked;
            }
        }

        private void UnsubscribeFromSimulation()
        {
            if (simulation != null)
            {
                simulation.OnSimulationTicked -= HandleSimulationTicked;
            }
        }

        private Light ResolveSunLight()
        {
            if (dominantSunLight != null)
            {
                return dominantSunLight;
            }

            if (dayNightCycle != null)
            {
                dominantSunLight = dayNightCycle.GetComponent<Light>();
                if (dominantSunLight != null)
                {
                    return dominantSunLight;
                }
            }

            if (RenderSettings.sun != null)
            {
                dominantSunLight = RenderSettings.sun;
                return dominantSunLight;
            }

            return null;
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = GetComponent<PlantSimulation>();
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();

            if (plantMesh == null) plantMesh = GetComponent<ProceduralPlantMesh>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
            if (dayNightCycle == null) dayNightCycle = FindAnyObjectByType<DayNightCycle>();
        }
    }
}
