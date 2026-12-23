using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Dynamically interpolates a pot's soil material albedo (dry light brown -> moist loam ->
    /// dark saturated earth) and URP Lit smoothness/specularity directly from PlantSimulation.Moisture M(t).
    /// Always calls GetPropertyBlock before writing to preserve compatibility with shared materials
    /// and other subsystems, and executes in LateUpdate so M4 owns final soil appearance cleanly.
    /// Owned by Member 4 (Dynamic Environment, Day/Night URP Lighting, Soil Wetness &amp; 3D Spatial Audio).
    /// </summary>
    public class SoilWetnessController : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private Renderer soilRenderer;

        [Header("Soil Albedo Palette (Dry -> Moist -> Saturated)")]
        [SerializeField] private Color drySoilColor = new Color(0.56f, 0.43f, 0.30f, 1f);
        [SerializeField] private Color moistSoilColor = new Color(0.28f, 0.19f, 0.12f, 1f);
        [SerializeField] private Color saturatedSoilColor = new Color(0.11f, 0.07f, 0.045f, 1f);

        [Header("URP Smoothness & Specular Response")]
        [SerializeField, Range(0f, 1f)] private float drySmoothness = 0.06f;
        [SerializeField, Range(0f, 1f)] private float moistSmoothness = 0.34f;
        [SerializeField, Range(0f, 1f)] private float saturatedSmoothness = 0.78f;

        [Header("Thresholds & Smoothing")]
        [SerializeField, Range(0.2f, 0.8f)] private float moistMidpoint = 0.55f;
        [SerializeField, Range(0.6f, 0.95f)] private float saturationVisualThreshold = 0.78f;
        [SerializeField, Min(0.5f)] private float moistureSmoothingRate = 6.0f;

        private MaterialPropertyBlock soilMpb;
        private float smoothedMoisture = 0.55f;
        private float lastAppliedMoisture = -1f;
        private float currentSmoothness = 0.25f;
        private Color currentSoilColor = new Color(0.28f, 0.19f, 0.12f, 1f);
        private bool initialized;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");

        public float SmoothedMoisture => smoothedMoisture;
        public float CurrentSmoothness => currentSmoothness;
        public Color CurrentSoilColor => currentSoilColor;
        public bool IsSaturatedVisual => smoothedMoisture >= saturationVisualThreshold;

        private void Awake()
        {
            ResolveReferences();
            ForceRefresh();
        }

        private void LateUpdate()
        {
            if (simulation == null || soilRenderer == null)
            {
                ResolveReferences();
                if (simulation == null || soilRenderer == null)
                {
                    return;
                }
            }

            float targetMoisture = Mathf.Clamp01(simulation.Moisture);
            if (!initialized)
            {
                smoothedMoisture = targetMoisture;
                initialized = true;
            }
            else
            {
                // Lecture 1 exponential smoothing filter for frame-rate independent soil absorption look
                float blend = 1f - Mathf.Exp(-moistureSmoothingRate * Time.deltaTime);
                smoothedMoisture = Mathf.Lerp(smoothedMoisture, targetMoisture, blend);
            }

            if (Mathf.Abs(smoothedMoisture - lastAppliedMoisture) >= 0.0005f)
            {
                ApplySoilMaterialProperties(smoothedMoisture);
            }
        }

        public void ConfigureLinks(PlantSimulation targetSimulation, Renderer targetSoilRenderer)
        {
            simulation = targetSimulation;
            soilRenderer = targetSoilRenderer;
            ForceRefresh();
        }

        public void ForceRefresh()
        {
            ResolveReferences();
            lastAppliedMoisture = -1f;
            if (simulation != null)
            {
                smoothedMoisture = Mathf.Clamp01(simulation.Moisture);
                initialized = true;
            }

            if (soilRenderer != null)
            {
                ApplySoilMaterialProperties(smoothedMoisture);
            }
        }

        private void ApplySoilMaterialProperties(float moisture)
        {
            float m = Mathf.Clamp01(moisture);
            lastAppliedMoisture = m;
            float mid = Mathf.Clamp(moistMidpoint, 0.2f, 0.85f);

            if (m <= mid)
            {
                float t = Mathf.SmoothStep(0f, 1f, m / mid);
                currentSoilColor = Color.Lerp(drySoilColor, moistSoilColor, t);
                currentSmoothness = Mathf.Lerp(drySmoothness, moistSmoothness, t);
            }
            else
            {
                float t = Mathf.SmoothStep(0f, 1f, (m - mid) / Mathf.Max(0.01f, 1f - mid));
                currentSoilColor = Color.Lerp(moistSoilColor, saturatedSoilColor, t);
                // Accelerate specular wetness sheen once moisture crosses saturation risk threshold
                float wetCurve = Mathf.Pow(t, 1.35f);
                currentSmoothness = Mathf.Lerp(moistSmoothness, saturatedSmoothness, wetCurve);
            }

            soilMpb ??= new MaterialPropertyBlock();
            soilRenderer.GetPropertyBlock(soilMpb);
            soilMpb.SetColor(BaseColorId, currentSoilColor);
            soilMpb.SetColor(ColorId, currentSoilColor);
            soilMpb.SetFloat(SmoothnessId, currentSmoothness);
            soilMpb.SetFloat(MetallicId, 0f);
            soilRenderer.SetPropertyBlock(soilMpb);
        }

        private void ResolveReferences()
        {
            if (soilRenderer == null)
            {
                soilRenderer = GetComponent<Renderer>();
            }

            if (simulation == null)
            {
                simulation = GetComponentInParent<PlantSimulation>();
                if (simulation == null)
                {
                    simulation = FindAnyObjectByType<PlantSimulation>();
                }
            }
        }
    }
}
