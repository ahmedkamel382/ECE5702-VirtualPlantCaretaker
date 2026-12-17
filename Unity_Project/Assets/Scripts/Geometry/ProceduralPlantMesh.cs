using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Geometry
{
    /// <summary>
    /// Real-time procedural 3D Functional-Structural Plant Model (FSPM) mesh generator.
    /// Synthesizes 3 distinct botanical species silhouettes (Sunburst Herb, Desert Succulent, Shade Orchid)
    /// using 100% custom C# geometry: parallel-transport quaternion tube frames, golden-angle phyllotaxis,
    /// volumetric succulent wedge leaves, bilateral orchid blossoms, turgor droop, phototropism bending,
    /// physiological vertex colors, UV3 wind-anchor weights, zero-GC dynamic buffers, and 3-level LOD.
    /// Zero reliance on pre-made 3D plant models.
    /// Owned by Member 2 (Procedural FSPM Geometry, Dynamic Mesh Optimization &amp; URP Foliage Shader).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class ProceduralPlantMesh : MonoBehaviour
    {
        private const string FoliageShaderName = "VirtualPlantCaretaker/URP/FoliageWindLit";

        [Header("Simulation & Species Profile")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private PlantSpeciesArchetype speciesArchetype = PlantSpeciesArchetype.SunburstHerb;
        [SerializeField] private SpeciesGeometryProfile speciesProfile;

        [Header("LOD & Rebuild Throttling")]
        [Tooltip("-1 = Automatic distance LOD; 0 = High (LOD0), 1 = Medium (LOD1), 2 = Low (LOD2).")]
        [SerializeField, Range(-1, 2)] private int lodOverride = -1;
        [Tooltip("Minimum biological state delta required to trigger a CPU mesh rebuild in Update().")]
        [SerializeField, Range(0.0005f, 0.05f)] private float rebuildEpsilon = 0.004f;
        [SerializeField] private bool emitDoubleSidedBladeBackfaces = true;

        [Header("Bounds, Pot-Rim Clearance & Runtime Integration")]
        [Tooltip("Extra XZ render-bounds padding (m) to prevent frustum culling pops during GPU wind sway in Close-Up camera.")]
        [SerializeField, Range(0f, 0.40f)] private float windBoundsPaddingXZ = 0.16f;
        [Tooltip("Extra Y render-bounds padding (m) to prevent frustum culling pops during GPU wind sway.")]
        [SerializeField, Range(0f, 0.30f)] private float windBoundsPaddingY = 0.10f;
        [Tooltip("Minimum local Y clearance (m) for outer drooping foliage (r > outerRimClearanceRadius) to clear M3 pot-rim highlight rings.")]
        [SerializeField, Range(0.02f, 0.15f)] private float minOuterFoliageClearanceY = 0.062f;
        [Tooltip("Horizontal radius (m) beyond which drooping leaves/branches clear the pot-rim rings.")]
        [SerializeField, Range(0.15f, 0.45f)] private float outerRimClearanceRadius = 0.28f;
        [Tooltip("Synchronizes a sibling CapsuleCollider with canopy bounds while preserving M3/M5 (0, 0.55, 0) picking aim.")]
        [SerializeField] private bool syncCapsuleColliderToCanopy = true;
        [Tooltip("Automatically attaches PlantVisualController on Play so unmodified MainGarden.unity gets live URP foliage wind & EMA smoothing.")]
        [SerializeField] private bool autoAttachVisualControllerInPlayMode = true;

        // Legacy serialized fields preserved for 100% MainGarden.unity scene YAML serialization compatibility.
        // Active geometry uses SpeciesGeometryProfile (or auto-provisioned runtime presets).
#pragma warning disable CS0414
        [HideInInspector, SerializeField] private int stemRings = 14;
        [HideInInspector, SerializeField] private int stemRadialSegments = 8;
        [HideInInspector, SerializeField] private float maxStemHeight = 1.45f;
        [HideInInspector, SerializeField] private float maxStemBaseRadius = 0.052f;
        [HideInInspector, SerializeField] private int maxBranchCount = 8;
        [HideInInspector, SerializeField] private int maxLeafCount = 18;
        [HideInInspector, SerializeField] private float maxLeafLength = 0.34f;
        [HideInInspector, SerializeField] private float maxLeafWidth = 0.145f;
        [HideInInspector, SerializeField] private int flowerPetalCount = 8;
        [HideInInspector, SerializeField] private float swayAmplitude = 0.035f;
        [HideInInspector, SerializeField] private float swayFrequency = 1.15f;
        [HideInInspector, SerializeField] private Color healthyStemColor = new Color(0.24f, 0.48f, 0.20f);
        [HideInInspector, SerializeField] private Color wiltedStemColor = new Color(0.47f, 0.39f, 0.22f);
        [HideInInspector, SerializeField] private Color healthyLeafColor = new Color(0.18f, 0.64f, 0.24f);
        [HideInInspector, SerializeField] private Color stressedLeafColor = new Color(0.68f, 0.67f, 0.20f);
        [HideInInspector, SerializeField] private Color wiltedLeafColor = new Color(0.52f, 0.37f, 0.16f);
        [HideInInspector, SerializeField] private Color healthyPetalColor = new Color(0.95f, 0.36f, 0.52f);
        [HideInInspector, SerializeField] private Color wiltedPetalColor = new Color(0.56f, 0.34f, 0.30f);
#pragma warning restore CS0414

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private CapsuleCollider plantCapsuleCollider;
        private Mesh proceduralMesh;
        private SpeciesGeometryProfile runtimeFallbackProfile;

        // Pre-allocated zero-GC geometry buffers (cleared and reused across rebuilds)
        private readonly List<Vector3> vertices = new List<Vector3>(4096);
        private readonly List<Vector2> uvs = new List<Vector2>(4096);
        private readonly List<Vector4> uv3s = new List<Vector4>(4096);
        private readonly List<Color> colors = new List<Color>(4096);
        private readonly List<int> stemTriangles = new List<int>(4096);
        private readonly List<int> leafTriangles = new List<int>(6144);
        private readonly List<int> petalTriangles = new List<int>(2048);

        // Pre-allocated zero-GC curve/spine scratch buffers
        private readonly List<Vector3> mainSpineBuffer = new List<Vector3>(32);
        private readonly List<Vector3> branchSpineBuffer = new List<Vector3>(16);
        private readonly List<Vector3> receptacleBuffer = new List<Vector3>(4);

        private MaterialPropertyBlock submeshMpb;
        private readonly Stopwatch rebuildStopwatch = new Stopwatch();

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        // Phototropism & external smoothed visual driver state
        private Vector3 phototropismWorldDir = new Vector3(0.25f, 0.94f, 0.22f).normalized;
        private bool hasExternalVisualState;
        private float extNormGrowth;
        private float extRawGrowth;
        private float extMoisture;
        private float extHealth;
        private float extNutrients;

        // Dirty-tracking state to avoid redundant rebuilds
        private bool forceDirty = true;
        private float lastBuiltNormGrowth = -1f;
        private float lastBuiltRawGrowth = -1f;
        private float lastBuiltMoisture = -1f;
        private float lastBuiltHealth = -1f;
        private float lastBuiltNutrients = -1f;
        private int lastBuiltLod = -1;
        private Vector3 lastBuiltLightDir;
        private int organCounter;

        // Profiling accumulators
        private double cumulativeRebuildMs;

        // =====================================================================
        // Backwards-Compatible Public API (M1, M3, M4, M5)
        // =====================================================================
        public int VertexCount => proceduralMesh != null ? proceduralMesh.vertexCount : 0;
        public int TriangleCount => (stemTriangles.Count + leafTriangles.Count + petalTriangles.Count) / 3;
        public int ActiveLeafCount { get; private set; }
        public int ActiveBranchCount { get; private set; }
        public float CurrentBloomFactor { get; private set; }

        // =====================================================================
        // Extended Profiling, LOD, Species & M3 Spatial Anchor API
        // =====================================================================
        public int ActiveVertexCount => VertexCount;
        public int ActiveTriangleCount => TriangleCount;
        public int CurrentLodLevel { get; private set; }
        public int LodOverride => lodOverride;
        public float LastMeshRebuildMs { get; private set; }
        public float AverageMeshRebuildMs => TotalMeshRebuilds > 0 ? (float)(cumulativeRebuildMs / TotalMeshRebuilds) : 0f;
        public int TotalMeshRebuilds { get; private set; }

        public PlantSpeciesArchetype SpeciesArchetype => ActiveProfile != null ? ActiveProfile.Archetype : speciesArchetype;
        public SpeciesGeometryProfile SpeciesProfile => ActiveProfile;
        public Vector3 PhototropismDirectionWorld => phototropismWorldDir;

        public Bounds CanopyBoundsLocal { get; private set; } = new Bounds(new Vector3(0f, 0.35f, 0f), new Vector3(0.4f, 0.7f, 0.4f));
        public Bounds CanopyBoundsWorld { get; private set; } = new Bounds(new Vector3(0f, 0.35f, 0f), new Vector3(0.4f, 0.7f, 0.4f));
        public Vector3 CanopyTopLocal { get; private set; } = new Vector3(0f, 0.5f, 0f);
        public Vector3 CanopyTopWorld => transform.TransformPoint(CanopyTopLocal);
        public Vector3 CanopyCenterWorld => transform.TransformPoint(CanopyBoundsLocal.center);
        public float PotFootprintRadius => ActiveProfile != null ? ActiveProfile.PotFootprintRadius : 0.42f;

        /// <summary>
        /// Fired after every mesh rebuild so M3 (raycasting/VFX/rings) and M5 (profiler/HUD) can react to canopy updates.
        /// </summary>
        public event Action<ProceduralPlantMesh> OnMeshRebuilt;

        private SpeciesGeometryProfile ActiveProfile
        {
            get
            {
                if (speciesProfile != null)
                {
                    return speciesProfile;
                }

                if (runtimeFallbackProfile == null || runtimeFallbackProfile.Archetype != speciesArchetype)
                {
                    if (runtimeFallbackProfile != null)
                    {
                        DestroyProfileSafe(runtimeFallbackProfile);
                    }

                    runtimeFallbackProfile = SpeciesGeometryProfile.CreateRuntimePreset(speciesArchetype);
                }

                return runtimeFallbackProfile;
            }
        }

        private void Awake()
        {
            InitializeComponents();
            RebuildMeshNow();
        }

        private void Start()
        {
            if (Application.isPlaying && autoAttachVisualControllerInPlayMode)
            {
                EnsureVisualControllerForRuntime();
            }
        }

        /// <summary>
        /// Auto-provisions <see cref="PlantVisualController"/> at runtime when absent so unmodified scenes
        /// receive EMA smoothing, live phototropism, care rustle impulses, and URP foliage materials automatically.
        /// </summary>
        public PlantVisualController EnsureVisualControllerForRuntime()
        {
            PlantVisualController existing = GetComponent<PlantVisualController>();
            if (existing != null)
            {
                return existing;
            }

            return gameObject.AddComponent<PlantVisualController>();
        }

        private void OnDestroy()
        {
            if (runtimeFallbackProfile != null)
            {
                DestroyProfileSafe(runtimeFallbackProfile);
                runtimeFallbackProfile = null;
            }

            if (proceduralMesh != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(proceduralMesh);
                }
                else
                {
                    DestroyImmediate(proceduralMesh);
                }

                proceduralMesh = null;
            }
        }

        private void Update()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            RebuildIfDirty();
        }

        public void SetSimulation(PlantSimulation targetSimulation)
        {
            simulation = targetSimulation;
            forceDirty = true;
        }

        /// <summary>
        /// Switches species archetype using an auto-provisioned runtime profile and immediately marks dirty.
        /// </summary>
        public void SetSpecies(PlantSpeciesArchetype archetype)
        {
            speciesArchetype = archetype;
            if (speciesProfile != null && speciesProfile.Archetype != archetype)
            {
                speciesProfile = null;
            }

            if (runtimeFallbackProfile != null && runtimeFallbackProfile.Archetype != archetype)
            {
                DestroyProfileSafe(runtimeFallbackProfile);
                runtimeFallbackProfile = null;
            }

            forceDirty = true;
            RebuildMeshNow();
        }

        /// <summary>
        /// Assigns an explicit <see cref="SpeciesGeometryProfile"/> ScriptableObject asset.
        /// </summary>
        public void SetSpeciesProfile(SpeciesGeometryProfile profile)
        {
            speciesProfile = profile;
            if (profile != null)
            {
                speciesArchetype = profile.Archetype;
            }

            forceDirty = true;
            RebuildMeshNow();
        }

        /// <summary>
        /// Sets manual LOD override (-1 = Auto camera distance, 0 = LOD0 High, 1 = LOD1 Medium, 2 = LOD2 Low).
        /// </summary>
        public void SetLodOverride(int overrideLevel)
        {
            int clamped = Mathf.Clamp(overrideLevel, -1, 2);
            if (lodOverride != clamped)
            {
                lodOverride = clamped;
                forceDirty = true;
            }
        }

        /// <summary>
        /// Sets the world-space dominant light direction used for stem phototropism deflection.
        /// </summary>
        public void SetPhototropismDirection(Vector3 worldLightDir)
        {
            if (worldLightDir.sqrMagnitude < 1e-5f)
            {
                return;
            }

            Vector3 normalized = worldLightDir.normalized;
            if ((normalized - phototropismWorldDir).sqrMagnitude > 1e-4f)
            {
                phototropismWorldDir = normalized;
            }
        }

        /// <summary>
        /// Supplies EMA-smoothed biological values from <see cref="PlantVisualController"/> so transitions
        /// remain fluid across sudden care impulses and high time-scales.
        /// </summary>
        public void ApplyVisualState(
            float normalizedGrowth,
            float rawGrowth,
            float moisture,
            float health,
            float nutrients,
            bool forceRebuild = false)
        {
            hasExternalVisualState = true;
            extNormGrowth = Mathf.Clamp01(normalizedGrowth);
            extRawGrowth = Mathf.Max(0f, rawGrowth);
            extMoisture = Mathf.Clamp01(moisture);
            extHealth = Mathf.Clamp01(health);
            extNutrients = Mathf.Clamp01(nutrients);

            if (forceRebuild)
            {
                RebuildMeshNow();
            }
            else
            {
                RebuildIfDirty();
            }
        }

        /// <summary>
        /// Releases external visual driver control so <see cref="ProceduralPlantMesh"/> reads directly from <see cref="PlantSimulation"/>.
        /// </summary>
        public void ClearExternalVisualState()
        {
            hasExternalVisualState = false;
            forceDirty = true;
        }

        /// <summary>
        /// Rebuilds the mesh only when biological state, LOD level, or phototropism direction exceeds <see cref="rebuildEpsilon"/>.
        /// </summary>
        public bool RebuildIfDirty()
        {
            InitializeComponents();
            SampleCurrentBiology(out float g, out float rawG, out float m, out float h, out float n);
            int targetLod = EvaluateTargetLod();

            bool dirty = forceDirty
                || targetLod != lastBuiltLod
                || Mathf.Abs(g - lastBuiltNormGrowth) >= rebuildEpsilon
                || Mathf.Abs(rawG - lastBuiltRawGrowth) >= rebuildEpsilon
                || Mathf.Abs(m - lastBuiltMoisture) >= rebuildEpsilon
                || Mathf.Abs(h - lastBuiltHealth) >= rebuildEpsilon
                || Mathf.Abs(n - lastBuiltNutrients) >= rebuildEpsilon
                || (phototropismWorldDir - lastBuiltLightDir).sqrMagnitude >= 0.0025f;

            if (!dirty)
            {
                return false;
            }

            RebuildMeshInternal(g, rawG, m, h, n, targetLod);
            return true;
        }

        /// <summary>
        /// Forces an immediate full 3D mesh rebuild from current biological state and species profile.
        /// Safe to call in Play Mode, Edit Mode, Editor builders, and automated benchmarks.
        /// </summary>
        [ContextMenu("Rebuild Procedural Plant Mesh")]
        public void RebuildMeshNow()
        {
            InitializeComponents();
            SampleCurrentBiology(out float g, out float rawG, out float m, out float h, out float n);
            int targetLod = EvaluateTargetLod();
            RebuildMeshInternal(g, rawG, m, h, n, targetLod);
        }

        private void SampleCurrentBiology(
            out float normGrowth,
            out float rawGrowth,
            out float moisture,
            out float health,
            out float nutrients)
        {
            if (hasExternalVisualState)
            {
                normGrowth = extNormGrowth;
                rawGrowth = extRawGrowth;
                moisture = extMoisture;
                health = extHealth;
                nutrients = extNutrients;
                return;
            }

            if (simulation != null)
            {
                normGrowth = simulation.NormalizedGrowth;
                rawGrowth = simulation.Growth;
                moisture = simulation.Moisture;
                health = simulation.Health;
                nutrients = simulation.Nutrients;
            }
            else
            {
                normGrowth = 0.45f;
                rawGrowth = 0.45f;
                moisture = 0.60f;
                health = 0.85f;
                nutrients = 0.62f;
            }
        }

        private int EvaluateTargetLod()
        {
            if (lodOverride >= 0)
            {
                return Mathf.Clamp(lodOverride, 0, 2);
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                return 0;
            }

            float distance = Vector3.Distance(cam.transform.position, transform.position + Vector3.up * 0.45f);
            return ActiveProfile.SelectLodLevel(distance);
        }

        private void RebuildMeshInternal(
            float g,
            float rawG,
            float m,
            float h,
            float n,
            int lodLevel)
        {
            rebuildStopwatch.Restart();

            SpeciesGeometryProfile profile = ActiveProfile;
            PlantLodResolution lod = profile.GetLodResolution(lodLevel);
            CurrentLodLevel = lodLevel;

            float budThresh = simulation != null && simulation.Config != null ? simulation.Config.buddingGrowthThreshold : 0.55f;
            float bloomThresh = simulation != null && simulation.Config != null ? simulation.Config.bloomingGrowthThreshold : 0.85f;

            // Turgor droop equation: alpha_droop(M, H) = alpha_max * (1 - 0.65*M - 0.35*H)
            // Plus mild hypoxia sag when soil is waterlogged (M > 0.85).
            float overwaterExcess = Mathf.InverseLerp(0.85f, 1.0f, m);
            float droopFactor = Mathf.Clamp01(1f - (0.65f * m + 0.35f * h) + overwaterExcess * 0.25f);
            float droopAngleRad = profile.MaxTurgorDroopRadians * droopFactor;
            float turgor = 1f - droopFactor;

            // Physiological vertex colors differentiating healthy, chlorosis (low N), drought (low M), and root-rot (M > 0.85)
            ComputePhysiologicalColors(profile, m, h, n, out Color stemColor, out Color leafColor, out Color petalColor, out Color labellumColor);

            // Bloom progression factors gated by growth thresholds
            float budProgress = Mathf.InverseLerp(budThresh * 0.82f, bloomThresh, rawG);
            float openProgress = Mathf.InverseLerp(budThresh, bloomThresh * 1.04f, rawG);
            CurrentBloomFactor = budProgress;

            // Local-space phototropism horizontal lean vector
            Vector3 localLightDir = transform.InverseTransformDirection(phototropismWorldDir);
            Vector3 horizontalLight = new Vector3(localLightDir.x, 0f, localLightDir.z);
            if (horizontalLight.sqrMagnitude > 1e-4f)
            {
                horizontalLight.Normalize();
            }
            else
            {
                horizontalLight = new Vector3(0.35f, 0f, 0.20f).normalized;
            }

            // Clear reusable buffers (zero heap allocations)
            vertices.Clear();
            uvs.Clear();
            uv3s.Clear();
            colors.Clear();
            stemTriangles.Clear();
            leafTriangles.Clear();
            petalTriangles.Clear();
            ActiveLeafCount = 0;
            ActiveBranchCount = 0;
            organCounter = 0;

            switch (profile.Archetype)
            {
                case PlantSpeciesArchetype.DesertSucculent:
                    BuildDesertSucculent(profile, lod, g, m, h, turgor, droopAngleRad, budProgress, openProgress, horizontalLight, stemColor, leafColor, petalColor);
                    break;

                case PlantSpeciesArchetype.ShadeOrchid:
                    BuildShadeOrchid(profile, lod, g, turgor, droopAngleRad, budProgress, openProgress, horizontalLight, stemColor, leafColor, petalColor, labellumColor);
                    break;

                default:
                    BuildSunburstHerb(profile, lod, g, turgor, droopAngleRad, budProgress, openProgress, horizontalLight, stemColor, leafColor, petalColor);
                    break;
            }

            // Upload buffers to dynamic GPU mesh
            proceduralMesh.Clear(keepVertexLayout: false);
            proceduralMesh.SetVertices(vertices);
            proceduralMesh.SetUVs(0, uvs);
            proceduralMesh.SetUVs(3, uv3s);
            proceduralMesh.SetColors(colors);
            proceduralMesh.subMeshCount = 3;
            proceduralMesh.SetTriangles(stemTriangles, 0, calculateBounds: false);
            proceduralMesh.SetTriangles(leafTriangles, 1, calculateBounds: false);
            proceduralMesh.SetTriangles(petalTriangles, 2, calculateBounds: false);
            proceduralMesh.RecalculateNormals();
            proceduralMesh.RecalculateBounds();

            UpdateCanopyAnchors();
            ApplyLegacySubmeshColorsIfNeeded(stemColor, leafColor, petalColor);

            // Record dirty-tracking snapshot and timing metrics
            forceDirty = false;
            lastBuiltNormGrowth = g;
            lastBuiltRawGrowth = rawG;
            lastBuiltMoisture = m;
            lastBuiltHealth = h;
            lastBuiltNutrients = n;
            lastBuiltLod = lodLevel;
            lastBuiltLightDir = phototropismWorldDir;

            rebuildStopwatch.Stop();
            float elapsedMs = (float)rebuildStopwatch.Elapsed.TotalMilliseconds;
            LastMeshRebuildMs = elapsedMs;
            TotalMeshRebuilds++;
            cumulativeRebuildMs += elapsedMs;

            OnMeshRebuilt?.Invoke(this);
        }

        // =====================================================================
        // SPECIES 1: SUNBURST HERB (Monopodial Branching + Phyllotaxis Crown)
        // =====================================================================
        private void BuildSunburstHerb(
            SpeciesGeometryProfile profile,
            PlantLodResolution lod,
            float g,
            float turgor,
            float droopAngleRad,
            float budProgress,
            float openProgress,
            Vector3 horizontalLight,
            Color stemColor,
            Color leafColor,
            Color petalColor)
        {
            float stemHeight = Mathf.Lerp(profile.MinStemHeight, profile.MaxStemHeight, Mathf.Pow(Mathf.Clamp01(g), 0.82f));
            float baseRadius = Mathf.Lerp(profile.MinStemBaseRadius, profile.MaxStemBaseRadius, Mathf.Pow(Mathf.Clamp01(g), 0.72f));
            float photoOffset = profile.PhototropismBendStrength * stemHeight * (0.30f + 0.70f * g);
            float wiltLean = (1f - turgor) * 0.30f * stemHeight;
            Vector3 leanVec = horizontalLight * photoOffset + new Vector3(1f, 0f, 0.25f).normalized * wiltLean;

            // Cubic Bezier main stem control points
            Vector3 p0 = Vector3.zero;
            Vector3 p1 = new Vector3(0f, stemHeight * 0.34f, 0f) + horizontalLight * (photoOffset * 0.22f);
            Vector3 p2 = new Vector3(0f, stemHeight * 0.72f, 0f) + leanVec * 0.60f;
            Vector3 p3 = new Vector3(0f, stemHeight * (1f - 0.14f * (1f - turgor)), 0f) + leanVec;

            EvaluateCubicBezierSpine(p0, p1, p2, p3, lod.stemSpineSteps, mainSpineBuffer);

            // Rigid lower-to-mid stem anchors (windWeight = 0 at soil root and branch zone, slight sway near crown)
            AppendParallelTransportTube(
                mainSpineBuffer,
                baseRadius,
                profile,
                lod.stemRadialSegments,
                stemColor,
                stemTriangles,
                baseWindWeight: 0f,
                tipWindWeight: 0.16f,
                organPhase: 0f,
                organId: NextOrganId(),
                anchorCutoffT: 0.82f,
                capTip: true);

            // Lateral phyllotactic branches emerging after early seedling stage
            float branchMaturity = Mathf.InverseLerp(0.14f, 0.88f, g);
            int targetBranches = Mathf.RoundToInt(branchMaturity * profile.MaxBranchCount * lod.organDensityScale);
            ActiveBranchCount = Mathf.Clamp(targetBranches, 0, profile.MaxBranchCount);

            float goldenRad = profile.GoldenAngleRadians;
            for (int b = 0; b < ActiveBranchCount; b++)
            {
                float frac = (b + 1f) / (Mathf.Max(1, ActiveBranchCount) + 1.4f);
                float attachT = Mathf.Lerp(0.26f, 0.80f, frac);
                Vector3 attachPos = SampleSpine(mainSpineBuffer, attachT);

                float azim = b * goldenRad;
                Vector3 radialDir = new Vector3(Mathf.Cos(azim), 0f, Mathf.Sin(azim));
                float branchAge = Mathf.Clamp01((branchMaturity * profile.MaxBranchCount - b) * 0.85f + 0.30f);
                float branchLen = stemHeight * Mathf.Lerp(0.22f, 0.38f, 1f - frac * 0.45f) * branchAge;
                float branchBaseR = Mathf.Max(0.004f, baseRadius * profile.EvaluateStemTaper(attachT) * 0.52f);

                float upLift = Mathf.Lerp(0.58f, 0.24f, frac) - droopAngleRad * 0.40f;
                Vector3 bp0 = attachPos;
                Vector3 bp1 = ApplyOuterRimClearance(
                    attachPos + radialDir * (branchLen * 0.48f) + Vector3.up * (branchLen * Mathf.Max(-0.20f, upLift * 0.65f)),
                    0f);
                Vector3 bp2 = ApplyOuterRimClearance(
                    attachPos + radialDir * branchLen + Vector3.up * (branchLen * upLift * 0.72f - droopAngleRad * branchLen * 0.22f),
                    0f);

                EvaluateQuadraticBezierSpine(bp0, bp1, bp2, lod.branchSpineSteps, branchSpineBuffer);

                float branchPhase = (b * 0.371f) % 1f;
                int branchOrganId = NextOrganId();
                const float branchTipWind = 0.38f;

                // Strictly anchored at attachPos (baseWindWeight = 0 at stem-branch junction)
                AppendParallelTransportTube(
                    branchSpineBuffer,
                    branchBaseR,
                    null,
                    lod.branchRadialSegments,
                    stemColor,
                    stemTriangles,
                    baseWindWeight: 0f,
                    tipWindWeight: branchTipWind,
                    organPhase: branchPhase,
                    organId: branchOrganId,
                    anchorCutoffT: 0f,
                    capTip: true,
                    linearTipRatio: 0.30f);

                // Attach articulated V-folded leaves along each branch (base wind matches branch joint)
                float leafScale = Mathf.Lerp(0.48f, 1.0f, branchAge) * Mathf.Lerp(0.62f, 1.0f, g);
                int branchLeafCount = Mathf.Max(1, Mathf.RoundToInt(profile.LeavesPerBranch * lod.organDensityScale));

                Vector3 tipPos = branchSpineBuffer[branchSpineBuffer.Count - 1];
                Vector3 tipDir = (tipPos - branchSpineBuffer[branchSpineBuffer.Count - 2]);
                tipDir = tipDir.sqrMagnitude > 1e-6f ? tipDir.normalized : radialDir;

                AppendLeafBlade(
                    tipPos,
                    tipDir,
                    profile.MaxLeafLength * leafScale,
                    profile.MaxLeafWidth * leafScale,
                    droopAngleRad,
                    profile.MidribVFoldDegrees,
                    lod.leafLengthSegments,
                    lod.leafWidthSegments,
                    leafColor,
                    baseWindWeight: branchTipWind,
                    tipWindWeight: 1.0f,
                    organPhase: branchPhase,
                    organId: NextOrganId());
                ActiveLeafCount++;

                if (branchLeafCount >= 2)
                {
                    int midIdx = branchSpineBuffer.Count / 2;
                    float midT = midIdx / (float)(branchSpineBuffer.Count - 1);
                    float midWind = branchTipWind * midT;
                    Vector3 midSideDir = Quaternion.AngleAxis(b % 2 == 0 ? 50f : -50f, Vector3.up) * radialDir;

                    AppendLeafBlade(
                        branchSpineBuffer[midIdx],
                        midSideDir.normalized,
                        profile.MaxLeafLength * leafScale * 0.82f,
                        profile.MaxLeafWidth * leafScale * 0.80f,
                        droopAngleRad * 1.05f,
                        profile.MidribVFoldDegrees,
                        lod.leafLengthSegments,
                        lod.leafWidthSegments,
                        leafColor,
                        baseWindWeight: midWind,
                        tipWindWeight: 0.92f,
                        organPhase: branchPhase,
                        organId: NextOrganId());
                    ActiveLeafCount++;
                }
            }

            // Direct stem leaves (present from Seedling stage onward)
            int directLeaves = Mathf.Clamp(
                Mathf.RoundToInt(Mathf.Lerp(2f, profile.MaxDirectStemLeaves, Mathf.Pow(g, 0.78f)) * lod.organDensityScale),
                2,
                profile.MaxDirectStemLeaves);

            for (int l = 0; l < directLeaves; l++)
            {
                float t = Mathf.Lerp(0.16f, 0.80f, (l + 0.5f) / directLeaves);
                Vector3 nodePos = SampleSpine(mainSpineBuffer, t);
                float angle = l * goldenRad + 0.55f;
                Vector3 outDir = new Vector3(Mathf.Cos(angle), 0.22f, Mathf.Sin(angle)).normalized;
                float sizeProfile = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI * 0.82f + 0.24f);
                float leafLen = Mathf.Lerp(0.085f, profile.MaxLeafLength, g) * sizeProfile;
                float leafWid = Mathf.Lerp(0.042f, profile.MaxLeafWidth, g) * sizeProfile;
                float leafPhase = (l * 0.6180339f) % 1f;

                AppendLeafBlade(
                    nodePos,
                    outDir,
                    leafLen,
                    leafWid,
                    droopAngleRad,
                    profile.MidribVFoldDegrees,
                    lod.leafLengthSegments,
                    lod.leafWidthSegments,
                    leafColor,
                    baseWindWeight: 0f,
                    tipWindWeight: 0.95f,
                    organPhase: leafPhase,
                    organId: NextOrganId());
                ActiveLeafCount++;
            }

            // Terminal radial flower crown during Budding -> Blooming
            if (budProgress > 0.01f)
            {
                Vector3 crownPos = mainSpineBuffer[mainSpineBuffer.Count - 1];
                Vector3 crownUp = (crownPos - mainSpineBuffer[mainSpineBuffer.Count - 2]).normalized;
                if (crownUp.sqrMagnitude < 1e-5f) crownUp = Vector3.up;

                AppendRadialFlowerCrown(
                    crownPos,
                    crownUp,
                    profile,
                    lod,
                    budProgress,
                    openProgress,
                    turgor,
                    petalColor,
                    stemColor,
                    baseWindWeight: 0.16f,
                    organPhase: 0f);
            }
        }

        // =====================================================================
        // SPECIES 2: DESERT SUCCULENT (Volumetric Closed 3D Rosette + Bloom Spire)
        // =====================================================================
        private void BuildDesertSucculent(
            SpeciesGeometryProfile profile,
            PlantLodResolution lod,
            float g,
            float m,
            float h,
            float turgor,
            float droopAngleRad,
            float budProgress,
            float openProgress,
            Vector3 horizontalLight,
            Color stemColor,
            Color leafColor,
            Color petalColor)
        {
            // Short, thick central caudex stem anchored at soil root
            float caudexHeight = Mathf.Lerp(profile.MinStemHeight, profile.MaxStemHeight, Mathf.Pow(g, 0.75f));
            float caudexRadius = Mathf.Lerp(profile.MinStemBaseRadius, profile.MaxStemBaseRadius, Mathf.Pow(g, 0.70f));

            EvaluateQuadraticBezierSpine(
                Vector3.zero,
                new Vector3(0f, caudexHeight * 0.5f, 0f),
                new Vector3(0f, caudexHeight, 0f),
                Mathf.Max(3, lod.stemSpineSteps / 2),
                mainSpineBuffer);

            AppendParallelTransportTube(
                mainSpineBuffer,
                caudexRadius,
                profile,
                lod.stemRadialSegments,
                stemColor,
                stemTriangles,
                baseWindWeight: 0f,
                tipWindWeight: 0.04f,
                organPhase: 0f,
                organId: NextOrganId(),
                anchorCutoffT: 1.0f,
                capTip: true);

            // Dense Fibonacci basal rosette of closed 3D volumetric fleshy wedge leaves
            int totalRosetteLeaves = Mathf.Clamp(
                Mathf.RoundToInt(Mathf.Lerp(5f, profile.SucculentMaxRosetteLeaves, Mathf.Pow(g, 0.72f)) * lod.organDensityScale),
                4,
                profile.SucculentMaxRosetteLeaves);

            float goldenRad = profile.GoldenAngleRadians;
            // Hydration plumpness: hydrated leaves plump & spread outward; drought leaves thin & curl inward
            float plumpness = Mathf.Lerp(0.55f, 1.15f, Mathf.Clamp01(0.65f * m + 0.35f * h));
            float droughtInwardCurl = (1f - turgor) * 0.45f;

            for (int i = 0; i < totalRosetteLeaves; i++)
            {
                // Order from outer older tier (tierFrac ~ 0) to inner juvenile core (tierFrac ~ 1)
                float tierFrac = totalRosetteLeaves > 1 ? i / (float)(totalRosetteLeaves - 1) : 0.5f;
                float azim = i * goldenRad;
                Vector3 radialDir = new Vector3(Mathf.Cos(azim), 0f, Mathf.Sin(azim));

                float attachY = Mathf.Lerp(0.015f, caudexHeight * 0.92f, tierFrac);
                float attachRadial = caudexRadius * Mathf.Lerp(0.65f, 0.18f, tierFrac);
                Vector3 origin = radialDir * attachRadial + Vector3.up * attachY;

                float sizeScale = Mathf.Lerp(1.0f, 0.38f, tierFrac) * Mathf.Lerp(0.36f, 1.0f, g);
                float leafLen = profile.MaxLeafLength * sizeScale;
                float leafWid = profile.MaxLeafWidth * sizeScale * Mathf.Lerp(0.84f, 1.08f, plumpness * 0.5f);
                float leafThick = profile.SucculentLeafThickness * sizeScale * plumpness;

                // Outer leaves spread flat (~18 deg up), inner leaves cup upward (~68 deg); drought curls inward
                float baseElevationRad = Mathf.Lerp(0.28f, 1.18f, tierFrac) + droughtInwardCurl * 0.55f - droopAngleRad * 0.18f * (1f - tierFrac);
                float tipCurlUpRad = Mathf.Lerp(0.22f, 0.52f, tierFrac) + droughtInwardCurl * 0.45f;

                // Slight pinkish/warm tip blush typical of rosettes
                Color tipBlush = Color.Lerp(leafColor, new Color(0.76f, 0.38f, 0.36f), Mathf.Clamp01((h - 0.35f) * 0.65f));
                float organPhase = (i * 0.6180339f) % 1f;

                AppendVolumetricSucculentWedge(
                    origin,
                    radialDir,
                    leafLen,
                    leafWid,
                    leafThick,
                    baseElevationRad,
                    tipCurlUpRad,
                    lod.leafLengthSegments,
                    leafColor,
                    tipBlush,
                    tipWindWeight: Mathf.Lerp(0.45f, 0.25f, tierFrac),
                    organPhase: organPhase,
                    organId: NextOrganId());
                ActiveLeafCount++;
            }

            // Emerging central bloom spire during Budding -> Blooming
            if (budProgress > 0.01f)
            {
                float spireHeight = profile.SucculentBloomSpireHeight * Mathf.Lerp(0.28f, 1.0f, budProgress);
                Vector3 spireStart = new Vector3(0f, caudexHeight * 0.95f, 0f);
                Vector3 spireMid = spireStart + Vector3.up * (spireHeight * 0.55f) + horizontalLight * (spireHeight * 0.14f);
                Vector3 spireTop = spireStart + Vector3.up * spireHeight + horizontalLight * (spireHeight * 0.28f);

                EvaluateQuadraticBezierSpine(spireStart, spireMid, spireTop, Mathf.Max(4, lod.stemSpineSteps - 2), branchSpineBuffer);
                float spireBaseR = Mathf.Max(0.006f, caudexRadius * 0.24f);
                const float spireTipWind = 0.42f;

                AppendParallelTransportTube(
                    branchSpineBuffer,
                    spireBaseR,
                    null,
                    Mathf.Max(4, lod.branchRadialSegments),
                    stemColor,
                    stemTriangles,
                    baseWindWeight: 0f,
                    tipWindWeight: spireTipWind,
                    organPhase: 0f,
                    organId: NextOrganId(),
                    anchorCutoffT: 0f,
                    capTip: true,
                    linearTipRatio: 0.38f);

                Vector3 crownUp = (spireTop - branchSpineBuffer[branchSpineBuffer.Count - 2]).normalized;
                if (crownUp.sqrMagnitude < 1e-5f) crownUp = Vector3.up;

                AppendRadialFlowerCrown(
                    spireTop,
                    crownUp,
                    profile,
                    lod,
                    budProgress,
                    openProgress,
                    turgor,
                    petalColor,
                    stemColor,
                    baseWindWeight: spireTipWind,
                    organPhase: 0f);
            }
        }

        // =====================================================================
        // SPECIES 3: SHADE ORCHID (Basal Strap Leaves + Arching Inflorescence + Bilateral Blossoms)
        // =====================================================================
        private void BuildShadeOrchid(
            SpeciesGeometryProfile profile,
            PlantLodResolution lod,
            float g,
            float turgor,
            float droopAngleRad,
            float budProgress,
            float openProgress,
            Vector3 horizontalLight,
            Color stemColor,
            Color leafColor,
            Color petalColor,
            Color labellumColor)
        {
            // Compact basal pseudobulb/crown anchored at soil root
            float crownHeight = Mathf.Lerp(0.05f, 0.11f, g);
            float crownRadius = Mathf.Lerp(0.018f, 0.040f, g);
            EvaluateQuadraticBezierSpine(
                Vector3.zero,
                new Vector3(0f, crownHeight * 0.5f, 0f),
                new Vector3(0f, crownHeight, 0f),
                3,
                branchSpineBuffer);

            AppendParallelTransportTube(
                branchSpineBuffer,
                crownRadius,
                null,
                Mathf.Max(4, lod.branchRadialSegments),
                stemColor,
                stemTriangles,
                baseWindWeight: 0f,
                tipWindWeight: 0f,
                organPhase: 0f,
                organId: NextOrganId(),
                anchorCutoffT: 1.0f,
                capTip: true,
                linearTipRatio: 0.60f);

            // Broad arching basal strap leaves (distichous / phyllotactic rosette base)
            int strapCount = Mathf.Clamp(
                Mathf.RoundToInt(Mathf.Lerp(2f, profile.OrchidBasalStrapLeafCount, Mathf.Pow(g, 0.72f)) * lod.organDensityScale),
                2,
                profile.OrchidBasalStrapLeafCount);

            float goldenRad = profile.GoldenAngleRadians;
            for (int l = 0; l < strapCount; l++)
            {
                float frac = strapCount > 1 ? l / (float)(strapCount - 1) : 0.5f;
                float angle = l * goldenRad + 0.35f;
                Vector3 outDir = new Vector3(Mathf.Cos(angle), 0.18f, Mathf.Sin(angle)).normalized;
                Vector3 origin = new Vector3(Mathf.Cos(angle) * crownRadius * 0.35f, Mathf.Lerp(0.02f, crownHeight * 0.85f, frac), Mathf.Sin(angle) * crownRadius * 0.35f);

                float scale = Mathf.Lerp(1.0f, 0.68f, frac) * Mathf.Lerp(0.38f, 1.0f, g);
                float strapLen = profile.MaxLeafLength * scale;
                float strapWid = profile.MaxLeafWidth * scale;
                float strapPhase = (l * 0.517f) % 1f;

                AppendLeafBlade(
                    origin,
                    outDir,
                    strapLen,
                    strapWid,
                    droopAngleRad * 1.15f + 0.18f,
                    profile.MidribVFoldDegrees,
                    lod.leafLengthSegments,
                    lod.leafWidthSegments,
                    leafColor,
                    baseWindWeight: 0f,
                    tipWindWeight: 0.82f,
                    organPhase: strapPhase,
                    organId: NextOrganId());
                ActiveLeafCount++;
            }

            // Graceful arching Bezier inflorescence stalk curving toward DominantLightDir
            float stalkHeight = Mathf.Lerp(profile.MinStemHeight, profile.MaxStemHeight, Mathf.Pow(g, 0.84f));
            float stalkBaseR = Mathf.Lerp(profile.MinStemBaseRadius, profile.MaxStemBaseRadius, Mathf.Pow(g, 0.70f));
            float archReach = stalkHeight * profile.OrchidArchCurvature * (0.45f + 0.55f * g) * (1f + profile.PhototropismBendStrength * 0.6f);
            float archDrop = stalkHeight * (0.14f + 0.22f * (1f - turgor));

            Vector3 p0 = new Vector3(0f, crownHeight * 0.65f, 0f);
            Vector3 p1 = new Vector3(0f, stalkHeight * 0.62f, 0f) + horizontalLight * (archReach * 0.12f);
            Vector3 p2 = ApplyOuterRimClearance(new Vector3(0f, stalkHeight * 1.06f, 0f) + horizontalLight * (archReach * 0.66f), 0f);
            Vector3 p3 = ApplyOuterRimClearance(new Vector3(0f, stalkHeight - archDrop, 0f) + horizontalLight * archReach, 0f);

            EvaluateCubicBezierSpine(p0, p1, p2, p3, lod.stemSpineSteps, mainSpineBuffer);

            const float stalkTipWind = 0.45f;
            AppendParallelTransportTube(
                mainSpineBuffer,
                stalkBaseR,
                profile,
                lod.stemRadialSegments,
                stemColor,
                stemTriangles,
                baseWindWeight: 0f,
                tipWindWeight: stalkTipWind,
                organPhase: 0f,
                organId: NextOrganId(),
                anchorCutoffT: 0.12f,
                capTip: true);

            // Bilateral symmetrical orchid blossoms arranged along the arching upper inflorescence
            if (budProgress > 0.01f)
            {
                int blossomCount = Mathf.Clamp(
                    Mathf.RoundToInt(Mathf.Lerp(1f, profile.OrchidBlossomNodes, budProgress) * lod.organDensityScale),
                    1,
                    profile.OrchidBlossomNodes);
                ActiveBranchCount = blossomCount; // Report floral pedicel nodes

                for (int nIdx = 0; nIdx < blossomCount; nIdx++)
                {
                    float nodeT = blossomCount > 1
                        ? Mathf.Lerp(0.64f, 0.98f, nIdx / (float)(blossomCount - 1))
                        : 0.96f;
                    Vector3 nodePos = SampleSpine(mainSpineBuffer, nodeT);
                    Vector3 stalkTangent = SampleSpineTangent(mainSpineBuffer, nodeT);
                    Vector3 sideAxis = Vector3.Cross(Vector3.up, horizontalLight);
                    if (sideAxis.sqrMagnitude < 1e-5f) sideAxis = Vector3.right;
                    sideAxis.Normalize();

                    float sideSign = (nIdx % 2 == 0) ? 1f : -1f;
                    Vector3 faceForward = (horizontalLight * 0.72f + sideAxis * (0.62f * sideSign) - Vector3.up * 0.12f).normalized;
                    Vector3 faceUp = Vector3.Cross(faceForward, Vector3.Cross(Vector3.up, faceForward)).normalized;
                    if (faceUp.sqrMagnitude < 1e-5f) faceUp = Vector3.up;

                    // Compute exact wind weight on stalk at nodeT so blossom never detaches
                    float stalkWindAtNode = EvaluateAnchorRamp(nodeT, 0.12f, 0f, stalkTipWind);
                    float localBloom = Mathf.Clamp01(budProgress * 1.15f - nIdx * 0.08f);
                    float localOpen = Mathf.Clamp01(openProgress * 1.15f - nIdx * 0.08f);
                    float sizeFactor = Mathf.Lerp(1.0f, 0.76f, nIdx / (float)Mathf.Max(1, blossomCount));

                    // Short floral pedicel connecting stalk to blossom calyx
                    Vector3 blossomPos = nodePos + faceForward * (0.045f * sizeFactor) + stalkTangent * 0.005f;
                    AppendBilateralOrchidBlossom(
                        blossomPos,
                        faceForward,
                        faceUp,
                        profile,
                        lod,
                        localBloom * sizeFactor,
                        localOpen,
                        turgor,
                        petalColor,
                        labellumColor,
                        baseWindWeight: stalkWindAtNode,
                        organPhase: 0f);
                }
            }
        }

        // =====================================================================
        // PARALLEL-TRANSPORT QUATERNION TUBE SWEEP (Lectures 3 & 7)
        // =====================================================================
        private void AppendParallelTransportTube(
            List<Vector3> points,
            float baseRadius,
            SpeciesGeometryProfile profile,
            int radialSegments,
            Color vertexColor,
            List<int> targetTriangles,
            float baseWindWeight,
            float tipWindWeight,
            float organPhase,
            int organId,
            float anchorCutoffT,
            bool capTip,
            float linearTipRatio = 0.25f)
        {
            if (points.Count < 2)
            {
                return;
            }

            int ringVertCount = radialSegments + 1;
            int baseIndex = vertices.Count;

            // Initialize first orthonormal frame
            Vector3 prevTangent = (points[1] - points[0]).normalized;
            if (prevTangent.sqrMagnitude < 1e-6f) prevTangent = Vector3.up;

            Vector3 refAxis = Mathf.Abs(Vector3.Dot(prevTangent, Vector3.right)) < 0.9f ? Vector3.right : Vector3.forward;
            Vector3 frameNormal = Vector3.Cross(prevTangent, refAxis).normalized;
            Vector3 frameBinormal = Vector3.Cross(prevTangent, frameNormal).normalized;

            for (int i = 0; i < points.Count; i++)
            {
                float v = i / (float)(points.Count - 1);
                float taper = profile != null ? profile.EvaluateStemTaper(v) : Mathf.Lerp(1f, linearTipRatio, v);
                float radius = Mathf.Max(0.0018f, baseRadius * taper);

                Vector3 tangent;
                if (i == 0) tangent = (points[1] - points[0]).normalized;
                else if (i == points.Count - 1) tangent = (points[i] - points[i - 1]).normalized;
                else tangent = (points[i + 1] - points[i - 1]).normalized;

                if (tangent.sqrMagnitude < 1e-6f) tangent = prevTangent;

                // Parallel transport: rotate previous frame by minimal quaternion from prevTangent -> tangent
                if (i > 0)
                {
                    Quaternion deltaRot = Quaternion.FromToRotation(prevTangent, tangent);
                    frameNormal = (deltaRot * frameNormal).normalized;
                    // Re-orthogonalize to suppress floating-point drift
                    frameNormal = (frameNormal - tangent * Vector3.Dot(frameNormal, tangent)).normalized;
                    if (frameNormal.sqrMagnitude < 1e-5f)
                    {
                        Vector3 fallback = Mathf.Abs(Vector3.Dot(tangent, Vector3.right)) < 0.9f ? Vector3.right : Vector3.forward;
                        frameNormal = Vector3.Cross(tangent, fallback).normalized;
                    }

                    frameBinormal = Vector3.Cross(tangent, frameNormal).normalized;
                    prevTangent = tangent;
                }

                // Soil base (i == 0) is strictly anchored at baseWindWeight (0 for roots & stem-branch junctions)
                float windWeight = i == 0 ? baseWindWeight : EvaluateAnchorRamp(v, anchorCutoffT, baseWindWeight, tipWindWeight);
                Vector4 uv3 = new Vector4(windWeight, organPhase, organId, 0f);
                Color ringColor = Color.Lerp(vertexColor * 0.88f, vertexColor * 1.06f, v);

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 radial = (Mathf.Cos(theta) * frameNormal + Mathf.Sin(theta) * frameBinormal) * radius;

                    vertices.Add(points[i] + radial);
                    uvs.Add(new Vector2(u, v));
                    uv3s.Add(uv3);
                    colors.Add(ringColor);
                }
            }

            for (int i = 0; i < points.Count - 1; i++)
            {
                int rowA = baseIndex + i * ringVertCount;
                int rowB = baseIndex + (i + 1) * ringVertCount;

                for (int s = 0; s < radialSegments; s++)
                {
                    int a = rowA + s;
                    int b = rowA + s + 1;
                    int c = rowB + s;
                    int d = rowB + s + 1;

                    targetTriangles.Add(a);
                    targetTriangles.Add(c);
                    targetTriangles.Add(b);

                    targetTriangles.Add(b);
                    targetTriangles.Add(c);
                    targetTriangles.Add(d);
                }
            }

            if (capTip)
            {
                int lastRow = baseIndex + (points.Count - 1) * ringVertCount;
                Vector3 tipCenter = points[points.Count - 1] + prevTangent * (baseRadius * 0.14f);
                int tipVertIdx = vertices.Count;
                vertices.Add(tipCenter);
                uvs.Add(new Vector2(0.5f, 1f));
                uv3s.Add(new Vector4(tipWindWeight, organPhase, organId, 0f));
                colors.Add(vertexColor * 1.08f);

                for (int s = 0; s < radialSegments; s++)
                {
                    targetTriangles.Add(lastRow + s);
                    targetTriangles.Add(tipVertIdx);
                    targetTriangles.Add(lastRow + s + 1);
                }
            }
        }

        // =====================================================================
        // ARTICULATED V-FOLDED ARCHED LEAF BLADE (SEPARATE BACKFACE VERTICES FOR UNIT NORMALS)
        // =====================================================================
        private void AppendLeafBlade(
            Vector3 origin,
            Vector3 direction,
            float length,
            float width,
            float droopAngleRad,
            float midribVFoldDeg,
            int lengthSegments,
            int widthSegments,
            Color leafColor,
            float baseWindWeight,
            float tipWindWeight,
            float organPhase,
            int organId)
        {
            Vector3 forward = new Vector3(direction.x, 0f, direction.z);
            if (forward.sqrMagnitude < 1e-5f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;

            int lenSegs = Mathf.Max(2, lengthSegments);
            int halfCols = Mathf.Max(1, widthSegments); // 1 -> 3 verts/row, 2 -> 5 verts/row
            int colsPerRow = halfCols * 2 + 1;
            float vFoldTan = Mathf.Tan(midribVFoldDeg * Mathf.Deg2Rad);

            int frontBase = vertices.Count;
            EmitLeafBladeSurface(
                origin, forward, side, length, width, droopAngleRad, vFoldTan,
                lenSegs, halfCols, leafColor, baseWindWeight, tipWindWeight, organPhase, organId,
                normalOffset: 0f);

            AddGridTriangles(frontBase, lenSegs, colsPerRow, flipWinding: false, leafTriangles);

            if (emitDoubleSidedBladeBackfaces)
            {
                int backBase = vertices.Count;
                EmitLeafBladeSurface(
                    origin, forward, side, length, width, droopAngleRad, vFoldTan,
                    lenSegs, halfCols, leafColor * 0.90f, baseWindWeight, tipWindWeight, organPhase, organId,
                    normalOffset: -0.0008f);

                AddGridTriangles(backBase, lenSegs, colsPerRow, flipWinding: true, leafTriangles);
            }
        }

        private void EmitLeafBladeSurface(
            Vector3 origin,
            Vector3 forward,
            Vector3 side,
            float length,
            float width,
            float droopAngleRad,
            float vFoldTan,
            int lenSegs,
            int halfCols,
            Color baseColor,
            float baseWindWeight,
            float tipWindWeight,
            float organPhase,
            int organId,
            float normalOffset)
        {
            int cols = halfCols * 2 + 1;
            for (int i = 0; i <= lenSegs; i++)
            {
                float t = i / (float)lenSegs;
                // Natural lanceolate width profile clamped strictly > 0 to avoid degenerate tip normals
                float shape = Mathf.Sin(t * Mathf.PI) * (1f - 0.16f * t);
                float halfW = Mathf.Max(0.0022f, width * 0.5f * shape);

                // Arch upward near petiole then droop downward proportionally to alpha_droop(M, H)
                float archY = (0.30f * (1f - t) - droopAngleRad * 0.78f * t) * length * t
                            + 0.025f * length * Mathf.Sin(t * Mathf.PI);
                float horizAdvance = length * t * Mathf.Cos(Mathf.Clamp(droopAngleRad * 0.48f * t, 0f, 1.15f));
                Vector3 rowCenter = origin + forward * horizAdvance + Vector3.up * (archY + normalOffset);

                float windWeight = Mathf.Lerp(baseWindWeight, tipWindWeight, Mathf.Pow(t, 1.15f));
                Vector4 uv3 = new Vector4(windWeight, organPhase, organId, 0f);

                for (int c = 0; c < cols; c++)
                {
                    float uNorm = c / (float)(cols - 1);          // [0, 1]
                    float lateral = (uNorm - 0.5f) * 2f;          // [-1, +1]
                    float absLat = Mathf.Abs(lateral);
                    float cupLift = halfW * absLat * vFoldTan;

                    Vector3 pos = rowCenter + side * (lateral * halfW) + Vector3.up * cupLift;
                    pos = ApplyOuterRimClearance(pos, normalOffset);
                    // Subtle midrib-to-margin and base-to-tip chlorophyll gradient
                    Color col = Color.Lerp(baseColor * 0.88f, baseColor * 1.08f, t * 0.7f + (1f - absLat) * 0.3f);

                    vertices.Add(pos);
                    uvs.Add(new Vector2(uNorm, t));
                    uv3s.Add(uv3);
                    colors.Add(col);
                }
            }
        }

        // =====================================================================
        // VOLUMETRIC CLOSED 3D SUCCULENT WEDGE LEAF (6-VERTEX RING CROSS-SECTIONS)
        // =====================================================================
        private void AppendVolumetricSucculentWedge(
            Vector3 origin,
            Vector3 radialDir,
            float length,
            float width,
            float thickness,
            float baseElevationRad,
            float tipCurlUpRad,
            int lengthSegments,
            Color baseColor,
            Color tipColor,
            float tipWindWeight,
            float organPhase,
            int organId)
        {
            int segs = Mathf.Max(2, lengthSegments);
            Vector3 side = Vector3.Cross(Vector3.up, radialDir).normalized;
            if (side.sqrMagnitude < 1e-5f) side = Vector3.right;

            // Cross-section has 6 perimeter vertices (closed hexagonal fleshy wedge):
            // 0: left-edge, 1: upper-left, 2: upper-right, 3: right-edge, 4: keel-right, 5: keel-left
            const int ringCount = 6;
            const int ringVerts = ringCount + 1; // seam duplicate for clean UVs
            int startIdx = vertices.Count;

            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float pitch = baseElevationRad + tipCurlUpRad * (t * t);
                float cosP = Mathf.Cos(pitch);
                float sinP = Mathf.Sin(pitch);

                Vector3 center = origin + radialDir * (length * t * Mathf.Lerp(1f, 0.86f, t * t))
                               + Vector3.up * (length * t * sinP * 0.78f);

                Vector3 localUp = (-radialDir * sinP + Vector3.up * cosP).normalized;

                // Broad fleshy mid-belly tapering sharply to a mucronate apex
                // Clamp Sin(...) >= 0 before Mathf.Pow to prevent IEEE-754 negative-epsilon NaN at t = 1
                float widthProfile = Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01(t * 0.84f + 0.14f) * Mathf.PI));
                float halfW = Mathf.Max(0.003f, width * 0.5f * Mathf.Pow(widthProfile, 0.70f));
                float thickProfile = Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01(t * 0.78f + 0.18f) * Mathf.PI));
                float halfT = Mathf.Max(0.0025f, thickness * 0.5f * Mathf.Pow(thickProfile, 0.65f));

                float windW = i == 0 ? 0f : tipWindWeight * (t * t);
                Vector4 uv3 = new Vector4(windW, organPhase, organId, 0f);
                Color rowCol = Color.Lerp(baseColor * 0.90f, tipColor, Mathf.Pow(t, 1.45f));

                // 6-point closed fleshy wedge cross-section (slightly concave upper face, rounded convex keel underside)
                for (int s = 0; s <= ringCount; s++)
                {
                    int slot = s % ringCount;
                    Vector3 offset;
                    switch (slot)
                    {
                        case 0: offset = -side * halfW + localUp * (halfT * 0.25f); break;
                        case 1: offset = -side * (halfW * 0.42f) + localUp * (halfT * 0.42f); break;
                        case 2: offset = side * (halfW * 0.42f) + localUp * (halfT * 0.42f); break;
                        case 3: offset = side * halfW + localUp * (halfT * 0.25f); break;
                        case 4: offset = side * (halfW * 0.45f) - localUp * (halfT * 0.95f); break;
                        default: offset = -side * (halfW * 0.45f) - localUp * (halfT * 0.95f); break;
                    }

                    vertices.Add(center + offset);
                    uvs.Add(new Vector2(s / (float)ringCount, t));
                    uv3s.Add(uv3);
                    colors.Add(slot >= 4 ? rowCol * 0.86f : rowCol);
                }
            }

            // Connect volumetric sides
            for (int i = 0; i < segs; i++)
            {
                int r0 = startIdx + i * ringVerts;
                int r1 = startIdx + (i + 1) * ringVerts;
                for (int s = 0; s < ringCount; s++)
                {
                    int a = r0 + s;
                    int b = r0 + s + 1;
                    int c = r1 + s;
                    int d = r1 + s + 1;

                    leafTriangles.Add(a);
                    leafTriangles.Add(b);
                    leafTriangles.Add(c);

                    leafTriangles.Add(b);
                    leafTriangles.Add(d);
                    leafTriangles.Add(c);
                }
            }

            // Closed pointed apex cap (distinct vertex so tip normal points outward cleanly)
            float endPitch = baseElevationRad + tipCurlUpRad;
            Vector3 apexDir = (radialDir * Mathf.Cos(endPitch) + Vector3.up * Mathf.Sin(endPitch)).normalized;
            int lastRing = startIdx + segs * ringVerts;
            Vector3 lastRingCenter = (vertices[lastRing] + vertices[lastRing + 3]) * 0.5f;
            int apexIdx = vertices.Count;

            vertices.Add(lastRingCenter + apexDir * (length * 0.08f));
            uvs.Add(new Vector2(0.5f, 1f));
            uv3s.Add(new Vector4(tipWindWeight, organPhase, organId, 0f));
            colors.Add(tipColor * 1.06f);

            for (int s = 0; s < ringCount; s++)
            {
                leafTriangles.Add(lastRing + s);
                leafTriangles.Add(lastRing + s + 1);
                leafTriangles.Add(apexIdx);
            }

            // Closed basal cap (so underside/detached views are strictly manifold)
            int baseCapIdx = vertices.Count;
            vertices.Add(origin - radialDir * 0.004f);
            uvs.Add(new Vector2(0.5f, 0f));
            uv3s.Add(new Vector4(0f, organPhase, organId, 0f));
            colors.Add(baseColor * 0.78f);

            for (int s = 0; s < ringCount; s++)
            {
                leafTriangles.Add(startIdx + s + 1);
                leafTriangles.Add(startIdx + s);
                leafTriangles.Add(baseCapIdx);
            }
        }

        // =====================================================================
        // RADIAL FLOWER CROWN (Sunburst Herb & Succulent Bloom Spire)
        // =====================================================================
        private void AppendRadialFlowerCrown(
            Vector3 crownCenter,
            Vector3 crownUp,
            SpeciesGeometryProfile profile,
            PlantLodResolution lod,
            float budProgress,
            float openProgress,
            float turgor,
            Color petalColor,
            Color calyxColor,
            float baseWindWeight,
            float organPhase)
        {
            // Golden receptacle center dome
            float centerRadius = Mathf.Lerp(0.014f, 0.040f, budProgress);
            receptacleBuffer.Clear();
            receptacleBuffer.Add(crownCenter - crownUp * 0.008f);
            receptacleBuffer.Add(crownCenter + crownUp * (centerRadius * 0.65f));
            receptacleBuffer.Add(crownCenter + crownUp * (centerRadius * 1.12f));

            Color centerCol = Color.Lerp(calyxColor, new Color(0.95f, 0.78f, 0.18f), openProgress);
            AppendParallelTransportTube(
                receptacleBuffer,
                centerRadius * 0.85f,
                null,
                Mathf.Max(4, lod.branchRadialSegments),
                centerCol,
                petalTriangles,
                baseWindWeight: baseWindWeight,
                tipWindWeight: Mathf.Min(1f, baseWindWeight + 0.08f),
                organPhase: organPhase,
                organId: NextOrganId(),
                anchorCutoffT: 0f,
                capTip: true,
                linearTipRatio: 0.25f);

            int petals = Mathf.Max(4, Mathf.RoundToInt(profile.PetalCount * Mathf.Lerp(0.75f, 1.0f, lod.organDensityScale)));
            float petalLen = Mathf.Lerp(0.042f, profile.MaxPetalLength, budProgress);
            float petalWid = Mathf.Lerp(0.024f, profile.MaxPetalWidth, budProgress);
            float openTilt = Mathf.Lerp(0.18f, 1.15f, openProgress) * Mathf.Lerp(0.68f, 1.05f, turgor);

            Vector3 refAxis = Mathf.Abs(Vector3.Dot(crownUp, Vector3.right)) < 0.9f ? Vector3.right : Vector3.forward;
            Vector3 tangentU = Vector3.Cross(crownUp, refAxis).normalized;
            Vector3 tangentV = Vector3.Cross(crownUp, tangentU).normalized;

            for (int p = 0; p < petals; p++)
            {
                float angle = (p / (float)petals) * Mathf.PI * 2f;
                Vector3 radial = (Mathf.Cos(angle) * tangentU + Mathf.Sin(angle) * tangentV).normalized;
                Vector3 side = Vector3.Cross(crownUp, radial).normalized;

                AppendPetalBlade(
                    crownCenter,
                    crownUp,
                    radial,
                    side,
                    petalLen,
                    petalWid,
                    openTilt,
                    lod.petalLengthSegments,
                    petalColor,
                    Color.Lerp(petalColor, Color.white, 0.20f),
                    baseWindWeight,
                    tipWindWeight: 1.0f,
                    organPhase,
                    NextOrganId());
            }
        }

        // =====================================================================
        // BILATERAL ORCHID BLOSSOM (3 Outer Sepals + 2 Lateral Petals + 1 Labellum Lip)
        // =====================================================================
        private void AppendBilateralOrchidBlossom(
            Vector3 center,
            Vector3 forward,
            Vector3 up,
            SpeciesGeometryProfile profile,
            PlantLodResolution lod,
            float budProgress,
            float openProgress,
            float turgor,
            Color petalColor,
            Color labellumColor,
            float baseWindWeight,
            float organPhase)
        {
            Vector3 right = Vector3.Cross(up, forward).normalized;
            if (right.sqrMagnitude < 1e-5f) right = Vector3.right;
            up = Vector3.Cross(forward, right).normalized;

            float baseLen = Mathf.Lerp(0.038f, profile.MaxPetalLength, budProgress);
            float baseWid = Mathf.Lerp(0.022f, profile.MaxPetalWidth, budProgress);
            float openSpread = Mathf.Lerp(0.22f, 1.05f, openProgress) * Mathf.Lerp(0.72f, 1.04f, turgor);

            // 1. Dorsal Sepal (top, 90 deg) + 2 Lateral Sepals (-145 deg, -35 deg)
            float[] sepalAnglesDeg = { 90f, -142f, -38f };
            Color sepalColor = Color.Lerp(petalColor, Color.white, 0.14f);
            for (int i = 0; i < sepalAnglesDeg.Length; i++)
            {
                float rad = sepalAnglesDeg[i] * Mathf.Deg2Rad;
                Vector3 radial = (Mathf.Cos(rad) * right + Mathf.Sin(rad) * up).normalized;
                Vector3 side = Vector3.Cross(forward, radial).normalized;

                AppendPetalBlade(
                    center,
                    forward,
                    radial,
                    side,
                    baseLen * 0.96f,
                    baseWid * 0.72f,
                    openSpread * 0.95f,
                    lod.petalLengthSegments,
                    sepalColor,
                    Color.Lerp(sepalColor, Color.white, 0.22f),
                    baseWindWeight,
                    tipWindWeight: 0.98f,
                    organPhase,
                    NextOrganId());
            }

            // 2. Two Broad Lateral Petals (+22 deg, +158 deg)
            float[] lateralAnglesDeg = { 18f, 162f };
            for (int i = 0; i < lateralAnglesDeg.Length; i++)
            {
                float rad = lateralAnglesDeg[i] * Mathf.Deg2Rad;
                Vector3 radial = (Mathf.Cos(rad) * right + Mathf.Sin(rad) * up).normalized;
                Vector3 side = Vector3.Cross(forward, radial).normalized;

                AppendPetalBlade(
                    center + forward * 0.004f,
                    forward,
                    radial,
                    side,
                    baseLen * 1.05f,
                    baseWid * 1.18f,
                    openSpread * 0.88f,
                    lod.petalLengthSegments,
                    petalColor,
                    Color.Lerp(petalColor, labellumColor, 0.18f),
                    baseWindWeight,
                    tipWindWeight: 1.0f,
                    organPhase,
                    NextOrganId());
            }

            // 3. Bilateral Labellum Lip (bottom -90 deg, forward-projecting & deeply curved)
            Vector3 lipRadial = (-up * 0.82f + forward * 0.57f).normalized;
            Vector3 lipSide = Vector3.Cross(forward, lipRadial).normalized;
            AppendPetalBlade(
                center + forward * 0.010f,
                forward,
                lipRadial,
                lipSide,
                baseLen * 0.84f,
                baseWid * 0.94f,
                openSpread * 0.76f,
                lod.petalLengthSegments,
                labellumColor,
                Color.Lerp(labellumColor, new Color(1.0f, 0.82f, 0.28f), 0.35f),
                baseWindWeight,
                tipWindWeight: 0.92f,
                organPhase,
                NextOrganId());
        }

        private void AppendPetalBlade(
            Vector3 origin,
            Vector3 axisUp,
            Vector3 radialDir,
            Vector3 sideDir,
            float length,
            float width,
            float openTilt,
            int lengthSegments,
            Color baseColor,
            Color tipColor,
            float baseWindWeight,
            float tipWindWeight,
            float organPhase,
            int organId)
        {
            int segs = Mathf.Max(2, lengthSegments);
            const int cols = 3;

            int frontBase = vertices.Count;
            EmitPetalSurface(origin, axisUp, radialDir, sideDir, length, width, openTilt, segs, baseColor, tipColor, baseWindWeight, tipWindWeight, organPhase, organId, normalOffset: 0f);
            AddGridTriangles(frontBase, segs, cols, flipWinding: false, petalTriangles);

            if (emitDoubleSidedBladeBackfaces)
            {
                int backBase = vertices.Count;
                EmitPetalSurface(origin, axisUp, radialDir, sideDir, length, width, openTilt, segs, baseColor * 0.92f, tipColor * 0.92f, baseWindWeight, tipWindWeight, organPhase, organId, normalOffset: -0.0006f);
                AddGridTriangles(backBase, segs, cols, flipWinding: true, petalTriangles);
            }
        }

        private void EmitPetalSurface(
            Vector3 origin,
            Vector3 axisUp,
            Vector3 radialDir,
            Vector3 sideDir,
            float length,
            float width,
            float openTilt,
            int segs,
            Color baseColor,
            Color tipColor,
            float baseWindWeight,
            float tipWindWeight,
            float organPhase,
            int organId,
            float normalOffset)
        {
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float halfW = Mathf.Max(0.0020f, width * 0.5f * Mathf.Sin(t * Mathf.PI * 0.92f + 0.10f));
                Vector3 outVec = Vector3.Lerp(axisUp, radialDir, Mathf.Clamp01(openTilt * (0.38f + 0.62f * t))).normalized;
                Vector3 pos = origin + outVec * (length * t) + axisUp * (0.016f * Mathf.Sin(t * Mathf.PI) + normalOffset);
                pos = ApplyOuterRimClearance(pos, normalOffset);

                float windW = Mathf.Lerp(baseWindWeight, tipWindWeight, t * t);
                Vector4 uv3 = new Vector4(windW, organPhase, organId, 0f);
                Color col = Color.Lerp(baseColor * 0.85f, tipColor, t);

                vertices.Add(ApplyOuterRimClearance(pos - sideDir * halfW, normalOffset));
                uvs.Add(new Vector2(0f, t));
                uv3s.Add(uv3);
                colors.Add(col);

                vertices.Add(ApplyOuterRimClearance(pos + axisUp * (halfW * 0.16f), normalOffset));
                uvs.Add(new Vector2(0.5f, t));
                uv3s.Add(uv3);
                colors.Add(col);

                vertices.Add(ApplyOuterRimClearance(pos + sideDir * halfW, normalOffset));
                uvs.Add(new Vector2(1f, t));
                uv3s.Add(uv3);
                colors.Add(col);
            }
        }

        // =====================================================================
        // GEOMETRY, COLOR & ANCHOR HELPERS
        // =====================================================================
        private static void ComputePhysiologicalColors(
            SpeciesGeometryProfile profile,
            float moisture,
            float health,
            float nutrients,
            out Color stemColor,
            out Color leafColor,
            out Color petalColor,
            out Color labellumColor)
        {
            stemColor = Color.Lerp(profile.WiltedStemColor, profile.HealthyStemColor, Mathf.SmoothStep(0f, 1f, health));

            // Blend healthy emerald -> chlorosis (low N) -> drought ochre (low M/H) -> root-rot olive-brown (M > 0.85)
            float chlorosisBlend = Mathf.InverseLerp(0.45f, 0.12f, nutrients);
            float droughtBlend = Mathf.Clamp01(Mathf.InverseLerp(0.35f, 0.10f, moisture) * 0.65f + Mathf.InverseLerp(0.55f, 0.18f, health) * 0.65f);
            float rootRotBlend = Mathf.InverseLerp(0.85f, 0.98f, moisture);

            Color baseLeaf = Color.Lerp(profile.HealthyLeafColor, profile.ChlorosisLeafColor, chlorosisBlend * 0.85f);
            baseLeaf = Color.Lerp(baseLeaf, profile.DroughtLeafColor, droughtBlend * 0.88f);
            leafColor = Color.Lerp(baseLeaf, profile.RootRotLeafColor, rootRotBlend * 0.85f);

            petalColor = Color.Lerp(profile.StressedPetalColor, profile.HealthyPetalColor, Mathf.SmoothStep(0.15f, 0.90f, health));
            labellumColor = Color.Lerp(profile.StressedPetalColor, profile.LabellumAccentColor, Mathf.SmoothStep(0.15f, 0.90f, health));
        }

        private static void AddGridTriangles(int baseIdx, int rowSegments, int colsPerRow, bool flipWinding, List<int> tris)
        {
            for (int r = 0; r < rowSegments; r++)
            {
                int rowA = baseIdx + r * colsPerRow;
                int rowB = baseIdx + (r + 1) * colsPerRow;

                for (int c = 0; c < colsPerRow - 1; c++)
                {
                    int bl = rowA + c;
                    int br = rowA + c + 1;
                    int tl = rowB + c;
                    int tr = rowB + c + 1;

                    if (!flipWinding)
                    {
                        tris.Add(bl);
                        tris.Add(tl);
                        tris.Add(br);

                        tris.Add(br);
                        tris.Add(tl);
                        tris.Add(tr);
                    }
                    else
                    {
                        tris.Add(bl);
                        tris.Add(br);
                        tris.Add(tl);

                        tris.Add(br);
                        tris.Add(tr);
                        tris.Add(tl);
                    }
                }
            }
        }

        private static void EvaluateCubicBezierSpine(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            int segments,
            List<Vector3> target)
        {
            target.Clear();
            int steps = Mathf.Max(2, segments);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1f - t;
                Vector3 pos = (u * u * u) * p0
                            + (3f * u * u * t) * p1
                            + (3f * u * t * t) * p2
                            + (t * t * t) * p3;
                target.Add(pos);
            }
        }

        private static void EvaluateQuadraticBezierSpine(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            int segments,
            List<Vector3> target)
        {
            target.Clear();
            int steps = Mathf.Max(2, segments);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float u = 1f - t;
                Vector3 pos = (u * u) * p0 + (2f * u * t) * p1 + (t * t) * p2;
                target.Add(pos);
            }
        }

        private static Vector3 SampleSpine(List<Vector3> spine, float t)
        {
            if (spine.Count == 0) return Vector3.zero;
            if (spine.Count == 1) return spine[0];

            float scaled = Mathf.Clamp01(t) * (spine.Count - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(scaled), spine.Count - 2);
            float frac = scaled - idx;
            return Vector3.Lerp(spine[idx], spine[idx + 1], frac);
        }

        private static Vector3 SampleSpineTangent(List<Vector3> spine, float t)
        {
            if (spine.Count < 2) return Vector3.up;

            float scaled = Mathf.Clamp01(t) * (spine.Count - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(scaled), spine.Count - 2);
            Vector3 dir = spine[idx + 1] - spine[idx];
            return dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
        }

        private static float EvaluateAnchorRamp(float t, float anchorCutoffT, float baseWeight, float tipWeight)
        {
            if (t <= anchorCutoffT)
            {
                return baseWeight;
            }

            float normalized = Mathf.InverseLerp(anchorCutoffT, 1f, t);
            return Mathf.Lerp(baseWeight, tipWeight, normalized * normalized);
        }

        private int NextOrganId()
        {
            return ++organCounter;
        }

        private Vector3 ApplyOuterRimClearance(Vector3 localPos, float normalOffset)
        {
            float horizDistSq = localPos.x * localPos.x + localPos.z * localPos.z;
            float rampStart = Mathf.Max(0.10f, outerRimClearanceRadius - 0.04f);
            if (horizDistSq <= rampStart * rampStart)
            {
                return localPos;
            }

            float horizDist = Mathf.Sqrt(horizDistSq);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(rampStart, outerRimClearanceRadius, horizDist));
            // Keep front/back faces separated by normalOffset even when resting near the clearance floor
            float floorY = minOuterFoliageClearanceY + (normalOffset < 0f ? 0f : 0.0008f);
            if (localPos.y < floorY)
            {
                localPos.y = Mathf.Lerp(localPos.y, floorY, blend);
            }

            return localPos;
        }

        private void UpdateCanopyAnchors()
        {
            Bounds localBounds = proceduralMesh != null && proceduralMesh.vertexCount > 0
                ? proceduralMesh.bounds
                : new Bounds(new Vector3(0f, 0.25f, 0f), new Vector3(0.3f, 0.5f, 0.3f));

            CanopyBoundsLocal = localBounds;
            CanopyTopLocal = new Vector3(localBounds.center.x, Mathf.Max(0.05f, localBounds.max.y), localBounds.center.z);

            // Compute accurate world-space AABB from all 8 local corners
            Vector3 min = localBounds.min;
            Vector3 max = localBounds.max;
            Bounds worldBounds = new Bounds(transform.TransformPoint(localBounds.center), Vector3.zero);
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(min.x, min.y, min.z)));
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(min.x, min.y, max.z)));
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(min.x, max.y, min.z)));
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(min.x, max.y, max.z)));
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(max.x, min.y, min.z)));
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(max.x, min.y, max.z)));
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(max.x, max.y, min.z)));
            worldBounds.Encapsulate(transform.TransformPoint(new Vector3(max.x, max.y, max.z)));
            CanopyBoundsWorld = worldBounds;

            // Expand GPU render bounds (without mutating exact CanopyBoundsLocal) so GPU wind sway never pops
            if (proceduralMesh != null && (windBoundsPaddingXZ > 0f || windBoundsPaddingY > 0f))
            {
                Bounds paddedRenderBounds = localBounds;
                paddedRenderBounds.Expand(new Vector3(windBoundsPaddingXZ * 2f, windBoundsPaddingY * 2f, windBoundsPaddingXZ * 2f));
                proceduralMesh.bounds = paddedRenderBounds;
            }

            // Smart species-aware CapsuleCollider sync (preserves M3/M5 (0, 0.55, 0) aim and stays clear of GrowLamp at r=0.79m)
            if (syncCapsuleColliderToCanopy && plantCapsuleCollider != null)
            {
                float pickMinY = Mathf.Min(0.05f, localBounds.min.y);
                float pickMaxY = Mathf.Max(0.90f, localBounds.max.y + 0.04f);
                float horizExtent = Mathf.Max(localBounds.extents.x, localBounds.extents.z);

                plantCapsuleCollider.radius = Mathf.Clamp(horizExtent, 0.34f, 0.74f);
                plantCapsuleCollider.height = Mathf.Max(0.85f, pickMaxY - pickMinY);
                plantCapsuleCollider.center = new Vector3(
                    Mathf.Clamp(localBounds.center.x, -0.22f, 0.22f),
                    (pickMinY + pickMaxY) * 0.5f,
                    Mathf.Clamp(localBounds.center.z, -0.22f, 0.22f));
            }
        }

        private void ApplyLegacySubmeshColorsIfNeeded(Color stemColor, Color leafColor, Color petalColor)
        {
            if (meshRenderer == null)
            {
                return;
            }

            Material[] mats = meshRenderer.sharedMaterials;
            if (mats == null || mats.Length == 0)
            {
                return;
            }

            submeshMpb ??= new MaterialPropertyBlock();

            ApplySubmeshColorSlot(mats, 0, stemColor);
            if (mats.Length > 1) ApplySubmeshColorSlot(mats, 1, leafColor);
            if (mats.Length > 2) ApplySubmeshColorSlot(mats, 2, petalColor);
        }

        private void ApplySubmeshColorSlot(Material[] mats, int index, Color legacyColor)
        {
            Material mat = mats[index];
            bool isCustomFoliageShader = mat != null && mat.shader != null && mat.shader.name == FoliageShaderName;

            if (isCustomFoliageShader)
            {
                // FoliageWindLit already uses rich per-vertex physiological colors and reads wind/health
                // uniforms from the renderer-level MaterialPropertyBlock managed by PlantVisualController.
                // Do not attach a per-submesh MPB that would mask renderer-level MPB properties.
                return;
            }

            // Legacy URP/Lit materials in unmodified MainGarden.unity do not read vertex colors;
            // read existing per-submesh MPB first so no other properties are clobbered.
            meshRenderer.GetPropertyBlock(submeshMpb, index);
            submeshMpb.SetColor(BaseColorId, legacyColor);
            submeshMpb.SetColor(ColorId, legacyColor);
            meshRenderer.SetPropertyBlock(submeshMpb, index);
        }

        private void InitializeComponents()
        {
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
            if (plantCapsuleCollider == null) plantCapsuleCollider = GetComponent<CapsuleCollider>();
            if (simulation == null) simulation = GetComponent<PlantSimulation>();

            if (proceduralMesh == null)
            {
                proceduralMesh = new Mesh
                {
                    name = "ProceduralPlantRuntimeMesh"
                };
                proceduralMesh.MarkDynamic();
                meshFilter.sharedMesh = proceduralMesh;
            }
            else if (meshFilter.sharedMesh != proceduralMesh)
            {
                meshFilter.sharedMesh = proceduralMesh;
            }
        }

        private static void DestroyProfileSafe(SpeciesGeometryProfile profile)
        {
            if (profile == null) return;
            if (Application.isPlaying)
            {
                Destroy(profile);
            }
            else
            {
                DestroyImmediate(profile);
            }
        }
    }
}
