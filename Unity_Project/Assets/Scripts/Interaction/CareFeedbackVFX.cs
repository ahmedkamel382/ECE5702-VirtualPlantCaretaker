using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Procedural URP visual feedback for plant care (Member 3, Phase C).
    /// Produces a water droplet arc, rising golden nutrient sparkles, a leaf-snip prune burst,
    /// a subtle pulsing selection ring around the active pot, and a diegetic tool-colored
    /// hover ring that previews the active tool on the pot rim.
    /// All effects are auto-provisioned in Play mode when references are unassigned, and the
    /// same static configuration helpers are reused by the editor prefab builder so the
    /// prefabs under <c>Assets/Prefabs/Interaction/</c> match runtime behaviour exactly.
    /// </summary>
    [DisallowMultipleComponent]
    public class CareFeedbackVFX : MonoBehaviour
    {
        /// <summary>Normalized radius (in ring texture UV space) of the glowing ring band centre.</summary>
        public const float RingBandCenterNormalized = 0.84f;

        public static readonly Color WaterParticleColor = new Color(0.42f, 0.82f, 1.0f, 0.95f);
        public static readonly Color FertilizerParticleColor = new Color(1.0f, 0.84f, 0.35f, 0.95f);
        public static readonly Color PruneParticleColor = new Color(0.42f, 0.85f, 0.42f, 0.96f);

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        [Header("Burst Particle Systems (auto-created if unassigned)")]
        [SerializeField] private ParticleSystem waterDropletParticles;
        [SerializeField] private ParticleSystem nutrientSparkleParticles;
        [SerializeField] private ParticleSystem pruneLeafParticles;

        [Header("Highlight Rings (auto-created if unassigned)")]
        [SerializeField] private Renderer selectionRingRenderer;
        [SerializeField] private Renderer hoverRingRenderer;

        [Header("Burst Counts")]
        [SerializeField] private int waterParticlesPerBurst = 28;
        [SerializeField] private int fertilizerParticlesPerBurst = 24;
        [SerializeField] private int pruneParticlesPerBurst = 18;

        [Header("Highlight Rings")]
        [SerializeField] private Color selectionRingColor = new Color(0.64f, 1.0f, 0.76f, 0.62f);
        [SerializeField] private float selectionRingMargin = 0.055f;
        [SerializeField] private float hoverRingMargin = 0.012f;
        [SerializeField] private float selectionRingHeightOffset = 0.018f;
        [SerializeField] private float hoverRingHeightOffset = 0.036f;
        [SerializeField] private float ringSmoothDamping = 14f;
        [SerializeField] private float ringPulseSpeed = 2.4f;
        [SerializeField, Range(0f, 1f)] private float ringPulseAmount = 0.22f;

        [Header("Runtime Autoprovision")]
        [SerializeField] private bool autoCreateMissingEffects = true;

        private readonly List<UnityEngine.Object> runtimeOwnedAssets = new List<UnityEngine.Object>();
        private readonly HashSet<GameObject> runtimeCreatedObjects = new HashSet<GameObject>();
        private readonly Dictionary<PlantSimulation, RingAnchor> ringAnchorCache = new Dictionary<PlantSimulation, RingAnchor>();

        private Material runtimeWaterMaterial;
        private Material runtimeNutrientMaterial;
        private Material runtimePruneMaterial;
        private Material runtimeRingMaterial;

        private MaterialPropertyBlock ringMpb;
        private bool initialized;

        private PlantSimulation selectedPlant;
        private PlantSimulation hoveredPlant;
        private CareTool activeTool = CareTool.Water;

        private bool hasSelectionAnchor;
        private Vector3 selectionTargetCenter;
        private float selectionTargetRadius;
        private bool selectionAnchorSmoothed;
        private Vector3 smoothedSelectionCenter;
        private float smoothedSelectionRadius;
        private float selectionAlpha;

        private bool hasHoverAnchor;
        private Vector3 hoverTargetCenter;
        private float hoverTargetRadius;
        private bool hoverAnchorSmoothed;
        private Vector3 smoothedHoverCenter;
        private float smoothedHoverRadius;
        private float hoverAlpha;

        /// <summary>Raised after a burst is emitted (tool + world-space burst origin). Useful for automated tests.</summary>
        public event Action<CareTool, Vector3> OnBurstEmitted;

        public bool IsInitialized => initialized;
        public PlantSimulation SelectedPlant => selectedPlant;
        public PlantSimulation HoveredPlant => hoveredPlant;
        public CareTool ActiveTool => activeTool;

        public int WaterBurstCount { get; private set; }
        public int FertilizerBurstCount { get; private set; }
        public int PruneBurstCount { get; private set; }

        public ParticleSystem WaterParticles => waterDropletParticles;
        public ParticleSystem NutrientParticles => nutrientSparkleParticles;
        public ParticleSystem PruneParticles => pruneLeafParticles;
        public Renderer SelectionRingRenderer => selectionRingRenderer;
        public Renderer HoverRingRenderer => hoverRingRenderer;
        public bool IsSelectionRingVisible => selectionRingRenderer != null && selectionRingRenderer.enabled;
        public bool IsHoverRingVisible => hoverRingRenderer != null && hoverRingRenderer.enabled;

        private struct RingAnchor
        {
            public bool valid;
            public Vector3 center;
            public float topY;
            public float radius;
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            EnsureInitialized();
            UpdateRings(Time.unscaledDeltaTime);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < runtimeOwnedAssets.Count; i++)
            {
                UnityEngine.Object asset = runtimeOwnedAssets[i];
                if (asset == null)
                {
                    continue;
                }

                if (Application.isPlaying)
                {
                    Destroy(asset);
                }
                else
                {
                    DestroyImmediate(asset);
                }
            }

            runtimeOwnedAssets.Clear();
            runtimeCreatedObjects.Clear();
            ringAnchorCache.Clear();
        }

        /// <summary>
        /// Assigns external effect references (prefab instances or existing scene objects).
        /// Null arguments leave the current reference untouched. Runtime auto-created objects
        /// that are being replaced are destroyed safely.
        /// </summary>
        public void ConfigureExternalEffects(
            ParticleSystem water,
            ParticleSystem nutrient,
            ParticleSystem prune,
            Renderer selectionRing = null,
            Renderer hoverRing = null)
        {
            AssignExternalParticle(ref waterDropletParticles, water);
            AssignExternalParticle(ref nutrientSparkleParticles, nutrient);
            AssignExternalParticle(ref pruneLeafParticles, prune);
            AssignExternalRenderer(ref selectionRingRenderer, selectionRing);
            AssignExternalRenderer(ref hoverRingRenderer, hoverRing);
        }

        /// <summary>
        /// Creates any missing burst systems and highlight rings. Safe to call repeatedly.
        /// In edit mode this only runs when explicitly invoked (e.g. by tests or tooling).
        /// </summary>
        public void EnsureInitialized()
        {
            if (initialized)
            {
                return;
            }

            if (!autoCreateMissingEffects)
            {
                initialized = true;
                return;
            }

            if (waterDropletParticles == null)
            {
                waterDropletParticles = CreateRuntimeBurst(
                    "WaterDropletParticles",
                    (ps, mat) => ConfigureWaterBurst(ps, mat),
                    EnsureRuntimeWaterMaterial());
            }

            if (nutrientSparkleParticles == null)
            {
                nutrientSparkleParticles = CreateRuntimeBurst(
                    "NutrientSparkleParticles",
                    (ps, mat) => ConfigureFertilizerBurst(ps, mat),
                    EnsureRuntimeNutrientMaterial());
            }

            if (pruneLeafParticles == null)
            {
                pruneLeafParticles = CreateRuntimeBurst(
                    "PruneLeafParticles",
                    (ps, mat) => ConfigurePruneBurst(ps, mat),
                    EnsureRuntimePruneMaterial());
            }

            if (selectionRingRenderer == null)
            {
                selectionRingRenderer = CreateRuntimeRing("SelectionHighlightRing");
            }

            if (hoverRingRenderer == null)
            {
                hoverRingRenderer = CreateRuntimeRing("HoverHighlightRing");
            }

            initialized = true;
        }

        /// <summary>
        /// Advances ring smoothing/pulse by <paramref name="deltaTime"/> seconds.
        /// Update calls this automatically in Play mode; exposed for deterministic tests/previews.
        /// </summary>
        public void AdvanceEffects(float deltaTime)
        {
            EnsureInitialized();
            UpdateRings(Mathf.Max(0.0001f, deltaTime));
        }

        #region Public playback API

        /// <summary>
        /// Emits a downward water droplet arc above the hit point.
        /// </summary>
        public void PlayWaterBurst(Vector3 hitPoint, PlantSimulation plant = null)
        {
            EnsureInitialized();
            Vector3 origin = hitPoint + Vector3.up * 0.38f;
            if (waterDropletParticles != null)
            {
                EmitBurst(waterDropletParticles, origin, waterParticlesPerBurst);
                WaterBurstCount++;
            }

            OnBurstEmitted?.Invoke(CareTool.Water, origin);
        }

        /// <summary>
        /// Emits rising golden nutrient sparkles around the hit point.
        /// </summary>
        public void PlayFertilizerBurst(Vector3 hitPoint, PlantSimulation plant = null)
        {
            EnsureInitialized();
            Vector3 origin = hitPoint + Vector3.up * 0.05f;
            if (nutrientSparkleParticles != null)
            {
                EmitBurst(nutrientSparkleParticles, origin, fertilizerParticlesPerBurst);
                FertilizerBurstCount++;
            }

            OnBurstEmitted?.Invoke(CareTool.Fertilize, origin);
        }

        /// <summary>
        /// Emits a leaf-snip burst of spinning foliage pieces from the trimmed spot.
        /// </summary>
        public void PlayPruneBurst(Vector3 hitPoint, PlantSimulation plant = null)
        {
            EnsureInitialized();
            Vector3 origin = hitPoint + Vector3.up * 0.12f;
            if (pruneLeafParticles != null)
            {
                EmitBurst(pruneLeafParticles, origin, pruneParticlesPerBurst);
                PruneBurstCount++;
            }

            OnBurstEmitted?.Invoke(CareTool.Prune, origin);
        }

        /// <summary>
        /// Moves the pulsing selection ring to the active plant's pot rim (null hides it).
        /// </summary>
        public void SetSelectedPlant(PlantSimulation plant)
        {
            EnsureInitialized();
            if (selectedPlant != plant)
            {
                selectedPlant = plant;
            }

            if (plant == null)
            {
                hasSelectionAnchor = false;
                return;
            }

            SetSelectionTarget(plant);
        }

        /// <summary>
        /// Shows the subtle diegetic tool cursor ring on the hovered plant's pot rim,
        /// tinted by the active care tool (null hides it).
        /// </summary>
        public void SetHoveredPlant(PlantSimulation plant, CareTool tool)
        {
            activeTool = tool;
            if (hoveredPlant == plant)
            {
                if (plant != null && !hasHoverAnchor && Application.isPlaying)
                {
                    EnsureInitialized();
                    SetHoverTarget(plant);
                }

                return;
            }

            hoveredPlant = plant;
            if (plant == null)
            {
                hasHoverAnchor = false;
                return;
            }

            EnsureInitialized();
            SetHoverTarget(plant);
            if (hoverAlpha <= 0.01f)
            {
                hoverAnchorSmoothed = false;
            }
        }

        public void ClearSelection()
        {
            SetSelectedPlant(null);
        }

        public void ClearHover()
        {
            SetHoveredPlant(null, activeTool);
        }

        public void InvalidateRingAnchors()
        {
            ringAnchorCache.Clear();
        }

        /// <summary>
        /// Ring tint associated with the active care tool (used for the hover preview ring).
        /// </summary>
        public static Color GetToolRingColor(CareTool tool)
        {
            switch (tool)
            {
                case CareTool.Water:
                    return new Color(0.38f, 0.78f, 1.0f, 0.55f);
                case CareTool.Fertilize:
                    return new Color(1.0f, 0.83f, 0.35f, 0.55f);
                case CareTool.Prune:
                    return new Color(0.45f, 0.88f, 0.52f, 0.55f);
                case CareTool.ToggleGrowLamp:
                    return new Color(1.0f, 0.68f, 0.45f, 0.55f);
                default:
                    return new Color(1f, 1f, 1f, 0.5f);
            }
        }

        #endregion

        #region Ring state and updates

        private void SetSelectionTarget(PlantSimulation plant)
        {
            RingAnchor anchor = ResolveRingAnchor(plant);
            selectionTargetCenter = anchor.center;
            selectionTargetRadius = anchor.radius;
            hasSelectionAnchor = anchor.valid;
        }

        private void SetHoverTarget(PlantSimulation plant)
        {
            RingAnchor anchor = ResolveRingAnchor(plant);
            hoverTargetCenter = anchor.center;
            hoverTargetRadius = anchor.radius;
            hasHoverAnchor = anchor.valid;
        }

        private RingAnchor ResolveRingAnchor(PlantSimulation plant)
        {
            if (plant == null)
            {
                return default;
            }

            if (ringAnchorCache.TryGetValue(plant, out RingAnchor cached) && cached.valid)
            {
                return cached;
            }

            RingAnchor anchor = ComputeRingAnchor(plant);
            ringAnchorCache[plant] = anchor;
            return anchor;
        }

        private static RingAnchor ComputeRingAnchor(PlantSimulation plant)
        {
            Transform plantTransform = plant.transform;

            Renderer potRenderer = FindClosestRendererByKeyword(plantTransform, "rim", 3.5f);
            if (potRenderer == null)
            {
                potRenderer = FindClosestRendererByKeyword(plantTransform, "soil", 3.5f);
            }

            if (potRenderer == null)
            {
                potRenderer = FindClosestRendererByKeyword(plantTransform, "pot", 3.5f);
            }

            if (potRenderer != null)
            {
                Bounds bounds = potRenderer.bounds;
                return new RingAnchor
                {
                    valid = true,
                    center = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z),
                    topY = bounds.max.y,
                    radius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z), 0.15f, 1.5f)
                };
            }

            // Fallback when a plant prefab has no discoverable pot/soil mesh (procedural plant root sits at soil level).
            return new RingAnchor
            {
                valid = true,
                center = plantTransform.position,
                topY = plantTransform.position.y,
                radius = 0.45f
            };
        }

        private static Renderer FindClosestRendererByKeyword(Transform plantTransform, string keyword, float maxHorizontalDistance)
        {
            Renderer[] renderers = FindObjectsByType<Renderer>();
            Vector3 plantPos = plantTransform.position;
            float bestSqr = maxHorizontalDistance * maxHorizontalDistance;
            Renderer best = null;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.gameObject == null)
                {
                    continue;
                }

                string objectName = renderer.gameObject.name;
                if (objectName.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                Vector3 boundsCenter = renderer.bounds.center;
                float dx = boundsCenter.x - plantPos.x;
                float dz = boundsCenter.z - plantPos.z;
                float sqr = dx * dx + dz * dz;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = renderer;
                }
            }

            return best;
        }

        private void UpdateRings(float dt)
        {
            float safeDt = Mathf.Max(0.0001f, dt);
            float smooth = 1f - Mathf.Exp(-Mathf.Max(0.01f, ringSmoothDamping) * safeDt);
            UpdateSelectionRing(smooth);
            UpdateHoverRing(smooth);
        }

        private void UpdateSelectionRing(float smooth)
        {
            if (selectionRingRenderer == null)
            {
                return;
            }

            bool hasTarget = selectedPlant != null && hasSelectionAnchor;
            selectionAlpha = Mathf.Lerp(selectionAlpha, hasTarget ? 1f : 0f, smooth);

            if (hasTarget)
            {
                if (!selectionAnchorSmoothed)
                {
                    smoothedSelectionCenter = selectionTargetCenter;
                    smoothedSelectionRadius = selectionTargetRadius;
                    selectionAnchorSmoothed = true;
                }
                else
                {
                    smoothedSelectionCenter = Vector3.Lerp(smoothedSelectionCenter, selectionTargetCenter, smooth);
                    smoothedSelectionRadius = Mathf.Lerp(smoothedSelectionRadius, selectionTargetRadius, smooth);
                }
            }

            if (selectionAlpha <= 0.002f && !hasTarget)
            {
                selectionAlpha = 0f;
                if (selectionRingRenderer.enabled)
                {
                    selectionRingRenderer.enabled = false;
                }

                return;
            }

            if (!selectionRingRenderer.enabled)
            {
                selectionRingRenderer.enabled = true;
            }

            float pulse01 = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * ringPulseSpeed);
            float bandRadius = smoothedSelectionRadius + selectionRingMargin + pulse01 * 0.003f;
            float scale = 2f * bandRadius / RingBandCenterNormalized;

            Transform ringTransform = selectionRingRenderer.transform;
            ringTransform.position = smoothedSelectionCenter + Vector3.up * selectionRingHeightOffset;
            ringTransform.rotation = Quaternion.Euler(90f, 0f, 0f);
            ringTransform.localScale = new Vector3(scale, scale, scale);

            float pulseAlpha = 1f - ringPulseAmount * (1f - pulse01);
            Color color = selectionRingColor;
            color.a *= selectionAlpha * pulseAlpha;
            ApplyRendererColor(selectionRingRenderer, color);
        }

        private void UpdateHoverRing(float smooth)
        {
            if (hoverRingRenderer == null)
            {
                return;
            }

            bool hasTarget = hoveredPlant != null && hasHoverAnchor;
            hoverAlpha = Mathf.Lerp(hoverAlpha, hasTarget ? 1f : 0f, smooth);

            if (hasTarget)
            {
                if (!hoverAnchorSmoothed)
                {
                    smoothedHoverCenter = hoverTargetCenter;
                    smoothedHoverRadius = hoverTargetRadius;
                    hoverAnchorSmoothed = true;
                }
                else
                {
                    smoothedHoverCenter = Vector3.Lerp(smoothedHoverCenter, hoverTargetCenter, smooth);
                    smoothedHoverRadius = Mathf.Lerp(smoothedHoverRadius, hoverTargetRadius, smooth);
                }
            }

            if (hoverAlpha <= 0.002f && !hasTarget)
            {
                hoverAlpha = 0f;
                if (hoverRingRenderer.enabled)
                {
                    hoverRingRenderer.enabled = false;
                }

                return;
            }

            if (!hoverRingRenderer.enabled)
            {
                hoverRingRenderer.enabled = true;
            }

            float bandRadius = smoothedHoverRadius + hoverRingMargin;
            float scale = 2f * bandRadius / RingBandCenterNormalized;

            Transform ringTransform = hoverRingRenderer.transform;
            ringTransform.position = smoothedHoverCenter + Vector3.up * hoverRingHeightOffset;
            ringTransform.rotation = Quaternion.Euler(90f, 0f, 0f);
            ringTransform.localScale = new Vector3(scale, scale, scale);

            Color color = GetToolRingColor(activeTool);
            color.a *= hoverAlpha;
            ApplyRendererColor(hoverRingRenderer, color);
        }

        private void ApplyRendererColor(Renderer renderer, Color color)
        {
            if (renderer == null)
            {
                return;
            }

            ringMpb ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(ringMpb);
            ringMpb.SetColor(BaseColorId, color);
            ringMpb.SetColor(ColorId, color);
            renderer.SetPropertyBlock(ringMpb);
        }

        #endregion

        #region Runtime provisioning

        private ParticleSystem CreateRuntimeBurst(string objectName, Action<ParticleSystem, Material> configure, Material material)
        {
            GameObject go = new GameObject(objectName);
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            configure(ps, material);
            runtimeCreatedObjects.Add(go);
            return ps;
        }

        private Renderer CreateRuntimeRing(string objectName)
        {
            GameObject go = new GameObject(objectName);
            go.transform.SetParent(transform, false);

            MeshFilter meshFilter = go.AddComponent<MeshFilter>();
            Mesh quad = CreateQuadMesh();
            runtimeOwnedAssets.Add(quad);
            meshFilter.sharedMesh = quad;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = EnsureRuntimeRingMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;

            runtimeCreatedObjects.Add(go);
            return renderer;
        }

        private Material EnsureRuntimeWaterMaterial()
        {
            if (runtimeWaterMaterial == null)
            {
                Texture2D texture = CreateSoftCircleTexture();
                runtimeOwnedAssets.Add(texture);
                runtimeWaterMaterial = CreateParticleMaterial(texture, additive: false);
                runtimeOwnedAssets.Add(runtimeWaterMaterial);
            }

            return runtimeWaterMaterial;
        }

        private Material EnsureRuntimeNutrientMaterial()
        {
            if (runtimeNutrientMaterial == null)
            {
                Texture2D texture = CreateSparkleStarTexture();
                runtimeOwnedAssets.Add(texture);
                runtimeNutrientMaterial = CreateParticleMaterial(texture, additive: true);
                runtimeOwnedAssets.Add(runtimeNutrientMaterial);
            }

            return runtimeNutrientMaterial;
        }

        private Material EnsureRuntimePruneMaterial()
        {
            if (runtimePruneMaterial == null)
            {
                Texture2D texture = CreateLeafTexture();
                runtimeOwnedAssets.Add(texture);
                runtimePruneMaterial = CreateParticleMaterial(texture, additive: false);
                runtimeOwnedAssets.Add(runtimePruneMaterial);
            }

            return runtimePruneMaterial;
        }

        private Material EnsureRuntimeRingMaterial()
        {
            if (runtimeRingMaterial == null)
            {
                Texture2D texture = CreateRingGlowTexture();
                runtimeOwnedAssets.Add(texture);
                runtimeRingMaterial = CreateRingMaterial(texture);
                runtimeOwnedAssets.Add(runtimeRingMaterial);
            }

            return runtimeRingMaterial;
        }

        private void AssignExternalParticle(ref ParticleSystem slot, ParticleSystem external)
        {
            if (external == null || slot == external)
            {
                return;
            }

            if (slot != null && runtimeCreatedObjects.Remove(slot.gameObject))
            {
                DestroyOwnedObject(slot.gameObject);
            }

            slot = external;
        }

        private void AssignExternalRenderer(ref Renderer slot, Renderer external)
        {
            if (external == null || slot == external)
            {
                return;
            }

            if (slot != null && runtimeCreatedObjects.Remove(slot.gameObject))
            {
                DestroyOwnedObject(slot.gameObject);
            }

            slot = external;
        }

        private static void DestroyOwnedObject(UnityEngine.Object obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }

        #endregion

        #region Shared procedural builders (runtime + editor prefab builder)

        private static void EmitBurst(ParticleSystem ps, Vector3 worldPos, int count)
        {
            if (ps == null)
            {
                return;
            }

            ps.transform.position = worldPos;
            ps.Play(false);
            ps.Emit(Mathf.Max(1, count));
        }

        /// <summary>
        /// Configures a particle system as the downward-falling water droplet arc.
        /// </summary>
        public static void ConfigureWaterBurst(ParticleSystem ps, Material materialOverride = null)
        {
            if (ps == null)
            {
                return;
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.gameObject.name = ps.gameObject.name == "GameObject" ? "WaterFeedbackVFX" : ps.gameObject.name;

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.prewarm = false;
            main.startDelay = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.095f);
            main.startColor = WaterParticleColor;
            main.gravityModifier = 1.85f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 128;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 20f;
            shape.radius = 0.18f;
            shape.radiusThickness = 1f;
            shape.scale = Vector3.one;
            shape.rotation = new Vector3(90f, 0f, 0f);
            shape.randomDirectionAmount = 0.12f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient colorGradient = new Gradient();
            colorGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.72f, 0.92f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.36f, 0.74f, 1.0f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1.0f, 0f),
                    new GradientAlphaKey(0.85f, 0.68f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = colorGradient;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.55f),
                    new Keyframe(0.25f, 1f),
                    new Keyframe(1f, 0.35f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = 0.105f;
                psr.lengthScale = 1.7f;
                psr.cameraVelocityScale = 0f;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.sharedMaterial = materialOverride != null
                    ? materialOverride
                    : CreateParticleMaterial(CreateSoftCircleTexture(), additive: false);
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>
        /// Configures a particle system as rising golden nutrient sparkles (additive star sprites).
        /// </summary>
        public static void ConfigureFertilizerBurst(ParticleSystem ps, Material materialOverride = null)
        {
            if (ps == null)
            {
                return;
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.gameObject.name = ps.gameObject.name == "GameObject" ? "FertilizerFeedbackVFX" : ps.gameObject.name;

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.playOnAwake = false;
            main.prewarm = false;
            main.startDelay = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.09f);
            main.startColor = FertilizerParticleColor;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = -0.22f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 128;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.2f;
            shape.radiusThickness = 1f;
            shape.scale = Vector3.one;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            shape.randomDirectionAmount = 0.25f;

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient colorGradient = new Gradient();
            colorGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.0f, 0.9f, 0.48f), 0f),
                    new GradientColorKey(new Color(1.0f, 0.72f, 0.24f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1.0f, 0f),
                    new GradientAlphaKey(0.9f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = colorGradient;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.35f),
                    new Keyframe(0.3f, 1f),
                    new Keyframe(1f, 0.15f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.sharedMaterial = materialOverride != null
                    ? materialOverride
                    : CreateParticleMaterial(CreateSparkleStarTexture(), additive: true);
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>
        /// Configures a particle system as the leaf-snip prune burst (spinning leaf pieces).
        /// </summary>
        public static void ConfigurePruneBurst(ParticleSystem ps, Material materialOverride = null)
        {
            if (ps == null)
            {
                return;
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.gameObject.name = ps.gameObject.name == "GameObject" ? "PruneFeedbackVFX" : ps.gameObject.name;

            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.4f;
            main.loop = false;
            main.playOnAwake = false;
            main.prewarm = false;
            main.startDelay = 0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.05f, 1.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.065f, 0.105f);
            main.startColor = PruneParticleColor;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 0.9f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 128;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.18f;
            shape.radiusThickness = 1f;
            shape.scale = Vector3.one;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            shape.randomDirectionAmount = 0.25f;

            ParticleSystem.RotationOverLifetimeModule rotationOverLifetime = ps.rotationOverLifetime;
            rotationOverLifetime.enabled = true;
            rotationOverLifetime.separateAxes = false;
            rotationOverLifetime.z = new ParticleSystem.MinMaxCurve(-3.2f, 3.2f);

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient colorGradient = new Gradient();
            colorGradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.42f, 0.85f, 0.42f), 0f),
                    new GradientColorKey(new Color(0.56f, 0.78f, 0.34f), 0.55f),
                    new GradientColorKey(new Color(0.42f, 0.55f, 0.25f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(1.0f, 0f),
                    new GradientAlphaKey(0.95f, 0.7f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLifetime.color = colorGradient;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 1f),
                    new Keyframe(1f, 0.8f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.renderMode = ParticleSystemRenderMode.Billboard;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
                psr.sharedMaterial = materialOverride != null
                    ? materialOverride
                    : CreateParticleMaterial(CreateLeafTexture(), additive: false);
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>
        /// Creates a URP transparent (alpha or additive) material for particles or glow quads.
        /// </summary>
        public static Material CreateParticleMaterial(Texture2D texture, bool additive)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Sprites/Default");
            Material material = new Material(shader);
            ConfigureTransparentMaterial(material, texture, additive);
            return material;
        }

        /// <summary>
        /// Creates a URP additive glow material used by the selection and hover rings.
        /// </summary>
        public static Material CreateRingMaterial(Texture2D texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Sprites/Default");
            Material material = new Material(shader);
            ConfigureTransparentMaterial(material, texture, additive: true);
            return material;
        }

        private static void ConfigureTransparentMaterial(Material material, Texture2D texture, bool additive)
        {
            if (material == null)
            {
                return;
            }

            if (texture != null)
            {
                if (material.HasProperty(BaseMapId))
                {
                    material.SetTexture(BaseMapId, texture);
                }

                if (material.HasProperty(MainTexId))
                {
                    material.SetTexture(MainTexId, texture);
                }
            }

            material.SetColor(BaseColorId, Color.white);
            if (material.HasProperty(ColorId))
            {
                material.SetColor(ColorId, Color.white);
            }

            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f); // Transparent
            }

            if (material.HasProperty("_Blend"))
            {
                material.SetFloat("_Blend", additive ? 2f : 0f); // Additive = 2, Alpha = 0
            }

            if (material.HasProperty("_SrcBlend"))
            {
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            }

            if (material.HasProperty("_DstBlend"))
            {
                material.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            }

            if (material.HasProperty("_SrcBlendAlpha"))
            {
                material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            }

            if (material.HasProperty("_DstBlendAlpha"))
            {
                material.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            }

            if (material.HasProperty("_ZWrite"))
            {
                material.SetFloat("_ZWrite", 0f);
            }

            if (material.HasProperty("_Cull"))
            {
                material.SetFloat("_Cull", (float)CullMode.Off);
            }

            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.DisableKeyword("_ALPHAMODULATE_ON");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        /// <summary>
        /// Generates the soft radial droplet particle texture (white RGB, radial alpha falloff).
        /// </summary>
        public static Texture2D CreateSoftCircleTexture(int size = 64)
        {
            return BuildTexture("SoftCircleParticle", size, (x, y) =>
            {
                float distance = Mathf.Sqrt(x * x + y * y);
                float alpha = Mathf.Pow(Mathf.Clamp01(1f - distance), 1.6f);
                alpha = Mathf.Clamp01(alpha * 1.15f);
                return new Color(1f, 1f, 1f, alpha);
            });
        }

        /// <summary>
        /// Generates the four-point sparkle star particle texture (white RGB, star-shaped alpha).
        /// </summary>
        public static Texture2D CreateSparkleStarTexture(int size = 64)
        {
            return BuildTexture("SparkleStarParticle", size, (x, y) =>
            {
                float ax = Mathf.Abs(x);
                float ay = Mathf.Abs(y);
                float r = Mathf.Sqrt(x * x + y * y);
                float core = Mathf.Exp(-r * r * 26f);
                float horizontalRay = Mathf.Exp(-ay * 22f) * Mathf.Exp(-ax * 2.2f);
                float verticalRay = Mathf.Exp(-ax * 22f) * Mathf.Exp(-ay * 2.2f);
                float star = Mathf.Clamp01(core + horizontalRay + verticalRay);
                float mask = 1f - Mathf.SmoothStep(0.72f, 1f, r);
                float alpha = Mathf.Clamp01(star * mask);
                return new Color(1f, 1f, 1f, alpha);
            });
        }

        /// <summary>
        /// Generates the tapered leaf-fragment texture with a subtle central vein (grayscale RGB + alpha).
        /// </summary>
        public static Texture2D CreateLeafTexture(int size = 64)
        {
            return BuildTexture("LeafParticle", size, (x, y) =>
            {
                float taper = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y * 1.05f));
                float width = 0.46f * taper * (1f - 0.25f * Mathf.Abs(y));
                float edge = Mathf.Abs(x) - width;
                float shape = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(-edge / 0.09f + 0.55f));
                float vein = Mathf.Clamp01(1f - Mathf.Exp(-Mathf.Abs(x) * 26f) * 0.5f);
                return new Color(vein, vein, vein, shape);
            });
        }

        /// <summary>
        /// Generates the soft glowing ring-band texture used by the selection and hover rings.
        /// </summary>
        public static Texture2D CreateRingGlowTexture(int size = 128)
        {
            return BuildTexture("InteractionRingGlow", size, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y);
                float d = r - RingBandCenterNormalized;
                float core = Mathf.Exp(-(d * d) / (2f * 0.030f * 0.030f));
                float halo = Mathf.Exp(-(d * d) / (2f * 0.085f * 0.085f)) * 0.42f;
                float innerHalo = Mathf.Exp(-(d * d) / (2f * 0.16f * 0.16f)) * 0.14f;
                float alpha = Mathf.Clamp01(core + halo + innerHalo);
                alpha *= 1f - Mathf.SmoothStep(0.95f, 1.0f, r);
                return new Color(1f, 1f, 1f, alpha);
            });
        }

        private static Texture2D BuildTexture(string textureName, int size, Func<float, float, Color> pixelFunc)
        {
            int clampedSize = Mathf.Clamp(size, 8, 256);
            Texture2D texture = new Texture2D(clampedSize, clampedSize, TextureFormat.RGBA32, mipChain: true)
            {
                name = textureName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 1
            };

            Color[] pixels = new Color[clampedSize * clampedSize];
            for (int py = 0; py < clampedSize; py++)
            {
                float y = ((py + 0.5f) / clampedSize) * 2f - 1f;
                for (int px = 0; px < clampedSize; px++)
                {
                    float x = ((px + 0.5f) / clampedSize) * 2f - 1f;
                    pixels[py * clampedSize + px] = pixelFunc(x, y);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: false);
            return texture;
        }

        /// <summary>
        /// Creates a unit quad in the XY plane (facing -Z), matching Unity's built-in Quad layout.
        /// Rotate by +90 degrees around X to lay it flat in the XZ plane facing upward.
        /// </summary>
        public static Mesh CreateQuadMesh()
        {
            Mesh mesh = new Mesh { name = "InteractionRingQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            mesh.normals = new[]
            {
                Vector3.back,
                Vector3.back,
                Vector3.back,
                Vector3.back
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// World-space quad scale required so the ring band centre lands on <paramref name="bandRadius"/>.
        /// </summary>
        public static float GetRingQuadScale(float bandRadius)
        {
            return 2f * Mathf.Max(0.01f, bandRadius) / RingBandCenterNormalized;
        }

        #endregion
    }
}
