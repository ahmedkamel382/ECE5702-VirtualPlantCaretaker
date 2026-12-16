using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Geometry
{
    /// <summary>
    /// Real-time procedural 3D botanical mesh generator for stem, branch segments,
    /// articulated leaf blades, and blooming petals driven directly by G(t), M(t), and H(t).
    /// Zero reliance on pre-made 3D plant models.
    /// Owned by Member 2 (Procedural / Parametric Plant Mesh).
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class ProceduralPlantMesh : MonoBehaviour
    {
        [Header("Simulation Link")]
        [SerializeField] private PlantSimulation simulation;

        [Header("Stem & Branch Geometry")]
        [SerializeField, Range(6, 20)] private int stemRings = 14;
        [SerializeField, Range(5, 12)] private int stemRadialSegments = 8;
        [SerializeField, Range(0.2f, 2.5f)] private float maxStemHeight = 1.45f;
        [SerializeField, Range(0.01f, 0.12f)] private float maxStemBaseRadius = 0.052f;
        [SerializeField, Range(0, 12)] private int maxBranchCount = 8;

        [Header("Leaf & Bloom Geometry")]
        [SerializeField, Range(2, 24)] private int maxLeafCount = 18;
        [SerializeField, Range(0.08f, 0.55f)] private float maxLeafLength = 0.34f;
        [SerializeField, Range(0.04f, 0.25f)] private float maxLeafWidth = 0.145f;
        [SerializeField, Range(4, 12)] private int flowerPetalCount = 8;

        [Header("Organic Motion & Colors")]
        [SerializeField] private float swayAmplitude = 0.035f;
        [SerializeField] private float swayFrequency = 1.15f;
        [SerializeField] private Color healthyStemColor = new Color(0.24f, 0.48f, 0.20f);
        [SerializeField] private Color wiltedStemColor = new Color(0.47f, 0.39f, 0.22f);
        [SerializeField] private Color healthyLeafColor = new Color(0.18f, 0.64f, 0.24f);
        [SerializeField] private Color stressedLeafColor = new Color(0.68f, 0.67f, 0.20f);
        [SerializeField] private Color wiltedLeafColor = new Color(0.52f, 0.37f, 0.16f);
        [SerializeField] private Color healthyPetalColor = new Color(0.95f, 0.36f, 0.52f);
        [SerializeField] private Color wiltedPetalColor = new Color(0.56f, 0.34f, 0.30f);

        private MeshFilter meshFilter;
        private MeshRenderer meshRenderer;
        private Mesh proceduralMesh;

        private readonly List<Vector3> vertices = new List<Vector3>(2048);
        private readonly List<Vector2> uvs = new List<Vector2>(2048);
        private readonly List<Color> colors = new List<Color>(2048);
        private readonly List<int> stemTriangles = new List<int>(2048);
        private readonly List<int> leafTriangles = new List<int>(2048);
        private readonly List<int> petalTriangles = new List<int>(1024);

        private MaterialPropertyBlock stemMpb;
        private MaterialPropertyBlock leafMpb;
        private MaterialPropertyBlock petalMpb;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private const float GoldenAngleRad = 2.39996323f; // 137.508 degrees

        public int VertexCount => proceduralMesh != null ? proceduralMesh.vertexCount : 0;
        public int TriangleCount => (stemTriangles.Count + leafTriangles.Count + petalTriangles.Count) / 3;
        public int ActiveLeafCount { get; private set; }
        public int ActiveBranchCount { get; private set; }
        public float CurrentBloomFactor { get; private set; }

        private void Awake()
        {
            InitializeComponents();
            RebuildMeshNow();
        }

        private void Update()
        {
            RebuildMeshNow();
        }

        public void SetSimulation(PlantSimulation targetSimulation)
        {
            simulation = targetSimulation;
        }

        /// <summary>
        /// Rebuilds the 3D stem, branches, leaf blades, and flower petals from current biological state.
        /// Safe to call both in Play Mode and from Editor scene-building scripts.
        /// </summary>
        [ContextMenu("Rebuild Procedural Plant Mesh")]
        public void RebuildMeshNow()
        {
            InitializeComponents();

            float g = simulation != null ? simulation.NormalizedGrowth : 0.45f;
            float m = simulation != null ? simulation.Moisture : 0.60f;
            float h = simulation != null ? simulation.Health : 0.85f;
            float rawG = simulation != null ? simulation.Growth : 0.45f;
            float budThresh = simulation != null && simulation.Config != null ? simulation.Config.buddingGrowthThreshold : 0.55f;
            float bloomThresh = simulation != null && simulation.Config != null ? simulation.Config.bloomingGrowthThreshold : 0.85f;

            float time = Application.isPlaying ? Time.time : 0f;

            // Turgor factor in [0, 1]: drops sharply under drought and moderately under severe overwatering.
            float droughtTurgor = Mathf.InverseLerp(0.10f, 0.42f, m);
            float overwaterPenalty = Mathf.InverseLerp(0.84f, 1.0f, m) * 0.35f;
            float turgor = Mathf.Clamp01(droughtTurgor * (0.45f + 0.55f * h) - overwaterPenalty);

            // Color interpolation: vibrant chlorophyll green -> yellow-green -> wilted yellow-brown.
            Color stemColor = Color.Lerp(wiltedStemColor, healthyStemColor, Mathf.SmoothStep(0f, 1f, h));
            Color leafColor = h >= 0.5f
                ? Color.Lerp(stressedLeafColor, healthyLeafColor, (h - 0.5f) * 2f)
                : Color.Lerp(wiltedLeafColor, stressedLeafColor, h * 2f);
            Color petalColor = Color.Lerp(wiltedPetalColor, healthyPetalColor, Mathf.SmoothStep(0.15f, 0.9f, h));

            vertices.Clear();
            uvs.Clear();
            colors.Clear();
            stemTriangles.Clear();
            leafTriangles.Clear();
            petalTriangles.Clear();

            // 1. Main Stem Spine
            float stemHeight = Mathf.Lerp(0.18f, maxStemHeight, Mathf.Pow(Mathf.Clamp01(g), 0.82f));
            float baseRadius = Mathf.Lerp(0.012f, maxStemBaseRadius, Mathf.Pow(Mathf.Clamp01(g), 0.72f));
            float tipRadius = baseRadius * 0.24f;
            float wiltLean = (1f - turgor) * 0.38f * stemHeight;
            float swayX = Mathf.Sin(time * swayFrequency) * swayAmplitude * (0.35f + 0.65f * g);
            float swayZ = Mathf.Cos(time * swayFrequency * 0.73f) * swayAmplitude * 0.6f * (0.35f + 0.65f * g);

            Vector3[] spine = new Vector3[stemRings + 1];
            for (int i = 0; i <= stemRings; i++)
            {
                float t = (float)i / stemRings;
                float organicCurveX = Mathf.Sin(t * Mathf.PI * 1.15f) * 0.04f * stemHeight;
                float organicCurveZ = Mathf.Sin(t * Mathf.PI * 0.85f + 0.6f) * 0.03f * stemHeight;
                float bend = t * t;

                spine[i] = new Vector3(
                    organicCurveX + (wiltLean + swayX) * bend,
                    t * stemHeight * (1f - 0.16f * (1f - turgor) * t),
                    organicCurveZ + swayZ * bend
                );
            }

            AppendTube(spine, baseRadius, tipRadius, stemRadialSegments, stemColor, stemTriangles);

            // 2. Lateral Branches (emerge progressively after early seedling stage)
            float branchMaturity = Mathf.InverseLerp(0.14f, 0.88f, g);
            ActiveBranchCount = Mathf.RoundToInt(branchMaturity * maxBranchCount);
            float droopAngleRad = Mathf.Lerp(0.95f, -0.15f, turgor); // positive = drooping down

            for (int b = 0; b < ActiveBranchCount; b++)
            {
                float frac = (b + 1f) / (maxBranchCount + 1.5f);
                float attachT = Mathf.Lerp(0.28f, 0.86f, frac);
                Vector3 attachPos = SampleSpine(spine, attachT);

                float azim = b * GoldenAngleRad;
                Vector3 radialDir = new Vector3(Mathf.Cos(azim), 0f, Mathf.Sin(azim));
                float branchAge = Mathf.Clamp01((branchMaturity * maxBranchCount - b) * 0.85f + 0.25f);
                float branchLen = stemHeight * Mathf.Lerp(0.20f, 0.38f, (1f - frac * 0.45f)) * branchAge;
                float branchBaseR = Mathf.Lerp(baseRadius, tipRadius, attachT) * 0.56f;

                Vector3[] branchSpine = new Vector3[5];
                for (int k = 0; k < branchSpine.Length; k++)
                {
                    float u = k / (float)(branchSpine.Length - 1);
                    float upLift = Mathf.Lerp(0.55f, 0.15f, u) - droopAngleRad * 0.42f * u;
                    Vector3 offset = radialDir * (branchLen * u) + Vector3.up * (branchLen * u * upLift);
                    branchSpine[k] = attachPos + offset;
                }

                AppendTube(branchSpine, branchBaseR, branchBaseR * 0.28f, 5, stemColor, stemTriangles);

                // Attach 2 articulated leaves along each branch
                Vector3 tipDir = (branchSpine[branchSpine.Length - 1] - branchSpine[branchSpine.Length - 2]).normalized;
                float leafScale = Mathf.Lerp(0.45f, 1.0f, branchAge) * Mathf.Lerp(0.65f, 1.0f, g);
                AppendLeafBlade(
                    branchSpine[branchSpine.Length - 1],
                    tipDir,
                    maxLeafLength * leafScale,
                    maxLeafWidth * leafScale,
                    droopAngleRad,
                    leafColor);

                Vector3 midSideDir = Quaternion.AngleAxis((b % 2 == 0 ? 48f : -48f), Vector3.up) * radialDir;
                AppendLeafBlade(
                    branchSpine[2],
                    midSideDir.normalized,
                    maxLeafLength * leafScale * 0.82f,
                    maxLeafWidth * leafScale * 0.80f,
                    droopAngleRad * 1.05f,
                    leafColor);
            }

            // 3. Direct Stem Leaves (present from Seedling stage onward)
            int directLeaves = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(2f, maxLeafCount, Mathf.Pow(g, 0.78f))), 2, maxLeafCount);
            ActiveLeafCount = directLeaves + ActiveBranchCount * 2;

            for (int l = 0; l < directLeaves; l++)
            {
                float t = Mathf.Lerp(0.18f, 0.96f, (l + 0.5f) / directLeaves);
                Vector3 nodePos = SampleSpine(spine, t);
                float angle = l * GoldenAngleRad + 0.5f;
                Vector3 outDir = new Vector3(Mathf.Cos(angle), 0.25f, Mathf.Sin(angle)).normalized;
                float sizeProfile = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI * 0.82f + 0.25f);
                float leafLen = Mathf.Lerp(0.08f, maxLeafLength, g) * sizeProfile;
                float leafWid = Mathf.Lerp(0.038f, maxLeafWidth, g) * sizeProfile;

                AppendLeafBlade(nodePos, outDir, leafLen, leafWid, droopAngleRad, leafColor);
            }

            // 4. Flower Bud & Blooming Petals at Crown
            float budProgress = Mathf.InverseLerp(budThresh * 0.85f, bloomThresh, rawG);
            float openProgress = Mathf.InverseLerp(budThresh, bloomThresh * 1.04f, rawG);
            CurrentBloomFactor = budProgress;

            if (budProgress > 0.01f)
            {
                Vector3 crownPos = spine[spine.Length - 1];
                Vector3 crownUp = (spine[spine.Length - 1] - spine[spine.Length - 2]).normalized;
                AppendFlowerCrown(crownPos, crownUp, budProgress, openProgress, turgor, petalColor, stemColor);
            }

            // 5. Commit geometry to Unity Mesh
            proceduralMesh.Clear();
            proceduralMesh.SetVertices(vertices);
            proceduralMesh.SetUVs(0, uvs);
            proceduralMesh.SetColors(colors);
            proceduralMesh.subMeshCount = 3;
            proceduralMesh.SetTriangles(stemTriangles, 0);
            proceduralMesh.SetTriangles(leafTriangles, 1);
            proceduralMesh.SetTriangles(petalTriangles, 2);
            proceduralMesh.RecalculateNormals();
            proceduralMesh.RecalculateBounds();

            // 6. Update URP material colors per submesh (works seamlessly with URP/Lit)
            ApplySubmeshColors(stemColor, leafColor, petalColor);
        }

        private void AppendTube(
            Vector3[] points,
            float startRadius,
            float endRadius,
            int radialSegments,
            Color vertexColor,
            List<int> targetTriangles)
        {
            int ringVertCount = radialSegments + 1;
            int baseIndex = vertices.Count;

            for (int i = 0; i < points.Length; i++)
            {
                float v = i / (float)(points.Length - 1);
                float radius = Mathf.Lerp(startRadius, endRadius, v);

                Vector3 tangent;
                if (i == 0) tangent = (points[1] - points[0]).normalized;
                else if (i == points.Length - 1) tangent = (points[i] - points[i - 1]).normalized;
                else tangent = (points[i + 1] - points[i - 1]).normalized;

                if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.up;

                Vector3 reference = Mathf.Abs(Vector3.Dot(tangent, Vector3.right)) < 0.9f ? Vector3.right : Vector3.forward;
                Vector3 binormal = Vector3.Cross(tangent, reference).normalized;
                Vector3 normal = Vector3.Cross(binormal, tangent).normalized;

                for (int s = 0; s <= radialSegments; s++)
                {
                    float u = s / (float)radialSegments;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 radial = (Mathf.Cos(theta) * normal + Mathf.Sin(theta) * binormal) * radius;

                    vertices.Add(points[i] + radial);
                    uvs.Add(new Vector2(u, v));
                    colors.Add(vertexColor);
                }
            }

            for (int i = 0; i < points.Length - 1; i++)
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
        }

        private void AppendLeafBlade(
            Vector3 origin,
            Vector3 horizontalDir,
            float length,
            float width,
            float droopAngleRad,
            Color leafColor)
        {
            Vector3 forward = new Vector3(horizontalDir.x, 0f, horizontalDir.z);
            if (forward.sqrMagnitude < 1e-5f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;

            const int lengthSegments = 4;
            int baseIdx = vertices.Count;

            // Build top-face strip: 3 vertices per cross-section (left edge, center midrib, right edge)
            for (int i = 0; i <= lengthSegments; i++)
            {
                float t = i / (float)lengthSegments;
                // Natural botanical lanceolate width curve
                float halfW = width * 0.5f * Mathf.Sin(t * Mathf.PI) * (1f - 0.18f * t);
                // Arch upward slightly near petiole, then droop progressively with low turgor
                float pitch = (0.32f * (1f - t) - droopAngleRad * t) * length;
                Vector3 center = origin + forward * (length * t) + Vector3.up * (pitch * t + 0.02f * length * Mathf.Sin(t * Mathf.PI));
                // Slight V-fold along midrib for realistic light catching
                float cupLift = halfW * 0.24f;

                vertices.Add(center - side * halfW + Vector3.up * cupLift);
                uvs.Add(new Vector2(0f, t));
                colors.Add(leafColor * 0.94f);

                vertices.Add(center);
                uvs.Add(new Vector2(0.5f, t));
                colors.Add(leafColor);

                vertices.Add(center + side * halfW + Vector3.up * cupLift);
                uvs.Add(new Vector2(1f, t));
                colors.Add(leafColor * 0.94f);
            }

            // Double-sided triangles so leaves render cleanly from above and below
            for (int i = 0; i < lengthSegments; i++)
            {
                int r0 = baseIdx + i * 3;
                int r1 = baseIdx + (i + 1) * 3;

                // Left half (top & bottom)
                AddDoubleSidedQuad(r0, r0 + 1, r1, r1 + 1, leafTriangles);
                // Right half (top & bottom)
                AddDoubleSidedQuad(r0 + 1, r0 + 2, r1 + 1, r1 + 2, leafTriangles);
            }
        }

        private void AppendFlowerCrown(
            Vector3 crownCenter,
            Vector3 crownUp,
            float budProgress,
            float openProgress,
            float turgor,
            Color petalColor,
            Color calyxColor)
        {
            // Golden receptacle center (tiny dome)
            float centerRadius = Mathf.Lerp(0.014f, 0.042f, budProgress);
            Vector3[] receptacle =
            {
                crownCenter - crownUp * 0.01f,
                crownCenter + crownUp * (centerRadius * 0.7f),
                crownCenter + crownUp * (centerRadius * 1.15f)
            };
            AppendTube(receptacle, centerRadius * 0.85f, centerRadius * 0.25f, 6, Color.Lerp(calyxColor, new Color(0.95f, 0.78f, 0.18f), openProgress), petalTriangles);

            // Layered petals opening radially as openProgress -> 1
            float petalLen = Mathf.Lerp(0.045f, 0.19f, budProgress);
            float petalWid = Mathf.Lerp(0.025f, 0.095f, budProgress);
            float openTilt = Mathf.Lerp(0.18f, 1.15f, openProgress) * Mathf.Lerp(0.65f, 1.05f, turgor);

            for (int p = 0; p < flowerPetalCount; p++)
            {
                float angle = (p / (float)flowerPetalCount) * Mathf.PI * 2f;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 side = Vector3.Cross(Vector3.up, radial).normalized;

                int baseIdx = vertices.Count;
                const int segs = 3;
                for (int i = 0; i <= segs; i++)
                {
                    float t = i / (float)segs;
                    float halfW = petalWid * 0.5f * Mathf.Sin(t * Mathf.PI * 0.92f + 0.12f);
                    Vector3 outVec = Vector3.Lerp(crownUp, radial, Mathf.Clamp01(openTilt * (0.4f + 0.6f * t))).normalized;
                    Vector3 pos = crownCenter + outVec * (petalLen * t) + Vector3.up * (0.015f * Mathf.Sin(t * Mathf.PI));
                    Color tipTint = Color.Lerp(petalColor * 0.82f, Color.Lerp(petalColor, Color.white, 0.18f), t);

                    vertices.Add(pos - side * halfW);
                    uvs.Add(new Vector2(0f, t));
                    colors.Add(tipTint);

                    vertices.Add(pos + Vector3.up * (halfW * 0.15f));
                    uvs.Add(new Vector2(0.5f, t));
                    colors.Add(tipTint);

                    vertices.Add(pos + side * halfW);
                    uvs.Add(new Vector2(1f, t));
                    colors.Add(tipTint);
                }

                for (int i = 0; i < segs; i++)
                {
                    int r0 = baseIdx + i * 3;
                    int r1 = baseIdx + (i + 1) * 3;
                    AddDoubleSidedQuad(r0, r0 + 1, r1, r1 + 1, petalTriangles);
                    AddDoubleSidedQuad(r0 + 1, r0 + 2, r1 + 1, r1 + 2, petalTriangles);
                }
            }
        }

        private static void AddDoubleSidedQuad(int bl, int br, int tl, int tr, List<int> tris)
        {
            // Front face
            tris.Add(bl);
            tris.Add(tl);
            tris.Add(br);
            tris.Add(br);
            tris.Add(tl);
            tris.Add(tr);

            // Back face
            tris.Add(bl);
            tris.Add(br);
            tris.Add(tl);
            tris.Add(br);
            tris.Add(tr);
            tris.Add(tl);
        }

        private static Vector3 SampleSpine(Vector3[] spine, float t)
        {
            float scaled = Mathf.Clamp01(t) * (spine.Length - 1);
            int idx = Mathf.Min(Mathf.FloorToInt(scaled), spine.Length - 2);
            float frac = scaled - idx;
            return Vector3.Lerp(spine[idx], spine[idx + 1], frac);
        }

        private void ApplySubmeshColors(Color stemColor, Color leafColor, Color petalColor)
        {
            if (meshRenderer == null)
            {
                return;
            }

            int matCount = meshRenderer.sharedMaterials != null ? meshRenderer.sharedMaterials.Length : 0;
            if (matCount == 0)
            {
                return;
            }

            stemMpb ??= new MaterialPropertyBlock();
            leafMpb ??= new MaterialPropertyBlock();
            petalMpb ??= new MaterialPropertyBlock();

            stemMpb.SetColor(BaseColorId, stemColor);
            stemMpb.SetColor(ColorId, stemColor);
            meshRenderer.SetPropertyBlock(stemMpb, 0);

            if (matCount > 1)
            {
                leafMpb.SetColor(BaseColorId, leafColor);
                leafMpb.SetColor(ColorId, leafColor);
                meshRenderer.SetPropertyBlock(leafMpb, 1);
            }

            if (matCount > 2)
            {
                petalMpb.SetColor(BaseColorId, petalColor);
                petalMpb.SetColor(ColorId, petalColor);
                meshRenderer.SetPropertyBlock(petalMpb, 2);
            }
        }

        private void InitializeComponents()
        {
            if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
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
    }
}
