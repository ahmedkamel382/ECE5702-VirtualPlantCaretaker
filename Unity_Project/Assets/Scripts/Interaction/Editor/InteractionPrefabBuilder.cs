using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VirtualPlantCaretaker.Environment;

namespace VirtualPlantCaretaker.Editor
{
    /// <summary>
    /// One-click generator for the Member 3 interaction feedback assets:
    /// procedural URP particle textures/materials, Water/Fertilizer/Prune burst prefabs,
    /// a selection highlight ring prefab, and a combined InteractionFeedbackRig prefab.
    /// Owned by Member 3 (Interactive Care Mechanics, 3D Raycasting, Particle Feedback &amp; Camera Controller).
    /// </summary>
    public static class InteractionPrefabBuilder
    {
        public const string InteractionRoot = "Assets/Prefabs/Interaction";
        public const string TexturesDir = InteractionRoot + "/Textures";
        public const string MaterialsDir = InteractionRoot + "/Materials";

        public const string WaterPrefabPath = InteractionRoot + "/WaterFeedbackVFX.prefab";
        public const string FertilizerPrefabPath = InteractionRoot + "/FertilizerFeedbackVFX.prefab";
        public const string PrunePrefabPath = InteractionRoot + "/PruneFeedbackVFX.prefab";
        public const string SelectionRingPrefabPath = InteractionRoot + "/SelectionHighlightRing.prefab";
        public const string FeedbackRigPrefabPath = InteractionRoot + "/InteractionFeedbackRig.prefab";

        private const string SoftCircleTexturePath = TexturesDir + "/SoftCircleParticle.png";
        private const string SparkleStarTexturePath = TexturesDir + "/SparkleStarParticle.png";
        private const string LeafTexturePath = TexturesDir + "/LeafParticle.png";
        private const string RingGlowTexturePath = TexturesDir + "/InteractionRingGlow.png";

        private const string WaterMaterialPath = MaterialsDir + "/WaterBurstMat.mat";
        private const string FertilizerMaterialPath = MaterialsDir + "/FertilizerBurstMat.mat";
        private const string PruneMaterialPath = MaterialsDir + "/PruneBurstMat.mat";
        private const string RingMaterialPath = MaterialsDir + "/InteractionRingGlowMat.mat";

        [MenuItem("Tools/Virtual Plant Caretaker/Build Interaction Feedback Prefabs")]
        public static void BuildAll()
        {
            EnsureAssetFolder("Assets/Prefabs");
            EnsureAssetFolder(InteractionRoot);
            EnsureAssetFolder(TexturesDir);
            EnsureAssetFolder(MaterialsDir);

            // 1. Procedural textures (persisted as PNG assets so prefabs/materials reference real assets).
            Texture2D softCircle = SaveGeneratedTexture(SoftCircleTexturePath, CareFeedbackVFX.CreateSoftCircleTexture(64));
            Texture2D sparkleStar = SaveGeneratedTexture(SparkleStarTexturePath, CareFeedbackVFX.CreateSparkleStarTexture(64));
            Texture2D leaf = SaveGeneratedTexture(LeafTexturePath, CareFeedbackVFX.CreateLeafTexture(64));
            Texture2D ringGlow = SaveGeneratedTexture(RingGlowTexturePath, CareFeedbackVFX.CreateRingGlowTexture(128));

            // 2. Persistent URP transparent/additive materials.
            Material waterMat = EnsureMaterialAsset(WaterMaterialPath, () => CareFeedbackVFX.CreateParticleMaterial(softCircle, additive: false));
            Material fertilizerMat = EnsureMaterialAsset(FertilizerMaterialPath, () => CareFeedbackVFX.CreateParticleMaterial(sparkleStar, additive: true));
            Material pruneMat = EnsureMaterialAsset(PruneMaterialPath, () => CareFeedbackVFX.CreateParticleMaterial(leaf, additive: false));
            Material ringMat = EnsureMaterialAsset(RingMaterialPath, () => CareFeedbackVFX.CreateRingMaterial(ringGlow));

            // 3. Individual burst prefabs (one-stop assets for VFX tuning / reuse).
            BuildBurstPrefab(WaterPrefabPath, "WaterFeedbackVFX", waterMat,
                (ps, mat) => CareFeedbackVFX.ConfigureWaterBurst(ps, mat));
            BuildBurstPrefab(FertilizerPrefabPath, "FertilizerFeedbackVFX", fertilizerMat,
                (ps, mat) => CareFeedbackVFX.ConfigureFertilizerBurst(ps, mat));
            BuildBurstPrefab(PrunePrefabPath, "PruneFeedbackVFX", pruneMat,
                (ps, mat) => CareFeedbackVFX.ConfigurePruneBurst(ps, mat));

            // 4. Selection highlight ring prefab (flat quad with additive ring-glow texture).
            BuildSelectionRingPrefab(ringMat);

            // 5. Combined feedback rig prefab (CareFeedbackVFX with pre-wired children).
            BuildFeedbackRigPrefab(waterMat, fertilizerMat, pruneMat, ringMat);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[InteractionPrefabBuilder] Interaction feedback assets generated under " + InteractionRoot + " (" +
                      "Water/Fertilizer/Prune burst prefabs, SelectionHighlightRing, InteractionFeedbackRig).");
        }

        [MenuItem("Tools/Virtual Plant Caretaker/Validate Interaction Feedback Prefabs")]
        public static void ValidateFromMenu()
        {
            bool ok = ValidatePrefabs(out string report);
            if (ok)
            {
                Debug.Log("[InteractionPrefabBuilder] Validation PASSED.\n" + report);
            }
            else
            {
                Debug.LogError("[InteractionPrefabBuilder] Validation FAILED.\n" + report);
            }
        }

        public static bool ValidatePrefabs(out string report)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            bool ok = true;

            GameObject waterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WaterPrefabPath);
            GameObject fertilizerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FertilizerPrefabPath);
            GameObject prunePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrunePrefabPath);
            GameObject ringPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SelectionRingPrefabPath);
            GameObject rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FeedbackRigPrefabPath);

            CheckAsset(sb, ref ok, "WaterFeedbackVFX", waterPrefab != null && waterPrefab.GetComponent<ParticleSystem>() != null);
            CheckAsset(sb, ref ok, "FertilizerFeedbackVFX", fertilizerPrefab != null && fertilizerPrefab.GetComponent<ParticleSystem>() != null);
            CheckAsset(sb, ref ok, "PruneFeedbackVFX", prunePrefab != null && prunePrefab.GetComponent<ParticleSystem>() != null);
            CheckAsset(sb, ref ok, "SelectionHighlightRing", ringPrefab != null && ringPrefab.GetComponent<MeshRenderer>() != null);

            if (rigPrefab != null)
            {
                CareFeedbackVFX vfx = rigPrefab.GetComponent<CareFeedbackVFX>();
                Transform rigTransform = rigPrefab.transform;
                int childCount = rigTransform.childCount;
                bool hasAllParticles = vfx != null && vfx.WaterParticles != null && vfx.NutrientParticles != null && vfx.PruneParticles != null;
                bool hasAllRings = vfx != null && vfx.SelectionRingRenderer != null && vfx.HoverRingRenderer != null;
                CheckAsset(sb, ref ok, "InteractionFeedbackRig component+effects", vfx != null && childCount >= 5 && hasAllParticles && hasAllRings);

                if (vfx != null)
                {
                    sb.AppendLine("Rig children=" + childCount +
                                  " waterMaterial=" + (vfx.WaterParticles != null && vfx.WaterParticles.GetComponent<ParticleSystemRenderer>() != null
                                      ? vfx.WaterParticles.GetComponent<ParticleSystemRenderer>().sharedMaterial != null
                                      : false) +
                                  " rings=" + hasAllRings);
                }
            }
            else
            {
                CheckAsset(sb, ref ok, "InteractionFeedbackRig", false);
            }

            report = sb.ToString().TrimEnd();
            return ok;
        }

        private static void CheckAsset(System.Text.StringBuilder sb, ref bool ok, string label, bool condition)
        {
            sb.AppendLine((condition ? "PASS " : "FAIL ") + label);
            if (!condition)
            {
                ok = false;
            }
        }

        private static void BuildBurstPrefab(
            string assetPath,
            string rootName,
            Material material,
            Action<ParticleSystem, Material> configure)
        {
            GameObject root = new GameObject(rootName);
            try
            {
                ParticleSystem ps = root.AddComponent<ParticleSystem>();
                configure(ps, material);
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                PrefabUtility.SaveAsPrefabAsset(root, assetPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildSelectionRingPrefab(Material ringMaterial)
        {
            GameObject root = GameObject.CreatePrimitive(PrimitiveType.Quad);
            try
            {
                root.name = "SelectionHighlightRing";
                RemoveColliderImmediate(root);

                float bandRadius = 0.46f + 0.055f;
                float scale = CareFeedbackVFX.GetRingQuadScale(bandRadius);
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(90f, 0f, 0f));
                root.transform.localScale = new Vector3(scale, scale, scale);

                MeshRenderer renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = ringMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

                PrefabUtility.SaveAsPrefabAsset(root, SelectionRingPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildFeedbackRigPrefab(Material waterMat, Material fertilizerMat, Material pruneMat, Material ringMat)
        {
            GameObject root = new GameObject("InteractionFeedbackRig");
            try
            {
                CareFeedbackVFX vfx = root.AddComponent<CareFeedbackVFX>();

                ParticleSystem water = CreateChildBurst(root.transform, "WaterDropletParticles", waterMat,
                    (ps, mat) => CareFeedbackVFX.ConfigureWaterBurst(ps, mat));
                ParticleSystem fertilizer = CreateChildBurst(root.transform, "NutrientSparkleParticles", fertilizerMat,
                    (ps, mat) => CareFeedbackVFX.ConfigureFertilizerBurst(ps, mat));
                ParticleSystem prune = CreateChildBurst(root.transform, "PruneLeafParticles", pruneMat,
                    (ps, mat) => CareFeedbackVFX.ConfigurePruneBurst(ps, mat));

                Renderer selectionRing = CreateChildRing(root.transform, "SelectionHighlightRing", ringMat, 0.46f + 0.055f);
                Renderer hoverRing = CreateChildRing(root.transform, "HoverHighlightRing", ringMat, 0.46f + 0.012f);

                vfx.ConfigureExternalEffects(water, fertilizer, prune, selectionRing, hoverRing);

                PrefabUtility.SaveAsPrefabAsset(root, FeedbackRigPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static ParticleSystem CreateChildBurst(
            Transform parent,
            string objectName,
            Material material,
            Action<ParticleSystem, Material> configure)
        {
            GameObject child = new GameObject(objectName);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = Vector3.zero;
            child.transform.localRotation = Quaternion.identity;
            child.transform.localScale = Vector3.one;
            ParticleSystem ps = child.AddComponent<ParticleSystem>();
            configure(ps, material);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static Renderer CreateChildRing(Transform parent, string objectName, Material ringMaterial, float bandRadius)
        {
            GameObject child = GameObject.CreatePrimitive(PrimitiveType.Quad);
            child.name = objectName;
            RemoveColliderImmediate(child);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = Vector3.zero;
            child.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float scale = CareFeedbackVFX.GetRingQuadScale(bandRadius);
            child.transform.localScale = new Vector3(scale, scale, scale);

            MeshRenderer renderer = child.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ringMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            return renderer;
        }

        private static void RemoveColliderImmediate(GameObject go)
        {
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                UnityEngine.Object.DestroyImmediate(collider);
            }
        }

        private static Texture2D SaveGeneratedTexture(string assetPath, Texture2D generated)
        {
            try
            {
                byte[] png = generated.EncodeToPNG();
                string fullPath = Path.Combine(GetProjectRoot(), assetPath.Replace('/', Path.DirectorySeparatorChar));
                string directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllBytes(fullPath, png);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(generated);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.anisoLevel = 1;
                importer.maxTextureSize = 128;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material EnsureMaterialAsset(string assetPath, Func<Material> generator)
        {
            Material generated = generator();
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, assetPath);
                return generated;
            }

            EditorUtility.CopySerialized(generated, existing);
            UnityEngine.Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void EnsureAssetFolder(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || assetFolderExists(folderPath))
            {
                return;
            }

            string[] segments = folderPath.Split('/');
            string current = segments[0];
            for (int i = 1; i < segments.Length; i++)
            {
                string next = current + "/" + segments[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, segments[i]);
                }

                current = next;
            }

            AssetDatabase.Refresh();
        }

        private static bool assetFolderExists(string folderPath)
        {
            return AssetDatabase.IsValidFolder(folderPath);
        }

        private static string GetProjectRoot()
        {
            return Path.GetDirectoryName(Application.dataPath) ?? Directory.GetCurrentDirectory();
        }
    }
}
