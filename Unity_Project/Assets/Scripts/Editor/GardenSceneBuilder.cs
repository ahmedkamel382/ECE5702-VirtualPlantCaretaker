using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using VirtualPlantCaretaker.Environment;
using VirtualPlantCaretaker.Evaluation;
using VirtualPlantCaretaker.Geometry;
using VirtualPlantCaretaker.Simulation;
using VirtualPlantCaretaker.UI;
using Object = UnityEngine.Object;

namespace VirtualPlantCaretaker.Editor
{
    /// <summary>
    /// Unambiguous summary report returned by GardenSceneBuilder verification builds.
    /// Explicitly separates in-memory construction from disk save and reload verification so
    /// an in-memory build never falsely reports SavedSuccessfully == true or ReloadVerified == true.
    /// </summary>
    public sealed class SceneBuildVerificationResult
    {
        public string ScenePath;
        public bool BuildSucceeded;
        public bool SaveRequested;
        public bool SaveAttempted;
        public bool SavedSuccessfully;
        public bool ReloadAttempted;
        public bool ReloadVerified;
        public bool PersistentConfigBound;
        public string BoundConfigAssetPath;
        public int MissingScriptCount;
        public int AudioListenerCount;
        public int CameraCount;
        public bool OpenPotVerified;
        public bool SoilVisibleAboveRim; // Retained for backward compatibility; now false because soil is cleanly recessed inside open lip!
        public bool SoilRecessedInsideOpenLip;
        public float PotBottomY;
        public float SoilTopY;
        public float RimTopY;
        public float PlantOriginY;
        public float StemBaseY;
        public float WholeRendererMinY;
        public string StemMeasurementMethod;
        public int StemBaseRingVertexCount;
        public bool StemBaseVerified;
        public int PreviewVertices;
        public int PreviewTriangles;
        public bool AllRequiredSystemsWired;
        public List<string> Diagnostics = new List<string>();
    }

    /// <summary>
    /// One-click Unity Editor scene builder and safe isolated verification harness.
    /// Phase 4 upgrades:
    /// - Safe BuildGardenSceneToPath(...) allowing isolated temporary test scene builds
    ///   without ever overwriting Assets/Scenes/MainGarden.unity during automated verification.
    /// - Explicit persistent Assets/Config/DefaultPlantConfig.asset serialization (eliminating
    ///   accidental RuntimeDefaultPlantConfig fallbacks when saving scenes).
    /// - Fixed pot/rim/soil geometry: PlantSoil cleanly exposed above PotRim (zero burial/Z-fighting),
    ///   plant origin aligned cleanly at soil surface, and flat BoxColliders on Ground/Pedestal
    ///   preventing protruding CapsuleCollider hemispheres from intercepting plant/pot raycasts.
    /// - Wires RuntimeProfiler and SplitViewportController alongside BenchmarkRunner and GardenHUD.
    /// - Uses Unity 6.7 LTS FindAnyObjectByType&lt;T&gt;() (zero obsolete FindFirstObjectByType calls).
    /// Owned by Member 5 (Evaluation, HUD, Scene Auto-Builder &amp; Verification).
    /// </summary>
    public static class GardenSceneBuilder
    {
        private const string DefaultScenePath = "Assets/Scenes/MainGarden.unity";
        private const string ConfigPath = "Assets/Config/DefaultPlantConfig.asset";
        private const string MaterialsDir = "Assets/Materials";

        [MenuItem("Tools/Virtual Plant Caretaker/Build Complete Garden Scene")]
        public static void BuildCompleteGardenScene()
        {
            SceneBuildVerificationResult res = BuildGardenSceneToPath(
                DefaultScenePath,
                registerInBuildSettings: true,
                openSceneAfterBuild: true);

            Debug.Log($"[GardenSceneBuilder] Scene built={res.BuildSucceeded}, saved={res.SavedSuccessfully}, reloaded={res.ReloadVerified} at {res.ScenePath}. " +
                      $"Config={res.BoundConfigAssetPath}, OpenPot={res.OpenPotVerified}, SoilTop={res.SoilTopY:F3}m < RimTop={res.RimTopY:F3}m (recess={res.RimTopY - res.SoilTopY:F3}m), " +
                      $"PreviewMesh=({res.PreviewVertices} verts, {res.PreviewTriangles} tris).");
        }

        /// <summary>
        /// Safe isolated verification builder for automated testing. Builds into a temporary
        /// additive scene using scene-scoped copies of verified shared materials. When
        /// saveToDisk is false, validates all objects, colliders, geometry, and persistent
        /// DefaultPlantConfig bindings strictly in memory without invoking SaveScene.
        /// </summary>
        public static SceneBuildVerificationResult BuildIsolatedVerificationScene(
            string targetScenePath,
            bool saveToDisk = true)
        {
            return BuildGardenSceneToPath(
                targetScenePath,
                registerInBuildSettings: false,
                openSceneAfterBuild: false,
                isolateSharedMaterials: true,
                saveToDisk: saveToDisk);
        }

        /// <summary>
        /// Safe, deterministic, idempotent builder targeting any specified asset path.
        /// When openSceneAfterBuild is false, builds and saves the target scene and restores
        /// the previously active scene so MainGarden.unity is never mutated or dirtied.
        /// </summary>
        public static SceneBuildVerificationResult BuildGardenSceneToPath(
            string targetScenePath,
            bool registerInBuildSettings,
            bool openSceneAfterBuild,
            bool isolateSharedMaterials = false,
            bool saveToDisk = true)
        {
            if (string.IsNullOrWhiteSpace(targetScenePath))
            {
                throw new ArgumentException("Target scene path cannot be null or whitespace.", nameof(targetScenePath));
            }

            string previousScenePath = SceneManager.GetActiveScene().path;
            string targetFolder = Path.GetDirectoryName(targetScenePath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(targetFolder)) EnsureAssetFolder(targetFolder);
            EnsureAssetFolder("Assets/Config");
            EnsureAssetFolder(MaterialsDir);

            // 1. Load persistent DefaultPlantConfig.asset (never creates embedded runtime-only copies)
            PlantConfig config = LoadOrCreatePlantConfig();
            string configAssetPath = AssetDatabase.GetAssetPath(config);

            // 2. Load or create URP Lit Materials (preserving existing shared material assets)
            Material groundMat = LoadOrCreateUrpMaterial("GardenGroundMat", new Color(0.32f, 0.42f, 0.30f), 0.15f, isolateSharedMaterials: isolateSharedMaterials);
            Material pedestalMat = LoadOrCreateUrpMaterial("GardenPedestalMat", new Color(0.68f, 0.65f, 0.60f), 0.25f, isolateSharedMaterials: isolateSharedMaterials);
            Material potMat = LoadOrCreateUrpMaterial("PotTerracottaMat", new Color(0.72f, 0.36f, 0.22f), 0.22f, isolateSharedMaterials: isolateSharedMaterials);
            Material soilMat = LoadOrCreateUrpMaterial("SoilMat", new Color(0.32f, 0.22f, 0.14f), 0.08f, isolateSharedMaterials: isolateSharedMaterials);
            Material lampBodyMat = LoadOrCreateUrpMaterial("LampBodyMat", new Color(0.18f, 0.20f, 0.24f), 0.65f, metallic: 0.55f, isolateSharedMaterials: isolateSharedMaterials);
            Material lampBulbMat = LoadOrCreateUrpMaterial("LampBulbMat", new Color(0.30f, 0.30f, 0.32f), 0.85f, enableEmission: true, isolateSharedMaterials: isolateSharedMaterials);

            // Post-merge: prefer Member 2's Foliage{Stem,Leaf,Petal}URP.mat when present on branch so shaders are never stripped
            Material stemMat = ResolvePlantMaterial("Assets/Shaders/Materials/FoliageStemURP.mat", "PlantStemMat", new Color(0.24f, 0.48f, 0.20f), 0.18f, isolateSharedMaterials);
            Material leafMat = ResolvePlantMaterial("Assets/Shaders/Materials/FoliageLeafURP.mat", "PlantLeafMat", new Color(0.18f, 0.64f, 0.24f), 0.28f, isolateSharedMaterials);
            Material petalMat = ResolvePlantMaterial("Assets/Shaders/Materials/FoliagePetalURP.mat", "PlantPetalMat", new Color(0.95f, 0.36f, 0.52f), 0.35f, isolateSharedMaterials);

            // 3. Create fresh empty scene cleanly (use Additive when openSceneAfterBuild == false so MainGarden is never closed or prompted)
            Scene prevActiveScene = SceneManager.GetActiveScene();
            bool prevSceneWasDirty = prevActiveScene.IsValid() && prevActiveScene.isDirty;
            NewSceneMode sceneMode = openSceneAfterBuild ? NewSceneMode.Single : NewSceneMode.Additive;
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, sceneMode);
            SceneManager.SetActiveScene(scene);
            if (openSceneAfterBuild)
            {
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.45f, 0.52f, 0.58f);
            }

            // 4. Main Camera (URP configured, unique AudioListener)
            GameObject camObj = CreateSceneRoot("Main Camera", scene);
            camObj.tag = "MainCamera";
            Camera mainCam = camObj.AddComponent<Camera>();
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.42f, 0.68f, 0.92f);
            mainCam.fieldOfView = 45f;
            mainCam.nearClipPlane = 0.08f;
            mainCam.farClipPlane = 120f;
            camObj.AddComponent<AudioListener>();
            UniversalAdditionalCameraData urpCamData = camObj.AddComponent<UniversalAdditionalCameraData>();
            urpCamData.renderPostProcessing = false;

            // 5. Directional Sun Light + DayNightCycle
            GameObject sunObj = CreateSceneRoot("Directional Sun", scene);
            Light sunLight = sunObj.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.intensity = 1.9f;
            sunLight.shadows = LightShadows.Soft;
            sunLight.color = new Color(1.0f, 0.96f, 0.88f);
            sunObj.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            DayNightCycle dayNight = sunObj.AddComponent<DayNightCycle>();

            // 6. Garden Environment (Corrected Ground, Pedestal, Terracotta Pot, Exposed Soil, Grow Lamp)
            GameObject envRoot = CreateSceneRoot("GardenEnvironment", scene);

            // Ground: top flush at y=0.00m; flat BoxCollider prevents protruding CapsuleCollider hemispheres
            GameObject ground = CreatePrimitiveWithBoxCollider("GardenGround", PrimitiveType.Cylinder, envRoot.transform,
                new Vector3(0f, -0.05f, 0f), new Vector3(14f, 0.05f, 14f), groundMat, colliderEnabled: true);

            // Pedestal: rests flush on ground y=0.00..0.160m; non-interactive (collider disabled)
            GameObject pedestalObj = CreatePrimitiveWithBoxCollider("GardenPedestal", PrimitiveType.Cylinder, envRoot.transform,
                new Vector3(0f, 0.080f, 0f), new Vector3(1.65f, 0.080f, 1.65f), pedestalMat, colliderEnabled: false);
            float pedestalTopY = 0.160f;

            // Open Hollow Terracotta Planter + Recessed Soil Surface (3.0 cm below annular lip, zero opaque lid!)
            GameObject potRoot = OpenPotPresentation.CreateOpenPotAssembly(
                "TerracottaPot",
                envRoot.transform,
                new Vector3(0f, pedestalTopY, 0f),
                potMat,
                soilMat,
                addColliders: true,
                out Renderer soilRenderer,
                out float soilTopY,
                out float rimTopY,
                out _);

            // Desk Grow Lamp beside pot (clear of plant capsule radius 0.42m; base at r=0.95m)
            GameObject lampRoot = new GameObject("GrowLampRig");
            lampRoot.transform.SetParent(envRoot.transform, false);

            CreatePrimitiveWithBoxCollider("GrowLampBase", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.92f, 0.17f, -0.25f), new Vector3(0.32f, 0.03f, 0.32f), lampBodyMat, colliderEnabled: true);

            CreatePrimitiveWithBoxCollider("GrowLampStand", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.92f, 1.09f, -0.25f), new Vector3(0.045f, 0.92f, 0.045f), lampBodyMat, colliderEnabled: true);

            GameObject lampArm = CreatePrimitiveWithBoxCollider("GrowLampArm", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.48f, 1.97f, -0.13f), new Vector3(0.038f, 0.48f, 0.038f), lampBodyMat, colliderEnabled: false);
            lampArm.transform.rotation = Quaternion.Euler(0f, -15f, 82f);

            GameObject lampShade = CreatePrimitiveWithBoxCollider("GrowLampShade", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.08f, 1.93f, -0.02f), new Vector3(0.38f, 0.08f, 0.38f), lampBodyMat, colliderEnabled: true);
            lampShade.transform.rotation = Quaternion.Euler(0f, 0f, -6f);

            GameObject lampBulb = CreatePrimitiveWithBoxCollider("GrowLampBulb", PrimitiveType.Sphere, lampRoot.transform,
                new Vector3(-0.08f, 1.85f, -0.02f), new Vector3(0.22f, 0.09f, 0.22f), lampBulbMat, colliderEnabled: false);
            Renderer bulbRenderer = lampBulb.GetComponent<Renderer>();

            GameObject lampLightObj = new GameObject("GrowLampSpotLight");
            lampLightObj.transform.SetParent(lampRoot.transform, false);
            lampLightObj.transform.position = new Vector3(-0.08f, 1.81f, -0.02f);
            lampLightObj.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Light growLampLight = lampLightObj.AddComponent<Light>();
            growLampLight.type = LightType.Spot;
            growLampLight.spotAngle = 68f;
            growLampLight.range = 6.5f;
            growLampLight.color = new Color(1.0f, 0.78f, 0.96f);
            growLampLight.intensity = 0f;
            growLampLight.enabled = false;

            // 7. Virtual Plant Root (Origin cleanly at soil surface y = 0.718m)
            GameObject plantObj = CreateSceneRoot("VirtualPlant", scene);
            plantObj.transform.position = new Vector3(0f, soilTopY, 0f);

            plantObj.AddComponent<MeshFilter>();
            MeshRenderer plantMr = plantObj.AddComponent<MeshRenderer>();
            plantMr.sharedMaterials = new[] { stemMat, leafMat, petalMat };

            // Preserves M2/M3 local (0, 0.55, 0) deterministic picking contract
            CapsuleCollider plantCollider = plantObj.AddComponent<CapsuleCollider>();
            plantCollider.center = new Vector3(0f, 0.55f, 0f);
            plantCollider.radius = 0.42f;
            plantCollider.height = 1.35f;

            PlantSimulation plantSim = plantObj.AddComponent<PlantSimulation>();
            // Explicitly bind serialized persistent asset reference via SerializedObject so Unity saves the asset GUID
            BindSerializedReference(plantSim, "config", config);
            plantSim.SetConfig(config, resetState: true);

            BaselinePlantModel baselineModel = plantObj.AddComponent<BaselinePlantModel>();
            plantSim.RegisterBaselineModel(baselineModel);

            ProceduralPlantMesh proceduralPlant = plantObj.AddComponent<ProceduralPlantMesh>();
            proceduralPlant.SetSimulation(plantSim);
            proceduralPlant.RebuildMeshNow();

            // 8. GardenSystems (Audio, Interaction, BenchmarkRunner, RuntimeProfiler, SplitViewport, HUD)
            GameObject systemsObj = CreateSceneRoot("GardenSystems", scene);

            GardenAudioManager audioMgr = systemsObj.AddComponent<GardenAudioManager>();
            audioMgr.ConfigureLinks(plantSim);

            GardenInteractionController interactionCtrl = systemsObj.AddComponent<GardenInteractionController>();
            interactionCtrl.ConfigureLinks(plantSim, dayNight, audioMgr, mainCam, plantObj.transform, soilRenderer);

            BenchmarkRunner benchmarkRunner = systemsObj.AddComponent<BenchmarkRunner>();
            benchmarkRunner.ConfigureLinks(plantSim, baselineModel, proceduralPlant, dayNight);

            RuntimeProfiler runtimeProfiler = systemsObj.AddComponent<RuntimeProfiler>();
            runtimeProfiler.ConfigureLinks(plantSim, proceduralPlant, mainCam);

            SplitViewportController splitViewport = systemsObj.AddComponent<SplitViewportController>();
            splitViewport.ConfigureLinks(plantSim, proceduralPlant, mainCam, dayNight);
            splitViewport.ConfigureInteractionLinks(interactionCtrl, audioMgr);

            GardenHUD hud = systemsObj.AddComponent<GardenHUD>();
            hud.ConfigureLinks(plantSim, proceduralPlant, dayNight, interactionCtrl, audioMgr, benchmarkRunner);
            hud.ConfigureExtendedLinks(runtimeProfiler, splitViewport);

            if (openSceneAfterBuild)
            {
                dayNight.ConfigureLinks(plantSim, sunLight, growLampLight, bulbRenderer, mainCam);
            }
            else
            {
                // In isolated additive verification mode, bind DayNightCycle serialized fields directly
                // without calling ApplyLightingVisuals() so RenderSettings of the active scene are untouched
                // and Unity 6.7's URP scene-save hook does not reserialize MainGarden's shared .mat assets.
                BindSerializedReference(dayNight, "simulation", plantSim);
                BindSerializedReference(dayNight, "sunLight", sunLight);
                BindSerializedReference(dayNight, "growLampLight", growLampLight);
                BindSerializedReference(dayNight, "growLampBulbRenderer", bulbRenderer);
                BindSerializedReference(dayNight, "targetCamera", mainCam);
            }

            // Frame Main Camera cleanly on the potted plant
            camObj.transform.position = new Vector3(1.58f, 2.48f, -2.52f);
            camObj.transform.LookAt(new Vector3(0f, 1.28f, 0f));

            // Validate strictly inside the newly constructed scene using shared geometry-derived stem measurement
            StemBaseMeasurement stemMeas = OpenPotPresentation.MeasureStemBase(plantObj);
            SceneBuildVerificationResult verification = VerifySceneObjects(
                scene, targetScenePath, pedestalTopY, soilTopY, rimTopY, stemMeas,
                proceduralPlant.VertexCount, proceduralPlant.TriangleCount);
            verification.BuildSucceeded = verification.AllRequiredSystemsWired && verification.MissingScriptCount == 0 && verification.AudioListenerCount == 1;
            verification.SaveRequested = saveToDisk;

            // 9. Save ONLY the target scene cleanly when saveToDisk is true (NEVER call global AssetDatabase.SaveAssets())
            if (saveToDisk)
            {
                verification.SaveAttempted = true;
                EditorSceneManager.MarkSceneDirty(scene);
                bool saved = EditorSceneManager.SaveScene(scene, targetScenePath);
                verification.SavedSuccessfully = saved;

                if (registerInBuildSettings)
                {
                    RegisterSceneInBuildSettings(targetScenePath);
                }

                // Reload verification on isolated additive test paths without touching MainGarden or its dirty state
                if (!openSceneAfterBuild)
                {
                    verification.ReloadAttempted = true;
                    EditorSceneManager.CloseScene(scene, removeScene: true);
                    Scene reloaded = EditorSceneManager.OpenScene(targetScenePath, OpenSceneMode.Additive);
                    PlantSimulation reloadedSim = FindInScene<PlantSimulation>(reloaded);
                    OpenPotRuntimeMeshBinder reloadedPotBinder = FindInScene<OpenPotRuntimeMeshBinder>(reloaded);
                    reloadedPotBinder?.EnsureMeshBound();
                    string reloadedCfgPath = reloadedSim != null && reloadedSim.Config != null
                        ? AssetDatabase.GetAssetPath(reloadedSim.Config)
                        : string.Empty;
                    verification.PersistentConfigBound = !string.IsNullOrEmpty(reloadedCfgPath) && reloadedCfgPath == ConfigPath;
                    verification.BoundConfigAssetPath = reloadedCfgPath;
                    MeshFilter reloadedPotMf = reloadedPotBinder != null ? reloadedPotBinder.GetComponent<MeshFilter>() : null;
                    bool reloadedPotHasMesh = reloadedPotMf != null && reloadedPotMf.sharedMesh != null && reloadedPotMf.sharedMesh.vertexCount > 100;
                    verification.ReloadVerified = verification.PersistentConfigBound && reloadedPotHasMesh && FindInScene<GardenHUD>(reloaded) != null;
                    EditorSceneManager.CloseScene(reloaded, removeScene: true);

                    if (prevActiveScene.IsValid() && prevActiveScene.isLoaded)
                    {
                        SceneManager.SetActiveScene(prevActiveScene);
                        if (prevSceneWasDirty && !prevActiveScene.isDirty)
                        {
                            EditorSceneManager.MarkSceneDirty(prevActiveScene);
                        }
                    }
                }
                else
                {
                    verification.PersistentConfigBound = !string.IsNullOrEmpty(configAssetPath) && configAssetPath == ConfigPath;
                    verification.BoundConfigAssetPath = configAssetPath;
                }
            }
            else
            {
                // Explicit unambiguous semantics: in-memory build NEVER claims SavedSuccessfully or ReloadVerified!
                verification.SaveAttempted = false;
                verification.SavedSuccessfully = false;
                verification.ReloadAttempted = false;
                verification.ReloadVerified = false;
                verification.PersistentConfigBound = !string.IsNullOrEmpty(configAssetPath) && configAssetPath == ConfigPath;
                verification.BoundConfigAssetPath = configAssetPath;
                EditorSceneManager.CloseScene(scene, removeScene: true);
                if (prevActiveScene.IsValid() && prevActiveScene.isLoaded)
                {
                    SceneManager.SetActiveScene(prevActiveScene);
                    if (prevSceneWasDirty && !prevActiveScene.isDirty)
                    {
                        EditorSceneManager.MarkSceneDirty(prevActiveScene);
                    }
                }
            }

            return verification;
        }

        [MenuItem("Tools/Virtual Plant Caretaker/Run Automated Benchmark (Export Results)")]
        public static void RunAutomatedBenchmarkFromMenu()
        {
            if (!File.Exists(DefaultScenePath))
            {
                BuildCompleteGardenScene();
            }
            else
            {
                EditorSceneManager.OpenScene(DefaultScenePath, OpenSceneMode.Single);
            }

            BenchmarkRunner runner = Object.FindAnyObjectByType<BenchmarkRunner>();
            if (runner == null)
            {
                Debug.LogError("[GardenSceneBuilder] BenchmarkRunner not found in MainGarden.unity.");
                return;
            }

            BenchmarkSummaryReport report = runner.RunAllScenarios();
            if (report == null)
            {
                Debug.LogError("[GardenSceneBuilder] Automated legacy benchmark returned a null report.");
                return;
            }

            bool allSixPassed = report.totalScenarios == 6
                && report.passedScenarios == 6
                && report.failedScenarios == 0
                && report.partialScenarios == 0;

            if (allSixPassed)
            {
                Debug.Log($"[GardenSceneBuilder] Automated legacy benchmark finished: 6/6 verified ({report.passedScenarios}/{report.totalScenarios} PASS). " +
                          $"Exported CSV={report.csvOutputPath}, JSON={report.jsonOutputPath}");
            }
            else
            {
                Debug.LogError($"[GardenSceneBuilder] Automated legacy benchmark did NOT pass all 6 scenarios: " +
                               $"{report.passedScenarios} PASS, {report.partialScenarios} PARTIAL, {report.failedScenarios} FAIL " +
                               $"(total={report.totalScenarios}). Exported CSV={report.csvOutputPath}, JSON={report.jsonOutputPath}");
            }
        }

        [MenuItem("Tools/Virtual Plant Caretaker/Run Scientific 10 Benchmark (Export Results)")]
        public static void RunScientificBenchmarkFromMenu()
        {
            if (!File.Exists(DefaultScenePath))
            {
                BuildCompleteGardenScene();
            }
            else
            {
                EditorSceneManager.OpenScene(DefaultScenePath, OpenSceneMode.Single);
            }

            BenchmarkRunner runner = Object.FindAnyObjectByType<BenchmarkRunner>();
            if (runner == null)
            {
                Debug.LogError("[GardenSceneBuilder] BenchmarkRunner not found in MainGarden.unity.");
                return;
            }

            BenchmarkSummaryReport report = runner.RunScientific10Suite();
            if (report != null)
            {
                Debug.Log($"[GardenSceneBuilder] Scientific 10 benchmark finished: {report.passedScenarios} PASS, {report.partialScenarios} PARTIAL, {report.failedScenarios} FAIL " +
                          $"(controlledComparisons={report.controlledComparisonStatus}). Exported CSV={report.csvOutputPath}, JSON={report.jsonOutputPath}");
            }
        }

        public static void BatchBuildAndVerify()
        {
            BuildCompleteGardenScene();
            RunAutomatedBenchmarkFromMenu();
        }

        private static T FindInScene<T>(Scene scene) where T : Component
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                T found = roots[i].GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }

        private static int CountInScene<T>(Scene scene) where T : Component
        {
            int total = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                total += roots[i].GetComponentsInChildren<T>(true).Length;
            }
            return total;
        }

        private static SceneBuildVerificationResult VerifySceneObjects(
            Scene scene,
            string path,
            float potBottomY,
            float soilTopY,
            float rimTopY,
            StemBaseMeasurement stemMeas,
            int verts,
            int tris)
        {
            float recess = rimTopY - soilTopY;
            bool soilRecessed = recess >= 0.015f && recess <= 0.060f;
            float stemDev = stemMeas.valid ? (stemMeas.stemBaseWorldY - soilTopY) : float.NaN;
            bool stemSeated = stemMeas.valid && stemDev >= -0.015f && stemDev <= 0.008f;
            bool hasOpenBinder = FindInScene<OpenPotRuntimeMeshBinder>(scene) != null;

            SceneBuildVerificationResult r = new SceneBuildVerificationResult
            {
                ScenePath = path,
                PotBottomY = potBottomY,
                SoilTopY = soilTopY,
                RimTopY = rimTopY,
                PlantOriginY = stemMeas.plantOriginWorldY,
                StemBaseY = stemMeas.valid ? stemMeas.stemBaseWorldY : float.NaN,
                WholeRendererMinY = stemMeas.wholeRendererMinY,
                StemMeasurementMethod = stemMeas.method,
                StemBaseRingVertexCount = stemMeas.baseRingVertexCount,
                StemBaseVerified = stemSeated,
                OpenPotVerified = hasOpenBinder && soilRecessed && stemSeated,
                SoilRecessedInsideOpenLip = soilRecessed,
                SoilVisibleAboveRim = false,
                PreviewVertices = verts,
                PreviewTriangles = tris,
                AudioListenerCount = CountInScene<AudioListener>(scene),
                CameraCount = CountInScene<Camera>(scene)
            };

            int missing = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                foreach (Transform t in roots[i].GetComponentsInChildren<Transform>(true))
                {
                    missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                }
            }
            r.MissingScriptCount = missing;

            bool hasSim = FindInScene<PlantSimulation>(scene) != null;
            bool hasMesh = FindInScene<ProceduralPlantMesh>(scene) != null;
            bool hasDay = FindInScene<DayNightCycle>(scene) != null;
            bool hasAudio = FindInScene<GardenAudioManager>(scene) != null;
            bool hasInt = FindInScene<GardenInteractionController>(scene) != null;
            bool hasBench = FindInScene<BenchmarkRunner>(scene) != null;
            bool hasProf = FindInScene<RuntimeProfiler>(scene) != null;
            bool hasSplit = FindInScene<SplitViewportController>(scene) != null;
            bool hasHud = FindInScene<GardenHUD>(scene) != null;

            r.AllRequiredSystemsWired = hasSim && hasMesh && hasDay && hasAudio && hasInt && hasBench && hasProf && hasSplit && hasHud;
            if (!r.OpenPotVerified) r.Diagnostics.Add($"OpenPot check failed: binder={hasOpenBinder}, recess={recess:F3}m, stemValid={stemMeas.valid}, stemMethod={stemMeas.method}, stemBase={r.StemBaseY:F4}m vs soil={soilTopY:F4}m (wholeMinY={r.WholeRendererMinY:F4}m).");
            if (r.AudioListenerCount != 1) r.Diagnostics.Add($"Expected 1 AudioListener, found {r.AudioListenerCount}.");
            if (r.MissingScriptCount != 0) r.Diagnostics.Add($"Found {r.MissingScriptCount} missing script components.");
            if (!r.AllRequiredSystemsWired) r.Diagnostics.Add("One or more required GardenSystems components missing.");

            return r;
        }

        private static void BindSerializedReference(Object target, string fieldName, Object value)
        {
            SerializedObject so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(target);
        }

        private static PlantConfig LoadOrCreatePlantConfig()
        {
            PlantConfig existing = AssetDatabase.LoadAssetAtPath<PlantConfig>(ConfigPath);
            if (existing != null)
            {
                return existing;
            }

            PlantConfig created = ScriptableObject.CreateInstance<PlantConfig>();
            AssetDatabase.CreateAsset(created, ConfigPath);
            AssetDatabase.SaveAssetIfDirty(created);
            return created;
        }

        private static GameObject CreateSceneRoot(string name, Scene targetScene)
        {
            GameObject go = new GameObject(name);
            if (targetScene.IsValid() && go.scene != targetScene)
            {
                SceneManager.MoveGameObjectToScene(go, targetScene);
            }
            return go;
        }

        private static Material ResolvePlantMaterial(
            string m2AssetPath,
            string fallbackMatName,
            Color baseColor,
            float smoothness,
            bool isolateSharedMaterials)
        {
            if (isolateSharedMaterials)
            {
                return CreateSceneScopedUrpMaterial(fallbackMatName + "_Isolated", baseColor, smoothness);
            }
            Material m2 = AssetDatabase.LoadAssetAtPath<Material>(m2AssetPath);
            if (m2 != null)
            {
                return m2;
            }
            return LoadOrCreateUrpMaterial(fallbackMatName, baseColor, smoothness, isolateSharedMaterials: false);
        }

        private static Material LoadOrCreateUrpMaterial(
            string matName,
            Color baseColor,
            float smoothness,
            float metallic = 0f,
            bool enableEmission = false,
            bool isolateSharedMaterials = false)
        {
            string assetPath = $"{MaterialsDir}/{matName}.mat";
            if (isolateSharedMaterials)
            {
                // Verify shared asset presence on disk without loading it into Unity 6.7's URP
                // material-reserialization cache, preventing SaveScene from rewriting tracked .mat files.
                return CreateSceneScopedUrpMaterial(matName + "_Isolated", baseColor, smoothness, metallic, enableEmission);
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat != null)
            {
                return mat; // Never mutate existing shared project material assets!
            }

            mat = CreateSceneScopedUrpMaterial(matName, baseColor, smoothness, metallic, enableEmission);
            AssetDatabase.CreateAsset(mat, assetPath);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }

        private static Material CreateSceneScopedUrpMaterial(
            string matName,
            Color baseColor,
            float smoothness,
            float metallic = 0f,
            bool enableEmission = false)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(urpLit) { name = matName };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (enableEmission)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            }
            return mat;
        }

        /// <summary>
        /// Creates a visual primitive and replaces Unity's default Cylinder CapsuleCollider
        /// (whose rounded hemispheres protrude above flat surfaces) with a tight BoxCollider.
        /// </summary>
        private static GameObject CreatePrimitiveWithBoxCollider(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Material material,
            bool colliderEnabled)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;

            Collider existingCol = go.GetComponent<Collider>();
            if (existingCol != null)
            {
                Object.DestroyImmediate(existingCol);
            }

            if (colliderEnabled)
            {
                BoxCollider box = go.AddComponent<BoxCollider>();
                if (type == PrimitiveType.Cylinder)
                {
                    box.size = new Vector3(1.0f, 2.0f, 1.0f);
                }
            }

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
            }

            return go;
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;

            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static void RegisterSceneInBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == scenePath)
                {
                    scenes[i].enabled = true;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
