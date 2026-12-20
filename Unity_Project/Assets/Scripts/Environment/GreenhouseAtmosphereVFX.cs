using UnityEngine;

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Lightweight procedural URP dust-mote and sunbeam particle ambience for the greenhouse.
    /// Dynamically responds to DayNightCycle solar intensity, weather cloud cover, Grow Lamp
    /// activation, and wind drift at minimal GPU cost (zero per-frame GC allocations).
    /// Owned by Member 4 (Dynamic Environment, Day/Night URP Lighting, Soil Wetness &amp; 3D Spatial Audio).
    /// </summary>
    public class GreenhouseAtmosphereVFX : MonoBehaviour
    {
        [Header("Links")]
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private Light growLampLight;
        [SerializeField] private ParticleSystem dustParticleSystem;

        [Header("Atmosphere Settings")]
        [SerializeField] private Vector3 emitterCenterOffset = new Vector3(0f, 1.45f, 0f);
        [SerializeField] private Vector3 emitterBoxSize = new Vector3(3.2f, 1.8f, 2.4f);
        [SerializeField, Range(8, 80)] private int maxParticles = 42;
        [SerializeField] private Color sunlitMoteColor = new Color(1.00f, 0.94f, 0.78f, 0.34f);
        [SerializeField] private Color lampMoteColor = new Color(0.98f, 0.72f, 0.95f, 0.30f);
        [SerializeField] private Color nightMoteColor = new Color(0.45f, 0.58f, 0.85f, 0.12f);

        private Material runtimeParticleMaterial;
        private Texture2D runtimeSoftDiscTexture;
        private ParticleSystem.MainModule cachedMain;
        private ParticleSystem.EmissionModule cachedEmission;
        private ParticleSystem.VelocityOverLifetimeModule cachedVelocity;
        private bool systemReady;

        private void Awake()
        {
            ResolveReferences();
            EnsureParticleSystem();
        }

        private void OnDestroy()
        {
            if (runtimeParticleMaterial != null)
            {
                Destroy(runtimeParticleMaterial);
                runtimeParticleMaterial = null;
            }

            if (runtimeSoftDiscTexture != null)
            {
                Destroy(runtimeSoftDiscTexture);
                runtimeSoftDiscTexture = null;
            }
        }

        public void ConfigureLinks(DayNightCycle targetDayNight, Light targetGrowLamp = null)
        {
            dayNightCycle = targetDayNight;
            growLampLight = targetGrowLamp;
            EnsureParticleSystem();
        }

        private void Update()
        {
            if (!systemReady)
            {
                return;
            }

            float daylight = dayNightCycle != null ? dayNightCycle.DaylightFactor : 0.75f;
            float weatherAlpha = dayNightCycle != null ? dayNightCycle.WeatherLightMultiplier : 1.0f;
            bool lampOn = dayNightCycle != null && dayNightCycle.IsGrowLampOn;
            float windStrength = dayNightCycle != null ? dayNightCycle.WindStrength : 0.25f;
            Vector3 windDir = dayNightCycle != null ? dayNightCycle.WindDirection : Vector3.right;

            float sunVisibility = Mathf.Clamp01(daylight * weatherAlpha);
            Color activeColor = Color.Lerp(nightMoteColor, sunlitMoteColor, sunVisibility);
            if (lampOn)
            {
                float lampWeight = Mathf.Lerp(0.75f, 0.28f, sunVisibility);
                activeColor = Color.Lerp(activeColor, lampMoteColor, lampWeight);
            }

            cachedMain.startColor = activeColor;
            cachedEmission.rateOverTime = Mathf.Lerp(3f, 9f, Mathf.Max(sunVisibility, lampOn ? 0.6f : 0f));

            Vector3 drift = windDir * (0.04f + 0.10f * windStrength);
            cachedVelocity.x = new ParticleSystem.MinMaxCurve(drift.x - 0.03f, drift.x + 0.03f);
            cachedVelocity.y = new ParticleSystem.MinMaxCurve(-0.025f, 0.035f);
            cachedVelocity.z = new ParticleSystem.MinMaxCurve(drift.z - 0.03f, drift.z + 0.03f);
        }

        private void EnsureParticleSystem()
        {
            if (dustParticleSystem == null)
            {
                dustParticleSystem = GetComponent<ParticleSystem>();
            }

            if (dustParticleSystem == null)
            {
                GameObject child = new GameObject("SunbeamDustMotes");
                child.transform.SetParent(transform, false);
                child.transform.position = emitterCenterOffset;
                dustParticleSystem = child.AddComponent<ParticleSystem>();
            }

            cachedMain = dustParticleSystem.main;
            cachedMain.loop = true;
            cachedMain.playOnAwake = true;
            cachedMain.simulationSpace = ParticleSystemSimulationSpace.World;
            cachedMain.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
            cachedMain.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.04f);
            cachedMain.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.042f);
            cachedMain.startColor = sunlitMoteColor;
            cachedMain.maxParticles = maxParticles;

            cachedEmission = dustParticleSystem.emission;
            cachedEmission.enabled = true;
            cachedEmission.rateOverTime = 7f;

            ParticleSystem.ShapeModule shape = dustParticleSystem.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = emitterBoxSize;

            cachedVelocity = dustParticleSystem.velocityOverLifetime;
            cachedVelocity.enabled = true;
            cachedVelocity.space = ParticleSystemSimulationSpace.World;

            ParticleSystem.ColorOverLifetimeModule colOverLife = dustParticleSystem.colorOverLifetime;
            colOverLife.enabled = true;
            Gradient fadeGradient = new Gradient();
            fadeGradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.25f),
                    new GradientAlphaKey(1f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = fadeGradient;

            ParticleSystemRenderer psRenderer = dustParticleSystem.GetComponent<ParticleSystemRenderer>();
            if (psRenderer != null)
            {
                psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                psRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psRenderer.receiveShadows = false;

                if (runtimeParticleMaterial == null)
                {
                    Shader urpParticleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                    if (urpParticleShader == null)
                    {
                        urpParticleShader = Shader.Find("Sprites/Default");
                    }

                    if (urpParticleShader != null)
                    {
                        runtimeSoftDiscTexture = CreateSoftDiscTexture(32);
                        runtimeParticleMaterial = new Material(urpParticleShader)
                        {
                            name = "Runtime_GreenhouseDustMat"
                        };
                        runtimeParticleMaterial.SetTexture("_BaseMap", runtimeSoftDiscTexture);
                        runtimeParticleMaterial.SetTexture("_MainTex", runtimeSoftDiscTexture);
                        runtimeParticleMaterial.SetFloat("_Surface", 1f); // Transparent
                        runtimeParticleMaterial.SetFloat("_Blend", 1f);   // Additive
                        runtimeParticleMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        runtimeParticleMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                        runtimeParticleMaterial.SetInt("_SrcBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
                        runtimeParticleMaterial.SetInt("_DstBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
                        runtimeParticleMaterial.SetInt("_ZWrite", 0);
                        runtimeParticleMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                        runtimeParticleMaterial.SetOverrideTag("RenderType", "Transparent");
                        runtimeParticleMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                        runtimeParticleMaterial.DisableKeyword("_ALPHATEST_ON");
                        runtimeParticleMaterial.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        runtimeParticleMaterial.renderQueue = 3000;
                    }
                }

                if (runtimeParticleMaterial != null)
                {
                    psRenderer.sharedMaterial = runtimeParticleMaterial;
                }
            }

            if (!dustParticleSystem.isPlaying)
            {
                dustParticleSystem.Play();
            }

            systemReady = true;
        }

        private static Texture2D CreateSoftDiscTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Synth_SoftDustDisc",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - r);
                    alpha = alpha * alpha * (3f - 2f * alpha); // smoothstep falloff
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private void ResolveReferences()
        {
            if (dayNightCycle == null)
            {
                dayNightCycle = GetComponentInParent<DayNightCycle>();
                if (dayNightCycle == null)
                {
                    dayNightCycle = FindAnyObjectByType<DayNightCycle>();
                }
            }
        }
    }
}
