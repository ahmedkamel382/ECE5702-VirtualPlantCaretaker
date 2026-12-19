using System;
using UnityEngine;

namespace VirtualPlantCaretaker.Geometry
{
    /// <summary>
    /// Botanical silhouettes supported by the procedural Functional-Structural Plant Model (FSPM).
    /// Each archetype produces a distinct 3D mesh topology with 100% custom C# geometry.
    /// </summary>
    public enum PlantSpeciesArchetype
    {
        SunburstHerb = 0,
        DesertSucculent = 1,
        ShadeOrchid = 2
    }

    /// <summary>
    /// Mesh tessellation settings for one procedural Level of Detail (LOD) tier.
    /// </summary>
    [Serializable]
    public struct PlantLodResolution
    {
        [Range(3, 16)] public int stemRadialSegments;
        [Range(3, 24)] public int stemSpineSteps;
        [Range(3, 10)] public int branchRadialSegments;
        [Range(2, 8)] public int branchSpineSteps;
        [Range(1, 8)] public int leafLengthSegments;
        [Range(1, 4)] public int leafWidthSegments;
        [Range(1, 6)] public int petalLengthSegments;
        [Range(0.25f, 1f)] public float organDensityScale;

        public void Validate()
        {
            stemRadialSegments = Mathf.Clamp(stemRadialSegments, 3, 16);
            stemSpineSteps = Mathf.Clamp(stemSpineSteps, 3, 24);
            branchRadialSegments = Mathf.Clamp(branchRadialSegments, 3, 10);
            branchSpineSteps = Mathf.Clamp(branchSpineSteps, 2, 8);
            leafLengthSegments = Mathf.Clamp(leafLengthSegments, 1, 8);
            leafWidthSegments = Mathf.Clamp(leafWidthSegments, 1, 4);
            petalLengthSegments = Mathf.Clamp(petalLengthSegments, 1, 6);
            organDensityScale = Mathf.Clamp(organDensityScale, 0.25f, 1f);
        }
    }

    /// <summary>
    /// ScriptableObject defining species-specific morphological, phyllotaxis, color,
    /// and 3-level LOD parameters for <see cref="ProceduralPlantMesh"/>.
    /// Owned by Member 2 (Procedural FSPM Geometry, Dynamic Mesh Optimization &amp; URP Foliage Shader).
    /// </summary>
    [CreateAssetMenu(
        fileName = "SpeciesGeometryProfile",
        menuName = "Virtual Plant Caretaker/Geometry/Species Geometry Profile")]
    public class SpeciesGeometryProfile : ScriptableObject
    {
        /// <summary>Canonical golden angle in degrees (360 * (1 - 1/phi) = 137.508 deg).</summary>
        public const float DefaultGoldenAngleDegrees = 137.508f;

        [Header("Identity")]
        [SerializeField] private PlantSpeciesArchetype archetype = PlantSpeciesArchetype.SunburstHerb;
        [SerializeField] private string displayName = "Sunburst Herb";

        [Header("Stem & Phototropism")]
        [SerializeField, Range(0.04f, 0.60f)] private float minStemHeight = 0.18f;
        [SerializeField, Range(0.10f, 2.60f)] private float maxStemHeight = 1.42f;
        [SerializeField, Range(0.008f, 0.10f)] private float minStemBaseRadius = 0.013f;
        [SerializeField, Range(0.015f, 0.18f)] private float maxStemBaseRadius = 0.052f;
        [SerializeField, Range(0.10f, 0.85f)] private float stemTipRadiusRatio = 0.24f;
        [SerializeField] private AnimationCurve stemTaperCurve = new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.55f, 0.62f),
            new Keyframe(1f, 0.24f));
        [SerializeField, Range(0f, 0.65f)] private float phototropismBendStrength = 0.22f;
        [SerializeField, Range(0.15f, 0.65f)] private float potFootprintRadius = 0.42f;

        [Header("Branching & Phyllotaxis")]
        [SerializeField, Range(90f, 180f)] private float goldenAngleDegrees = DefaultGoldenAngleDegrees;
        [SerializeField, Range(0, 14)] private int maxBranchCount = 8;
        [SerializeField, Range(0, 6)] private int leavesPerBranch = 2;
        [SerializeField, Range(2, 24)] private int maxDirectStemLeaves = 16;

        [Header("Succulent Rosette Parameters")]
        [SerializeField, Range(1, 6)] private int succulentRosetteTiers = 4;
        [SerializeField, Range(8, 36)] private int succulentMaxRosetteLeaves = 26;
        [SerializeField, Range(0.01f, 0.08f)] private float succulentLeafThickness = 0.036f;
        [SerializeField, Range(0.08f, 0.70f)] private float succulentBloomSpireHeight = 0.38f;

        [Header("Orchid Strap & Inflorescence Parameters")]
        [SerializeField, Range(2, 8)] private int orchidBasalStrapLeafCount = 5;
        [SerializeField, Range(0.10f, 1.0f)] private float orchidArchCurvature = 0.58f;
        [SerializeField, Range(1, 6)] private int orchidBlossomNodes = 4;

        [Header("Leaf Blade Morphology")]
        [SerializeField, Range(0.06f, 0.65f)] private float maxLeafLength = 0.34f;
        [SerializeField, Range(0.03f, 0.28f)] private float maxLeafWidth = 0.145f;
        [SerializeField, Range(0f, 45f)] private float midribVFoldDegrees = 18f;
        [Tooltip("Maximum turgor droop angle alpha_max in degrees when moisture and health collapse.")]
        [SerializeField, Range(5f, 85f)] private float maxTurgorDroopDegrees = 54f;

        [Header("Blossom Morphology")]
        [SerializeField, Range(3, 14)] private int petalCount = 8;
        [SerializeField, Range(0.03f, 0.30f)] private float maxPetalLength = 0.185f;
        [SerializeField, Range(0.015f, 0.16f)] private float maxPetalWidth = 0.092f;
        [SerializeField] private bool useBilateralLabellum = false;

        [Header("Physiological Color Palettes")]
        [SerializeField] private Color healthyStemColor = new Color(0.24f, 0.49f, 0.21f);
        [SerializeField] private Color wiltedStemColor = new Color(0.47f, 0.39f, 0.22f);
        [SerializeField] private Color healthyLeafColor = new Color(0.18f, 0.64f, 0.24f);
        [SerializeField] private Color chlorosisLeafColor = new Color(0.70f, 0.69f, 0.21f);
        [SerializeField] private Color droughtLeafColor = new Color(0.55f, 0.41f, 0.17f);
        [SerializeField] private Color rootRotLeafColor = new Color(0.32f, 0.34f, 0.16f);
        [SerializeField] private Color healthyPetalColor = new Color(0.95f, 0.36f, 0.52f);
        [SerializeField] private Color stressedPetalColor = new Color(0.56f, 0.34f, 0.30f);
        [SerializeField] private Color labellumAccentColor = new Color(0.86f, 0.18f, 0.44f);

        [Header("3-Level Procedural LOD (Calibrated to M3 CameraOrbitController: Close-Up 1.6-3.2m, Overview 2.0-5.5m)")]
        [Tooltip("Camera distance <= lod0MaxDistance uses LOD0 (keeps M3 Close-Up and Overview crisp at full detail).")]
        [SerializeField, Range(2f, 20f)] private float lod0MaxDistance = 6.5f;
        [Tooltip("Camera distance <= lod1MaxDistance uses LOD1; beyond this switches to LOD2.")]
        [SerializeField, Range(4f, 40f)] private float lod1MaxDistance = 12.0f;

        [SerializeField] private PlantLodResolution lod0High = new PlantLodResolution
        {
            stemRadialSegments = 8,
            stemSpineSteps = 14,
            branchRadialSegments = 6,
            branchSpineSteps = 5,
            leafLengthSegments = 4,
            leafWidthSegments = 2,
            petalLengthSegments = 4,
            organDensityScale = 1.0f
        };

        [SerializeField] private PlantLodResolution lod1Medium = new PlantLodResolution
        {
            stemRadialSegments = 6,
            stemSpineSteps = 9,
            branchRadialSegments = 4,
            branchSpineSteps = 3,
            leafLengthSegments = 3,
            leafWidthSegments = 2,
            petalLengthSegments = 3,
            organDensityScale = 0.78f
        };

        [SerializeField] private PlantLodResolution lod2Low = new PlantLodResolution
        {
            stemRadialSegments = 4,
            stemSpineSteps = 6,
            branchRadialSegments = 3,
            branchSpineSteps = 2,
            leafLengthSegments = 2,
            leafWidthSegments = 1,
            petalLengthSegments = 2,
            organDensityScale = 0.55f
        };

        // Public Read-Only Accessors
        public PlantSpeciesArchetype Archetype => archetype;
        public string DisplayName => displayName;
        public float MinStemHeight => minStemHeight;
        public float MaxStemHeight => maxStemHeight;
        public float MinStemBaseRadius => minStemBaseRadius;
        public float MaxStemBaseRadius => maxStemBaseRadius;
        public float StemTipRadiusRatio => stemTipRadiusRatio;
        public AnimationCurve StemTaperCurve => stemTaperCurve;
        public float PhototropismBendStrength => phototropismBendStrength;
        public float PotFootprintRadius => potFootprintRadius;

        public float GoldenAngleDegrees => goldenAngleDegrees;
        public float GoldenAngleRadians => goldenAngleDegrees * Mathf.Deg2Rad;
        public int MaxBranchCount => maxBranchCount;
        public int LeavesPerBranch => leavesPerBranch;
        public int MaxDirectStemLeaves => maxDirectStemLeaves;

        public int SucculentRosetteTiers => succulentRosetteTiers;
        public int SucculentMaxRosetteLeaves => succulentMaxRosetteLeaves;
        public float SucculentLeafThickness => succulentLeafThickness;
        public float SucculentBloomSpireHeight => succulentBloomSpireHeight;

        public int OrchidBasalStrapLeafCount => orchidBasalStrapLeafCount;
        public float OrchidArchCurvature => orchidArchCurvature;
        public int OrchidBlossomNodes => orchidBlossomNodes;

        public float MaxLeafLength => maxLeafLength;
        public float MaxLeafWidth => maxLeafWidth;
        public float MidribVFoldDegrees => midribVFoldDegrees;
        public float MaxTurgorDroopDegrees => maxTurgorDroopDegrees;
        public float MaxTurgorDroopRadians => maxTurgorDroopDegrees * Mathf.Deg2Rad;

        public int PetalCount => petalCount;
        public float MaxPetalLength => maxPetalLength;
        public float MaxPetalWidth => maxPetalWidth;
        public bool UseBilateralLabellum => useBilateralLabellum;

        public Color HealthyStemColor => healthyStemColor;
        public Color WiltedStemColor => wiltedStemColor;
        public Color HealthyLeafColor => healthyLeafColor;
        public Color ChlorosisLeafColor => chlorosisLeafColor;
        public Color DroughtLeafColor => droughtLeafColor;
        public Color RootRotLeafColor => rootRotLeafColor;
        public Color HealthyPetalColor => healthyPetalColor;
        public Color StressedPetalColor => stressedPetalColor;
        public Color LabellumAccentColor => labellumAccentColor;

        public float Lod0MaxDistance => lod0MaxDistance;
        public float Lod1MaxDistance => lod1MaxDistance;
        public PlantLodResolution Lod0High => lod0High;
        public PlantLodResolution Lod1Medium => lod1Medium;
        public PlantLodResolution Lod2Low => lod2Low;

        /// <summary>
        /// Evaluates the clamped stem radius taper multiplier at normalized spine height t in [0, 1].
        /// </summary>
        public float EvaluateStemTaper(float t)
        {
            float clampedT = Mathf.Clamp01(t);
            if (stemTaperCurve == null || stemTaperCurve.length == 0)
            {
                return Mathf.Lerp(1f, stemTipRadiusRatio, clampedT);
            }

            return Mathf.Clamp(stemTaperCurve.Evaluate(clampedT), 0.12f, 1.25f);
        }

        /// <summary>
        /// Selects LOD tier (0=High, 1=Medium, 2=Low) from camera distance in meters.
        /// </summary>
        public int SelectLodLevel(float cameraDistanceMeters)
        {
            if (cameraDistanceMeters <= lod0MaxDistance)
            {
                return 0;
            }

            if (cameraDistanceMeters <= lod1MaxDistance)
            {
                return 1;
            }

            return 2;
        }

        /// <summary>
        /// Returns the validated tessellation parameters for the requested LOD level (0, 1, or 2).
        /// </summary>
        public PlantLodResolution GetLodResolution(int lodLevel)
        {
            int clamped = Mathf.Clamp(lodLevel, 0, 2);
            return clamped switch
            {
                0 => lod0High,
                1 => lod1Medium,
                _ => lod2Low
            };
        }

        private void OnValidate()
        {
            ValidateParameters();
        }

        /// <summary>
        /// Enforces valid parameter ordering and monotonic LOD thresholds.
        /// </summary>
        public void ValidateParameters()
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = archetype.ToString();
            }

            minStemHeight = Mathf.Clamp(minStemHeight, 0.04f, 0.60f);
            maxStemHeight = Mathf.Max(minStemHeight + 0.05f, Mathf.Clamp(maxStemHeight, 0.10f, 2.60f));
            minStemBaseRadius = Mathf.Clamp(minStemBaseRadius, 0.008f, 0.10f);
            maxStemBaseRadius = Mathf.Max(minStemBaseRadius + 0.004f, Mathf.Clamp(maxStemBaseRadius, 0.015f, 0.18f));
            stemTipRadiusRatio = Mathf.Clamp(stemTipRadiusRatio, 0.10f, 0.85f);
            phototropismBendStrength = Mathf.Clamp(phototropismBendStrength, 0f, 0.65f);
            potFootprintRadius = Mathf.Clamp(potFootprintRadius, 0.15f, 0.65f);

            goldenAngleDegrees = Mathf.Clamp(goldenAngleDegrees, 90f, 180f);
            maxBranchCount = Mathf.Clamp(maxBranchCount, 0, 14);
            leavesPerBranch = Mathf.Clamp(leavesPerBranch, 0, 6);
            maxDirectStemLeaves = Mathf.Clamp(maxDirectStemLeaves, 2, 24);

            succulentRosetteTiers = Mathf.Clamp(succulentRosetteTiers, 1, 6);
            succulentMaxRosetteLeaves = Mathf.Clamp(succulentMaxRosetteLeaves, 8, 36);
            succulentLeafThickness = Mathf.Clamp(succulentLeafThickness, 0.01f, 0.08f);
            succulentBloomSpireHeight = Mathf.Clamp(succulentBloomSpireHeight, 0.08f, 0.70f);

            orchidBasalStrapLeafCount = Mathf.Clamp(orchidBasalStrapLeafCount, 2, 8);
            orchidArchCurvature = Mathf.Clamp(orchidArchCurvature, 0.10f, 1.0f);
            orchidBlossomNodes = Mathf.Clamp(orchidBlossomNodes, 1, 6);

            maxLeafLength = Mathf.Clamp(maxLeafLength, 0.06f, 0.65f);
            maxLeafWidth = Mathf.Clamp(maxLeafWidth, 0.03f, 0.28f);
            midribVFoldDegrees = Mathf.Clamp(midribVFoldDegrees, 0f, 45f);
            maxTurgorDroopDegrees = Mathf.Clamp(maxTurgorDroopDegrees, 5f, 85f);

            petalCount = Mathf.Clamp(petalCount, 3, 14);
            maxPetalLength = Mathf.Clamp(maxPetalLength, 0.03f, 0.30f);
            maxPetalWidth = Mathf.Clamp(maxPetalWidth, 0.015f, 0.16f);

            lod0MaxDistance = Mathf.Clamp(lod0MaxDistance, 2f, 20f);
            lod1MaxDistance = Mathf.Max(lod0MaxDistance + 2.0f, Mathf.Clamp(lod1MaxDistance, 4f, 40f));

            lod0High.Validate();
            lod1Medium.Validate();
            lod2Low.Validate();

            // Guarantee strictly non-increasing resolution from LOD0 -> LOD1 -> LOD2
            lod1Medium.stemRadialSegments = Mathf.Min(lod1Medium.stemRadialSegments, lod0High.stemRadialSegments);
            lod2Low.stemRadialSegments = Mathf.Min(lod2Low.stemRadialSegments, lod1Medium.stemRadialSegments);
            lod1Medium.stemSpineSteps = Mathf.Min(lod1Medium.stemSpineSteps, lod0High.stemSpineSteps);
            lod2Low.stemSpineSteps = Mathf.Min(lod2Low.stemSpineSteps, lod1Medium.stemSpineSteps);
            lod1Medium.leafLengthSegments = Mathf.Min(lod1Medium.leafLengthSegments, lod0High.leafLengthSegments);
            lod2Low.leafLengthSegments = Mathf.Min(lod2Low.leafLengthSegments, lod1Medium.leafLengthSegments);
            lod1Medium.leafWidthSegments = Mathf.Min(lod1Medium.leafWidthSegments, lod0High.leafWidthSegments);
            lod2Low.leafWidthSegments = Mathf.Min(lod2Low.leafWidthSegments, lod1Medium.leafWidthSegments);
            lod1Medium.organDensityScale = Mathf.Min(lod1Medium.organDensityScale, lod0High.organDensityScale);
            lod2Low.organDensityScale = Mathf.Min(lod2Low.organDensityScale, lod1Medium.organDensityScale);

            if (stemTaperCurve == null || stemTaperCurve.length == 0)
            {
                stemTaperCurve = new AnimationCurve(
                    new Keyframe(0f, 1f),
                    new Keyframe(0.55f, 0.62f),
                    new Keyframe(1f, stemTipRadiusRatio));
            }
        }

        /// <summary>
        /// Applies canonical botanical values for <paramref name="targetArchetype"/> onto this profile.
        /// Used by both runtime auto-provisioning and the Editor preset builder so runtime and serialized
        /// ScriptableObject presets remain 100% identical.
        /// </summary>
        public void ApplyArchetypeDefaults(PlantSpeciesArchetype targetArchetype)
        {
            archetype = targetArchetype;
            goldenAngleDegrees = DefaultGoldenAngleDegrees;

            // Calibrated to Omar's CameraOrbitController (Close-Up 1.6-3.2m, Overview 2.0-5.5m):
            // LOD0 remains active across all interactive Close-Up and Overview camera distances.
            lod0MaxDistance = 6.5f;
            lod1MaxDistance = 12.0f;

            switch (targetArchetype)
            {
                case PlantSpeciesArchetype.SunburstHerb:
                    displayName = "Sunburst Herb";
                    minStemHeight = 0.18f;
                    maxStemHeight = 1.42f;
                    minStemBaseRadius = 0.013f;
                    maxStemBaseRadius = 0.052f;
                    stemTipRadiusRatio = 0.24f;
                    stemTaperCurve = new AnimationCurve(
                        new Keyframe(0f, 1.0f),
                        new Keyframe(0.50f, 0.64f),
                        new Keyframe(1.0f, 0.24f));
                    phototropismBendStrength = 0.24f;
                    potFootprintRadius = 0.42f;

                    maxBranchCount = 8;
                    leavesPerBranch = 2;
                    maxDirectStemLeaves = 16;

                    maxLeafLength = 0.34f;
                    maxLeafWidth = 0.145f;
                    midribVFoldDegrees = 18f;
                    maxTurgorDroopDegrees = 56f;

                    petalCount = 8;
                    maxPetalLength = 0.185f;
                    maxPetalWidth = 0.092f;
                    useBilateralLabellum = false;

                    healthyStemColor = new Color(0.24f, 0.50f, 0.20f);
                    wiltedStemColor = new Color(0.47f, 0.39f, 0.22f);
                    healthyLeafColor = new Color(0.18f, 0.66f, 0.24f);
                    chlorosisLeafColor = new Color(0.72f, 0.70f, 0.20f);
                    droughtLeafColor = new Color(0.56f, 0.41f, 0.17f);
                    rootRotLeafColor = new Color(0.30f, 0.33f, 0.16f);
                    healthyPetalColor = new Color(0.96f, 0.42f, 0.48f);
                    stressedPetalColor = new Color(0.56f, 0.35f, 0.30f);
                    labellumAccentColor = new Color(0.98f, 0.78f, 0.20f);

                    lod0High = new PlantLodResolution
                    {
                        stemRadialSegments = 8,
                        stemSpineSteps = 14,
                        branchRadialSegments = 6,
                        branchSpineSteps = 5,
                        leafLengthSegments = 4,
                        leafWidthSegments = 2,
                        petalLengthSegments = 4,
                        organDensityScale = 1.0f
                    };
                    lod1Medium = new PlantLodResolution
                    {
                        stemRadialSegments = 6,
                        stemSpineSteps = 9,
                        branchRadialSegments = 4,
                        branchSpineSteps = 3,
                        leafLengthSegments = 3,
                        leafWidthSegments = 2,
                        petalLengthSegments = 3,
                        organDensityScale = 0.76f
                    };
                    lod2Low = new PlantLodResolution
                    {
                        stemRadialSegments = 4,
                        stemSpineSteps = 6,
                        branchRadialSegments = 3,
                        branchSpineSteps = 2,
                        leafLengthSegments = 2,
                        leafWidthSegments = 1,
                        petalLengthSegments = 2,
                        organDensityScale = 0.52f
                    };
                    break;

                case PlantSpeciesArchetype.DesertSucculent:
                    displayName = "Desert Succulent";
                    minStemHeight = 0.06f;
                    maxStemHeight = 0.18f;
                    minStemBaseRadius = 0.022f;
                    maxStemBaseRadius = 0.068f;
                    stemTipRadiusRatio = 0.52f;
                    stemTaperCurve = new AnimationCurve(
                        new Keyframe(0f, 1.0f),
                        new Keyframe(0.60f, 0.80f),
                        new Keyframe(1.0f, 0.52f));
                    phototropismBendStrength = 0.08f;
                    potFootprintRadius = 0.40f;

                    maxBranchCount = 0;
                    leavesPerBranch = 0;
                    maxDirectStemLeaves = 24;

                    succulentRosetteTiers = 4;
                    succulentMaxRosetteLeaves = 26;
                    succulentLeafThickness = 0.042f;
                    succulentBloomSpireHeight = 0.42f;

                    maxLeafLength = 0.26f;
                    maxLeafWidth = 0.125f;
                    midribVFoldDegrees = 10f;
                    maxTurgorDroopDegrees = 28f;

                    petalCount = 6;
                    maxPetalLength = 0.11f;
                    maxPetalWidth = 0.052f;
                    useBilateralLabellum = false;

                    healthyStemColor = new Color(0.28f, 0.46f, 0.34f);
                    wiltedStemColor = new Color(0.46f, 0.42f, 0.28f);
                    healthyLeafColor = new Color(0.30f, 0.62f, 0.48f);
                    chlorosisLeafColor = new Color(0.64f, 0.66f, 0.30f);
                    droughtLeafColor = new Color(0.58f, 0.44f, 0.26f);
                    rootRotLeafColor = new Color(0.29f, 0.30f, 0.20f);
                    healthyPetalColor = new Color(0.98f, 0.64f, 0.24f);
                    stressedPetalColor = new Color(0.58f, 0.40f, 0.26f);
                    labellumAccentColor = new Color(0.95f, 0.32f, 0.22f);

                    lod0High = new PlantLodResolution
                    {
                        stemRadialSegments = 8,
                        stemSpineSteps = 10,
                        branchRadialSegments = 5,
                        branchSpineSteps = 4,
                        leafLengthSegments = 4,
                        leafWidthSegments = 2,
                        petalLengthSegments = 3,
                        organDensityScale = 1.0f
                    };
                    lod1Medium = new PlantLodResolution
                    {
                        stemRadialSegments = 6,
                        stemSpineSteps = 7,
                        branchRadialSegments = 4,
                        branchSpineSteps = 3,
                        leafLengthSegments = 3,
                        leafWidthSegments = 2,
                        petalLengthSegments = 2,
                        organDensityScale = 0.78f
                    };
                    lod2Low = new PlantLodResolution
                    {
                        stemRadialSegments = 4,
                        stemSpineSteps = 4,
                        branchRadialSegments = 3,
                        branchSpineSteps = 2,
                        leafLengthSegments = 2,
                        leafWidthSegments = 1,
                        petalLengthSegments = 2,
                        organDensityScale = 0.56f
                    };
                    break;

                case PlantSpeciesArchetype.ShadeOrchid:
                    displayName = "Shade Orchid";
                    minStemHeight = 0.22f;
                    maxStemHeight = 1.28f;
                    minStemBaseRadius = 0.010f;
                    maxStemBaseRadius = 0.028f;
                    stemTipRadiusRatio = 0.32f;
                    stemTaperCurve = new AnimationCurve(
                        new Keyframe(0f, 1.0f),
                        new Keyframe(0.50f, 0.68f),
                        new Keyframe(1.0f, 0.32f));
                    phototropismBendStrength = 0.32f;
                    potFootprintRadius = 0.44f;

                    maxBranchCount = 0;
                    leavesPerBranch = 0;
                    maxDirectStemLeaves = 6;

                    orchidBasalStrapLeafCount = 5;
                    orchidArchCurvature = 0.62f;
                    orchidBlossomNodes = 4;

                    maxLeafLength = 0.42f;
                    maxLeafWidth = 0.165f;
                    midribVFoldDegrees = 22f;
                    maxTurgorDroopDegrees = 48f;

                    petalCount = 6; // 3 outer sepals + 2 lateral petals + 1 labellum lip
                    maxPetalLength = 0.155f;
                    maxPetalWidth = 0.088f;
                    useBilateralLabellum = true;

                    healthyStemColor = new Color(0.20f, 0.44f, 0.22f);
                    wiltedStemColor = new Color(0.45f, 0.38f, 0.23f);
                    healthyLeafColor = new Color(0.14f, 0.50f, 0.24f);
                    chlorosisLeafColor = new Color(0.65f, 0.66f, 0.22f);
                    droughtLeafColor = new Color(0.52f, 0.40f, 0.19f);
                    rootRotLeafColor = new Color(0.26f, 0.29f, 0.15f);
                    healthyPetalColor = new Color(0.92f, 0.72f, 0.96f);
                    stressedPetalColor = new Color(0.56f, 0.44f, 0.52f);
                    labellumAccentColor = new Color(0.76f, 0.12f, 0.46f);

                    lod0High = new PlantLodResolution
                    {
                        stemRadialSegments = 8,
                        stemSpineSteps = 16,
                        branchRadialSegments = 5,
                        branchSpineSteps = 4,
                        leafLengthSegments = 5,
                        leafWidthSegments = 2,
                        petalLengthSegments = 4,
                        organDensityScale = 1.0f
                    };
                    lod1Medium = new PlantLodResolution
                    {
                        stemRadialSegments = 6,
                        stemSpineSteps = 10,
                        branchRadialSegments = 4,
                        branchSpineSteps = 3,
                        leafLengthSegments = 3,
                        leafWidthSegments = 2,
                        petalLengthSegments = 3,
                        organDensityScale = 0.78f
                    };
                    lod2Low = new PlantLodResolution
                    {
                        stemRadialSegments = 4,
                        stemSpineSteps = 6,
                        branchRadialSegments = 3,
                        branchSpineSteps = 2,
                        leafLengthSegments = 2,
                        leafWidthSegments = 1,
                        petalLengthSegments = 2,
                        organDensityScale = 0.56f
                    };
                    break;
            }

            ValidateParameters();
        }

        /// <summary>
        /// Auto-provisions an in-memory <see cref="SpeciesGeometryProfile"/> preset at runtime
        /// when no ScriptableObject asset is assigned in the Inspector.
        /// </summary>
        public static SpeciesGeometryProfile CreateRuntimePreset(PlantSpeciesArchetype archetype)
        {
            SpeciesGeometryProfile profile = CreateInstance<SpeciesGeometryProfile>();
            profile.name = $"Runtime{archetype}Profile";
            profile.ApplyArchetypeDefaults(archetype);
            return profile;
        }
    }
}
