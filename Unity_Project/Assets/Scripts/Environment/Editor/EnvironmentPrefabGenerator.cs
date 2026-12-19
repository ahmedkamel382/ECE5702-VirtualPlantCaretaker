using System.IO;
using UnityEditor;
using UnityEngine;

namespace VirtualPlantCaretaker.Environment.Editor
{
    /// <summary>
    /// Editor utility that generates 100% original procedural PBR textures, URP Lit materials,
    /// and reusable Environment prefabs under Assets/Prefabs/Environment/ without editing
    /// Assets/Scenes/MainGarden.unity directly.
    /// Owned by Member 4 (Dynamic Environment, Day/Night URP Lighting, Soil Wetness &amp; 3D Spatial Audio).
    /// </summary>
    public static class EnvironmentPrefabGenerator
    {
        private const string PrefabsRoot = "Assets/Prefabs/Environment";
        private const string TexturesRoot = "Assets/Prefabs/Environment/Textures";
        private const string MaterialsRoot = "Assets/Prefabs/Environment/Materials";
        private const int TextureSize = 256;

        [MenuItem("Tools/Virtual Plant Caretaker/Member 4/Generate Environment Prefabs & PBR Assets")]
        public static void GenerateAllAssetsMenu()
        {
            GenerateAllAssets();
        }

        /// <summary>
        /// Batchmode entry point invoked via -executeMethod to build Member 4 prefabs cleanly.
        /// </summary>
        public static void GenerateAllAssetsBatch()
        {
            GenerateAllAssets();
        }

        public static void GenerateAllAssets()
        {
            EnsureAssetFolder("Assets/Prefabs");
            EnsureAssetFolder(PrefabsRoot);
            EnsureAssetFolder(TexturesRoot);
            EnsureAssetFolder(MaterialsRoot);

            // 1. Procedural seamless textures (100% original, zero external dependencies)
            Texture2D woodTex = SaveProceduralTexture("Proc_WeatheredWood_Albedo.png", GenerateWoodTexture(TextureSize));
            Texture2D clayTex = SaveProceduralTexture("Proc_TerracottaClay_Albedo.png", GenerateTerracottaTexture(TextureSize));
            Texture2D soilTex = SaveProceduralTexture("Proc_OrganicSoil_Albedo.png", GenerateSoilTexture(TextureSize));
            Texture2D stoneTex = SaveProceduralTexture("Proc_GreenhouseStone_Albedo.png", GenerateStoneTexture(TextureSize));

            // 2. URP Lit PBR Materials
            Material woodMat = CreateOrUpdateUrpMaterial("Env_GreenhouseWood", Color.white, woodTex, smoothness: 0.24f, metallic: 0.0f);
            Material clayMat = CreateOrUpdateUrpMaterial("Env_TerracottaClay", Color.white, clayTex, smoothness: 0.26f, metallic: 0.0f);
            Material soilMat = CreateOrUpdateUrpMaterial("Env_PottingSoil", new Color(0.85f, 0.78f, 0.72f), soilTex, smoothness: 0.14f, metallic: 0.0f);
            Material stoneMat = CreateOrUpdateUrpMaterial("Env_GreenhouseStone", Color.white, stoneTex, smoothness: 0.18f, metallic: 0.0f);
            Material lampMetalMat = CreateOrUpdateUrpMaterial("Env_GrowLampMetal", new Color(0.17f, 0.19f, 0.23f), null, smoothness: 0.68f, metallic: 0.65f);
            Material lampBulbMat = CreateOrUpdateUrpMaterial("Env_GrowLampBulb", new Color(0.30f, 0.30f, 0.33f), null, smoothness: 0.85f, metallic: 0.0f, enableEmission: true);

            // 3. Build & Save Prefabs
            GameObject benchPrefab = BuildGreenhouseBenchPrefab(woodMat, stoneMat);
            GameObject potPrefab = BuildTerracottaPotPrefab(clayMat, soilMat);
            GameObject lampPrefab = BuildGrowLampRigPrefab(lampMetalMat, lampBulbMat);
            BuildGreenhouseEnvironmentRigPrefab(benchPrefab, lampPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[EnvironmentPrefabGenerator] Generated Member 4 procedural PBR textures, URP materials, and 4 environment prefabs under Assets/Prefabs/Environment/.");
        }

        private static GameObject BuildGreenhouseBenchPrefab(Material woodMat, Material stoneMat)
        {
            GameObject root = new GameObject("GreenhouseBench");
            try
            {
                // Stone greenhouse floor plinth
                CreateChildPrimitive("StonePlinth", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, 0.04f, 0f), new Vector3(4.2f, 0.08f, 2.2f), stoneMat);

                // Weathered wooden tabletop (accommodates 1 center plant or 3 side-by-side species)
                CreateChildPrimitive("BenchTop", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, 0.78f, 0f), new Vector3(3.4f, 0.09f, 1.15f), woodMat);

                // Lower storage shelf
                CreateChildPrimitive("BenchLowerShelf", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, 0.28f, 0f), new Vector3(3.1f, 0.06f, 0.92f), woodMat);

                // Four sturdy corner legs
                Vector3[] legPositions =
                {
                    new Vector3(-1.52f, 0.42f, -0.44f),
                    new Vector3( 1.52f, 0.42f, -0.44f),
                    new Vector3(-1.52f, 0.42f,  0.44f),
                    new Vector3( 1.52f, 0.42f,  0.44f)
                };

                for (int i = 0; i < legPositions.Length; i++)
                {
                    CreateChildPrimitive($"BenchLeg_{i + 1}", PrimitiveType.Cube, root.transform,
                        legPositions[i], new Vector3(0.11f, 0.70f, 0.11f), woodMat);
                }

                // Rear greenhouse timber frame rail
                CreateChildPrimitive("BackdropRail", PrimitiveType.Cube, root.transform,
                    new Vector3(0f, 1.55f, 0.56f), new Vector3(3.4f, 0.08f, 0.08f), woodMat);
                CreateChildPrimitive("BackdropPostLeft", PrimitiveType.Cube, root.transform,
                    new Vector3(-1.52f, 1.18f, 0.56f), new Vector3(0.09f, 0.82f, 0.09f), woodMat);
                CreateChildPrimitive("BackdropPostRight", PrimitiveType.Cube, root.transform,
                    new Vector3(1.52f, 1.18f, 0.56f), new Vector3(0.09f, 0.82f, 0.09f), woodMat);

                return SavePrefab(root, $"{PrefabsRoot}/GreenhouseBench.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildTerracottaPotPrefab(Material clayMat, Material soilMat)
        {
            GameObject root = new GameObject("TerracottaPot");
            try
            {
                CreateChildPrimitive("PotSaucer", PrimitiveType.Cylinder, root.transform,
                    new Vector3(0f, 0.03f, 0f), new Vector3(0.86f, 0.03f, 0.86f), clayMat);

                CreateChildPrimitive("PotBody", PrimitiveType.Cylinder, root.transform,
                    new Vector3(0f, 0.30f, 0f), new Vector3(0.76f, 0.25f, 0.76f), clayMat);

                CreateChildPrimitive("PotRim", PrimitiveType.Cylinder, root.transform,
                    new Vector3(0f, 0.56f, 0f), new Vector3(0.86f, 0.055f, 0.86f), clayMat);

                GameObject soilObj = CreateChildPrimitive("PlantSoil", PrimitiveType.Cylinder, root.transform,
                    new Vector3(0f, 0.58f, 0f), new Vector3(0.73f, 0.03f, 0.73f), soilMat);

                SoilWetnessController wetness = soilObj.AddComponent<SoilWetnessController>();
                wetness.ConfigureLinks(null, soilObj.GetComponent<Renderer>());

                return SavePrefab(root, $"{PrefabsRoot}/TerracottaPot.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildGrowLampRigPrefab(Material metalMat, Material bulbMat)
        {
            GameObject root = new GameObject("GrowLampRig");
            try
            {
                CreateChildPrimitive("GrowLampBase", PrimitiveType.Cylinder, root.transform,
                    new Vector3(-0.92f, 0.03f, -0.25f), new Vector3(0.32f, 0.03f, 0.32f), metalMat);

                CreateChildPrimitive("GrowLampStand", PrimitiveType.Cylinder, root.transform,
                    new Vector3(-0.92f, 0.95f, -0.25f), new Vector3(0.045f, 0.92f, 0.045f), metalMat);

                GameObject arm = CreateChildPrimitive("GrowLampArm", PrimitiveType.Cylinder, root.transform,
                    new Vector3(-0.48f, 1.83f, -0.13f), new Vector3(0.038f, 0.48f, 0.038f), metalMat);
                arm.transform.localRotation = Quaternion.Euler(0f, -15f, 82f);

                GameObject shade = CreateChildPrimitive("GrowLampShade", PrimitiveType.Cylinder, root.transform,
                    new Vector3(-0.08f, 1.79f, -0.02f), new Vector3(0.38f, 0.08f, 0.38f), metalMat);
                shade.transform.localRotation = Quaternion.Euler(0f, 0f, -6f);

                CreateChildPrimitive("GrowLampBulb", PrimitiveType.Sphere, root.transform,
                    new Vector3(-0.08f, 1.71f, -0.02f), new Vector3(0.22f, 0.09f, 0.22f), bulbMat);

                GameObject spotObj = new GameObject("GrowLampSpotLight");
                spotObj.transform.SetParent(root.transform, false);
                spotObj.transform.localPosition = new Vector3(-0.08f, 1.67f, -0.02f);
                spotObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Light spot = spotObj.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.spotAngle = 72f;
                spot.range = 7.0f;
                spot.color = new Color(1.0f, 0.78f, 0.96f);
                spot.intensity = 0f;
                spot.enabled = false;

                return SavePrefab(root, $"{PrefabsRoot}/GrowLampRig.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void BuildGreenhouseEnvironmentRigPrefab(GameObject benchPrefab, GameObject lampPrefab)
        {
            GameObject root = new GameObject("GreenhouseEnvironmentRig");
            try
            {
                if (benchPrefab != null)
                {
                    GameObject benchInst = (GameObject)PrefabUtility.InstantiatePrefab(benchPrefab, root.transform);
                    benchInst.transform.localPosition = Vector3.zero;
                }

                if (lampPrefab != null)
                {
                    GameObject lampInst = (GameObject)PrefabUtility.InstantiatePrefab(lampPrefab, root.transform);
                    lampInst.transform.localPosition = new Vector3(0f, 0.825f, 0f);
                }

                // Standardized 3-plant socket anchors on the workbench top (for M5 multi-species integration)
                CreateAnchor(root.transform, "PlantSlot_Left", new Vector3(-1.05f, 0.825f, 0f));
                CreateAnchor(root.transform, "PlantSlot_Center", new Vector3(0.00f, 0.825f, 0f));
                CreateAnchor(root.transform, "PlantSlot_Right", new Vector3(1.05f, 0.825f, 0f));

                // Floating dust motes / sunbeam VFX helper
                GameObject vfxObj = new GameObject("GreenhouseAtmosphereVFX");
                vfxObj.transform.SetParent(root.transform, false);
                vfxObj.AddComponent<GreenhouseAtmosphereVFX>();

                SavePrefab(root, $"{PrefabsRoot}/GreenhouseEnvironmentRig.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void CreateAnchor(Transform parent, string name, Vector3 localPos)
        {
            GameObject anchor = new GameObject(name);
            anchor.transform.SetParent(parent, false);
            anchor.transform.localPosition = localPos;
        }

        private static GameObject CreateChildPrimitive(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null)
            {
                r.sharedMaterial = mat;
            }
            return go;
        }

        private static GameObject SavePrefab(GameObject source, string prefabPath)
        {
            return PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
        }

        private static Material CreateOrUpdateUrpMaterial(
            string matName,
            Color baseColor,
            Texture2D albedoTex,
            float smoothness,
            float metallic,
            bool enableEmission = false)
        {
            string assetPath = $"{MaterialsRoot}/{matName}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = matName };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);
            if (albedoTex != null)
            {
                mat.SetTexture("_BaseMap", albedoTex);
                mat.SetTexture("_MainTex", albedoTex);
            }

            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);

            if (enableEmission)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D SaveProceduralTexture(string fileName, Texture2D tex)
        {
            string assetPath = $"{TexturesRoot}/{fileName}";
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string diskPath = Path.Combine(projectRoot, assetPath);

            byte[] png = tex.EncodeToPNG();
            File.WriteAllBytes(diskPath, png);
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D GenerateWoodTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            Color darkWood = new Color(0.32f, 0.21f, 0.13f);
            Color lightWood = new Color(0.56f, 0.40f, 0.26f);

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float grain = Mathf.Sin((v * 22f + Mathf.PerlinNoise(u * 3.5f, v * 12f) * 2.4f) * Mathf.PI);
                    float fine = Mathf.PerlinNoise(u * 28f, v * 6f) * 0.22f;
                    float plankSeam = Mathf.Abs(Mathf.Repeat(v * 4f, 1f) - 0.5f) > 0.485f ? 0.65f : 1.0f;
                    float t = Mathf.Clamp01(0.5f + 0.35f * grain + fine);
                    pixels[y * size + x] = Color.Lerp(darkWood, lightWood, t) * plankSeam;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateTerracottaTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            Color clayDark = new Color(0.58f, 0.27f, 0.16f);
            Color clayLight = new Color(0.79f, 0.42f, 0.26f);

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float n1 = Mathf.PerlinNoise(u * 8f + 3.1f, v * 8f + 1.7f);
                    float n2 = Mathf.PerlinNoise(u * 32f + 11.4f, v * 32f + 7.2f);
                    float t = Mathf.Clamp01(n1 * 0.72f + n2 * 0.28f);
                    pixels[y * size + x] = Color.Lerp(clayDark, clayLight, t);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateSoilTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            Color soilDark = new Color(0.24f, 0.17f, 0.11f);
            Color soilLight = new Color(0.54f, 0.42f, 0.30f);

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float coarse = Mathf.PerlinNoise(u * 14f + 5.2f, v * 14f + 2.9f);
                    float grit = Mathf.PerlinNoise(u * 54f + 9.7f, v * 54f + 14.3f);
                    float pebble = grit > 0.80f ? 0.16f : 0f;
                    float t = Mathf.Clamp01(coarse * 0.65f + grit * 0.35f + pebble);
                    pixels[y * size + x] = Color.Lerp(soilDark, soilLight, t);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D GenerateStoneTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            Color stoneDark = new Color(0.46f, 0.45f, 0.43f);
            Color stoneLight = new Color(0.68f, 0.66f, 0.62f);

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float n = Mathf.PerlinNoise(u * 10f + 1.3f, v * 10f + 4.8f) * 0.7f
                            + Mathf.PerlinNoise(u * 36f + 8.1f, v * 36f + 2.4f) * 0.3f;
                    float mortarX = Mathf.Abs(Mathf.Repeat(u * 4f, 1f) - 0.5f) > 0.475f ? 0.74f : 1.0f;
                    float mortarY = Mathf.Abs(Mathf.Repeat(v * 4f, 1f) - 0.5f) > 0.475f ? 0.74f : 1.0f;
                    pixels[y * size + x] = Color.Lerp(stoneDark, stoneLight, Mathf.Clamp01(n)) * Mathf.Min(mortarX, mortarY);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folderPath).Replace("\\", "/");
            string name = Path.GetFileName(folderPath);
            if (!AssetDatabase.IsValidFolder(parent))
            {
                EnsureAssetFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
