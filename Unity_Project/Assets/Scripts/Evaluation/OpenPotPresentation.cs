using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using VirtualPlantCaretaker.Geometry;
using Object = UnityEngine.Object;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Geometry-derived physical stem-base measurement separating the placement anchor
    /// (transform origin), the physical main-stem base-ring centroid (submesh 0 / anchor),
    /// and the whole-renderer minimum Y (which includes drooping leaves, branches, and petals).
    /// </summary>
    [Serializable]
    public struct StemBaseMeasurement
    {
        public bool valid;
        public string method;
        public float plantOriginWorldY;
        public float stemBaseWorldY;
        public float stemBaseRingMinY;
        public float stemBaseRingMaxY;
        public float wholeRendererMinY;
        public int baseRingVertexCount;
        public float baseRingRadiusM;
        public string diagnosticNote;
    }

    /// <summary>
    /// Machine-readable placement and contact record for every displayed plant-pot pair.
    /// </summary>
    [Serializable]
    public struct PotPlacementRecord
    {
        public string runId;
        public string mode;
        public string plantId;
        public string plantState;
        public string potId;
        public string sourceType;
        public float supportY;
        public float potBottomY;
        public float soilSurfaceY;
        public float rimTopY;
        public float plantOriginY;
        public float stemBaseY;
        public string stemMeasurementMethod;
        public float stemBaseRingMinY;
        public float wholeRendererMinY;
        public int baseRingVertexCount;
        public float baseRingRadiusM;
        public string stemDiagnosticNote;
        public float baseToSupportGapM;
        public float soilBelowRimM;
        public float stemToSoilDeviationM;
        public float minRimClearanceM;
        public bool cameraVisible;
        public bool checksPassed;
        public string failedChecks;
        public int plantVertices;
        public int plantTriangles;
        public int potVertices;
        public int potTriangles;
        public int soilVertices;
        public int soilTriangles;
    }

    /// <summary>
    /// Lightweight runtime/editor binder attached to scene-built open terracotta pots so that
    /// reloading a saved scene from disk automatically regenerates the procedural hollow planter
    /// and recessed soil meshes without relying on unsaved temporary mesh asset references.
    /// Replaceable once Member 4 delivers final terracotta pot prefabs.
    /// </summary>
    [ExecuteAlways]
    public class OpenPotRuntimeMeshBinder : MonoBehaviour
    {
        public enum PartKind
        {
            HollowTerracottaPot = 0,
            RecessedSoilDisk = 1
        }

        [SerializeField] private PartKind partKind = PartKind.HollowTerracottaPot;
        [SerializeField] private float potHeight = OpenPotPresentation.DefaultPotHeight;
        [SerializeField] private float soilRecess = OpenPotPresentation.DefaultSoilRecess;

        private Mesh ownedRuntimeMesh;
        private PartKind builtPartKind = (PartKind)(-1);

        public void Configure(PartKind kind, float height = OpenPotPresentation.DefaultPotHeight, float recess = OpenPotPresentation.DefaultSoilRecess)
        {
            if (partKind != kind || !Mathf.Approximately(potHeight, height) || !Mathf.Approximately(soilRecess, recess))
            {
                ReleaseOwnedMesh();
            }
            partKind = kind;
            potHeight = height;
            soilRecess = recess;
            EnsureMeshBound();
        }

        private void OnEnable()
        {
            EnsureMeshBound();
        }

        private void OnDestroy()
        {
            ReleaseOwnedMesh();
        }

        public void EnsureMeshBound()
        {
            MeshFilter mf = GetComponent<MeshFilter>();
            if (mf == null) return;

            if (ownedRuntimeMesh != null && builtPartKind != partKind)
            {
                ReleaseOwnedMesh();
            }

            if (ownedRuntimeMesh == null)
            {
                ownedRuntimeMesh = partKind == PartKind.HollowTerracottaPot
                    ? OpenPotPresentation.CreateHollowTerracottaPotMesh(potHeight)
                    : OpenPotPresentation.CreateRecessedSoilDiskMesh(OpenPotPresentation.DefaultSoilRadius);
                ownedRuntimeMesh.hideFlags = HideFlags.DontSave;
                builtPartKind = partKind;
            }

            mf.sharedMesh = ownedRuntimeMesh;

            if (partKind == PartKind.HollowTerracottaPot)
            {
                MeshCollider mc = GetComponent<MeshCollider>();
                if (mc != null && mc.sharedMesh != ownedRuntimeMesh)
                {
                    mc.sharedMesh = ownedRuntimeMesh;
                }
            }
        }

        private void ReleaseOwnedMesh()
        {
            if (ownedRuntimeMesh != null)
            {
                MeshFilter mf = GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh == ownedRuntimeMesh)
                {
                    mf.sharedMesh = null;
                }
                MeshCollider mc = GetComponent<MeshCollider>();
                if (mc != null && mc.sharedMesh == ownedRuntimeMesh)
                {
                    mc.sharedMesh = null;
                }

                if (Application.isPlaying) Destroy(ownedRuntimeMesh);
                else DestroyImmediate(ownedRuntimeMesh);
                ownedRuntimeMesh = null;
            }
        }
    }

    /// <summary>
    /// Shared Member 5 open terracotta planter geometry and placement helper used consistently
    /// across ordinary MainGarden Play Mode, GardenSceneBuilder, SplitViewportController, and
    /// RuntimeProfiler 1/3/9 scaling.
    ///
    /// Design &amp; M4 Handoff:
    /// - Reuses an explicit M4 pot prefab when supplied (zero code changes in benchmarks/teammates).
    /// - Otherwise provides clearly marked fallback "M5_OpenTerracottaPlanter_Fallback" using
    ///   existing shared terracotta/soil materials (zero new shared material/texture/shader assets).
    /// - Hollow tapered pot body with flared 4.5 cm annular lip, descending inner wall below soil,
    ///   completely open top (no opaque cap), and a separate recessed soil disk 3.0 cm below the lip.
    /// - Aligns soil center directly to the plant root so stem base meets/embeds slightly (~2.6 mm)
    ///   into visible dark soil without floating or burying leaves.
    /// Owned by Member 5 (Evaluation, UI &amp; Scene Assembly).
    /// </summary>
    public static class OpenPotPresentation
    {
        public const string FallbackSourceName = "M5_OpenTerracottaPlanter_Fallback";
        public const int RadialSegments = 32;

        // Proportions matched to existing MainGarden pedestal top (0.160m) -> plant root (0.730m)
        public const float DefaultPotHeight = 0.600f;          // PotBottom (0.160) -> RimTop (0.760)
        public const float DefaultSoilRecess = 0.030f;         // 3.0 cm recess: SoilSurface = 0.730, RimTop = 0.760
        public const float DefaultSoilElevation = DefaultPotHeight - DefaultSoilRecess; // 0.570m above pot base
        public const float DefaultBaseRadius = 0.330f;
        public const float DefaultNeckRadius = 0.420f;
        public const float DefaultOuterRimRadius = 0.460f;
        public const float DefaultInnerRimRadius = 0.415f;     // 4.5 cm visible annular lip thickness
        public const float DefaultInnerCavityBottomY = 0.460f; // Inner wall extends 11 cm below soil surface
        public const float DefaultInnerCavityBottomRadius = 0.375f;
        public const float DefaultSoilRadius = 0.408f;         // Tucked 7 mm inside inner wall (zero z-fighting/gap)
        public const float DefaultSoilDiskThickness = 0.024f;

        /// <summary>
        /// Generates a single watertight hollow terracotta planter mesh with an open center,
        /// tapered exterior wall, flared collar lip, flat/beveled annular rim, and descending
        /// inner terracotta wall below the soil line. Local origin y=0 sits flush on support surface.
        /// </summary>
        public static Mesh CreateHollowTerracottaPotMesh(float totalHeight = DefaultPotHeight, int segments = RadialSegments)
        {
            float scaleY = totalHeight / DefaultPotHeight;
            // Profile points (radius, y) traced from bottom-center -> outer base -> outer neck ->
            // outer collar -> outer lip -> inner lip -> inner wall down -> inner floor center.
            // Duplicate corner vertices split normals cleanly at sharp geometric creases.
            Vector2[] ringProfiles =
            {
                // Bottom base cap (facing -Y)
                new Vector2(0.001f, 0.000f * scaleY),
                new Vector2(DefaultBaseRadius, 0.000f * scaleY),

                // Outer tapered body (smoothly curved side)
                new Vector2(DefaultBaseRadius, 0.000f * scaleY),
                new Vector2(0.352f, 0.140f * scaleY),
                new Vector2(0.386f, 0.330f * scaleY),
                new Vector2(DefaultNeckRadius, 0.505f * scaleY),

                // Under-lip collar step (facing -Y/+R)
                new Vector2(DefaultNeckRadius, 0.505f * scaleY),
                new Vector2(DefaultOuterRimRadius, 0.515f * scaleY),

                // Outer vertical lip band
                new Vector2(DefaultOuterRimRadius, 0.515f * scaleY),
                new Vector2(DefaultOuterRimRadius, 0.592f * scaleY),
                new Vector2(DefaultOuterRimRadius - 0.006f, 0.600f * scaleY),

                // Annular rim top (facing +Y, visible 4.5 cm lip thickness, NO center cap!)
                new Vector2(DefaultOuterRimRadius - 0.006f, 0.600f * scaleY),
                new Vector2(DefaultInnerRimRadius + 0.005f, 0.600f * scaleY),

                // Inner lip bevel + descending inner wall below soil level
                new Vector2(DefaultInnerRimRadius + 0.005f, 0.600f * scaleY),
                new Vector2(DefaultInnerRimRadius, 0.592f * scaleY),
                new Vector2(DefaultInnerCavityBottomRadius, DefaultInnerCavityBottomY * scaleY),

                // Inner floor below soil (so cavity is completely watertight even if viewed through soil edge)
                new Vector2(DefaultInnerCavityBottomRadius, DefaultInnerCavityBottomY * scaleY),
                new Vector2(0.001f, DefaultInnerCavityBottomY * scaleY)
            };

            // Connect consecutive pairs belonging to smooth strips (skipping seam-split duplicates)
            int[] stripStarts = { 0, 2, 6, 8, 11, 13, 16 };
            int[] stripLengths = { 2, 4, 2, 3, 2, 3, 2 };

            List<Vector3> verts = new List<Vector3>(segments * 24);
            List<Vector2> uvs = new List<Vector2>(segments * 24);
            List<int> tris = new List<int>(segments * 96);

            for (int st = 0; st < stripStarts.Length; st++)
            {
                int pStart = stripStarts[st];
                int pLen = stripLengths[st];
                int baseVert = verts.Count;

                for (int r = 0; r < pLen; r++)
                {
                    Vector2 prof = ringProfiles[pStart + r];
                    float vCoord = Mathf.Clamp01(prof.y / Mathf.Max(0.001f, totalHeight));
                    for (int s = 0; s <= segments; s++)
                    {
                        float u = (float)s / segments;
                        float ang = u * Mathf.PI * 2f;
                        float cos = Mathf.Cos(ang);
                        float sin = Mathf.Sin(ang);
                        verts.Add(new Vector3(prof.x * cos, prof.y, prof.x * sin));
                        uvs.Add(new Vector2(u, vCoord));
                    }
                }

                int ringStride = segments + 1;
                for (int r = 0; r < pLen - 1; r++)
                {
                    int rowA = baseVert + r * ringStride;
                    int rowB = baseVert + (r + 1) * ringStride;
                    for (int s = 0; s < segments; s++)
                    {
                        int a0 = rowA + s;
                        int a1 = rowA + s + 1;
                        int b0 = rowB + s;
                        int b1 = rowB + s + 1;

                        // Clockwise winding in Unity left-handed space -> outward normals on exterior,
                        // +Y on rim top, inward-facing normals on descending inner cavity wall!
                        tris.Add(a0);
                        tris.Add(b0);
                        tris.Add(a1);

                        tris.Add(a1);
                        tris.Add(b0);
                        tris.Add(b1);
                    }
                }
            }

            Mesh mesh = new Mesh { name = "M5_HollowTerracottaPot_Mesh" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Generates a recessed soil surface disk whose top sits at local y = 0.000m
        /// (with a subtle natural 4 mm mound at the stem center and slight skirt down to -2.4 cm).
        /// Compatible with MaterialPropertyBlock wetness tinting.
        /// </summary>
        public static Mesh CreateRecessedSoilDiskMesh(float radius = DefaultSoilRadius, int segments = RadialSegments)
        {
            List<Vector3> verts = new List<Vector3>(segments * 3 + 4);
            List<Vector2> uvs = new List<Vector2>(segments * 3 + 4);
            List<int> tris = new List<int>(segments * 12);

            // Top surface: center + mid ring + outer ring (flat at center y=0 so stem origin matches exact soil height)
            int centerIdx = 0;
            verts.Add(new Vector3(0f, 0.000f, 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));

            int innerStart = verts.Count;
            float rMid = radius * 0.55f;
            for (int s = 0; s <= segments; s++)
            {
                float ang = (float)s / segments * Mathf.PI * 2f;
                float c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                verts.Add(new Vector3(rMid * c, -0.002f, rMid * sn));
                uvs.Add(new Vector2(0.5f + 0.275f * c, 0.5f + 0.275f * sn));
            }

            int outerStart = verts.Count;
            for (int s = 0; s <= segments; s++)
            {
                float ang = (float)s / segments * Mathf.PI * 2f;
                float c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                verts.Add(new Vector3(radius * c, -0.005f, radius * sn));
                uvs.Add(new Vector2(0.5f + 0.5f * c, 0.5f + 0.5f * sn));
            }

            // Top triangles (wound for +Y upward normals)
            for (int s = 0; s < segments; s++)
            {
                tris.Add(centerIdx);
                tris.Add(innerStart + s + 1);
                tris.Add(innerStart + s);

                int i0 = innerStart + s;
                int i1 = innerStart + s + 1;
                int o0 = outerStart + s;
                int o1 = outerStart + s + 1;
                tris.Add(i0);
                tris.Add(i1);
                tris.Add(o0);
                tris.Add(i1);
                tris.Add(o1);
                tris.Add(o0);
            }

            // Side skirt down to -DefaultSoilDiskThickness so soil looks thick & solid inside cavity
            int skirtTop = verts.Count;
            for (int s = 0; s <= segments; s++)
            {
                float ang = (float)s / segments * Mathf.PI * 2f;
                verts.Add(new Vector3(radius * Mathf.Cos(ang), -0.005f, radius * Mathf.Sin(ang)));
                uvs.Add(new Vector2((float)s / segments, 1f));
            }
            int skirtBot = verts.Count;
            for (int s = 0; s <= segments; s++)
            {
                float ang = (float)s / segments * Mathf.PI * 2f;
                verts.Add(new Vector3(radius * Mathf.Cos(ang), -DefaultSoilDiskThickness, radius * Mathf.Sin(ang)));
                uvs.Add(new Vector2((float)s / segments, 0f));
            }
            for (int s = 0; s < segments; s++)
            {
                int t0 = skirtTop + s, t1 = skirtTop + s + 1;
                int b0 = skirtBot + s, b1 = skirtBot + s + 1;
                tris.Add(t0); tris.Add(t1); tris.Add(b0);
                tris.Add(t1); tris.Add(b1); tris.Add(b0);
            }

            Mesh mesh = new Mesh { name = "M5_RecessedSoilDisk_Mesh" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Spawns a complete open terracotta pot + recessed soil assembly seated flush on supportY
        /// at worldXZ, returning the root GameObject, soil Renderer (for MPB wetness binding),
        /// and exact world SoilSurfaceY for planting the plant root.
        /// If a real Member 4 pot prefab is provided, instantiates it cleanly instead of the fallback.
        /// </summary>
        public static GameObject CreateOpenPotAssembly(
            string potRootName,
            Transform parent,
            Vector3 worldSupportCenter,
            Material potMaterial,
            Material soilMaterial,
            bool addColliders,
            out Renderer soilRenderer,
            out float soilSurfaceY,
            out float rimTopY,
            out string sourceType,
            GameObject optionalM4PotPrefab = null)
        {
            if (optionalM4PotPrefab != null)
            {
                GameObject m4Inst = Object.Instantiate(optionalM4PotPrefab, worldSupportCenter, Quaternion.identity, parent);
                m4Inst.name = potRootName;
                sourceType = $"M4_Prefab:{optionalM4PotPrefab.name}";
                soilRenderer = FindSoilRendererInHierarchy(m4Inst);
                soilSurfaceY = soilRenderer != null ? soilRenderer.bounds.max.y : worldSupportCenter.y + DefaultSoilElevation;
                Bounds combined = CalculateHierarchyBounds(m4Inst);
                rimTopY = combined.max.y;
                return m4Inst;
            }

            sourceType = FallbackSourceName;
            GameObject root = new GameObject(potRootName);
            if (parent != null) root.transform.SetParent(parent, false);
            root.transform.position = worldSupportCenter;
            root.transform.rotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            // 1. Hollow Terracotta Pot Body + Annular Rim + Inner Wall
            GameObject potBody = new GameObject("PotBody");
            potBody.transform.SetParent(root.transform, false);
            potBody.transform.localPosition = Vector3.zero;
            potBody.AddComponent<MeshFilter>();
            MeshRenderer potMr = potBody.AddComponent<MeshRenderer>();
            if (potMaterial != null) potMr.sharedMaterial = potMaterial;
            potMr.shadowCastingMode = ShadowCastingMode.On;
            potMr.receiveShadows = true;

            if (addColliders)
            {
                // Non-convex MeshCollider matches the REAL hollow opening so rays to soil/plant are NEVER blocked!
                MeshCollider mc = potBody.AddComponent<MeshCollider>();
                mc.convex = false;
            }

            OpenPotRuntimeMeshBinder potBinder = potBody.AddComponent<OpenPotRuntimeMeshBinder>();
            potBinder.Configure(OpenPotRuntimeMeshBinder.PartKind.HollowTerracottaPot, DefaultPotHeight, DefaultSoilRecess);

            // 2. Recessed Soil Surface (3.0 cm below lip top, zero z-fighting, compatible with M4/M3 MPB)
            GameObject soilObj = new GameObject("PlantSoil");
            soilObj.transform.SetParent(root.transform, false);
            soilObj.transform.localPosition = new Vector3(0f, DefaultSoilElevation, 0f);
            soilObj.AddComponent<MeshFilter>();
            MeshRenderer soilMr = soilObj.AddComponent<MeshRenderer>();
            if (soilMaterial != null) soilMr.sharedMaterial = soilMaterial;
            soilMr.shadowCastingMode = ShadowCastingMode.Off;
            soilMr.receiveShadows = true;

            if (addColliders)
            {
                BoxCollider soilCol = soilObj.AddComponent<BoxCollider>();
                soilCol.center = new Vector3(0f, -DefaultSoilDiskThickness * 0.5f, 0f);
                soilCol.size = new Vector3(DefaultSoilRadius * 1.92f, DefaultSoilDiskThickness, DefaultSoilRadius * 1.92f);
            }

            OpenPotRuntimeMeshBinder soilBinder = soilObj.AddComponent<OpenPotRuntimeMeshBinder>();
            soilBinder.Configure(OpenPotRuntimeMeshBinder.PartKind.RecessedSoilDisk, DefaultPotHeight, DefaultSoilRecess);

            soilRenderer = soilMr;
            soilSurfaceY = worldSupportCenter.y + DefaultSoilElevation;
            rimTopY = worldSupportCenter.y + DefaultPotHeight;
            return root;
        }

        /// <summary>
        /// Safely upgrades the untouched legacy MainGarden.unity cylinder pot at Play-Mode startup
        /// (without modifying persistent scene assets!) so the saved scene renders a genuine open
        /// terracotta pot with recessed visible soil, fixes oversized CapsuleColliders, and preserves
        /// GardenInteractionController's existing serialized PlantSoil renderer binding.
        /// Idempotent: calling multiple times never creates duplicate components or pots.
        /// </summary>
        public static bool UpgradeLegacyMainGardenPotAtRuntime()
        {
            if (!Application.isPlaying) return false;

            GameObject potBody = GameObject.Find("PotBody");
            GameObject potRim = GameObject.Find("PotRim");
            GameObject plantSoil = GameObject.Find("PlantSoil");
            GameObject pedestal = GameObject.Find("GardenPedestal");
            GameObject ground = GameObject.Find("GardenGround");
            GameObject plantObj = GameObject.Find("VirtualPlant");

            if (potBody == null || plantSoil == null) return false;

            // Already upgraded (either by GardenSceneBuilder or earlier bootstrap call)
            if (potBody.GetComponent<OpenPotRuntimeMeshBinder>() != null)
            {
                return true;
            }

            // Derive exact support top from actual GardenPedestal bounds (0.160m in tracked MainGarden)
            float supportY = 0.160f;
            if (pedestal != null)
            {
                Renderer pedMr = pedestal.GetComponent<Renderer>();
                if (pedMr != null) supportY = pedMr.bounds.max.y;

                // Disable legacy protruding CapsuleCollider (maxY=0.905m) that intercepted pot/plant rays
                CapsuleCollider pedCap = pedestal.GetComponent<CapsuleCollider>();
                if (pedCap != null) pedCap.enabled = false;
            }

            if (ground != null)
            {
                // Disable legacy protruding CapsuleCollider (maxY=+6.90m!) and replace with flat runtime BoxCollider
                CapsuleCollider gndCap = ground.GetComponent<CapsuleCollider>();
                if (gndCap != null && gndCap.enabled)
                {
                    gndCap.enabled = false;
                    if (ground.GetComponent<BoxCollider>() == null)
                    {
                        BoxCollider box = ground.AddComponent<BoxCollider>();
                        box.center = Vector3.zero;
                        box.size = new Vector3(1.0f, 2.0f, 1.0f);
                    }
                }
            }

            float centerX = plantObj != null ? plantObj.transform.position.x : potBody.transform.position.x;
            float centerZ = plantObj != null ? plantObj.transform.position.z : potBody.transform.position.z;

            // 1. Replace legacy solid PotBody cylinder with hollow open terracotta planter seated flush on supportY
            potBody.transform.position = new Vector3(centerX, supportY, centerZ);
            potBody.transform.rotation = Quaternion.identity;
            potBody.transform.localScale = Vector3.one;

            CapsuleCollider oldPotCap = potBody.GetComponent<CapsuleCollider>();
            if (oldPotCap != null) oldPotCap.enabled = false;
            MeshCollider potMc = potBody.GetComponent<MeshCollider>();
            if (potMc == null) potMc = potBody.AddComponent<MeshCollider>();
            potMc.convex = false;

            OpenPotRuntimeMeshBinder potBinder = potBody.AddComponent<OpenPotRuntimeMeshBinder>();
            potBinder.Configure(OpenPotRuntimeMeshBinder.PartKind.HollowTerracottaPot, DefaultPotHeight, DefaultSoilRecess);

            // 2. Hide legacy solid capped PotRim (which buried soil inside an opaque terracotta lid)
            if (potRim != null)
            {
                Renderer rimMr = potRim.GetComponent<Renderer>();
                if (rimMr != null) rimMr.enabled = false;
                Collider rimCol = potRim.GetComponent<Collider>();
                if (rimCol != null) rimCol.enabled = false;
            }

            // 3. Upgrade existing PlantSoil GameObject in-place so GardenInteractionController's
            //    serialized soilRenderer reference continues updating soil wetness MPB with ZERO duplicate writers!
            float targetSoilY = supportY + DefaultSoilElevation; // 0.160 + 0.570 = 0.730m == VirtualPlant.y!
            plantSoil.transform.position = new Vector3(centerX, targetSoilY, centerZ);
            plantSoil.transform.rotation = Quaternion.identity;
            plantSoil.transform.localScale = Vector3.one;

            MeshRenderer soilMr = plantSoil.GetComponent<MeshRenderer>();
            if (soilMr != null)
            {
                soilMr.shadowCastingMode = ShadowCastingMode.Off;
                soilMr.receiveShadows = true;
            }
            CapsuleCollider oldSoilCap = plantSoil.GetComponent<CapsuleCollider>();
            if (oldSoilCap != null) oldSoilCap.enabled = false;
            if (plantSoil.GetComponent<BoxCollider>() == null)
            {
                BoxCollider soilCol = plantSoil.AddComponent<BoxCollider>();
                soilCol.center = new Vector3(0f, -DefaultSoilDiskThickness * 0.5f, 0f);
                soilCol.size = new Vector3(DefaultSoilRadius * 1.92f, DefaultSoilDiskThickness, DefaultSoilRadius * 1.92f);
            }

            OpenPotRuntimeMeshBinder soilBinder = plantSoil.AddComponent<OpenPotRuntimeMeshBinder>();
            soilBinder.Configure(OpenPotRuntimeMeshBinder.PartKind.RecessedSoilDisk, DefaultPotHeight, DefaultSoilRecess);

            // 4. Verify VirtualPlant root sits cleanly on soil surface (0.730m -> 0.730m; preserves existing root!)
            if (plantObj != null && Mathf.Abs(plantObj.transform.position.y - targetSoilY) > 0.005f)
            {
                plantObj.transform.position = new Vector3(centerX, targetSoilY, centerZ);
            }

            return true;
        }

        /// <summary>
        /// Derives the physical main-stem root/base-ring centroid in world space without relying
        /// on whole-renderer bounds (which include drooping leaves/petals) and without blindly
        /// substituting Transform.position. Shared by runtime evaluation and GardenSceneBuilder.
        /// </summary>
        public static StemBaseMeasurement MeasureStemBase(GameObject plantObj)
        {
            StemBaseMeasurement res = new StemBaseMeasurement
            {
                valid = false,
                method = "Unavailable",
                plantOriginWorldY = plantObj != null ? plantObj.transform.position.y : float.NaN,
                stemBaseWorldY = float.NaN,
                stemBaseRingMinY = float.NaN,
                stemBaseRingMaxY = float.NaN,
                wholeRendererMinY = float.NaN,
                baseRingVertexCount = 0,
                baseRingRadiusM = 0f,
                diagnosticNote = "none"
            };

            if (plantObj == null)
            {
                res.diagnosticNote = "plantObj_null";
                return res;
            }

            Renderer plantMr = plantObj.GetComponent<Renderer>() ?? plantObj.GetComponentInChildren<Renderer>();
            if (plantMr != null)
            {
                res.wholeRendererMinY = plantMr.bounds.min.y;
            }

            // 1. Prefer an explicit planting/stem-root anchor child if the plant hierarchy provides one.
            Transform explicitAnchor = FindExplicitPlantingAnchor(plantObj.transform);
            if (explicitAnchor != null)
            {
                float ay = explicitAnchor.position.y;
                if (!float.IsNaN(ay) && !float.IsInfinity(ay))
                {
                    res.valid = true;
                    res.method = "ExplicitPlantingAnchor";
                    res.stemBaseWorldY = ay;
                    res.stemBaseRingMinY = ay;
                    res.stemBaseRingMaxY = ay;
                    res.diagnosticNote = $"anchor={explicitAnchor.name}";
                    return res;
                }
            }

            // 2. Inspect actual stem mesh geometry (accounting for local-to-world matrix and local vertex offsets).
            MeshFilter mf = plantObj.GetComponent<MeshFilter>() ?? plantObj.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                res.diagnosticNote = "missing_mesh_filter_or_mesh";
                return res;
            }

            Mesh mesh = mf.sharedMesh;
            if (!mesh.isReadable || mesh.vertexCount == 0)
            {
                res.diagnosticNote = "mesh_unreadable_or_empty";
                return res;
            }

            Vector3[] verts = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            bool hasUvs = uvs != null && uvs.Length == verts.Length;
            Matrix4x4 l2w = mf.transform.localToWorldMatrix;

            // Submesh 0 in ProceduralPlantMesh contains exclusively stem & branch tubes (excluding submesh 1 leaves & submesh 2 petals).
            HashSet<int> candidateIndices = new HashSet<int>();
            bool usedSubmesh0Only = false;
            if (mesh.subMeshCount >= 2)
            {
                int[] sub0Tris = mesh.GetTriangles(0);
                if (sub0Tris != null && sub0Tris.Length >= 3)
                {
                    for (int i = 0; i < sub0Tris.Length; i++)
                    {
                        candidateIndices.Add(sub0Tris[i]);
                    }
                    usedSubmesh0Only = true;
                }
            }

            if (candidateIndices.Count == 0)
            {
                for (int i = 0; i < verts.Length; i++)
                {
                    candidateIndices.Add(i);
                }
            }

            List<Vector3> worldStemVerts = new List<Vector3>(candidateIndices.Count);
            List<Vector3> worldUvStartVerts = new List<Vector3>(32);
            float minStemY = float.PositiveInfinity;
            float minUvStartY = float.PositiveInfinity;

            foreach (int idx in candidateIndices)
            {
                if (idx < 0 || idx >= verts.Length) continue;
                Vector3 wp = l2w.MultiplyPoint3x4(verts[idx]);
                if (float.IsNaN(wp.x) || float.IsNaN(wp.y) || float.IsNaN(wp.z)) continue;
                worldStemVerts.Add(wp);
                if (wp.y < minStemY) minStemY = wp.y;

                if (hasUvs && uvs[idx].y <= 0.005f)
                {
                    worldUvStartVerts.Add(wp);
                    if (wp.y < minUvStartY) minUvStartY = wp.y;
                }
            }

            if (worldStemVerts.Count == 0)
            {
                res.diagnosticNote = "no_valid_stem_vertices";
                return res;
            }

            // 3. Extract distinct main-stem base-ring vertices (prefer lowest UV.y==0 tube start ring, else lowest geometric band).
            List<Vector3> ringVerts = new List<Vector3>(16);
            bool usedUvRing = false;

            if (worldUvStartVerts.Count >= 3 && !float.IsInfinity(minUvStartY))
            {
                // Lateral branches start well above the base ring (attachT >= 0.28), so vertices within 6 cm of minUvStartY
                // isolate the main stem base ring cleanly even under severe Wilting lean.
                const float uvRingBandM = 0.060f;
                for (int i = 0; i < worldUvStartVerts.Count; i++)
                {
                    Vector3 p = worldUvStartVerts[i];
                    if (p.y <= minUvStartY + uvRingBandM)
                    {
                        AddDistinctPoint(ringVerts, p, 1e-4f);
                    }
                }
                usedUvRing = ringVerts.Count >= 3;
            }

            if (!usedUvRing)
            {
                ringVerts.Clear();
                const float geomBandM = 0.025f;
                for (int i = 0; i < worldStemVerts.Count; i++)
                {
                    Vector3 p = worldStemVerts[i];
                    if (p.y <= minStemY + geomBandM)
                    {
                        AddDistinctPoint(ringVerts, p, 1e-4f);
                    }
                }
            }

            if (ringVerts.Count < 3)
            {
                res.diagnosticNote = $"insufficient_base_ring_vertices({ringVerts.Count})";
                return res;
            }

            Vector3 sum = Vector3.zero;
            float rMinY = float.PositiveInfinity;
            float rMaxY = float.NegativeInfinity;
            for (int i = 0; i < ringVerts.Count; i++)
            {
                Vector3 p = ringVerts[i];
                sum += p;
                if (p.y < rMinY) rMinY = p.y;
                if (p.y > rMaxY) rMaxY = p.y;
            }

            Vector3 centroid = sum / ringVerts.Count;
            float radiusSum = 0f;
            for (int i = 0; i < ringVerts.Count; i++)
            {
                Vector2 d = new Vector2(ringVerts[i].x - centroid.x, ringVerts[i].z - centroid.z);
                radiusSum += d.magnitude;
            }

            res.valid = !float.IsNaN(centroid.y) && !float.IsInfinity(centroid.y);
            res.method = usedSubmesh0Only
                ? (usedUvRing ? "Submesh0StemBaseRingCentroid" : "Submesh0LowestCrossSectionCentroid")
                : (usedUvRing ? "SingleSubmeshUvBaseRingCentroid" : "SingleSubmeshLowestCrossSectionCentroid");
            res.stemBaseWorldY = centroid.y;
            res.stemBaseRingMinY = rMinY;
            res.stemBaseRingMaxY = rMaxY;
            res.baseRingVertexCount = ringVerts.Count;
            res.baseRingRadiusM = radiusSum / ringVerts.Count;
            res.diagnosticNote = !float.IsNaN(res.wholeRendererMinY) && (centroid.y - res.wholeRendererMinY) > 0.015f
                ? $"foliage_below_stem_base_by={(centroid.y - res.wholeRendererMinY):F4}m"
                : "ok";
            return res;
        }

        private static Transform FindExplicitPlantingAnchor(Transform root)
        {
            if (root == null) return null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                if (string.Equals(t.name, "PlantingAnchor", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t.name, "StemRootAnchor", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(t.name, "StemBaseAnchor", StringComparison.OrdinalIgnoreCase))
                {
                    return t;
                }
            }
            return null;
        }

        private static void AddDistinctPoint(List<Vector3> points, Vector3 candidate, float eps)
        {
            float epsSq = eps * eps;
            for (int i = 0; i < points.Count; i++)
            {
                if ((points[i] - candidate).sqrMagnitude <= epsSq) return;
            }
            points.Add(candidate);
        }

        /// <summary>
        /// Evaluates numerical placement tolerances, geometry budgets, and camera visibility for a plant-pot pair.
        /// Uses geometry-derived stem-base ring centroid (never whole-renderer bounds.min.y) while preserving
        /// whole-renderer minimum Y as an explicit separate diagnostic.
        /// </summary>
        public static PotPlacementRecord EvaluatePlacement(
            string runId,
            string mode,
            GameObject plantObj,
            GameObject potBodyObj,
            GameObject soilObj,
            float supportY,
            float minRimClearanceM,
            Camera cam,
            string sourceType = FallbackSourceName,
            string plantStateOverride = null)
        {
            Renderer potMr = potBodyObj != null ? potBodyObj.GetComponent<Renderer>() : null;
            Renderer soilMr = soilObj != null ? soilObj.GetComponent<Renderer>() : null;
            Renderer plantMr = plantObj != null ? (plantObj.GetComponent<Renderer>() ?? plantObj.GetComponentInChildren<Renderer>()) : null;
            MeshFilter potMf = potBodyObj != null ? potBodyObj.GetComponent<MeshFilter>() : null;
            MeshFilter soilMf = soilObj != null ? soilObj.GetComponent<MeshFilter>() : null;
            MeshFilter plantMf = plantObj != null ? (plantObj.GetComponent<MeshFilter>() ?? plantObj.GetComponentInChildren<MeshFilter>()) : null;

            float potBottomY = potMr != null ? potMr.bounds.min.y : float.NaN;
            float rimTopY = potMr != null ? potMr.bounds.max.y : float.NaN;
            float soilSurfaceY = soilMr != null ? soilMr.bounds.max.y : float.NaN;

            StemBaseMeasurement stemMeas = MeasureStemBase(plantObj);
            float stemBaseY = stemMeas.valid ? stemMeas.stemBaseWorldY : float.NaN;

            string resolvedState = plantStateOverride;
            if (string.IsNullOrEmpty(resolvedState) && plantObj != null)
            {
                var sim = plantObj.GetComponent<VirtualPlantCaretaker.Simulation.PlantSimulation>();
                resolvedState = sim != null ? sim.CurrentState.ToString() : "Unknown";
            }

            float baseGap = !float.IsNaN(potBottomY) ? Mathf.Abs(potBottomY - supportY) : float.NaN;
            float soilBelowRim = (!float.IsNaN(rimTopY) && !float.IsNaN(soilSurfaceY)) ? (rimTopY - soilSurfaceY) : float.NaN;
            float stemDev = (!float.IsNaN(stemBaseY) && !float.IsNaN(soilSurfaceY)) ? (stemBaseY - soilSurfaceY) : float.NaN;

            bool camVis = false;
            if (cam != null && potMr != null && plantMr != null)
            {
                Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
                camVis = GeometryUtility.TestPlanesAABB(planes, potMr.bounds) && GeometryUtility.TestPlanesAABB(planes, plantMr.bounds);
            }

            List<string> fails = new List<string>();
            if (float.IsNaN(baseGap) || baseGap > 0.010f) fails.Add($"baseGap={baseGap:F4}m>0.010m");
            if (float.IsNaN(soilBelowRim) || soilBelowRim < 0.015f || soilBelowRim > 0.060f) fails.Add($"soilBelowRim={soilBelowRim:F4}m_outOf[0.015,0.060]");
            if (!stemMeas.valid)
            {
                fails.Add($"stemMeasurementUnavailable({stemMeas.diagnosticNote})");
            }
            else if (float.IsNaN(stemDev) || stemDev < -0.015f || stemDev > 0.008f)
            {
                // Stem base should meet or embed slightly into soil: [-0.015m, +0.008m]
                fails.Add($"stemDev={stemDev:F4}m_outOf[-0.015,+0.008]");
            }
            if (minRimClearanceM >= 0f && minRimClearanceM < 0.05f) fails.Add($"clearance={minRimClearanceM:F3}m<0.05m");

            return new PotPlacementRecord
            {
                runId = runId,
                mode = mode,
                plantId = plantObj != null ? plantObj.name : "null",
                plantState = resolvedState ?? "Unknown",
                potId = potBodyObj != null ? potBodyObj.name : "null",
                sourceType = sourceType,
                supportY = supportY,
                potBottomY = potBottomY,
                soilSurfaceY = soilSurfaceY,
                rimTopY = rimTopY,
                plantOriginY = stemMeas.plantOriginWorldY,
                stemBaseY = stemBaseY,
                stemMeasurementMethod = stemMeas.method,
                stemBaseRingMinY = stemMeas.stemBaseRingMinY,
                wholeRendererMinY = stemMeas.wholeRendererMinY,
                baseRingVertexCount = stemMeas.baseRingVertexCount,
                baseRingRadiusM = stemMeas.baseRingRadiusM,
                stemDiagnosticNote = stemMeas.diagnosticNote,
                baseToSupportGapM = baseGap,
                soilBelowRimM = soilBelowRim,
                stemToSoilDeviationM = stemDev,
                minRimClearanceM = minRimClearanceM,
                cameraVisible = camVis,
                checksPassed = fails.Count == 0,
                failedChecks = fails.Count == 0 ? "none" : string.Join("; ", fails),
                plantVertices = plantMf != null && plantMf.sharedMesh != null ? plantMf.sharedMesh.vertexCount : 0,
                plantTriangles = plantMf != null && plantMf.sharedMesh != null ? plantMf.sharedMesh.triangles.Length / 3 : 0,
                potVertices = potMf != null && potMf.sharedMesh != null ? potMf.sharedMesh.vertexCount : 0,
                potTriangles = potMf != null && potMf.sharedMesh != null ? potMf.sharedMesh.triangles.Length / 3 : 0,
                soilVertices = soilMf != null && soilMf.sharedMesh != null ? soilMf.sharedMesh.vertexCount : 0,
                soilTriangles = soilMf != null && soilMf.sharedMesh != null ? soilMf.sharedMesh.triangles.Length / 3 : 0
            };
        }

        private static Renderer FindSoilRendererInHierarchy(GameObject root)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.gameObject.name.IndexOf("Soil", StringComparison.OrdinalIgnoreCase) >= 0) return r;
            }
            return null;
        }

        private static Bounds CalculateHierarchyBounds(GameObject root)
        {
            Renderer[] rs = root.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(root.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }
    }
}
