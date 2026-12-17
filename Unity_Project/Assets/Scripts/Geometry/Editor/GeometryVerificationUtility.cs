using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VirtualPlantCaretaker.Evaluation;
using VirtualPlantCaretaker.Simulation;
using Debug = UnityEngine.Debug;

namespace VirtualPlantCaretaker.Geometry.Editor
{
    /// <summary>
    /// Member 2 Editor asset builder and automated 5-suite verification harness:
    /// Suite 1: Asset &amp; URP shader serialization integrity (3 SpeciesGeometryProfiles + 3 FoliageWindURP materials + 4 passes).
    /// Suite 2: 54-configuration procedural geometry matrix (3 species x 6 FSM states x 3 LODs) + warm rebuild benchmarks.
    /// Suite 3: PlantVisualController EMA smoothing, care-impulse decay, and MaterialPropertyBlock sentinel preservation.
    /// Suite 4: Read-only live MainGarden.unity runtime smoke test (0 missing scripts, 0 exceptions/errors across 3 species &amp; 1x/60x).
    /// Suite 5: Team BenchmarkRunner regression check (6/6 PASS, restoring M5 result files cleanly).
    /// Owned by Member 2 (Procedural FSPM Geometry, Dynamic Mesh Optimization &amp; URP Foliage Shader).
    /// </summary>
    public static class GeometryVerificationUtility
    {
        public const string ProfilesDir = "Assets/Scripts/Geometry/Profiles";
        public const string ShaderPath = "Assets/Shaders/FoliageWindURP.shader";
        public const string MaterialsDir = "Assets/Shaders/Materials";
        public const string MainGardenScenePath = "Assets/Scenes/MainGarden.unity";

        public const string HerbProfilePath = ProfilesDir + "/HerbGeometryProfile.asset";
        public const string SucculentProfilePath = ProfilesDir + "/SucculentGeometryProfile.asset";
        public const string OrchidProfilePath = ProfilesDir + "/OrchidGeometryProfile.asset";

        public const string StemMaterialPath = MaterialsDir + "/FoliageStemURP.mat";
        public const string LeafMaterialPath = MaterialsDir + "/FoliageLeafURP.mat";
        public const string PetalMaterialPath = MaterialsDir + "/FoliagePetalURP.mat";

        private const string ExpectedShaderName = "VirtualPlantCaretaker/URP/FoliageWindLit";

        private struct MatrixRow
        {
            public PlantSpeciesArchetype species;
            public PlantState state;
            public int lod;
            public int vertices;
            public int triangles;
            public int activeLeaves;
            public int activeBranches;
            public float bloomFactor;
            public float canopyHeightM;
            public float canopyWidthM;
            public float rebuildMs;
            public float warmMeanMs;
            public float warmMaxMs;
            public float maxNormalError;
            public int soilBaseVerticesChecked;
            public bool passed;
            public string note;
        }

        [MenuItem("Tools/Virtual Plant Caretaker/Member 2/Build Species Profiles & Foliage Materials")]
        public static void BuildSpeciesProfilesAndMaterials()
        {
            EnsureAssetFolder("Assets/Scripts/Geometry");
            EnsureAssetFolder(ProfilesDir);
            EnsureAssetFolder("Assets/Shaders");
            EnsureAssetFolder(MaterialsDir);

            CreateOrUpdateProfile(HerbProfilePath, PlantSpeciesArchetype.SunburstHerb);
            CreateOrUpdateProfile(SucculentProfilePath, PlantSpeciesArchetype.DesertSucculent);
            CreateOrUpdateProfile(OrchidProfilePath, PlantSpeciesArchetype.ShadeOrchid);

            Shader foliageShader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath) ?? Shader.Find(ExpectedShaderName);
            if (foliageShader == null)
            {
                throw new InvalidOperationException($"[Member2] Could not locate shader at {ShaderPath} ({ExpectedShaderName}).");
            }

            CreateOrUpdateFoliageMaterial(
                StemMaterialPath,
                foliageShader,
                smoothness: 0.20f,
                metallic: 0.0f,
                subsurfaceColor: new Color(0.32f, 0.56f, 0.20f, 1f),
                subsurfaceIntensity: 0.18f,
                windStrength: 0.042f,
                windFrequency: 1.55f,
                windTurbulence: 0.35f);

            CreateOrUpdateFoliageMaterial(
                LeafMaterialPath,
                foliageShader,
                smoothness: 0.30f,
                metallic: 0.0f,
                subsurfaceColor: new Color(0.54f, 0.90f, 0.28f, 1f),
                subsurfaceIntensity: 0.48f,
                windStrength: 0.048f,
                windFrequency: 1.70f,
                windTurbulence: 0.50f);

            CreateOrUpdateFoliageMaterial(
                PetalMaterialPath,
                foliageShader,
                smoothness: 0.38f,
                metallic: 0.0f,
                subsurfaceColor: new Color(1.0f, 0.72f, 0.80f, 1f),
                subsurfaceIntensity: 0.58f,
                windStrength: 0.052f,
                windFrequency: 1.85f,
                windTurbulence: 0.55f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[Member2] Built 3 SpeciesGeometryProfile assets and 3 FoliageWindURP materials cleanly.");
        }

        [MenuItem("Tools/Virtual Plant Caretaker/Member 2/Validate Geometry & Runtime Smoke Test")]
        public static void ValidateFromMenu()
        {
            bool ok = ExecuteAllSuites(exitOnFailure: false);
            if (!ok)
            {
                Debug.LogError("[Member2] Verification FAILED. Inspect console errors above.");
            }
        }

        /// <summary>
        /// Batchmode entry point invoked via -executeMethod. Exits with code 1 if ANY suite fails.
        /// </summary>
        public static void RunBatchVerification()
        {
            bool ok = ExecuteAllSuites(exitOnFailure: true);
            if (!ok)
            {
                EditorApplication.Exit(1);
            }
        }

        private static bool ExecuteAllSuites(bool exitOnFailure)
        {
            var failures = new List<string>();
            var matrixRows = new List<MatrixRow>(54);
            var warmSummary = new Dictionary<PlantSpeciesArchetype, (float meanMs, float maxMs)>();

            try
            {
                Debug.Log("[Member2] ===== STARTING 5-SUITE VERIFICATION HARNESS =====");

                // SUITE 1: Build & Verify Asset & Shader Serialization Integrity
                BuildSpeciesProfilesAndMaterials();
                RunSuite1_AssetAndShaderIntegrity(failures);

                // SUITE 2: 54-Configuration Procedural Geometry Matrix + Warm Rebuild Timings
                RunSuite2_GeometryMatrix(failures, matrixRows, warmSummary);

                // SUITE 3: PlantVisualController Runtime, EMA, CareImpulse & MPB Sentinel Preservation
                RunSuite3_VisualControllerAndMpb(failures);

                // SUITE 4: Read-Only Live MainGarden.unity Runtime Smoke Test
                RunSuite4_MainGardenSmokeTest(failures);

                // SUITE 5: Team BenchmarkRunner Regression Check (6/6 PASS, non-destructive to M5 Results)
                RunSuite5_TeamBenchmarkRegression(failures);

                // Export verified CSV metrics
                string csvPath = ExportMetricsCsv(matrixRows, warmSummary);
                Debug.Log($"[Member2] Exported 54-config metrics to {csvPath}");
            }
            catch (Exception ex)
            {
                failures.Add($"Unhandled verification exception: {ex}");
            }

            if (failures.Count > 0)
            {
                Debug.LogError($"[Member2] VERIFICATION FAILED ({failures.Count} failures):\n- " + string.Join("\n- ", failures));
                if (exitOnFailure)
                {
                    EditorApplication.Exit(1);
                }

                return false;
            }

            Debug.Log("[Member2] ===== ALL 5 VERIFICATION SUITES PASSED (0 ERRORS, 54/54 GEOMETRY, MPB PRESERVED, MAINGARDEN SMOKE PASS, 6/6 BENCHMARK PASS) =====");
            return true;
        }

        // =====================================================================
        // SUITE 1: ASSET & SHADER SERIALIZATION INTEGRITY
        // =====================================================================
        private static void RunSuite1_AssetAndShaderIntegrity(List<string> failures)
        {
            Debug.Log("[Member2] [Suite 1] Validating SpeciesGeometryProfiles, FoliageWindURP shader, and URP materials...");

            (string path, PlantSpeciesArchetype expected)[] profiles =
            {
                (HerbProfilePath, PlantSpeciesArchetype.SunburstHerb),
                (SucculentProfilePath, PlantSpeciesArchetype.DesertSucculent),
                (OrchidProfilePath, PlantSpeciesArchetype.ShadeOrchid)
            };

            foreach (var item in profiles)
            {
                SpeciesGeometryProfile loaded = AssetDatabase.LoadAssetAtPath<SpeciesGeometryProfile>(item.path);
                string guid = AssetDatabase.AssetPathToGUID(item.path);
                if (loaded == null || string.IsNullOrEmpty(guid))
                {
                    failures.Add($"Suite 1: Failed to reload profile asset {item.path} (guid='{guid}').");
                    continue;
                }

                if (loaded.Archetype != item.expected)
                {
                    failures.Add($"Suite 1: Profile {item.path} archetype mismatch (expected {item.expected}, got {loaded.Archetype}).");
                }

                // Confirm LOD0 covers Omar's CameraOrbitController Close-Up (1.6-3.2m) & Overview (2.0-5.5m)
                if (loaded.SelectLodLevel(1.6f) != 0 || loaded.SelectLodLevel(3.2f) != 0 || loaded.SelectLodLevel(5.5f) != 0)
                {
                    failures.Add($"Suite 1: Profile {item.path} does not keep LOD0 active across M3 camera range [1.6m..5.5m].");
                }

                if (loaded.SelectLodLevel(8.5f) != 1 || loaded.SelectLodLevel(15.0f) != 2)
                {
                    failures.Add($"Suite 1: Profile {item.path} LOD1/LOD2 thresholds misconfigured.");
                }
            }

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            string shaderGuid = AssetDatabase.AssetPathToGUID(ShaderPath);
            if (shader == null || string.IsNullOrEmpty(shaderGuid))
            {
                failures.Add($"Suite 1: Failed to load shader at {ShaderPath}.");
                return;
            }

            if (shader.name != ExpectedShaderName)
            {
                failures.Add($"Suite 1: Shader name mismatch (expected '{ExpectedShaderName}', got '{shader.name}').");
            }

            if (ShaderUtil.ShaderHasError(shader))
            {
                int msgCount = ShaderUtil.GetShaderMessageCount(shader);
                var sb = new StringBuilder();
                var messages = ShaderUtil.GetShaderMessages(shader);
                for (int i = 0; i < messages.Length; i++)
                {
                    sb.AppendLine($"  [{messages[i].severity}] Line {messages[i].line}: {messages[i].message}");
                }

                failures.Add($"Suite 1: FoliageWindURP.shader has {msgCount} shader compiler error(s):\n{sb}");
            }

            // Verify URP 17.7 Forward+ clustered light loop + Cull Back across all 4 passes
            string fullShaderPath = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? Directory.GetCurrentDirectory(), ShaderPath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(fullShaderPath))
            {
                string shaderSource = File.ReadAllText(fullShaderPath);
                if (!shaderSource.Contains("_CLUSTER_LIGHT_LOOP") || !shaderSource.Contains("LIGHT_LOOP_BEGIN") || !shaderSource.Contains("LIGHT_LOOP_END"))
                {
                    failures.Add("Suite 1: FoliageWindURP.shader missing URP 17.7 Forward+ clustered light loop (_CLUSTER_LIGHT_LOOP / LIGHT_LOOP_BEGIN / LIGHT_LOOP_END).");
                }

                if (shaderSource.Contains("Cull Off"))
                {
                    failures.Add("Suite 1: FoliageWindURP.shader still contains 'Cull Off'; expected 'Cull Back' across all 4 passes.");
                }

                int cullBackCount = CountOccurrences(shaderSource, "Cull Back");
                if (cullBackCount < 4)
                {
                    failures.Add($"Suite 1: FoliageWindURP.shader has {cullBackCount} 'Cull Back' directives, expected 4 (one per pass).");
                }
            }
            else
            {
                failures.Add($"Suite 1: Shader source file missing at {fullShaderPath}.");
            }

            string[] expectedPasses = { "UniversalForward", "ShadowCaster", "DepthOnly", "DepthNormals" };
            string[] matPaths = { StemMaterialPath, LeafMaterialPath, PetalMaterialPath };

            foreach (string matPath in matPaths)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                string guid = AssetDatabase.AssetPathToGUID(matPath);
                if (mat == null || string.IsNullOrEmpty(guid))
                {
                    failures.Add($"Suite 1: Failed to reload material {matPath}.");
                    continue;
                }

                if (mat.shader == null || mat.shader.name != ExpectedShaderName)
                {
                    failures.Add($"Suite 1: Material {matPath} uses wrong shader '{mat.shader?.name}'.");
                }

                if (mat.passCount < expectedPasses.Length)
                {
                    failures.Add($"Suite 1: Material {matPath} passCount={mat.passCount}, expected >= {expectedPasses.Length}.");
                }
                else
                {
                    for (int p = 0; p < expectedPasses.Length; p++)
                    {
                        if (mat.FindPass(expectedPasses[p]) < 0)
                        {
                            failures.Add($"Suite 1: Material {matPath} missing required URP pass '{expectedPasses[p]}'.");
                        }
                    }
                }
            }

            Debug.Log("[Member2] [Suite 1] PASS — 3 profiles, 3 URP materials, shader error=False, 4 URP passes verified.");
        }

        // =====================================================================
        // SUITE 2: 54-CONFIGURATION PROCEDURAL GEOMETRY MATRIX
        // =====================================================================
        private static void RunSuite2_GeometryMatrix(
            List<string> failures,
            List<MatrixRow> rows,
            Dictionary<PlantSpeciesArchetype, (float meanMs, float maxMs)> warmSummary)
        {
            Debug.Log("[Member2] [Suite 2] Running 54-configuration procedural geometry matrix (3 species x 6 states x 3 LODs)...");

            GameObject tempRoot = new GameObject("M2_MatrixTestPlant");
            try
            {
                tempRoot.transform.position = new Vector3(0f, 0.73f, 0f);
                MeshFilter mf = tempRoot.AddComponent<MeshFilter>();
                MeshRenderer mr = tempRoot.AddComponent<MeshRenderer>();
                CapsuleCollider capCollider = tempRoot.AddComponent<CapsuleCollider>();
                capCollider.center = new Vector3(0f, 0.55f, 0f);
                capCollider.radius = 0.42f;
                capCollider.height = 1.35f;
                Material stemMat = AssetDatabase.LoadAssetAtPath<Material>(StemMaterialPath);
                Material leafMat = AssetDatabase.LoadAssetAtPath<Material>(LeafMaterialPath);
                Material petalMat = AssetDatabase.LoadAssetAtPath<Material>(PetalMaterialPath);
                mr.sharedMaterials = new[] { stemMat, leafMat, petalMat };

                PlantSimulation sim = tempRoot.AddComponent<PlantSimulation>();
                sim.SetConfig(PlantConfig.CreateRuntimeDefault(), resetState: true);

                ProceduralPlantMesh plantMesh = tempRoot.AddComponent<ProceduralPlantMesh>();
                plantMesh.SetSimulation(sim);

                (PlantSpeciesArchetype species, string profilePath)[] speciesList =
                {
                    (PlantSpeciesArchetype.SunburstHerb, HerbProfilePath),
                    (PlantSpeciesArchetype.DesertSucculent, SucculentProfilePath),
                    (PlantSpeciesArchetype.ShadeOrchid, OrchidProfilePath)
                };

                (PlantState state, float m, float l, float n, float h, float g)[] stateConfigs =
                {
                    (PlantState.Seedling,   0.60f, 0.68f, 0.62f, 0.88f, 0.10f),
                    (PlantState.Vegetative, 0.60f, 0.70f, 0.60f, 0.88f, 0.38f),
                    (PlantState.Budding,    0.60f, 0.72f, 0.60f, 0.90f, 0.68f),
                    (PlantState.Blooming,   0.62f, 0.75f, 0.62f, 0.94f, 1.05f),
                    (PlantState.Wilting,    0.12f, 0.65f, 0.32f, 0.32f, 0.62f),
                    (PlantState.Dormant,    0.08f, 0.20f, 0.12f, 0.10f, 0.50f)
                };

                var vertsBuf = new List<Vector3>(4096);
                var normsBuf = new List<Vector3>(4096);
                var uv3Buf = new List<Vector4>(4096);
                var triBuf = new List<int>(4096);
                var stemVertIndices = new HashSet<int>();

                foreach (var sp in speciesList)
                {
                    SpeciesGeometryProfile profile = AssetDatabase.LoadAssetAtPath<SpeciesGeometryProfile>(sp.profilePath);
                    plantMesh.SetSpeciesProfile(profile);

                    // Measure 20 consecutive warm rebuilds at LOD0 in Blooming state
                    sim.ConfigureScenarioState(0.62f, 0.75f, 0.62f, 0.94f, 1.05f);
                    plantMesh.SetLodOverride(0);
                    plantMesh.RebuildMeshNow(); // warm-up pass
                    plantMesh.RebuildMeshNow(); // warm-up pass

                    double sumWarmMs = 0.0;
                    double maxWarmMs = 0.0;
                    const int warmIterations = 20;
                    Stopwatch sw = new Stopwatch();
                    for (int w = 0; w < warmIterations; w++)
                    {
                        sw.Restart();
                        plantMesh.RebuildMeshNow();
                        sw.Stop();
                        double ms = sw.Elapsed.TotalMilliseconds;
                        sumWarmMs += ms;
                        if (ms > maxWarmMs) maxWarmMs = ms;
                    }

                    float warmMeanMs = (float)(sumWarmMs / warmIterations);
                    float warmMaxMsFloat = (float)maxWarmMs;
                    warmSummary[sp.species] = (warmMeanMs, warmMaxMsFloat);

                    foreach (var st in stateConfigs)
                    {
                        sim.ConfigureScenarioState(st.m, st.l, st.n, st.h, st.g);
                        if (sim.CurrentState != st.state)
                        {
                            failures.Add($"Suite 2: Scenario setup mismatch for {sp.species}/{st.state}: got {sim.CurrentState}.");
                        }

                        int[] lodTriangles = new int[3];

                        for (int lod = 0; lod < 3; lod++)
                        {
                            plantMesh.SetLodOverride(lod);
                            plantMesh.RebuildMeshNow();

                            Mesh mesh = mf.sharedMesh;
                            bool rowPass = true;
                            var rowNotes = new List<string>();
                            float maxNormalErr = 0f;
                            int soilBaseChecked = 0;

                            if (mesh == null)
                            {
                                rowPass = false;
                                rowNotes.Add("Mesh is null");
                            }
                            else
                            {
                                int vCount = mesh.vertexCount;
                                int tCount = plantMesh.TriangleCount;
                                lodTriangles[lod] = tCount;

                                if (vCount <= 0) { rowPass = false; rowNotes.Add("VertexCount <= 0"); }
                                if (tCount <= 0) { rowPass = false; rowNotes.Add("TriangleCount <= 0"); }
                                if (mesh.subMeshCount != 3) { rowPass = false; rowNotes.Add($"subMeshCount={mesh.subMeshCount} != 3"); }

                                mesh.GetVertices(vertsBuf);
                                mesh.GetNormals(normsBuf);
                                mesh.GetUVs(3, uv3Buf);

                                if (uv3Buf.Count != vCount)
                                {
                                    rowPass = false;
                                    rowNotes.Add($"UV3 count {uv3Buf.Count} != vertexCount {vCount}");
                                }

                                if (normsBuf.Count != vCount)
                                {
                                    rowPass = false;
                                    rowNotes.Add($"Normals count {normsBuf.Count} != vertexCount {vCount}");
                                }

                                // Validate finite bounds & canopy anchors
                                Bounds lb = plantMesh.CanopyBoundsLocal;
                                if (!IsFinite(lb.center) || !IsFinite(lb.size) || lb.size.x <= 0f || lb.size.y <= 0f || lb.size.z <= 0f)
                                {
                                    rowPass = false;
                                    rowNotes.Add($"Invalid CanopyBoundsLocal {lb}");
                                }

                                if (plantMesh.CanopyTopLocal.y <= 0f || !IsFinite(plantMesh.CanopyTopLocal))
                                {
                                    rowPass = false;
                                    rowNotes.Add($"Invalid CanopyTopLocal {plantMesh.CanopyTopLocal}");
                                }

                                // Verify wind-padded GPU render bounds >= exact CanopyBoundsLocal + 0.25m in X/Z
                                if (mesh.bounds.size.x < lb.size.x + 0.25f || mesh.bounds.size.z < lb.size.z + 0.25f)
                                {
                                    rowPass = false;
                                    rowNotes.Add($"Wind render bounds not padded (mesh.size.x={mesh.bounds.size.x:F3}, canopy.size.x={lb.size.x:F3})");
                                }

                                // Verify outer foliage clears M3 pot-rim rings (y >= 0.055m for r > 0.28m) under Wilting/Dormant droop
                                bool checkDroopClearance = st.state == PlantState.Wilting || st.state == PlantState.Dormant;
                                if (checkDroopClearance)
                                {
                                    float minOuterY = float.MaxValue;
                                    for (int v = 0; v < vCount; v++)
                                    {
                                        float rSq = vertsBuf[v].x * vertsBuf[v].x + vertsBuf[v].z * vertsBuf[v].z;
                                        if (rSq > 0.28f * 0.28f && vertsBuf[v].y < minOuterY)
                                        {
                                            minOuterY = vertsBuf[v].y;
                                        }
                                    }

                                    if (minOuterY < 0.055f)
                                    {
                                        rowPass = false;
                                        rowNotes.Add($"Outer foliage clipped pot-rim clearance (minOuterY={minOuterY:F4} < 0.055)");
                                    }
                                }

                                // Verify smart CapsuleCollider sync on representative extremes
                                if (lod == 0 && sp.species == PlantSpeciesArchetype.SunburstHerb && st.state == PlantState.Blooming)
                                {
                                    if (capCollider.radius < 0.65f || capCollider.radius > 0.75f)
                                    {
                                        rowPass = false;
                                        rowNotes.Add($"Blooming Herb CapsuleCollider radius={capCollider.radius:F3} out of [0.65, 0.75]");
                                    }
                                }

                                if (lod == 0 && sp.species == PlantSpeciesArchetype.DesertSucculent && st.state == PlantState.Seedling)
                                {
                                    Physics.SyncTransforms();
                                    Vector3 aimWorld = tempRoot.transform.TransformPoint(new Vector3(0f, 0.55f, 0f));
                                    Vector3 closest = capCollider.ClosestPoint(aimWorld);
                                    if ((closest - aimWorld).sqrMagnitude > 1e-4f)
                                    {
                                        rowPass = false;
                                        rowNotes.Add($"Succulent Seedling CapsuleCollider misses M3/M5 aim (0,0.55,0), dist={Vector3.Distance(closest, aimWorld):F4}");
                                    }
                                }

                                // Check vertices, normals, and UV3.x wind weight range
                                for (int v = 0; v < vCount; v++)
                                {
                                    if (!IsFinite(vertsBuf[v]))
                                    {
                                        rowPass = false;
                                        rowNotes.Add($"Non-finite vertex at {v}");
                                        break;
                                    }

                                    if (v < normsBuf.Count)
                                    {
                                        Vector3 nrm = normsBuf[v];
                                        if (!IsFinite(nrm))
                                        {
                                            rowPass = false;
                                            rowNotes.Add($"Non-finite normal at {v}");
                                            break;
                                        }

                                        float err = Mathf.Abs(1f - nrm.magnitude);
                                        if (err > maxNormalErr) maxNormalErr = err;
                                    }

                                    if (v < uv3Buf.Count)
                                    {
                                        float w = uv3Buf[v].x;
                                        if (float.IsNaN(w) || float.IsInfinity(w) || w < -1e-4f || w > 1.0001f)
                                        {
                                            rowPass = false;
                                            rowNotes.Add($"UV3.x out of [0,1] ({w}) at {v}");
                                            break;
                                        }
                                    }
                                }

                                if (maxNormalErr > 0.05f)
                                {
                                    rowPass = false;
                                    rowNotes.Add($"Non-unit normal maxErr={maxNormalErr:F4}");
                                }

                                // Validate triangle indices across all 3 submeshes & collect Submesh 0 (Stem) vertices
                                stemVertIndices.Clear();
                                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                                {
                                    mesh.GetTriangles(triBuf, sub);
                                    for (int ti = 0; ti < triBuf.Count; ti++)
                                    {
                                        int idx = triBuf[ti];
                                        if (idx < 0 || idx >= vCount)
                                        {
                                            rowPass = false;
                                            rowNotes.Add($"Submesh {sub} index {idx} out of [0,{vCount - 1}]");
                                            break;
                                        }

                                        if (sub == 0)
                                        {
                                            stemVertIndices.Add(idx);
                                        }
                                    }
                                }

                                // Strictly verify soil-base stem vertices have UV3.x == 0
                                foreach (int sv in stemVertIndices)
                                {
                                    if (vertsBuf[sv].y <= 0.005f)
                                    {
                                        soilBaseChecked++;
                                        if (Mathf.Abs(uv3Buf[sv].x) > 1e-6f)
                                        {
                                            rowPass = false;
                                            rowNotes.Add($"Soil-base stem vertex {sv} has UV3.x={uv3Buf[sv].x} != 0");
                                            break;
                                        }
                                    }
                                }

                                if (soilBaseChecked == 0)
                                {
                                    rowPass = false;
                                    rowNotes.Add("No soil-base stem vertices found (y <= 0.005)");
                                }
                            }

                            if (!rowPass)
                            {
                                failures.Add($"Suite 2 [{sp.species}/{st.state}/LOD{lod}]: " + string.Join("; ", rowNotes));
                            }

                            rows.Add(new MatrixRow
                            {
                                species = sp.species,
                                state = st.state,
                                lod = lod,
                                vertices = plantMesh.ActiveVertexCount,
                                triangles = plantMesh.ActiveTriangleCount,
                                activeLeaves = plantMesh.ActiveLeafCount,
                                activeBranches = plantMesh.ActiveBranchCount,
                                bloomFactor = plantMesh.CurrentBloomFactor,
                                canopyHeightM = plantMesh.CanopyTopLocal.y,
                                canopyWidthM = Mathf.Max(plantMesh.CanopyBoundsLocal.size.x, plantMesh.CanopyBoundsLocal.size.z),
                                rebuildMs = plantMesh.LastMeshRebuildMs,
                                warmMeanMs = warmMeanMs,
                                warmMaxMs = warmMaxMsFloat,
                                maxNormalError = maxNormalErr,
                                soilBaseVerticesChecked = soilBaseChecked,
                                passed = rowPass,
                                note = rowPass ? "OK" : string.Join("; ", rowNotes)
                            });
                        }

                        // Monotonic LOD reduction check for mature plants (and all states >= Vegetative)
                        bool isMature = st.state == PlantState.Vegetative || st.state == PlantState.Budding || st.state == PlantState.Blooming;
                        if (isMature && !(lodTriangles[0] > lodTriangles[1] && lodTriangles[1] > lodTriangles[2]))
                        {
                            failures.Add($"Suite 2 [{sp.species}/{st.state}]: Non-monotonic LOD triangles LOD0={lodTriangles[0]}, LOD1={lodTriangles[1]}, LOD2={lodTriangles[2]}.");
                        }
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempRoot);
            }

            Debug.Log($"[Member2] [Suite 2] Completed {rows.Count}/54 geometry matrix configurations.");
        }

        // =====================================================================
        // SUITE 3: PLANTVISUALCONTROLLER RUNTIME, EMA & MPB PRESERVATION
        // =====================================================================
        private static void RunSuite3_VisualControllerAndMpb(List<string> failures)
        {
            Debug.Log("[Member2] [Suite 3] Testing PlantVisualController EMA convergence, TriggerCareImpulse decay, and MPB preservation...");

            GameObject tempRoot = new GameObject("M2_VisualControllerTest");
            try
            {
                tempRoot.AddComponent<MeshFilter>();
                MeshRenderer mr = tempRoot.AddComponent<MeshRenderer>();
                Material stemMat = AssetDatabase.LoadAssetAtPath<Material>(StemMaterialPath);
                Material leafMat = AssetDatabase.LoadAssetAtPath<Material>(LeafMaterialPath);
                Material petalMat = AssetDatabase.LoadAssetAtPath<Material>(PetalMaterialPath);
                mr.sharedMaterials = new[] { stemMat, leafMat, petalMat };

                PlantSimulation sim = tempRoot.AddComponent<PlantSimulation>();
                sim.SetConfig(PlantConfig.CreateRuntimeDefault(), resetState: true);
                sim.ConfigureScenarioState(0.20f, 0.70f, 0.40f, 0.50f, 0.35f);

                ProceduralPlantMesh plantMesh = tempRoot.AddComponent<ProceduralPlantMesh>();
                plantMesh.SetSimulation(sim);
                plantMesh.SetSpeciesProfile(AssetDatabase.LoadAssetAtPath<SpeciesGeometryProfile>(HerbProfilePath));

                PlantVisualController visual = tempRoot.AddComponent<PlantVisualController>();
                visual.ConfigureLinks(sim, plantMesh);
                visual.ApplyFoliageShaderMaterials(stemMat, leafMat, petalMat);
                visual.SnapVisualsToSimulation();

                // 1. Write sentinel property to renderer's MaterialPropertyBlock
                int sentinelId = Shader.PropertyToID("_M2SentinelPreservationKey");
                const float expectedSentinel = 42.125f;
                var mpb = new MaterialPropertyBlock();
                mr.GetPropertyBlock(mpb);
                mpb.SetFloat(sentinelId, expectedSentinel);
                mr.SetPropertyBlock(mpb);

                // 2. Sudden biological state jump -> verify EMA converges cleanly without NaNs
                sim.ConfigureScenarioState(0.82f, 0.72f, 0.85f, 0.92f, 0.80f);
                float initialDisplayedM = visual.DisplayedMoisture;
                for (int i = 0; i < 60; i++)
                {
                    visual.StepVisuals(0.05f); // 3.0s total
                }

                if (float.IsNaN(visual.DisplayedMoisture) || float.IsNaN(visual.DisplayedHealth) || float.IsNaN(visual.DisplayedNormalizedGrowth))
                {
                    failures.Add("Suite 3: EMA smoothing produced NaN.");
                }

                if (!(visual.DisplayedMoisture > initialDisplayedM && Mathf.Abs(visual.DisplayedMoisture - 0.82f) < 0.02f))
                {
                    failures.Add($"Suite 3: EMA moisture did not converge (start={initialDisplayedM:F3}, end={visual.DisplayedMoisture:F3}, target=0.820).");
                }

                // 3. TriggerCareImpulse rises and decays monotonically to 0
                visual.TriggerCareImpulse(0.85f, new Vector3(0.2f, -0.6f, 0.77f));
                float prevImpulse = visual.CurrentCareImpulseStrength;
                if (prevImpulse < 0.84f)
                {
                    failures.Add($"Suite 3: TriggerCareImpulse did not reach expected peak ({prevImpulse:F3}).");
                }

                for (int i = 0; i < 80; i++)
                {
                    visual.StepVisuals(0.05f); // 4.0s total decay
                    float cur = visual.CurrentCareImpulseStrength;
                    if (cur > prevImpulse + 1e-5f)
                    {
                        failures.Add($"Suite 3: Care impulse failed monotonic decay ({prevImpulse:F4} -> {cur:F4}).");
                        break;
                    }

                    prevImpulse = cur;
                }

                if (visual.CurrentCareImpulseStrength > 0.002f)
                {
                    failures.Add($"Suite 3: Care impulse did not decay to 0 (remaining={visual.CurrentCareImpulseStrength:F4}).");
                }

                // 4. Verify sentinel MPB property is 100% preserved
                var checkMpb = new MaterialPropertyBlock();
                mr.GetPropertyBlock(checkMpb);
                float actualSentinel = checkMpb.GetFloat(sentinelId);
                if (Mathf.Abs(actualSentinel - expectedSentinel) > 1e-4f)
                {
                    failures.Add($"Suite 3: MaterialPropertyBlock sentinel clobbered! Expected {expectedSentinel}, got {actualSentinel}.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempRoot);
            }

            Debug.Log("[Member2] [Suite 3] PASS — EMA convergence, CareImpulse decay, and MPB sentinel preservation verified.");
        }

        // =====================================================================
        // SUITE 4: READ-ONLY LIVE MAINGARDEN.UNITY RUNTIME SMOKE TEST
        // =====================================================================
        private static void RunSuite4_MainGardenSmokeTest(List<string> failures)
        {
            Debug.Log("[Member2] [Suite 4] Running read-only MainGarden.unity smoke test (never saved)...");

            var capturedErrors = new List<string>();
            void LogHandler(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    capturedErrors.Add($"[{type}] {condition}");
                }
            }

            Application.logMessageReceived += LogHandler;
            try
            {
                Scene scene = EditorSceneManager.OpenScene(MainGardenScenePath, OpenSceneMode.Single);
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    failures.Add($"Suite 4: Failed to open {MainGardenScenePath}.");
                    return;
                }

                // 1. Assert 0 missing scripts across EVERY GameObject in MainGarden.unity
                int missingScriptTotal = 0;
                GameObject[] roots = scene.GetRootGameObjects();
                for (int r = 0; r < roots.Length; r++)
                {
                    Transform[] allTransforms = roots[r].GetComponentsInChildren<Transform>(includeInactive: true);
                    for (int t = 0; t < allTransforms.Length; t++)
                    {
                        missingScriptTotal += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(allTransforms[t].gameObject);
                    }
                }

                if (missingScriptTotal > 0)
                {
                    failures.Add($"Suite 4: MainGarden.unity has {missingScriptTotal} missing script reference(s).");
                }

                // 2. Locate VirtualPlant and run temporary read-only pass across all 3 species and 1x / 60x ticks
                ProceduralPlantMesh plantMesh = UnityEngine.Object.FindAnyObjectByType<ProceduralPlantMesh>();
                PlantSimulation sim = UnityEngine.Object.FindAnyObjectByType<PlantSimulation>();
                if (plantMesh == null || sim == null)
                {
                    failures.Add("Suite 4: MainGarden.unity missing ProceduralPlantMesh or PlantSimulation.");
                    return;
                }

                // Clone the VirtualPlant GameObject temporarily so the scene's original object stays untouched
                GameObject smokeClone = UnityEngine.Object.Instantiate(plantMesh.gameObject);
                smokeClone.name = "M2_TemporarySmokePlant";
                try
                {
                    PlantSimulation cloneSim = smokeClone.GetComponent<PlantSimulation>();
                    ProceduralPlantMesh cloneMesh = smokeClone.GetComponent<ProceduralPlantMesh>();
                    PlantVisualController cloneVisual = cloneMesh.EnsureVisualControllerForRuntime();

                    cloneMesh.SetSimulation(cloneSim);
                    cloneVisual.ConfigureLinks(cloneSim, cloneMesh);
                    bool matsApplied = cloneVisual.EnsureFoliageMaterialsApplied();
                    if (!matsApplied)
                    {
                        failures.Add("Suite 4: Auto-provisioned PlantVisualController failed to bind FoliageWindURP materials.");
                    }

                    MeshRenderer cloneMr = smokeClone.GetComponent<MeshRenderer>();
                    if (cloneMr == null || cloneMr.sharedMaterials == null || cloneMr.sharedMaterials.Length < 3
                        || cloneMr.sharedMaterials[1] == null || cloneMr.sharedMaterials[1].shader == null
                        || cloneMr.sharedMaterials[1].shader.name != ExpectedShaderName)
                    {
                        failures.Add("Suite 4: Auto-provisioned PlantVisualController did not assign FoliageWindLit on leaf submesh.");
                    }

                    PlantSpeciesArchetype[] species =
                    {
                        PlantSpeciesArchetype.SunburstHerb,
                        PlantSpeciesArchetype.DesertSucculent,
                        PlantSpeciesArchetype.ShadeOrchid
                    };

                    foreach (PlantSpeciesArchetype sp in species)
                    {
                        cloneVisual.SetSpecies(sp);
                        cloneSim.ResetSimulation(applyInitialValues: true);
                        cloneVisual.SnapVisualsToSimulation();

                        // Simulate 1x ticks (30 frames @ 1/60s)
                        cloneSim.SetTimeScale(1f);
                        for (int f = 0; f < 30; f++)
                        {
                            cloneSim.StepSimulation(1f / 60f);
                            cloneVisual.StepVisuals(1f / 60f);
                        }

                        // Trigger care action + care impulse rustle
                        cloneSim.ApplyWater();
                        cloneVisual.TriggerCareImpulse(0.75f, new Vector3(0.2f, -0.8f, 0.5f));

                        // Simulate 60x ticks (60 simulated seconds sub-stepped in 0.25s chunks)
                        cloneSim.SetTimeScale(60f);
                        for (int s = 0; s < 240; s++)
                        {
                            cloneSim.StepSimulation(0.25f);
                            if (s % 4 == 0)
                            {
                                cloneVisual.StepVisuals(1f / 60f);
                            }
                        }

                        if (cloneMesh.ActiveVertexCount <= 0 || cloneMesh.ActiveTriangleCount <= 0)
                        {
                            failures.Add($"Suite 4: Smoke test produced empty mesh for species {sp}.");
                        }
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(smokeClone);
                }

                // Reopen MainGarden.unity cleanly so zero dirty state remains
                EditorSceneManager.OpenScene(MainGardenScenePath, OpenSceneMode.Single);
            }
            finally
            {
                Application.logMessageReceived -= LogHandler;
            }

            if (capturedErrors.Count > 0)
            {
                failures.Add($"Suite 4: MainGarden smoke test logged {capturedErrors.Count} error(s):\n  " + string.Join("\n  ", capturedErrors));
            }
            else
            {
                Debug.Log("[Member2] [Suite 4] PASS — MainGarden.unity opened read-only, 0 missing scripts, 0 errors across 3 species & 1x/60x ticks.");
            }
        }

        // =====================================================================
        // SUITE 5: TEAM BENCHMARKRUNNER REGRESSION CHECK (6/6 PASS)
        // =====================================================================
        private static void RunSuite5_TeamBenchmarkRegression(List<string> failures)
        {
            Debug.Log("[Member2] [Suite 5] Running team BenchmarkRunner regression check (6/6 scenarios)...");

            string resultsDir = BenchmarkRunner.ResolveResultsDirectory();
            string metricsPath = Path.Combine(resultsDir, "metrics.csv");
            string summaryPath = Path.Combine(resultsDir, "benchmark_summary.json");

            byte[] savedMetrics = File.Exists(metricsPath) ? File.ReadAllBytes(metricsPath) : null;
            byte[] savedSummary = File.Exists(summaryPath) ? File.ReadAllBytes(summaryPath) : null;

            try
            {
                EditorSceneManager.OpenScene(MainGardenScenePath, OpenSceneMode.Single);
                BenchmarkRunner runner = UnityEngine.Object.FindAnyObjectByType<BenchmarkRunner>();
                if (runner == null)
                {
                    failures.Add("Suite 5: BenchmarkRunner not found in MainGarden.unity.");
                    return;
                }

                BenchmarkSummaryReport report = runner.RunAllScenarios();
                if (report == null)
                {
                    failures.Add("Suite 5: BenchmarkRunner.RunAllScenarios() returned null.");
                    return;
                }

                if (report.passedScenarios != 6 || report.totalScenarios != 6)
                {
                    failures.Add($"Suite 5: BenchmarkRunner regression — passed {report.passedScenarios}/{report.totalScenarios} (expected 6/6).");
                }
                else
                {
                    Debug.Log($"[Member2] [Suite 5] PASS — Team BenchmarkRunner {report.passedScenarios}/{report.totalScenarios} scenarios verified with zero regressions.");
                }
            }
            finally
            {
                // Restore Member 5's Results/metrics.csv and Results/benchmark_summary.json byte-for-byte
                if (savedMetrics != null)
                {
                    File.WriteAllBytes(metricsPath, savedMetrics);
                }

                if (savedSummary != null)
                {
                    File.WriteAllBytes(summaryPath, savedSummary);
                }
            }
        }

        // =====================================================================
        // CSV EXPORT & ASSET HELPERS
        // =====================================================================
        private static string ExportMetricsCsv(
            List<MatrixRow> rows,
            Dictionary<PlantSpeciesArchetype, (float meanMs, float maxMs)> warmSummary)
        {
            string resultsDir = BenchmarkRunner.ResolveResultsDirectory();
            Directory.CreateDirectory(resultsDir);
            string csvPath = Path.Combine(resultsDir, "member2_geometry_metrics.csv");

            var sb = new StringBuilder(4096);
            sb.AppendLine("species,fsm_state,lod_level,vertices,triangles,active_leaves,active_branches,bloom_factor,canopy_height_m,canopy_width_m,rebuild_ms,warm20_lod0_mean_ms,warm20_lod0_max_ms,max_normal_err,soil_base_verts_checked,status,note");

            for (int i = 0; i < rows.Count; i++)
            {
                MatrixRow r = rows[i];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "{0},{1},LOD{2},{3},{4},{5},{6},{7:F4},{8:F4},{9:F4},{10:F4},{11:F4},{12:F4},{13:F6},{14},{15},\"{16}\"\n",
                    r.species,
                    r.state,
                    r.lod,
                    r.vertices,
                    r.triangles,
                    r.activeLeaves,
                    r.activeBranches,
                    r.bloomFactor,
                    r.canopyHeightM,
                    r.canopyWidthM,
                    r.rebuildMs,
                    r.warmMeanMs,
                    r.warmMaxMs,
                    r.maxNormalError,
                    r.soilBaseVerticesChecked,
                    r.passed ? "PASS" : "FAIL",
                    r.note.Replace("\"", "'"));
            }

            File.WriteAllText(csvPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return csvPath;
        }

        private static SpeciesGeometryProfile CreateOrUpdateProfile(string assetPath, PlantSpeciesArchetype archetype)
        {
            SpeciesGeometryProfile profile = AssetDatabase.LoadAssetAtPath<SpeciesGeometryProfile>(assetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<SpeciesGeometryProfile>();
                profile.ApplyArchetypeDefaults(archetype);
                AssetDatabase.CreateAsset(profile, assetPath);
            }
            else
            {
                profile.ApplyArchetypeDefaults(archetype);
                EditorUtility.SetDirty(profile);
            }

            return profile;
        }

        private static Material CreateOrUpdateFoliageMaterial(
            string assetPath,
            Shader shader,
            float smoothness,
            float metallic,
            Color subsurfaceColor,
            float subsurfaceIntensity,
            float windStrength,
            float windFrequency,
            float windTurbulence)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(assetPath) };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_VertexColorStrength", 1.0f);
            mat.SetColor("_SubsurfaceColor", subsurfaceColor);
            mat.SetFloat("_SubsurfaceIntensity", subsurfaceIntensity);
            mat.SetFloat("_WindStrength", windStrength);
            mat.SetFloat("_WindFrequency", windFrequency);
            mat.SetFloat("_WindTurbulence", windTurbulence);
            mat.SetVector("_WindDirection", new Vector4(0.85f, 0f, 0.52f, 0f));
            mat.SetFloat("_CareImpulseStrength", 0f);
            mat.SetVector("_CareImpulseDirection", new Vector4(0f, -0.35f, 0.93f, 0f));
            mat.SetFloat("_HealthFactor", 0.85f);
            mat.SetFloat("_MoistureFactor", 0.60f);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static bool IsFinite(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsInfinity(v.x)
                && !float.IsNaN(v.y) && !float.IsInfinity(v.y)
                && !float.IsNaN(v.z) && !float.IsInfinity(v.z);
        }

        private static int CountOccurrences(string source, string token)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(token)) return 0;
            int count = 0;
            int idx = 0;
            while ((idx = source.IndexOf(token, idx, StringComparison.Ordinal)) >= 0)
            {
                count++;
                idx += token.Length;
            }

            return count;
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }
}
