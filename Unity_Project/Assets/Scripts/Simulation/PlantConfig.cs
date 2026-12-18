using UnityEngine;

namespace VirtualPlantCaretaker.Simulation
{
    /// <summary>
    /// ScriptableObject defining biological parameters, optimal environmental bands,
    /// FSM thresholds, care deltas, species traits, and time-scale presets.
    /// Owned by Member 1 (Plant Physiology Engine).
    /// </summary>
    [CreateAssetMenu(fileName = "DefaultPlantConfig", menuName = "Virtual Plant Caretaker/Plant Config")]
    public class PlantConfig : ScriptableObject
    {
        [Header("Species Identity")]
        public string speciesName = "Sunburst Herb";
        [Tooltip("Must match Member 2's PlantSpeciesArchetype: SunburstHerb, DesertSucculent or ShadeOrchid.")]
        public string speciesArchetype = "SunburstHerb";

        [Header("Initial Conditions")]
        [Range(0f, 1f)] public float initialMoisture = 0.58f;
        [Range(0f, 1f)] public float initialLight = 0.65f;
        [Range(0f, 1f)] public float initialNutrients = 0.62f;
        [Range(0f, 1f)] public float initialHealth = 0.85f;
        [Min(0f)] public float initialGrowth = 0.08f;

        [Header("Continuous Differential Rates (per simulated second)")]
        [Tooltip("Maximum growth rate dG/dt under optimal environmental suitability and full health.")]
        [Min(0f)] public float baseGrowthRate = 0.0085f;

        [Tooltip("Base soil moisture evaporation rate dM/dt before light and canopy coupling.")]
        [Min(0f)] public float moistureEvaporationRate = 0.0042f;

        [Tooltip("Base nutrient consumption rate dN/dt driven by metabolic uptake.")]
        [Min(0f)] public float nutrientConsumptionRate = 0.0024f;

        [Tooltip("Extra nutrient leaching rate when soil is overwatered.")]
        [Min(0f)] public float overwaterNutrientLeachRate = 0.012f;

        [Tooltip("First-order tracking speed for perceived light exposure L(t).")]
        [Min(0.05f)] public float lightAdaptationRate = 1.5f;

        [Tooltip("Health recovery rate dH/dt when all environmental factors are favorable.")]
        [Min(0f)] public float healthRecoveryRate = 0.014f;

        [Tooltip("Base health decay rate dH/dt under environmental stress.")]
        [Min(0f)] public float healthDecayRate = 0.020f;

        [Header("Stress Severity Multipliers")]
        [Min(0f)] public float droughtDecayMultiplier = 1.6f;
        [Min(0f)] public float overwaterDecayMultiplier = 1.45f;
        [Min(0f)] public float lowLightDecayMultiplier = 0.95f;
        [Min(0f)] public float lowNutrientDecayMultiplier = 0.80f;

        [Header("Light Scorch (set threshold above 1 to disable)")]
        [Tooltip("Light level above which leaves start to scorch if it persists.")]
        [Min(0f)] public float lightScorchThreshold = 1.5f;
        [Tooltip("Simulated seconds light must stay above the threshold before scorching starts.")]
        [Min(0f)] public float lightScorchDelaySeconds = 6f;
        [Min(0f)] public float lightScorchDecayMultiplier = 1.2f;

        [Header("Optimal Environmental Bands")]
        [Range(0f, 1f)] public float moistureOptimalMin = 0.35f;
        [Range(0f, 1f)] public float moistureOptimalMax = 0.75f;
        [Range(0f, 1f)] public float moistureCriticalLow = 0.18f;
        [Range(0f, 1f)] public float moistureOverwaterThreshold = 0.86f;

        [Range(0f, 1f)] public float lightOptimalMin = 0.35f;
        [Range(0f, 1f)] public float lightOptimalMax = 0.95f;
        [Range(0f, 1f)] public float lightCriticalLow = 0.16f;

        [Range(0f, 1f)] public float nutrientOptimalMin = 0.30f;
        [Range(0f, 1f)] public float nutrientOptimalMax = 0.85f;
        [Range(0f, 1f)] public float nutrientCriticalLow = 0.14f;

        [Header("Growth & FSM State Thresholds")]
        [Min(0.05f)] public float vegetativeGrowthThreshold = 0.22f;
        [Min(0.10f)] public float buddingGrowthThreshold = 0.55f;
        [Min(0.20f)] public float bloomingGrowthThreshold = 0.85f;
        [Min(0.50f)] public float maxGrowth = 1.25f;

        [Range(0f, 1f)] public float wiltingHealthThreshold = 0.42f;
        [Range(0f, 1f)] public float recoveryHealthThreshold = 0.50f;
        [Range(0f, 1f)] public float dormantHealthThreshold = 0.16f;

        [Tooltip("Hysteresis margin (+/-) applied to FSM thresholds to stop rapid state flicker.")]
        [Range(0f, 0.1f)] public float stateHysteresis = 0.03f;

        [Header("Care Action Impulses")]
        [Range(0.01f, 0.6f)] public float waterMoistureDelta = 0.26f;
        [Range(0.01f, 0.6f)] public float fertilizeNutrientDelta = 0.28f;
        [Range(0.01f, 0.4f)] public float pruneHealthDelta = 0.12f;
        [Range(0f, 0.25f)] public float pruneOverwaterRelief = 0.08f;

        [Header("Numerical Integration")]
        [Tooltip("Maximum sub-step (simulated seconds) so 1x, 10x and 60x stay numerically stable.")]
        [Range(0.005f, 0.25f)] public float maxSubStep = 0.05f;

        [Header("Simulation Time-Scale Multipliers")]
        public float[] timeScalePresets = { 1f, 10f, 60f };

        public static PlantConfig CreateRuntimeDefault()
        {
            PlantConfig cfg = CreateInstance<PlantConfig>();
            cfg.name = "RuntimeDefaultPlantConfig";
            return cfg;
        }

        /// <summary>
        /// Smooth trapezoidal suitability: 1 inside [optMin, optMax], linear decay outside.
        /// </summary>
        public static float EvaluateBandSuitability(float value, float optMin, float optMax, float margin = 0.25f)
        {
            if (value >= optMin && value <= optMax)
            {
                return 1f;
            }

            float safeMargin = Mathf.Max(0.05f, margin);
            if (value < optMin)
            {
                return Mathf.Clamp01(1f - (optMin - value) / safeMargin);
            }

            return Mathf.Clamp01(1f - (value - optMax) / safeMargin);
        }
    }
}