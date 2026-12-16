using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Evaluation
{
    /// <summary>
    /// Toggleable Fixed/Unregulated Baseline Model for controlled evaluation against the
    /// Proposed coupled differential model. Uses constant linear decay rates without
    /// light-canopy evapotranspiration coupling, ignores overwatering/root-rot toxicity
    /// and nutrient leaching, and applies uncoupled linear growth.
    /// Owned by Member 4 (Baseline Mode &amp; Automated Benchmark Harness).
    /// </summary>
    public class BaselinePlantModel : MonoBehaviour, IPlantDynamicsModel
    {
        [Header("Fixed Unregulated Baseline Constants")]
        [SerializeField] private float fixedMoistureDrainRate = 0.0028f;
        [SerializeField] private float fixedNutrientDrainRate = 0.0018f;
        [SerializeField] private float fixedLinearGrowthRate = 0.0062f;
        [SerializeField] private float fixedHealthDriftRate = 0.0045f;

        public string ModelName => "Baseline Fixed/Unregulated Model";

        private void Awake()
        {
            PlantSimulation sim = GetComponent<PlantSimulation>();
            if (sim != null)
            {
                sim.RegisterBaselineModel(this);
            }
        }

        public void Step(
            PlantConfig config,
            float dt,
            float targetLight,
            ref float moisture,
            ref float light,
            ref float nutrients,
            ref float health,
            ref float growth)
        {
            // Uncoupled direct light assignment (no biological adaptation inertia)
            light = Mathf.Clamp01(targetLight);

            // Constant linear resource decay (ignores solar intensity, canopy size, and leaching)
            moisture = Mathf.Clamp01(moisture - fixedMoistureDrainRate * dt);
            nutrients = Mathf.Clamp01(nutrients - fixedNutrientDrainRate * dt);

            // Naive additive health model: only reacts to severe dryness; completely ignores
            // overwatering toxicity, low-light stress, and coupled stress amplification.
            if (moisture < 0.08f)
            {
                health = Mathf.Clamp01(health - fixedHealthDriftRate * 1.5f * dt);
            }
            else
            {
                health = Mathf.Clamp01(health + fixedHealthDriftRate * 0.65f * dt);
            }

            // Uncoupled additive growth: ignores Liebig minimum limiting factor & saturation
            float naiveDrive = Mathf.Clamp01((moisture + nutrients + 0.5f) / 2.5f);
            float maxG = config != null ? config.maxGrowth : 1.25f;
            growth = Mathf.Clamp(growth + fixedLinearGrowthRate * naiveDrive * dt, 0f, maxG);
        }
    }
}
