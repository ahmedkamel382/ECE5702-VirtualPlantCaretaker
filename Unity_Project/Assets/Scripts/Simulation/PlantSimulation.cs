using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualPlantCaretaker.Simulation
{
    public enum PlantState
    {
        Seedling = 0,
        Vegetative = 1,
        Budding = 2,
        Blooming = 3,
        Wilting = 4,
        Dormant = 5
    }

    public enum IntegrationMethod
    {
        Euler = 0,
        RK4 = 1
    }

    public enum CareType
    {
        Water = 0,
        Fertilize = 1,
        Prune = 2
    }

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

    /// <summary>Emitted every time a care action is applied (for VFX, audio, HUD, telemetry).</summary>
    [Serializable]
    public struct CareActionRecord
    {
        public float simulationTime;
        public CareType type;
        public bool beneficial;
        public float magnitude;
    }

    /// <summary>Pluggable dynamics interface for the Proposed vs. Baseline comparison.</summary>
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
    /// Coupled ODE plant physiology (M, L, N, H, G) with Euler / RK4 integration, sub-stepping,
    /// species stress rules, phototropism light direction and FSM.
    /// Owned by Member 1 (Plant Physiology Engine).
    /// </summary>
    public class PlantSimulation : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private PlantConfig config;

        [Header("Runtime Controls")]
        [SerializeField] private float timeScale = 1f;
        [SerializeField] private bool useBaselineMode = false;
        [SerializeField] private bool pauseSimulation = false;
        [SerializeField] private IntegrationMethod integrationMethod = IntegrationMethod.RK4;

        [Header("Live Biological State (Read-Only)")]
        [SerializeField, Range(0f, 1f)] private float moisture = 0.58f;
        [SerializeField, Range(0f, 1f)] private float lightExposure = 0.65f;
        [SerializeField, Range(0f, 1f)] private float nutrients = 0.62f;
        [SerializeField, Range(0f, 1f)] private float health = 0.85f;
        [SerializeField, Min(0f)] private float growth = 0.08f;
        [SerializeField] private PlantState currentState = PlantState.Seedling;

        private float simulationTime;
        private float targetExternalLight = 0.65f;
        private Vector3 dominantLightDir = Vector3.up;
        private float scorchTimer;
        private IPlantDynamicsModel baselineModel;
        private PlantStateMachine stateMachine;

        public event Action<StateTransitionRecord> OnStateChanged;
        public event Action<PlantStateSnapshot> OnSimulationTicked;
        public event Action<CareActionRecord> OnCareApplied;

        private PlantStateMachine Machine
        {
            get
            {
                if (stateMachine == null)
                {
                    stateMachine = new PlantStateMachine();
                }
                return stateMachine;
            }
        }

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
        public IntegrationMethod Integrator => integrationMethod;

        /// <summary>Unit vector pointing from the plant toward the dominant light (sun + grow lamp).</summary>
        public Vector3 DominantLightDir => dominantLightDir;

        /// <summary>True when light has stayed above the species scorch threshold long enough.</summary>
        public bool IsScorching => config != null && scorchTimer >= config.lightScorchDelaySeconds
                                   && lightExposure > config.lightScorchThreshold;

        /// <summary>Remaining scorch timer (simulated seconds), exposed for the save system.</summary>
        public float ScorchTimer => scorchTimer;

        public IReadOnlyList<StateTransitionRecord> TransitionLog => Machine.History;
        public IReadOnlyList<StateTransitionRecord> TransitionHistory => Machine.History;
        public string ActiveModelName => useBaselineMode && baselineModel != null
            ? baselineModel.ModelName
            : "Proposed Coupled ODE Model (" + integrationMethod + ")";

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
            if (dt > 0f)
            {
                StepSimulation(dt);
            }
        }

        // ------------------------------------------------------------------
        // Setup / control API
        // ------------------------------------------------------------------

        public void SetConfig(PlantConfig newConfig, bool resetState = false)
        {
            config = newConfig;
            EnsureConfig();
            if (resetState)
            {
                ResetSimulation(true);
            }
        }

        public void RegisterBaselineModel(IPlantDynamicsModel model)
        {
            baselineModel = model;
        }

        public void SetBaselineMode(bool enabled)
        {
            ResolveBaselineModel();
            useBaselineMode = enabled;
        }

        public void SetIntegrationMethod(IntegrationMethod method)
        {
            integrationMethod = method;
        }

        public void SetTimeScale(float newTimeScale)
        {
            timeScale = Mathf.Clamp(newTimeScale, 0f, 120f);
        }

        public void SetPaused(bool paused)
        {
            pauseSimulation = paused;
        }

        /// <summary>Sets the total target light L_target in [0, 1] (kept for compatibility).</summary>
        public void SetExternalLight(float normalizedLight)
        {
            targetExternalLight = Mathf.Clamp01(normalizedLight);
        }

        /// <summary>
        /// Sets target light from sun + grow lamp and computes the phototropism direction.
        /// Direction vectors point from the plant toward each light source.
        /// </summary>
        public void SetLightSources(float sunIntensity, Vector3 towardSun, float lampIntensity, Vector3 towardLamp)
        {
            float sun = Mathf.Clamp01(sunIntensity);
            float lamp = Mathf.Clamp01(lampIntensity);
            targetExternalLight = Mathf.Clamp01(sun + lamp);

            Vector3 weighted = Vector3.zero;
            if (towardSun.sqrMagnitude > 1e-6f) weighted += towardSun.normalized * sun;
            if (towardLamp.sqrMagnitude > 1e-6f) weighted += towardLamp.normalized * lamp;
            if (weighted.sqrMagnitude > 1e-6f)
            {
                dominantLightDir = weighted.normalized;
            }
        }

        public void ResetSimulation(bool applyInitialValues = true)
        {
            EnsureConfig();
            simulationTime = 0f;
            scorchTimer = 0f;

            if (applyInitialValues)
            {
                moisture = Mathf.Clamp01(config.initialMoisture);
                lightExposure = Mathf.Clamp01(config.initialLight);
                targetExternalLight = lightExposure;
                nutrients = Mathf.Clamp01(config.initialNutrients);
                health = Mathf.Clamp01(config.initialHealth);
                growth = Mathf.Max(0f, config.initialGrowth);
            }

            Machine.Reset(config, GetSnapshot(), DescribePrimaryStressor());
            currentState = Machine.Current;
            OnSimulationTicked?.Invoke(GetSnapshot());
        }

        public void ConfigureScenarioState(
            float startMoisture,
            float startLight,
            float startNutrients,
            float startHealth,
            float startGrowth)
        {
            EnsureConfig();
            simulationTime = 0f;
            scorchTimer = 0f;
            moisture = Mathf.Clamp01(startMoisture);
            lightExposure = Mathf.Clamp01(startLight);
            targetExternalLight = lightExposure;
            nutrients = Mathf.Clamp01(startNutrients);
            health = Mathf.Clamp01(startHealth);
            growth = Mathf.Max(0f, startGrowth);

            Machine.Reset(config, GetSnapshot(), DescribePrimaryStressor());
            currentState = Machine.Current;
            OnSimulationTicked?.Invoke(GetSnapshot());
        }

        // ------------------------------------------------------------------
        // Time stepping (sub-stepped for numerical stability at 1x / 10x / 60x)
        // ------------------------------------------------------------------

        public void StepSimulation(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            EnsureConfig();
            float maxStep = Mathf.Max(0.005f, config.maxSubStep);
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / maxStep), 1, 2000);
            float h = dt / steps;

            for (int i = 0; i < steps; i++)
            {
                SubStep(h);
            }

            OnSimulationTicked?.Invoke(GetSnapshot());
        }

        private void SubStep(float h)
        {
            simulationTime += h;

            if (useBaselineMode && baselineModel != null)
            {
                baselineModel.Step(
                    config,
                    h,
                    targetExternalLight,
                    ref moisture,
                    ref lightExposure,
                    ref nutrients,
                    ref health,
                    ref growth);
            }
            else
            {
                StepProposed(h);
            }

            EvaluateStateTransitions();
        }

        // ------------------------------------------------------------------
        // Care actions
        // ------------------------------------------------------------------

        public bool ApplyWater(float multiplier = 1f)
        {
            EnsureConfig();
            float delta = config.waterMoistureDelta * Mathf.Max(0.1f, multiplier);
            bool wasAlreadySaturated = moisture >= 0.98f;
            moisture = Mathf.Clamp01(moisture + delta);

            if (!useBaselineMode && moisture > config.moistureOverwaterThreshold)
            {
                float excess = moisture - config.moistureOverwaterThreshold;
                health = Mathf.Clamp01(health - excess * 0.12f);
            }

            bool beneficial = !wasAlreadySaturated;
            FinishCareAction(CareType.Water, beneficial, delta);
            return beneficial;
        }

        public bool ApplyFertilizer(float multiplier = 1f)
        {
            EnsureConfig();
            float delta = config.fertilizeNutrientDelta * Mathf.Max(0.1f, multiplier);
            bool wasAlreadyMax = nutrients >= 0.98f;
            nutrients = Mathf.Clamp01(nutrients + delta);

            if (!useBaselineMode && nutrients > 0.95f)
            {
                health = Mathf.Clamp01(health - 0.03f);
            }

            bool beneficial = !wasAlreadyMax;
            FinishCareAction(CareType.Fertilize, beneficial, delta);
            return beneficial;
        }

        public bool ApplyPrune()
        {
            EnsureConfig();
            bool beneficial = health < 0.96f || moisture > config.moistureOptimalMax;

            health = Mathf.Clamp01(health + config.pruneHealthDelta);
            if (!useBaselineMode && moisture > config.moistureOptimalMax)
            {
                moisture = Mathf.Clamp01(moisture - config.pruneOverwaterRelief);
            }

            FinishCareAction(CareType.Prune, beneficial, config.pruneHealthDelta);
            return beneficial;
        }

        private void FinishCareAction(CareType type, bool beneficial, float magnitude)
        {
            EvaluateStateTransitions();
            OnSimulationTicked?.Invoke(GetSnapshot());
            OnCareApplied?.Invoke(new CareActionRecord
            {
                simulationTime = simulationTime,
                type = type,
                beneficial = beneficial,
                magnitude = magnitude
            });
        }

        /// <summary>
        /// Restores a previously saved state (used by PlantSaveSystem).
        /// Public API only, so no other class needs to touch private fields.
        /// </summary>
        public void RestoreState(
            PlantStateSnapshot snapshot,
            float savedScorchTimer,
            float savedTargetLight,
            Vector3 savedLightDir,
            IEnumerable<StateTransitionRecord> savedHistory)
        {
            EnsureConfig();
            simulationTime = Mathf.Max(0f, snapshot.simulationTime);
            moisture = Mathf.Clamp01(snapshot.moisture);
            lightExposure = Mathf.Clamp01(snapshot.light);
            nutrients = Mathf.Clamp01(snapshot.nutrients);
            health = Mathf.Clamp01(snapshot.health);
            growth = Mathf.Clamp(snapshot.growth, 0f, config.maxGrowth);
            targetExternalLight = Mathf.Clamp01(savedTargetLight);
            scorchTimer = Mathf.Max(0f, savedScorchTimer);

            if (savedLightDir.sqrMagnitude > 1e-6f)
            {
                dominantLightDir = savedLightDir.normalized;
            }

            Machine.Restore(snapshot.state, savedHistory);
            currentState = Machine.Current;
            OnSimulationTicked?.Invoke(GetSnapshot());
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

        public float GetEnvironmentalSuitability()
        {
            EnsureConfig();
            float sM = PlantConfig.EvaluateBandSuitability(moisture, config.moistureOptimalMin, config.moistureOptimalMax);
            float sL = PlantConfig.EvaluateBandSuitability(lightExposure, config.lightOptimalMin, config.lightOptimalMax);
            float sN = PlantConfig.EvaluateBandSuitability(nutrients, config.nutrientOptimalMin, config.nutrientOptimalMax);
            return (sM + sL + sN) / 3f;
        }

        // ------------------------------------------------------------------
        // Coupled ODE system  x = [M, L, N, H, G]
        // ------------------------------------------------------------------

        private struct Vec5
        {
            public float M, L, N, H, G;
        }

        private void StepProposed(float h)
        {
            UpdateScorchTimer(h);

            Vec5 s0 = new Vec5 { M = moisture, L = lightExposure, N = nutrients, H = health, G = growth };
            Vec5 next;

            if (integrationMethod == IntegrationMethod.RK4)
            {
                Vec5 k1 = Derivatives(s0);
                Vec5 k2 = Derivatives(Advance(s0, k1, h * 0.5f));
                Vec5 k3 = Derivatives(Advance(s0, k2, h * 0.5f));
                Vec5 k4 = Derivatives(Advance(s0, k3, h));

                Vec5 slope = new Vec5
                {
                    M = (k1.M + 2f * k2.M + 2f * k3.M + k4.M) / 6f,
                    L = (k1.L + 2f * k2.L + 2f * k3.L + k4.L) / 6f,
                    N = (k1.N + 2f * k2.N + 2f * k3.N + k4.N) / 6f,
                    H = (k1.H + 2f * k2.H + 2f * k3.H + k4.H) / 6f,
                    G = (k1.G + 2f * k2.G + 2f * k3.G + k4.G) / 6f
                };
                next = Advance(s0, slope, h);
            }
            else
            {
                next = Advance(s0, Derivatives(s0), h);
            }

            moisture = next.M;
            lightExposure = next.L;
            nutrients = next.N;
            health = next.H;
            growth = next.G;
        }

        private Vec5 Advance(Vec5 s, Vec5 d, float h)
        {
            return new Vec5
            {
                M = Mathf.Clamp01(s.M + d.M * h),
                L = Mathf.Clamp01(s.L + d.L * h),
                N = Mathf.Clamp01(s.N + d.N * h),
                H = Mathf.Clamp01(s.H + d.H * h),
                G = Mathf.Clamp(s.G + d.G * h, 0f, config.maxGrowth)
            };
        }

        private Vec5 Derivatives(Vec5 s)
        {
            float gNorm = Mathf.Clamp01(s.G / Mathf.Max(0.01f, config.maxGrowth));

            // L: first-order tracking of target light (sun arc + grow lamp).
            float dL = config.lightAdaptationRate * (targetExternalLight - s.L);

            // M: evapotranspiration coupled to light and canopy size.
            float canopy = 0.70f + 0.65f * gNorm;
            float solar = 0.55f + 0.90f * s.L;
            float dM = -config.moistureEvaporationRate * solar * canopy;

            // Suitability factors in [0, 1].
            float sM = PlantConfig.EvaluateBandSuitability(s.M, config.moistureOptimalMin, config.moistureOptimalMax, 0.22f);
            float sL = PlantConfig.EvaluateBandSuitability(s.L, config.lightOptimalMin, config.lightOptimalMax, 0.22f);
            float sN = PlantConfig.EvaluateBandSuitability(s.N, config.nutrientOptimalMin, config.nutrientOptimalMax, 0.22f);

            // N: metabolic uptake + overwatering leaching.
            float metabolic = 0.35f + 0.95f * sM * sL * s.H;
            float overExcess = Mathf.Max(0f, s.M - config.moistureOverwaterThreshold);
            float dN = -(config.nutrientConsumptionRate * metabolic * (0.60f + 0.60f * gNorm))
                       - (config.overwaterNutrientLeachRate * overExcess);

            // Stressors.
            float drought = s.M < config.moistureCriticalLow
                ? ((config.moistureCriticalLow - s.M) / Mathf.Max(0.05f, config.moistureCriticalLow)) * config.droughtDecayMultiplier
                : 0f;

            float overwater = s.M > config.moistureOverwaterThreshold
                ? ((s.M - config.moistureOverwaterThreshold) / Mathf.Max(0.05f, 1f - config.moistureOverwaterThreshold)) * config.overwaterDecayMultiplier
                : 0f;

            float lowLight = s.L < config.lightCriticalLow
                ? ((config.lightCriticalLow - s.L) / Mathf.Max(0.05f, config.lightCriticalLow)) * config.lowLightDecayMultiplier
                : 0f;

            float lowNutrient = s.N < config.nutrientCriticalLow
                ? ((config.nutrientCriticalLow - s.N) / Mathf.Max(0.05f, config.nutrientCriticalLow)) * config.lowNutrientDecayMultiplier
                : 0f;

            float scorch = 0f;
            if (scorchTimer >= config.lightScorchDelaySeconds && s.L > config.lightScorchThreshold)
            {
                scorch = ((s.L - config.lightScorchThreshold) / Mathf.Max(0.05f, 1f - config.lightScorchThreshold))
                         * config.lightScorchDecayMultiplier;
            }

            float totalStress = drought + overwater + lowLight + lowNutrient + scorch;
            float meanSuitability = (sM + sL + sN) / 3f;

            // H: recovery in favorable bands, decay under stress.
            float recovery = totalStress < 0.10f
                ? config.healthRecoveryRate * meanSuitability * (1.15f - s.H)
                : 0f;
            float dH = recovery - config.healthDecayRate * totalStress;

            // G: Liebig minimum + synergy with logistic cap.
            float dG = 0f;
            if (s.H > config.wiltingHealthThreshold && totalStress < 0.35f)
            {
                float limiting = Mathf.Min(sM, Mathf.Min(sL, sN));
                float synergy = sM * sL * sN;
                float composite = Mathf.Sqrt(Mathf.Max(0f, limiting * synergy));
                float headroom = Mathf.Clamp01(1f - (s.G / Mathf.Max(0.01f, config.maxGrowth)));
                dG = config.baseGrowthRate * composite * s.H * (0.25f + 0.75f * headroom);
            }

            return new Vec5 { M = dM, L = dL, N = dN, H = dH, G = dG };
        }

        private void UpdateScorchTimer(float h)
        {
            if (lightExposure > config.lightScorchThreshold)
            {
                scorchTimer += h;
            }
            else
            {
                scorchTimer = 0f;
            }
        }

        // ------------------------------------------------------------------
        // FSM bridge
        // ------------------------------------------------------------------

        private void EvaluateStateTransitions()
        {
            if (Machine.TryUpdate(config, GetSnapshot(), DescribePrimaryStressor(), out StateTransitionRecord record))
            {
                currentState = Machine.Current;
                OnStateChanged?.Invoke(record);
            }
        }

        private string DescribePrimaryStressor()
        {
            if (IsScorching) return "Light Scorch";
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