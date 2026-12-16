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

namespace VirtualPlantCaretaker.Editor
{
    /// <summary>
    /// One-click Unity Editor scene builder and offline benchmark runner.
    /// Automatically creates and wires the URP garden environment, terracotta pot, soil,
    /// grow lamp, directional sun, procedural plant, interaction controller, audio manager,
    /// benchmark harness, and HUD into Assets/Scenes/MainGarden.unity and Build Settings.
    /// Owned by Member 5 (HUD, Scene Auto-Builder &amp; Verification).
    /// </summary>
    public static class GardenSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/MainGarden.unity";
        private const string ConfigPath = "Assets/Config/DefaultPlantConfig.asset";
        private const string MaterialsDir = "Assets/Materials";

        [MenuItem("Tools/Virtual Plant Caretaker/Build Complete Garden Scene")]
        public static void BuildCompleteGardenScene()
        {
            EnsureAssetFolder("Assets/Scenes");
            EnsureAssetFolder("Assets/Config");
            EnsureAssetFolder(MaterialsDir);

            // 1. Create or load PlantConfig ScriptableObject
            PlantConfig config = LoadOrCreatePlantConfig();

            // 2. Create URP Lit Materials
            Material groundMat = LoadOrCreateUrpMaterial("GardenGroundMat", new Color(0.32f, 0.42f, 0.30f), 0.15f);
            Material pedestalMat = LoadOrCreateUrpMaterial("GardenPedestalMat", new Color(0.68f, 0.65f, 0.60f), 0.25f);
            Material potMat = LoadOrCreateUrpMaterial("PotTerracottaMat", new Color(0.72f, 0.36f, 0.22f), 0.22f);
            Material soilMat = LoadOrCreateUrpMaterial("SoilMat", new Color(0.32f, 0.22f, 0.14f), 0.08f);
            Material lampBodyMat = LoadOrCreateUrpMaterial("LampBodyMat", new Color(0.18f, 0.20f, 0.24f), 0.65f, metallic: 0.55f);
            Material lampBulbMat = LoadOrCreateUrpMaterial("LampBulbMat", new Color(0.30f, 0.30f, 0.32f), 0.85f, enableEmission: true);

            Material stemMat = LoadOrCreateUrpMaterial("PlantStemMat", new Color(0.24f, 0.48f, 0.20f), 0.18f);
            Material leafMat = LoadOrCreateUrpMaterial("PlantLeafMat", new Color(0.18f, 0.64f, 0.24f), 0.28f);
            Material petalMat = LoadOrCreateUrpMaterial("PlantPetalMat", new Color(0.95f, 0.36f, 0.52f), 0.35f);

            // 3. Create fresh scene
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.52f, 0.58f);

            // 4. Main Camera (URP configured)
            GameObject camObj = new GameObject("Main Camera");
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
            GameObject sunObj = new GameObject("Directional Sun");
            Light sunLight = sunObj.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.intensity = 1.9f;
            sunLight.shadows = LightShadows.Soft;
            sunLight.color = new Color(1.0f, 0.96f, 0.88f);
            sunObj.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            DayNightCycle dayNight = sunObj.AddComponent<DayNightCycle>();

            // 6. Garden Environment (Ground, Pedestal, Terracotta Pot, Soil, Grow Lamp)
            GameObject envRoot = new GameObject("GardenEnvironment");

            GameObject ground = CreatePrimitive("GardenGround", PrimitiveType.Cylinder, envRoot.transform,
                new Vector3(0f, -0.10f, 0f), new Vector3(14f, 0.10f, 14f), groundMat);
            ground.GetComponent<Collider>().enabled = true;

            CreatePrimitive("GardenPedestal", PrimitiveType.Cylinder, envRoot.transform,
                new Vector3(0f, 0.08f, 0f), new Vector3(1.65f, 0.08f, 1.65f), pedestalMat);

            // Terracotta Pot body & rim
            GameObject potRoot = new GameObject("TerracottaPot");
            potRoot.transform.SetParent(envRoot.transform, false);

            CreatePrimitive("PotBody", PrimitiveType.Cylinder, potRoot.transform,
                new Vector3(0f, 0.42f, 0f), new Vector3(0.82f, 0.28f, 0.82f), potMat);

            CreatePrimitive("PotRim", PrimitiveType.Cylinder, potRoot.transform,
                new Vector3(0f, 0.69f, 0f), new Vector3(0.92f, 0.055f, 0.92f), potMat);

            GameObject soilObj = CreatePrimitive("PlantSoil", PrimitiveType.Cylinder, potRoot.transform,
                new Vector3(0f, 0.71f, 0f), new Vector3(0.79f, 0.03f, 0.79f), soilMat);
            Renderer soilRenderer = soilObj.GetComponent<Renderer>();

            // Sleek Desk Grow Lamp beside pot
            GameObject lampRoot = new GameObject("GrowLampRig");
            lampRoot.transform.SetParent(envRoot.transform, false);

            CreatePrimitive("GrowLampBase", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.92f, 0.18f, -0.25f), new Vector3(0.32f, 0.03f, 0.32f), lampBodyMat);

            CreatePrimitive("GrowLampStand", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.92f, 1.10f, -0.25f), new Vector3(0.045f, 0.92f, 0.045f), lampBodyMat);

            GameObject lampArm = CreatePrimitive("GrowLampArm", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.48f, 1.98f, -0.13f), new Vector3(0.038f, 0.48f, 0.038f), lampBodyMat);
            lampArm.transform.rotation = Quaternion.Euler(0f, -15f, 82f);

            GameObject lampShade = CreatePrimitive("GrowLampShade", PrimitiveType.Cylinder, lampRoot.transform,
                new Vector3(-0.08f, 1.94f, -0.02f), new Vector3(0.38f, 0.08f, 0.38f), lampBodyMat);
            lampShade.transform.rotation = Quaternion.Euler(0f, 0f, -6f);

            GameObject lampBulb = CreatePrimitive("GrowLampBulb", PrimitiveType.Sphere, lampRoot.transform,
                new Vector3(-0.08f, 1.86f, -0.02f), new Vector3(0.22f, 0.09f, 0.22f), lampBulbMat);
            Renderer bulbRenderer = lampBulb.GetComponent<Renderer>();

            GameObject lampLightObj = new GameObject("GrowLampSpotLight");
            lampLightObj.transform.SetParent(lampRoot.transform, false);
            lampLightObj.transform.position = new Vector3(-0.08f, 1.82f, -0.02f);
            lampLightObj.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Light growLampLight = lampLightObj.AddComponent<Light>();
            growLampLight.type = LightType.Spot;
            growLampLight.spotAngle = 68f;
            growLampLight.range = 6.5f;
            growLampLight.color = new Color(1.0f, 0.78f, 0.96f);
            growLampLight.intensity = 0f;
            growLampLight.enabled = false;

            // 7. Virtual Plant Root (Simulation + Baseline + Procedural 3D Mesh + Collider)
            GameObject plantObj = new GameObject("VirtualPlant");
            plantObj.transform.position = new Vector3(0f, 0.73f, 0f);

            plantObj.AddComponent<MeshFilter>();
            MeshRenderer plantMr = plantObj.AddComponent<MeshRenderer>();
            plantMr.sharedMaterials = new[] { stemMat, leafMat, petalMat };

            CapsuleCollider plantCollider = plantObj.AddComponent<CapsuleCollider>();
            plantCollider.center = new Vector3(0f, 0.55f, 0f);
            plantCollider.radius = 0.42f;
            plantCollider.height = 1.35f;

            PlantSimulation plantSim = plantObj.AddComponent<PlantSimulation>();
            plantSim.SetConfig(config, resetState: true);

            BaselinePlantModel baselineModel = plantObj.AddComponent<BaselinePlantModel>();
            plantSim.RegisterBaselineModel(baselineModel);

            ProceduralPlantMesh proceduralPlant = plantObj.AddComponent<ProceduralPlantMesh>();
            proceduralPlant.SetSimulation(plantSim);
            proceduralPlant.RebuildMeshNow();

            // 8. Controllers, Spatial Audio, Benchmark Harness & Runtime HUD
            GameObject systemsObj = new GameObject("GardenSystems");

            GardenAudioManager audioMgr = systemsObj.AddComponent<GardenAudioManager>();
            audioMgr.ConfigureLinks(plantSim);

            GardenInteractionController interactionCtrl = systemsObj.AddComponent<GardenInteractionController>();
            interactionCtrl.ConfigureLinks(plantSim, dayNight, audioMgr, mainCam, plantObj.transform, soilRenderer);

            BenchmarkRunner benchmarkRunner = systemsObj.AddComponent<BenchmarkRunner>();
            benchmarkRunner.ConfigureLinks(plantSim, baselineModel, proceduralPlant, dayNight);

            GardenHUD hud = systemsObj.AddComponent<GardenHUD>();
            hud.ConfigureLinks(plantSim, proceduralPlant, dayNight, interactionCtrl, audioMgr, benchmarkRunner);

            dayNight.ConfigureLinks(plantSim, sunLight, growLampLight, bulbRenderer, mainCam);

            // Frame Main Camera cleanly on the potted plant
            camObj.transform.position = new Vector3(1.58f, 2.48f, -2.52f);
            camObj.transform.LookAt(new Vector3(0f, 1.28f, 0f));

            // 9. Save scene & register in Build Settings
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterSceneInBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[GardenSceneBuilder] Scene built and saved={saved} at {ScenePath}. " +
                      $"Procedural preview mesh generated ({proceduralPlant.VertexCount} verts, {proceduralPlant.TriangleCount} tris).");
        }

        [MenuItem("Tools/Virtual Plant Caretaker/Run Automated Benchmark (Export Results)")]
        public static void RunAutomatedBenchmarkFromMenu()
        {
            if (!File.Exists(ScenePath))
            {
                BuildCompleteGardenScene();
            }
            else
            {
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            BenchmarkRunner runner = Object.FindAnyObjectByType<BenchmarkRunner>();
            if (runner == null)
            {
                Debug.LogError("[GardenSceneBuilder] BenchmarkRunner not found in MainGarden.unity.");
                return;
            }

            BenchmarkSummaryReport report = runner.RunAllScenarios();
            if (report != null)
            {
                Debug.Log($"[GardenSceneBuilder] Offline benchmark finished: {report.passedScenarios}/{report.totalScenarios} passed. " +
                          $"Exported CSV={report.csvOutputPath}, JSON={report.jsonOutputPath}");
            }
        }

        /// <summary>
        /// Batchmode entry point invoked via -executeMethod to build MainGarden.unity and run the benchmark verification.
        /// </summary>
        public static void BatchBuildAndVerify()
        {
            BuildCompleteGardenScene();
            RunAutomatedBenchmarkFromMenu();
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
            AssetDatabase.SaveAssets();
            return created;
        }

        private static Material LoadOrCreateUrpMaterial(
            string matName,
            Color baseColor,
            float smoothness,
            float metallic = 0f,
            bool enableEmission = false)
        {
            string assetPath = $"{MaterialsDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (mat == null)
            {
                mat = new Material(urpLit) { name = matName };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (urpLit != null && mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (enableEmission && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject CreatePrimitive(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && material != null)
            {
                r.sharedMaterial = material;
            }
            return go;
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
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static void RegisterSceneInBuildSettings(string sceneAssetPath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>();
            scenes.Add(new EditorBuildSettingsScene(sceneAssetPath, true));

            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].path != sceneAssetPath)
                {
                    scenes.Add(existing[i]);
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
