using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualPlantCaretaker.Simulation
{
    /// <summary>
    /// Discrete botanical lifecycle states driven deterministically by growth G(t) and health H(t).
    /// </summary>
    public enum PlantState
    {
        Seedling = 0,
        Vegetative = 1,
        Budding = 2,
        Blooming = 3,
        Wilting = 4,
        Dormant = 5
    }

    /// <summary>
    /// Immutable snapshot of plant biological state variables at a point in time.
    /// </summary>
    [Serializable]
    public struct PlantStateSnapshot
    {
        public float simulationTime;
        public float moisture;
        public float light;
        public float nutrients;
        public float health;
        public float growth;
        public PlantState state;
    }

    /// <summary>
    /// Deterministic audit entry recorded on every FSM state transition.
    /// </summary>
    [Serializable]
    public struct StateTransitionRecord
    {
        public float simulationTime;
        public PlantState fromState;
        public PlantState toState;
        public string reason;
        public float moisture;
        public float light;
        public float nutrients;
        public float health;
        public float growth;

        public override string ToString()
        {
            return $"[t={simulationTime:F1}s] {fromState} -> {toState} ({reason}) " +
                   $"[M={moisture:F2}, L={light:F2}, N={nutrients:F2}, H={health:F2}, G={growth:F2}]";
        }
    }

    /// <summary>
    /// Pluggable dynamics interface allowing clean runtime toggling between
    /// the Proposed coupled ODE model and an unregulated Baseline model.
    /// </summary>
    public interface IPlantDynamicsModel
    {
        string ModelName { get; }

        void Step(
            PlantConfig config,
            float dt,
            float targetLight,
            ref float moisture,
            ref float light,
            ref float nutrients,
            ref float health,
            ref float growth);
    }

    /// <summary>
    /// Continuous coupled differential/Euler plant biology simulation and deterministic FSM.
    /// Owned by Member 1 (Plant Biology &amp; Environment Model).
    /// </summary>
    public class PlantSimulation : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private PlantConfig config;

        [Header("Runtime Controls")]
        [SerializeField] private float timeScale = 1f;
        [SerializeField] private bool useBaselineMode = false;
        [SerializeField] private bool pauseSimulation = false;

        [Header("Live Biological State (Read-Only)")]
        [SerializeField, Range(0f, 1f)] private float moisture = 0.58f;
        [SerializeField, Range(0f, 1f)] private float lightExposure = 0.65f;
        [SerializeField, Range(0f, 1f)] private float nutrients = 0.62f;
        [SerializeField, Range(0f, 1f)] private float health = 0.85f;
        [SerializeField, Min(0f)] private float growth = 0.08f;
        [SerializeField] private PlantState currentState = PlantState.Seedling;

        private float simulationTime;
        private float targetExternalLight = 0.65f;
        private IPlantDynamicsModel baselineModel;
        private readonly List<StateTransitionRecord> transitionLog = new List<StateTransitionRecord>(64);

        public event Action<StateTransitionRecord> OnStateChanged;
        public event Action<PlantStateSnapshot> OnSimulationTicked;

        public PlantConfig Config => config;
        public float Moisture => moisture;
        public float LightExposure => lightExposure;
        public float Nutrients => nutrients;
        public float Health => health;
        public float Growth => growth;
        public float NormalizedGrowth => config != null && config.maxGrowth > 0f
            ? Mathf.Clamp01(growth / config.maxGrowth)
            : Mathf.Clamp01(growth);
        public PlantState CurrentState => currentState;
        public float SimulationTime => simulationTime;
        public float TimeScale => timeScale;
        public bool UseBaselineMode => useBaselineMode;
        public bool IsPaused => pauseSimulation;
        public float TargetExternalLight => targetExternalLight;
        public IReadOnlyList<StateTransitionRecord> TransitionLog => transitionLog;
        public string ActiveModelName => useBaselineMode && baselineModel != null
            ? baselineModel.ModelName
            : "Proposed Coupled ODE Model";

        private void Awake()
        {
            EnsureConfig();
            ResolveBaselineModel();
            ResetSimulation(applyInitialValues: true);
        }

        private void Update()
        {
            if (pauseSimulation)
            {
                return;
            }

            float dt = Time.deltaTime * Mathf.Max(0f, timeScale);
            if (dt <= 0f)
            {
                return;
            }

            // Sub-step large time-scale ticks (e.g., 60x) to keep explicit Euler integration numerically stable.
            const float maxStep = 0.25f;
            float remaining = dt;
            while (remaining > 0f)
            {
                float step = Mathf.Min(remaining, maxStep);
                StepSimulation(step);
                remaining -= step;
            }
        }

        /// <summary>
        /// Assigns a PlantConfig asset programmatically (used by SceneBuilder and tests).
        /// </summary>
        public void SetConfig(PlantConfig newConfig, bool resetState = false)
        {
            config = newConfig;
            EnsureConfig();
            if (resetState)
            {
                ResetSimulation(true);
            }
        }

        /// <summary>
        /// Registers an IPlantDynamicsModel implementation for Baseline comparisons.
        /// </summary>
        public void RegisterBaselineModel(IPlantDynamicsModel model)
        {
            baselineModel = model;
        }

        /// <summary>
        /// Switches between the Proposed coupled model and the Fixed/Unregulated Baseline model.
        /// </summary>
        public void SetBaselineMode(bool enabled)
        {
            ResolveBaselineModel();
            useBaselineMode = enabled;
        }

        public void SetTimeScale(float newTimeScale)
        {
            timeScale = Mathf.Clamp(newTimeScale, 0f, 120f);
        }

        public void SetPaused(bool paused)
        {
            pauseSimulation = paused;
        }

        public void SetExternalLight(float normalizedLight)
        {
            targetExternalLight = Mathf.Clamp01(normalizedLight);
        }

        /// <summary>
        /// Resets biological variables and transition history to deterministic initial conditions.
        /// </summary>
        public void ResetSimulation(bool applyInitialValues = true)
        {
            EnsureConfig();
            simulationTime = 0f;
            transitionLog.Clear();

            if (applyInitialValues)
            {
                moisture = Mathf.Clamp01(config.initialMoisture);
                lightExposure = Mathf.Clamp01(config.initialLight);
                targetExternalLight = lightExposure;
                nutrients = Mathf.Clamp01(config.initialNutrients);
                health = Mathf.Clamp01(config.initialHealth);
                growth = Mathf.Max(0f, config.initialGrowth);
            }

            currentState = DetermineNextState(currentState, out _);
            OnSimulationTicked?.Invoke(GetSnapshot());
        }

        /// <summary>
        /// Overrides state variables directly for controlled benchmark scenario initialization.
        /// </summary>
        public void ConfigureScenarioState(
            float startMoisture,
            float startLight,
            float startNutrients,
            float startHealth,
            float startGrowth)
        {
            EnsureConfig();
            simulationTime = 0f;
            transitionLog.Clear();
            moisture = Mathf.Clamp01(startMoisture);
            lightExposure = Mathf.Clamp01(startLight);
            targetExternalLight = lightExposure;
            nutrients = Mathf.Clamp01(startNutrients);
            health = Mathf.Clamp01(startHealth);
            growth = Mathf.Max(0f, startGrowth);
            currentState = DetermineNextState(PlantState.Seedling, out _);
            OnSimulationTicked?.Invoke(GetSnapshot());
        }

        /// <summary>
        /// Advances the continuous ODE model and evaluates deterministic FSM transitions by dt seconds.
        /// </summary>
        public void StepSimulation(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            EnsureConfig();
            simulationTime += dt;

            if (useBaselineMode && baselineModel != null)
            {
                baselineModel.Step(
                    config,
                    dt,
                    targetExternalLight,
                    ref moisture,
                    ref lightExposure,
                    ref nutrients,
                    ref health,
                    ref growth);
            }
            else
            {
                StepProposedCoupledModel(dt);
            }

            EvaluateStateTransitions();
            OnSimulationTicked?.Invoke(GetSnapshot());
        }

        /// <summary>
        /// Applies watering care action. Returns true if soil could meaningfully accept water.
        /// </summary>
        public bool ApplyWater(float multiplier = 1f)
        {
            EnsureConfig();
            float delta = config.waterMoistureDelta * Mathf.Max(0.1f, multiplier);
            bool wasAlreadySaturated = moisture >= 0.98f;
            moisture = Mathf.Clamp01(moisture + delta);

            if (!useBaselineMode && moisture > config.moistureOverwaterThreshold)
            {
                // Immediate mild root oxygen penalty if user floods already saturated soil.
                float excess = moisture - config.moistureOverwaterThreshold;
                health = Mathf.Clamp01(health - excess * 0.12f);
            }

            EvaluateStateTransitions();
            OnSimulationTicked?.Invoke(GetSnapshot());
            return !wasAlreadySaturated;
        }

        /// <summary>
        /// Applies fertilizer nutrient boost. Returns true if soil needed nutrients.
        /// </summary>
        public bool ApplyFertilizer(float multiplier = 1f)
        {
            EnsureConfig();
            float delta = config.fertilizeNutrientDelta * Mathf.Max(0.1f, multiplier);
            bool wasAlreadyMax = nutrients >= 0.98f;
            nutrients = Mathf.Clamp01(nutrients + delta);

            if (!useBaselineMode && nutrients > 0.95f)
            {
                // Slight fertilizer burn penalty when over-concentrated.
                health = Mathf.Clamp01(health - 0.03f);
            }

            EvaluateStateTransitions();
            OnSimulationTicked?.Invoke(GetSnapshot());
            return !wasAlreadyMax;
        }

        /// <summary>
        /// Prunes wilted foliage and aerates roots to boost recovery and reduce waterlogging.
        /// </summary>
        public bool ApplyPrune()
        {
            EnsureConfig();
            bool beneficial = health < 0.96f || moisture > config.moistureOptimalMax;

            health = Mathf.Clamp01(health + config.pruneHealthDelta);
            if (!useBaselineMode && moisture > config.moistureOptimalMax)
            {
                moisture = Mathf.Clamp01(moisture - config.pruneOverwaterRelief);
            }

            EvaluateStateTransitions();
            OnSimulationTicked?.Invoke(GetSnapshot());
            return beneficial;
        }

        public PlantStateSnapshot GetSnapshot()
        {
            return new PlantStateSnapshot
            {
                simulationTime = simulationTime,
                moisture = moisture,
                light = lightExposure,
                nutrients = nutrients,
                health = health,
                growth = growth,
                state = currentState
            };
        }

        /// <summary>
        /// Computes overall environmental suitability in [0, 1] for telemetry and diagnostics.
        /// </summary>
        public float GetEnvironmentalSuitability()
        {
            EnsureConfig();
            float sM = PlantConfig.EvaluateBandSuitability(moisture, config.moistureOptimalMin, config.moistureOptimalMax);
            float sL = PlantConfig.EvaluateBandSuitability(lightExposure, config.lightOptimalMin, config.lightOptimalMax);
            float sN = PlantConfig.EvaluateBandSuitability(nutrients, config.nutrientOptimalMin, config.nutrientOptimalMax);
            return (sM + sL + sN) / 3f;
        }

        private void StepProposedCoupledModel(float dt)
        {
            // 1. Light adaptation L(t) tracks environmental + grow-lamp target smoothly.
            float dL = config.lightAdaptationRate * (targetExternalLight - lightExposure);
            lightExposure = Mathf.Clamp01(lightExposure + dL * dt);

            // 2. Evapotranspiration couples moisture loss to light intensity and plant canopy size.
            float canopyFactor = 0.70f + 0.65f * NormalizedGrowth;
            float solarEvapFactor = 0.55f + 0.90f * lightExposure;
            float dM = -config.moistureEvaporationRate * solarEvapFactor * canopyFactor;
            moisture = Mathf.Clamp01(moisture + dM * dt);

            // 3. Band suitability factors sM, sL, sN in [0, 1].
            float sM = PlantConfig.EvaluateBandSuitability(moisture, config.moistureOptimalMin, config.moistureOptimalMax, 0.22f);
            float sL = PlantConfig.EvaluateBandSuitability(lightExposure, config.lightOptimalMin, config.lightOptimalMax, 0.22f);
            float sN = PlantConfig.EvaluateBandSuitability(nutrients, config.nutrientOptimalMin, config.nutrientOptimalMax, 0.22f);

            // 4. Nutrient uptake coupled to photosynthetic activity + overwatering leaching.
            float metabolicActivity = 0.35f + 0.95f * sM * sL * health;
            float overwaterExcess = Mathf.Max(0f, moisture - config.moistureOverwaterThreshold);
            float dN = -(config.nutrientConsumptionRate * metabolicActivity * (0.60f + 0.60f * NormalizedGrowth))
                       - (config.overwaterNutrientLeachRate * overwaterExcess);
            nutrients = Mathf.Clamp01(nutrients + dN * dt);

            // 5. Coupled environmental stressors (drought, root-rot overwatering, low light, nutrient deficit).
            float droughtStress = moisture < config.moistureCriticalLow
                ? ((config.moistureCriticalLow - moisture) / Mathf.Max(0.05f, config.moistureCriticalLow)) * config.droughtDecayMultiplier
                : 0f;

            float overwaterStress = moisture > config.moistureOverwaterThreshold
                ? ((moisture - config.moistureOverwaterThreshold) / Mathf.Max(0.05f, 1f - config.moistureOverwaterThreshold)) * config.overwaterDecayMultiplier
                : 0f;

            float lowLightStress = lightExposure < config.lightCriticalLow
                ? ((config.lightCriticalLow - lightExposure) / Mathf.Max(0.05f, config.lightCriticalLow)) * config.lowLightDecayMultiplier
                : 0f;

            float lowNutrientStress = nutrients < config.nutrientCriticalLow
                ? ((config.nutrientCriticalLow - nutrients) / Mathf.Max(0.05f, config.nutrientCriticalLow)) * config.lowNutrientDecayMultiplier
                : 0f;

            float totalStress = droughtStress + overwaterStress + lowLightStress + lowNutrientStress;
            float meanSuitability = (sM + sL + sN) / 3f;

            // Health differential equation dH/dt: recovers in favorable bands, decays under stress.
            float recoveryTerm = totalStress < 0.10f
                ? config.healthRecoveryRate * meanSuitability * (1.15f - health)
                : 0f;
            float decayTerm = config.healthDecayRate * totalStress;
            health = Mathf.Clamp01(health + (recoveryTerm - decayTerm) * dt);

            // 6. Cumulative growth dG/dt: Liebig limiting-factor blend with logistic saturation.
            if (health > config.wiltingHealthThreshold && totalStress < 0.35f)
            {
                float limitingFactor = Mathf.Min(sM, Mathf.Min(sL, sN));
                float multiplicativeSynergy = sM * sL * sN;
                float suitabilityComposite = Mathf.Sqrt(Mathf.Max(0f, limitingFactor * multiplicativeSynergy));
                float logisticHeadroom = Mathf.Clamp01(1f - (growth / Mathf.Max(0.01f, config.maxGrowth)));

                float dG = config.baseGrowthRate * suitabilityComposite * health * (0.25f + 0.75f * logisticHeadroom);
                growth = Mathf.Clamp(growth + dG * dt, 0f, config.maxGrowth);
            }
        }

        private void EvaluateStateTransitions()
        {
            PlantState next = DetermineNextState(currentState, out string reason);
            if (next == currentState)
            {
                return;
            }

            StateTransitionRecord record = new StateTransitionRecord
            {
                simulationTime = simulationTime,
                fromState = currentState,
                toState = next,
                reason = reason,
                moisture = moisture,
                light = lightExposure,
                nutrients = nutrients,
                health = health,
                growth = growth
            };

            currentState = next;
            transitionLog.Add(record);
            OnStateChanged?.Invoke(record);
        }

        private PlantState DetermineNextState(PlantState priorState, out string reason)
        {
            // Critical dormancy takes precedence.
            if (health <= config.dormantHealthThreshold)
            {
                reason = "Health critically depleted (" + DescribePrimaryStressor() + ")";
                return PlantState.Dormant;
            }

            // Wilting with hysteresis to prevent rapid oscillation near threshold.
            bool enterWilting = health <= config.wiltingHealthThreshold;
            bool stayWilting = (priorState == PlantState.Wilting || priorState == PlantState.Dormant)
                               && health < config.recoveryHealthThreshold;
            if (enterWilting || stayWilting)
            {
                reason = "Stress wilting (" + DescribePrimaryStressor() + ")";
                return PlantState.Wilting;
            }

            // Healthy developmental progression driven deterministically by cumulative growth G(t).
            if (growth >= config.bloomingGrowthThreshold)
            {
                reason = $"Growth reached blooming threshold ({growth:F2} >= {config.bloomingGrowthThreshold:F2})";
                return PlantState.Blooming;
            }

            if (growth >= config.buddingGrowthThreshold)
            {
                reason = $"Growth reached budding threshold ({growth:F2} >= {config.buddingGrowthThreshold:F2})";
                return PlantState.Budding;
            }

            if (growth >= config.vegetativeGrowthThreshold)
            {
                reason = $"Growth reached vegetative threshold ({growth:F2} >= {config.vegetativeGrowthThreshold:F2})";
                return PlantState.Vegetative;
            }

            reason = "Seedling stage";
            return PlantState.Seedling;
        }

        private string DescribePrimaryStressor()
        {
            if (moisture < config.moistureCriticalLow) return "Drought";
            if (moisture > config.moistureOverwaterThreshold) return "Overwatering";
            if (lightExposure < config.lightCriticalLow) return "Low Light";
            if (nutrients < config.nutrientCriticalLow) return "Nutrient Deficit";
            return "Recovering";
        }

        private void EnsureConfig()
        {
            if (config == null)
            {
                config = PlantConfig.CreateRuntimeDefault();
            }
        }

        private void ResolveBaselineModel()
        {
            if (baselineModel == null)
            {
                MonoBehaviour[] components = GetComponents<MonoBehaviour>();
                for (int i = 0; i < components.Length; i++)
                {
                    if (components[i] is IPlantDynamicsModel model)
                    {
                        baselineModel = model;
                        break;
                    }
                }
            }
        }
    }
}
