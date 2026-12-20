using System;
using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Greenhouse sky/cloud-cover presets scaling natural solar light L(t)
    /// and softening URP directional shadows.
    /// </summary>
    public enum WeatherMode
    {
        Sunny = 0,
        PartlyCloudy = 1,
        Overcast = 2
    }

    /// <summary>
    /// Smooth 24-hour directional sun rotation, sunrise/noon/sunset/night color temperature
    /// gradients, soft URP shadows, nocturnal moonlight fill, weather/cloud-cover attenuation,
    /// wind field output for foliage shaders, and interactive Grow Lamp illumination feeding
    /// L(t) into all registered PlantSimulation instances.
    /// Owned by Member 4 (Dynamic Environment, Day/Night URP Lighting, Soil Wetness &amp; 3D Spatial Audio).
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private List<PlantSimulation> additionalSimulations = new List<PlantSimulation>();
        [SerializeField] private Light sunLight;
        [SerializeField] private Light moonLight;
        [SerializeField] private Light growLampLight;
        [SerializeField] private Renderer growLampBulbRenderer;
        [SerializeField] private Camera targetCamera;

        [Header("Solar Cycle Settings")]
        [Tooltip("Starting hour in 24-hour time (0..24).")]
        [SerializeField, Range(0f, 24f)] private float timeOfDayHours = 9.5f;

        [Tooltip("Simulated seconds representing one full 24-hour cycle.")]
        [SerializeField, Min(12f)] private float dayDurationSimSeconds = 120f;

        [SerializeField] private float maxSunIntensity = 2.15f;
        [SerializeField] private float maxMoonIntensity = 0.28f;
        [SerializeField] private float growLampLightContribution = 0.58f;
        [SerializeField] private bool growLampEnabled = false;
        [SerializeField] private bool overrideExternalLightForBenchmark = false;

        [Header("Weather & Wind Settings")]
        [SerializeField] private WeatherMode weatherMode = WeatherMode.Sunny;
        [SerializeField, Range(0.5f, 10f)] private float weatherTransitionSpeed = 2.5f;
        [SerializeField, Range(0f, 1f)] private float baseWindStrength = 0.28f;
        [SerializeField] private Vector3 baseWindDirection = new Vector3(0.85f, 0f, 0.52f);

        [Header("Auto-Provisioning")]
        [Tooltip("Automatically creates a moonlight fill light, SoilWetnessController, and ambient dust motes if absent.")]
        [SerializeField] private bool autoProvisionEnvironmentHelpers = true;

        [Header("Color Temperature Palette")]
        [SerializeField] private Color nightSunColor = new Color(0.18f, 0.25f, 0.48f);
        [SerializeField] private Color sunriseSunColor = new Color(1.00f, 0.62f, 0.35f);
        [SerializeField] private Color noonSunColor = new Color(1.00f, 0.97f, 0.90f);
        [SerializeField] private Color sunsetSunColor = new Color(0.98f, 0.50f, 0.28f);
        [SerializeField] private Color moonFillColor = new Color(0.32f, 0.45f, 0.74f);

        [SerializeField] private Color nightAmbientColor = new Color(0.08f, 0.11f, 0.19f);
        [SerializeField] private Color dayAmbientColor = new Color(0.45f, 0.52f, 0.58f);
        [SerializeField] private Color overcastAmbientColor = new Color(0.34f, 0.38f, 0.44f);

        [SerializeField] private Color nightSkyColor = new Color(0.05f, 0.08f, 0.15f);
        [SerializeField] private Color dawnSkyColor = new Color(0.84f, 0.56f, 0.42f);
        [SerializeField] private Color duskSkyColor = new Color(0.76f, 0.42f, 0.38f);
        [SerializeField] private Color daySkyColor = new Color(0.42f, 0.68f, 0.92f);
        [SerializeField] private Color overcastSkyColor = new Color(0.48f, 0.54f, 0.60f);

        private int dayCount = 1;
        private float currentEffectiveLight = 0.65f;
        private float currentDaylightFactor = 0.65f;
        private float smoothedWeatherAlpha = 1.0f;
        private float currentWindStrength = 0.28f;
        private Vector3 currentWindDirection = new Vector3(0.85f, 0f, 0.52f);
        private Vector3 sunDirection = Vector3.up;
        private Vector3 dominantLightDirection = Vector3.up;
        private float windPhase;

        private readonly List<PlantSimulation> runtimeSimulations = new List<PlantSimulation>(8);
        private GardenInteractionController interactionController;
        private MaterialPropertyBlock bulbMpb;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public event Action<WeatherMode, float> OnWeatherChanged;
        public event Action<bool> OnGrowLampToggled;

        // Backward-compatible public API + M1/M2/M4/M5 integration contract
        public float TimeOfDayHours => timeOfDayHours;
        public float HourOfDay => timeOfDayHours;
        public int DayCount => dayCount;
        public bool GrowLampEnabled => growLampEnabled;
        public bool IsGrowLampOn => growLampEnabled;
        public float CurrentEffectiveLight => currentEffectiveLight;
        public float DaylightFactor => currentDaylightFactor;
        public WeatherMode WeatherMode => weatherMode;
        public float WeatherLightMultiplier => smoothedWeatherAlpha;
        public float WindStrength => currentWindStrength;
        public Vector3 WindDirection => currentWindDirection;
        public Vector3 SunDirection => sunDirection;
        public Vector3 DominantLightDirection => dominantLightDirection;

        private void Awake()
        {
            smoothedWeatherAlpha = GetTargetWeatherAlpha(weatherMode);
            currentWindDirection = baseWindDirection.sqrMagnitude > 0.0001f
                ? baseWindDirection.normalized
                : Vector3.right;

            ResolveReferences();
            RebuildSimulationList();
            ApplyLightingVisuals();
        }

        private void Start()
        {
            if (autoProvisionEnvironmentHelpers)
            {
                EnsureMoonLight();
                EnsureEnvironmentHelpers();
            }

            RebuildSimulationList();
            ApplyLightingVisuals();
            PushLightToSimulations();
        }

        private void Update()
        {
            float targetAlpha = GetTargetWeatherAlpha(weatherMode);
            float alphaBlend = 1f - Mathf.Exp(-weatherTransitionSpeed * Time.unscaledDeltaTime);
            smoothedWeatherAlpha = Mathf.Lerp(smoothedWeatherAlpha, targetAlpha, alphaBlend);

            UpdateWindField(Time.unscaledDeltaTime);

            PlantSimulation activeSim = ResolveActiveClockSimulation();
            bool paused = activeSim != null && activeSim.IsPaused;
            if (!paused)
            {
                float scale = activeSim != null ? activeSim.TimeScale : 1f;
                float hoursPerSimSecond = 24f / Mathf.Max(12f, dayDurationSimSeconds);
                timeOfDayHours += Time.deltaTime * scale * hoursPerSimSecond;

                while (timeOfDayHours >= 24f)
                {
                    timeOfDayHours -= 24f;
                    dayCount++;
                }
            }

            ApplyLightingVisuals();
            PushLightToSimulations();
        }

        public void ConfigureLinks(
            PlantSimulation targetSimulation,
            Light directionalSun,
            Light lampLight,
            Renderer lampBulbRenderer,
            Camera mainCam)
        {
            simulation = targetSimulation;
            sunLight = directionalSun;
            growLampLight = lampLight;
            growLampBulbRenderer = lampBulbRenderer;
            targetCamera = mainCam;

            RebuildSimulationList();
            ApplyLightingVisuals();
            PushLightToSimulations();
        }

        public void ConfigureMoonLight(Light targetMoonLight)
        {
            moonLight = targetMoonLight;
            ApplyLightingVisuals();
        }

        public void RegisterSimulation(PlantSimulation targetSimulation)
        {
            if (targetSimulation == null)
            {
                return;
            }

            if (simulation == null)
            {
                simulation = targetSimulation;
            }

            if (!runtimeSimulations.Contains(targetSimulation))
            {
                runtimeSimulations.Add(targetSimulation);
            }

            if (!overrideExternalLightForBenchmark)
            {
                targetSimulation.SetExternalLight(currentEffectiveLight);
            }
        }

        public void UnregisterSimulation(PlantSimulation targetSimulation)
        {
            if (targetSimulation == null)
            {
                return;
            }

            runtimeSimulations.Remove(targetSimulation);
        }

        public bool ToggleGrowLamp()
        {
            SetGrowLamp(!growLampEnabled);
            return growLampEnabled;
        }

        public void SetGrowLamp(bool enabled)
        {
            bool changed = growLampEnabled != enabled;
            growLampEnabled = enabled;
            ApplyLightingVisuals();
            PushLightToSimulations();

            if (changed)
            {
                OnGrowLampToggled?.Invoke(growLampEnabled);
            }
        }

        public void SetWeatherMode(WeatherMode mode, bool immediate = false)
        {
            bool changed = weatherMode != mode;
            weatherMode = mode;

            if (immediate)
            {
                smoothedWeatherAlpha = GetTargetWeatherAlpha(weatherMode);
            }

            ApplyLightingVisuals();
            PushLightToSimulations();

            if (changed)
            {
                OnWeatherChanged?.Invoke(weatherMode, GetTargetWeatherAlpha(weatherMode));
            }
        }

        [ContextMenu("Cycle Weather Mode")]
        public WeatherMode CycleWeatherMode()
        {
            int next = ((int)weatherMode + 1) % 3;
            SetWeatherMode((WeatherMode)next, immediate: false);
            return weatherMode;
        }

        public static float GetTargetWeatherAlpha(WeatherMode mode)
        {
            switch (mode)
            {
                case WeatherMode.PartlyCloudy:
                    return 0.65f;
                case WeatherMode.Overcast:
                    return 0.35f;
                case WeatherMode.Sunny:
                default:
                    return 1.00f;
            }
        }

        public void SetBenchmarkOverride(bool isOverridden)
        {
            overrideExternalLightForBenchmark = isOverridden;
        }

        public void ResetClock(float startHour = 9.5f)
        {
            timeOfDayHours = Mathf.Repeat(startHour, 24f);
            dayCount = 1;
            ApplyLightingVisuals();
            PushLightToSimulations();
        }

        public string GetFormattedTime()
        {
            int hour24 = Mathf.FloorToInt(timeOfDayHours);
            int minute = Mathf.FloorToInt((timeOfDayHours - hour24) * 60f);
            string suffix = hour24 >= 12 ? "PM" : "AM";
            int hour12 = hour24 % 12;
            if (hour12 == 0) hour12 = 12;
            return $"Day {dayCount}  {hour12:00}:{minute:00} {suffix}";
        }

        private void UpdateWindField(float dt)
        {
            windPhase += dt * 0.65f;
            float weatherWindBoost = weatherMode == WeatherMode.Overcast
                ? 1.55f
                : (weatherMode == WeatherMode.PartlyCloudy ? 1.22f : 1.0f);

            float gust = 0.80f + 0.20f * Mathf.Sin(windPhase) + 0.10f * Mathf.Sin(windPhase * 2.37f + 1.1f);
            currentWindStrength = Mathf.Clamp(baseWindStrength * weatherWindBoost * gust, 0.05f, 1.0f);

            float swayAngleDeg = Mathf.Sin(windPhase * 0.42f) * 14f;
            Vector3 normalizedBase = baseWindDirection.sqrMagnitude > 0.0001f
                ? baseWindDirection.normalized
                : Vector3.right;
            currentWindDirection = (Quaternion.Euler(0f, swayAngleDeg, 0f) * normalizedBase).normalized;
        }

        private void ApplyLightingVisuals()
        {
            // Solar elevation: 0 at 06:00 & 18:00, +1 at 12:00 noon, -1 at 00:00 midnight.
            float solarPhaseRad = ((timeOfDayHours - 6f) / 24f) * Mathf.PI * 2f;
            float sunElevationSin = Mathf.Sin(solarPhaseRad);
            float daylightFactor = Mathf.Clamp01(sunElevationSin);
            float nightFactor = Mathf.Clamp01(-sunElevationSin);
            float twilightFactor = Mathf.Clamp01(1f - Mathf.Abs(sunElevationSin) * 3.5f);
            bool isEvening = timeOfDayHours >= 12f;

            currentDaylightFactor = daylightFactor;
            float cloudCover = Mathf.Clamp01((1f - smoothedWeatherAlpha) / 0.65f);

            // Directional sun rotation (east -> zenith -> west) + soft URP shadows
            if (sunLight != null)
            {
                float pitchDeg = (timeOfDayHours / 24f) * 360f - 90f;
                sunLight.transform.rotation = Quaternion.Euler(pitchDeg, -32f, 0f);
                sunLight.shadows = LightShadows.Soft;

                Color horizonColor = isEvening ? sunsetSunColor : sunriseSunColor;
                Color clearSunColor = daylightFactor > 0.01f
                    ? Color.Lerp(horizonColor, noonSunColor, Mathf.SmoothStep(0f, 1f, daylightFactor))
                    : nightSunColor;
                Color overcastSunTint = Color.Lerp(clearSunColor, new Color(0.84f, 0.88f, 0.94f), cloudCover * 0.55f);

                sunLight.color = overcastSunTint;
                float clearIntensity = Mathf.Lerp(0.06f, maxSunIntensity, Mathf.Pow(daylightFactor, 0.72f));
                sunLight.intensity = clearIntensity * Mathf.Lerp(1f, smoothedWeatherAlpha, daylightFactor);

                float weatherShadowStrength = Mathf.Lerp(0.85f, 0.28f, cloudCover);
                sunLight.shadowStrength = weatherShadowStrength * Mathf.SmoothStep(0.05f, 0.35f, daylightFactor);

                sunDirection = (-sunLight.transform.forward).normalized;
            }
            else
            {
                sunDirection = new Vector3(Mathf.Cos(solarPhaseRad), Mathf.Max(0.1f, sunElevationSin), 0.35f).normalized;
            }

            // Nocturnal moonlight fill (opposite azimuth, soft silver-blue tint, shadowless for URP perf)
            if (moonLight != null)
            {
                float moonPitchDeg = ((timeOfDayHours + 12f) / 24f) * 360f - 90f;
                moonLight.transform.rotation = Quaternion.Euler(Mathf.Clamp(moonPitchDeg, 18f, 162f), 148f, 0f);
                moonLight.color = moonFillColor;
                float moonVisibility = Mathf.SmoothStep(0f, 0.75f, nightFactor) * Mathf.Lerp(1f, 0.45f, cloudCover);
                moonLight.intensity = maxMoonIntensity * moonVisibility;
                moonLight.enabled = moonLight.intensity > 0.005f;
            }

            // Ambient lighting & background sky gradient
            Color clearDayAmbient = Color.Lerp(nightAmbientColor, dayAmbientColor, Mathf.Pow(daylightFactor, 0.65f));
            Color weatherDayAmbient = Color.Lerp(clearDayAmbient, overcastAmbientColor, cloudCover * daylightFactor * 0.65f);
            RenderSettings.ambientLight = weatherDayAmbient;
            RenderSettings.ambientIntensity = Mathf.Lerp(0.42f, 1.15f, daylightFactor) * Mathf.Lerp(1f, 0.82f, cloudCover);

            if (targetCamera != null)
            {
                Color clearSky = Color.Lerp(nightSkyColor, daySkyColor, Mathf.Pow(daylightFactor, 0.6f));
                Color weatheredSky = Color.Lerp(clearSky, overcastSkyColor, cloudCover * Mathf.Clamp01(daylightFactor + 0.15f) * 0.78f);
                Color horizonSky = isEvening ? duskSkyColor : dawnSkyColor;
                targetCamera.backgroundColor = Color.Lerp(weatheredSky, horizonSky, twilightFactor * 0.48f * (1f - cloudCover * 0.65f));
            }

            // Grow Lamp illumination & bulb glow (uses GetPropertyBlock to stay safe with URP)
            if (growLampLight != null)
            {
                growLampLight.enabled = growLampEnabled;
                growLampLight.intensity = growLampEnabled ? 7.5f : 0f;
            }

            if (growLampBulbRenderer != null)
            {
                bulbMpb ??= new MaterialPropertyBlock();
                growLampBulbRenderer.GetPropertyBlock(bulbMpb);
                Color bulbBase = growLampEnabled
                    ? new Color(1.0f, 0.90f, 0.98f)
                    : new Color(0.28f, 0.28f, 0.30f);
                Color bulbEmission = growLampEnabled
                    ? new Color(1.6f, 0.75f, 1.5f)
                    : Color.black;
                bulbMpb.SetColor(BaseColorId, bulbBase);
                bulbMpb.SetColor(EmissionColorId, bulbEmission);
                growLampBulbRenderer.SetPropertyBlock(bulbMpb);
            }

            // Exact coupled light exposure equation from Section 1.1:
            // L(t) = clip(max(0, sin(pi * (h - 6) / 12)) * alpha_weather + L_lamp * 1_lamp, 0, 1)
            float naturalSolar = Mathf.Max(0f, sunElevationSin) * smoothedWeatherAlpha;
            float ambientNightFloor = 0.04f * (1f - daylightFactor);
            float lampBoost = growLampEnabled ? growLampLightContribution : 0f;
            currentEffectiveLight = Mathf.Clamp01(naturalSolar + ambientNightFloor + lampBoost);

            // Weighted dominant light direction for M1/M2 phototropism
            Vector3 lampDir = Vector3.up;
            if (growLampLight != null && simulation != null)
            {
                Vector3 toLamp = growLampLight.transform.position - simulation.transform.position;
                if (toLamp.sqrMagnitude > 0.001f)
                {
                    lampDir = toLamp.normalized;
                }
            }

            Vector3 weightedDir = sunDirection * Mathf.Max(0.05f, naturalSolar) + lampDir * lampBoost;
            dominantLightDirection = weightedDir.sqrMagnitude > 0.0001f ? weightedDir.normalized : Vector3.up;
        }

        private void PushLightToSimulations()
        {
            if (overrideExternalLightForBenchmark)
            {
                return;
            }

            if (runtimeSimulations.Count == 0 && simulation != null)
            {
                simulation.SetExternalLight(currentEffectiveLight);
                return;
            }

            for (int i = 0; i < runtimeSimulations.Count; i++)
            {
                PlantSimulation sim = runtimeSimulations[i];
                if (sim != null)
                {
                    sim.SetExternalLight(currentEffectiveLight);
                }
            }
        }

        private void RebuildSimulationList()
        {
            runtimeSimulations.Clear();

            if (simulation != null)
            {
                runtimeSimulations.Add(simulation);
            }

            for (int i = 0; i < additionalSimulations.Count; i++)
            {
                PlantSimulation extra = additionalSimulations[i];
                if (extra != null && !runtimeSimulations.Contains(extra))
                {
                    runtimeSimulations.Add(extra);
                }
            }

            PlantSimulation[] discovered = FindObjectsByType<PlantSimulation>();
            for (int i = 0; i < discovered.Length; i++)
            {
                PlantSimulation found = discovered[i];
                if (found != null && !runtimeSimulations.Contains(found))
                {
                    runtimeSimulations.Add(found);
                }
            }

            if (simulation == null && runtimeSimulations.Count > 0)
            {
                simulation = runtimeSimulations[0];
            }
        }

        private void EnsureMoonLight()
        {
            if (moonLight != null)
            {
                return;
            }

            Transform existing = transform.Find("MoonFillLight");
            if (existing != null)
            {
                moonLight = existing.GetComponent<Light>();
                if (moonLight != null)
                {
                    return;
                }
            }

            GameObject moonObj = new GameObject("MoonFillLight");
            moonObj.transform.SetParent(transform, false);
            moonLight = moonObj.AddComponent<Light>();
            moonLight.type = LightType.Directional;
            moonLight.shadows = LightShadows.None;
            moonLight.color = moonFillColor;
            moonLight.intensity = 0f;
            moonLight.enabled = false;
        }

        private void EnsureEnvironmentHelpers()
        {
            // Auto-attach SoilWetnessController on PlantSoil if absent (zero MainGarden.unity edits required)
            if (FindAnyObjectByType<SoilWetnessController>() == null)
            {
                GameObject soilObj = GameObject.Find("PlantSoil");
                if (soilObj != null && soilObj.TryGetComponent<Renderer>(out Renderer soilRenderer))
                {
                    SoilWetnessController wetness = soilObj.AddComponent<SoilWetnessController>();
                    wetness.ConfigureLinks(simulation, soilRenderer);
                }
            }

            // Auto-attach GreenhouseAtmosphereVFX (dust motes) if absent
            if (FindAnyObjectByType<GreenhouseAtmosphereVFX>() == null)
            {
                GameObject vfxObj = new GameObject("GreenhouseAtmosphereVFX");
                vfxObj.transform.SetParent(transform, false);
                GreenhouseAtmosphereVFX dustVfx = vfxObj.AddComponent<GreenhouseAtmosphereVFX>();
                dustVfx.ConfigureLinks(this, growLampLight);
            }
        }

        private PlantSimulation ResolveActiveClockSimulation()
        {
            if (interactionController == null)
            {
                interactionController = FindAnyObjectByType<GardenInteractionController>();
            }

            if (interactionController != null && interactionController.SelectedPlant != null)
            {
                return interactionController.SelectedPlant;
            }

            return simulation;
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            if (interactionController == null) interactionController = FindAnyObjectByType<GardenInteractionController>();
            if (sunLight == null) sunLight = GetComponent<Light>();
            if (targetCamera == null) targetCamera = Camera.main;
        }
    }
}
