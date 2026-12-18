using UnityEditor;
using UnityEngine;

namespace VirtualPlantCaretaker.Simulation.EditorTools
{
    public static class SpeciesConfigCreator
    {
        [MenuItem("Tools/Virtual Plant Caretaker/M1/Create Species Configs")]
        public static void CreateAll()
        {
            Make("HerbConfig", c =>
            {
                c.speciesName = "Sunburst Herb";
                c.speciesArchetype = "SunburstHerb";
                c.baseGrowthRate = 0.0105f;
            });

            Make("SucculentConfig", c =>
            {
                c.speciesName = "Desert Succulent";
                c.speciesArchetype = "DesertSucculent";
                c.initialMoisture = 0.30f; c.initialLight = 0.80f; c.initialNutrients = 0.55f;
                c.baseGrowthRate = 0.0060f;
                c.moistureEvaporationRate = 0.0022f;
                c.nutrientConsumptionRate = 0.0014f;
                c.moistureOptimalMin = 0.12f; c.moistureOptimalMax = 0.55f;
                c.moistureCriticalLow = 0.06f; c.moistureOverwaterThreshold = 0.75f;
                c.overwaterDecayMultiplier = 3.0f;
                c.lightOptimalMin = 0.55f; c.lightOptimalMax = 1.0f; c.lightCriticalLow = 0.30f;
                c.waterMoistureDelta = 0.20f;
            });

            Make("OrchidConfig", c =>
            {
                c.speciesName = "Shade Orchid";
                c.speciesArchetype = "ShadeOrchid";
                c.initialMoisture = 0.65f; c.initialLight = 0.50f;
                c.baseGrowthRate = 0.0072f;
                c.moistureEvaporationRate = 0.0050f;
                c.moistureOptimalMin = 0.50f; c.moistureOptimalMax = 0.85f;
                c.moistureCriticalLow = 0.30f; c.moistureOverwaterThreshold = 0.92f;
                c.lightOptimalMin = 0.25f; c.lightOptimalMax = 0.85f; c.lightCriticalLow = 0.12f;
                c.lightScorchThreshold = 0.85f;
                c.lightScorchDelaySeconds = 6f;
                c.lightScorchDecayMultiplier = 1.2f;
                c.buddingGrowthThreshold = 0.50f;
                c.bloomingGrowthThreshold = 0.75f;
            });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Species configs created in Assets/Config");
        }

        private static void Make(string assetName, System.Action<PlantConfig> setup)
        {
            string path = "Assets/Config/" + assetName + ".asset";
            PlantConfig cfg = AssetDatabase.LoadAssetAtPath<PlantConfig>(path);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<PlantConfig>();
                AssetDatabase.CreateAsset(cfg, path);
            }
            setup(cfg);
            EditorUtility.SetDirty(cfg);
        }
    }
}