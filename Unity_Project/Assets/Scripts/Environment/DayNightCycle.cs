using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Smooth 24-hour directional sun rotation, color temperature gradient, ambient curve,
    /// and interactive Grow Lamp contribution feeding L(t) into PlantSimulation.
    /// Owned by Member 3 (Care Interactions, Day/Night Lighting &amp; Spatial Audio).
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private Light sunLight;
        [SerializeField] private Light growLampLight;
        [SerializeField] private Renderer growLampBulbRenderer;
        [SerializeField] private Camera targetCamera;

        [Header("Solar Cycle Settings")]
        [Tooltip("Starting hour in 24-hour time (0..24).")]
        [SerializeField, Range(0f, 24f)] private float timeOfDayHours = 9.5f;

        [Tooltip("Simulated seconds representing one full 24-hour cycle.")]
        [SerializeField, Min(12f)] private float dayDurationSimSeconds = 120f;

        [SerializeField] private float maxSunIntensity = 2.1f;
        [SerializeField] private float growLampLightContribution = 0.58f;
        [SerializeField] private bool growLampEnabled = false;
        [SerializeField] private bool overrideExternalLightForBenchmark = false;

        [Header("Color Temperature Palette")]
        [SerializeField] private Color nightSunColor = new Color(0.18f, 0.25f, 0.48f);
        [SerializeField] private Color sunriseSunColor = new Color(1.00f, 0.62f, 0.35f);
        [SerializeField] private Color noonSunColor = new Color(1.00f, 0.97f, 0.90f);

        [SerializeField] private Color nightAmbientColor = new Color(0.08f, 0.11f, 0.19f);
        [SerializeField] private Color dayAmbientColor = new Color(0.45f, 0.52f, 0.58f);

        [SerializeField] private Color nightSkyColor = new Color(0.05f, 0.08f, 0.15f);
        [SerializeField] private Color dawnSkyColor = new Color(0.84f, 0.56f, 0.42f);
        [SerializeField] private Color daySkyColor = new Color(0.42f, 0.68f, 0.92f);

        private int dayCount = 1;
        private float currentEffectiveLight = 0.65f;
        private MaterialPropertyBlock bulbMpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public float TimeOfDayHours => timeOfDayHours;
        public int DayCount => dayCount;
        public bool GrowLampEnabled => growLampEnabled;
        public float CurrentEffectiveLight => currentEffectiveLight;

        private void Awake()
        {
            ResolveReferences();
            ApplyLightingVisuals();
        }

        private void Update()
        {
            if (simulation != null && simulation.IsPaused)
            {
                return;
            }

            float scale = simulation != null ? simulation.TimeScale : 1f;
            float hoursPerSimSecond = 24f / Mathf.Max(12f, dayDurationSimSeconds);
            timeOfDayHours += Time.deltaTime * scale * hoursPerSimSecond;

            while (timeOfDayHours >= 24f)
            {
                timeOfDayHours -= 24f;
                dayCount++;
            }

            ApplyLightingVisuals();

            if (simulation != null && !overrideExternalLightForBenchmark)
            {
                simulation.SetExternalLight(currentEffectiveLight);
            }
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
            ApplyLightingVisuals();
        }

        public bool ToggleGrowLamp()
        {
            SetGrowLamp(!growLampEnabled);
            return growLampEnabled;
        }

        public void SetGrowLamp(bool enabled)
        {
            growLampEnabled = enabled;
            ApplyLightingVisuals();
            if (simulation != null && !overrideExternalLightForBenchmark)
            {
                simulation.SetExternalLight(currentEffectiveLight);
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

        private void ApplyLightingVisuals()
        {
            // Solar elevation: 0 at 06:00 & 18:00, +1 at 12:00 noon, -1 at 00:00 midnight.
            float solarPhaseRad = ((timeOfDayHours - 6f) / 24f) * Mathf.PI * 2f;
            float sunElevationSin = Mathf.Sin(solarPhaseRad);
            float daylightFactor = Mathf.Clamp01(sunElevationSin);
            float twilightFactor = Mathf.Clamp01(1f - Mathf.Abs(sunElevationSin) * 3.5f);

            // Directional sun rotation (east -> zenith -> west)
            if (sunLight != null)
            {
                float pitchDeg = (timeOfDayHours / 24f) * 360f - 90f;
                sunLight.transform.rotation = Quaternion.Euler(pitchDeg, -32f, 0f);

                Color sunColor = daylightFactor > 0.01f
                    ? Color.Lerp(sunriseSunColor, noonSunColor, Mathf.SmoothStep(0f, 1f, daylightFactor))
                    : nightSunColor;
                sunLight.color = sunColor;
                sunLight.intensity = Mathf.Lerp(0.08f, maxSunIntensity, Mathf.Pow(daylightFactor, 0.72f));
            }

            // Ambient lighting & background sky gradient
            RenderSettings.ambientLight = Color.Lerp(nightAmbientColor, dayAmbientColor, Mathf.Pow(daylightFactor, 0.65f));
            RenderSettings.ambientIntensity = Mathf.Lerp(0.45f, 1.15f, daylightFactor);

            if (targetCamera != null)
            {
                Color baseSky = Color.Lerp(nightSkyColor, daySkyColor, Mathf.Pow(daylightFactor, 0.6f));
                targetCamera.backgroundColor = Color.Lerp(baseSky, dawnSkyColor, twilightFactor * 0.48f);
            }

            // Grow Lamp illumination & bulb glow
            if (growLampLight != null)
            {
                growLampLight.enabled = growLampEnabled;
                growLampLight.intensity = growLampEnabled ? 7.5f : 0f;
            }

            if (growLampBulbRenderer != null)
            {
                bulbMpb ??= new MaterialPropertyBlock();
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

            // Combined effective photosynthetic light exposure L_target(t) in [0, 1]
            float naturalLight = Mathf.Lerp(0.06f, 0.94f, Mathf.Pow(daylightFactor, 0.65f));
            float lampBoost = growLampEnabled ? growLampLightContribution : 0f;
            currentEffectiveLight = Mathf.Clamp01(naturalLight + lampBoost * (1f - naturalLight * 0.45f));
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            if (sunLight == null) sunLight = GetComponent<Light>();
            if (targetCamera == null) targetCamera = Camera.main;
        }
    }
}
