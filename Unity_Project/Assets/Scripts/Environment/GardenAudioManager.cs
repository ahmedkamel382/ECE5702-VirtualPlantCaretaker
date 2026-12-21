using System.Collections.Generic;
using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// 3D spatialized audio manager and procedural PCM synthesizer with smooth day-to-night
    /// ambient crossfading (day breeze/birdsong -> night breeze/crickets), spatial care SFX,
    /// and multi-plant FSM state chimes. Works out-of-the-box via 44.1 kHz PCM synthesis while
    /// supporting optional CC0 AudioClip overrides in the Inspector.
    /// Owned by Member 4 (Dynamic Environment, Day/Night URP Lighting, Soil Wetness &amp; 3D Spatial Audio).
    /// </summary>
    public class GardenAudioManager : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private PlantSimulation simulation;
        [SerializeField] private DayNightCycle dayNightCycle;
        [SerializeField] private Transform defaultPlantAudioAnchor;
        [SerializeField] private Transform defaultLampAudioAnchor;

        [Header("Audio Sources (Auto-created if unassigned)")]
        [SerializeField] private AudioSource ambientSource;
        [SerializeField] private AudioSource nightAmbientSource;
        [SerializeField] private AudioSource sfxSource;

        [Header("Optional CC0 Custom Clips (Assets/Audio/)")]
        [SerializeField] private AudioClip customAmbientClip;
        [SerializeField] private AudioClip customNightAmbientClip;
        [SerializeField] private AudioClip customWaterClip;
        [SerializeField] private AudioClip customFertilizeClip;
        [SerializeField] private AudioClip customPruneClip;
        [SerializeField] private AudioClip customLampClip;
        [SerializeField] private AudioClip customBloomChimeClip;
        [SerializeField] private AudioClip customWiltChimeClip;

        [Header("Volume, Crossfade & 3D Spatial Settings")]
        [SerializeField, Range(0f, 1f)] private float ambientVolume = 0.22f;
        [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.58f;
        [SerializeField, Range(0f, 1f)] private float spatialSfxBlend = 0.90f;
        [SerializeField, Min(0.2f)] private float spatialMinDistance = 1.2f;
        [SerializeField, Min(2f)] private float spatialMaxDistance = 14.0f;
        [SerializeField, Range(0.5f, 8f)] private float ambientCrossfadeSpeed = 2.0f;
        [SerializeField] private bool isMuted = false;

        private AudioClip activeDayAmbientClip;
        private AudioClip activeNightAmbientClip;
        private AudioClip activeWaterClip;
        private AudioClip activeFertilizeClip;
        private AudioClip activePruneClip;
        private AudioClip activeLampClip;
        private AudioClip activeBloomChimeClip;
        private AudioClip activeWiltChimeClip;

        private readonly List<AudioClip> synthesizedClips = new List<AudioClip>(8);
        private readonly List<PlantSimulation> subscribedSimulations = new List<PlantSimulation>(8);
        private Transform spatialEmitterTransform;
        private float smoothedDayWeight = 1.0f;

        private const int SampleRate = 44100;

        public bool IsMuted => isMuted;
        public float DayAmbientWeight => smoothedDayWeight;
        public float NightAmbientWeight => 1f - smoothedDayWeight;

        // Read-only clip accessors & telemetry event for authentic demo/QA audio verification
        public AudioClip DayAmbientClip => activeDayAmbientClip;
        public AudioClip NightAmbientClip => activeNightAmbientClip;
        public AudioClip WaterSfxClip => activeWaterClip;
        public AudioClip FertilizeSfxClip => activeFertilizeClip;
        public AudioClip PruneSfxClip => activePruneClip;
        public AudioClip LampSfxClip => activeLampClip;
        public AudioClip BloomChimeClip => activeBloomChimeClip;
        public AudioClip WiltChimeClip => activeWiltChimeClip;

        public event System.Action<string, float, Vector3> OnAudioClipTriggered;

        private void Awake()
        {
            ResolveReferences();
            EnsureAudioSources();
            BuildAudioBank();
            StartAmbientLoops();
        }

        private void OnEnable()
        {
            SubscribeAllSimulations();
        }

        private void OnDisable()
        {
            UnsubscribeAllSimulations();
        }

        private void OnDestroy()
        {
            UnsubscribeAllSimulations();
            for (int i = 0; i < synthesizedClips.Count; i++)
            {
                if (synthesizedClips[i] != null)
                {
                    Destroy(synthesizedClips[i]);
                }
            }

            synthesizedClips.Clear();
        }

        private void Update()
        {
            UpdateDayNightAmbientCrossfade(Time.unscaledDeltaTime);
        }

        public void ConfigureLinks(PlantSimulation targetSimulation)
        {
            ConfigureLinks(targetSimulation, dayNightCycle, defaultPlantAudioAnchor);
        }

        public void ConfigureLinks(
            PlantSimulation targetSimulation,
            DayNightCycle targetDayNight,
            Transform plantAnchor = null,
            Transform lampAnchor = null)
        {
            UnsubscribeAllSimulations();

            simulation = targetSimulation;
            if (targetDayNight != null) dayNightCycle = targetDayNight;
            if (plantAnchor != null) defaultPlantAudioAnchor = plantAnchor;
            if (lampAnchor != null) defaultLampAudioAnchor = lampAnchor;

            if (defaultPlantAudioAnchor == null && simulation != null)
            {
                defaultPlantAudioAnchor = simulation.transform;
            }

            if (isActiveAndEnabled)
            {
                SubscribeAllSimulations();
            }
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

            if (!subscribedSimulations.Contains(targetSimulation))
            {
                subscribedSimulations.Add(targetSimulation);
                if (isActiveAndEnabled)
                {
                    targetSimulation.OnStateChanged += HandlePlantStateChanged;
                }
            }
        }

        public void UnregisterSimulation(PlantSimulation targetSimulation)
        {
            if (targetSimulation == null)
            {
                return;
            }

            targetSimulation.OnStateChanged -= HandlePlantStateChanged;
            subscribedSimulations.Remove(targetSimulation);
        }

        public void SetMuted(bool muted)
        {
            isMuted = muted;
            if (ambientSource != null) ambientSource.mute = isMuted;
            if (nightAmbientSource != null) nightAmbientSource.mute = isMuted;
            if (sfxSource != null) sfxSource.mute = isMuted;
        }

        public bool ToggleMute()
        {
            SetMuted(!isMuted);
            return isMuted;
        }

        // Backward-compatible 0-arg API (called directly by Member 3's GardenInteractionController)
        public void PlayWaterSfx() => PlayClipAt("Water", activeWaterClip, 0.95f, 1.08f, ResolvePlantPosition());
        public void PlayFertilizeSfx() => PlayClipAt("Fertilize", activeFertilizeClip, 0.98f, 1.04f, ResolvePlantPosition());
        public void PlayPruneSfx() => PlayClipAt("Prune", activePruneClip, 0.95f, 1.10f, ResolvePlantPosition());
        public void PlayLampToggleSfx(bool turnedOn) => PlayClipAt("Lamp", activeLampClip, turnedOn ? 1.06f : 0.88f, turnedOn ? 1.08f : 0.92f, ResolveLampPosition());

        // 3D Spatialized overloads for multi-plant interaction & Member 3 / Member 5 integration
        public void PlayWaterSfx(Vector3 worldPosition) => PlayClipAt("Water", activeWaterClip, 0.95f, 1.08f, worldPosition);
        public void PlayFertilizeSfx(Vector3 worldPosition) => PlayClipAt("Fertilize", activeFertilizeClip, 0.98f, 1.04f, worldPosition);
        public void PlayPruneSfx(Vector3 worldPosition) => PlayClipAt("Prune", activePruneClip, 0.95f, 1.10f, worldPosition);
        public void PlayLampToggleSfx(bool turnedOn, Vector3 worldPosition) => PlayClipAt("Lamp", activeLampClip, turnedOn ? 1.06f : 0.88f, turnedOn ? 1.08f : 0.92f, worldPosition);
        public void PlayBloomChime(Vector3? worldPosition = null) => PlayClipAt("Bloom", activeBloomChimeClip, 1f, 1f, worldPosition ?? ResolvePlantPosition());
        public void PlayWiltChime(Vector3? worldPosition = null) => PlayClipAt("Wilt", activeWiltChimeClip, 1f, 1f, worldPosition ?? ResolvePlantPosition());

        public void PlayCareSFX(CareTool tool, Vector3? worldPosition = null, bool lampTurnedOn = true)
        {
            switch (tool)
            {
                case CareTool.Water:
                    PlayWaterSfx(worldPosition ?? ResolvePlantPosition());
                    break;
                case CareTool.Fertilize:
                    PlayFertilizeSfx(worldPosition ?? ResolvePlantPosition());
                    break;
                case CareTool.Prune:
                    PlayPruneSfx(worldPosition ?? ResolvePlantPosition());
                    break;
                case CareTool.ToggleGrowLamp:
                    PlayLampToggleSfx(lampTurnedOn, worldPosition ?? ResolveLampPosition());
                    break;
            }
        }

        private void HandlePlantStateChanged(StateTransitionRecord record)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (record.toState == PlantState.Wilting || record.toState == PlantState.Dormant)
            {
                PlayWiltChime(ResolvePlantPosition());
            }
            else
            {
                PlayBloomChime(ResolvePlantPosition());
            }
        }

        private void PlayClipAt(string clipKey, AudioClip clip, float minPitch, float maxPitch, Vector3 worldPosition)
        {
            if (isMuted || sfxSource == null || clip == null)
            {
                return;
            }

            if (spatialEmitterTransform != null)
            {
                spatialEmitterTransform.position = worldPosition;
            }

            float chosenPitch = Random.Range(minPitch, maxPitch);
            sfxSource.pitch = chosenPitch;
            sfxSource.PlayOneShot(clip, sfxVolume);
            OnAudioClipTriggered?.Invoke(clipKey, chosenPitch, worldPosition);
        }

        private void UpdateDayNightAmbientCrossfade(float dt)
        {
            if (ambientSource == null && nightAmbientSource == null)
            {
                return;
            }

            float targetDay = dayNightCycle != null
                ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(dayNightCycle.DaylightFactor * 1.4f))
                : 1f;

            float blend = 1f - Mathf.Exp(-ambientCrossfadeSpeed * dt);
            smoothedDayWeight = Mathf.Lerp(smoothedDayWeight, targetDay, blend);

            float windScale = dayNightCycle != null
                ? Mathf.Lerp(0.85f, 1.25f, dayNightCycle.WindStrength)
                : 1.0f;

            // Equal-power crossfade keeps perceived loudness steady through dawn & dusk
            float dayGain = Mathf.Sqrt(Mathf.Clamp01(smoothedDayWeight)) * ambientVolume * windScale;
            float nightGain = Mathf.Sqrt(Mathf.Clamp01(1f - smoothedDayWeight)) * ambientVolume * windScale;

            if (ambientSource != null)
            {
                ambientSource.volume = Mathf.Clamp01(dayGain);
                ambientSource.mute = isMuted;
            }

            if (nightAmbientSource != null)
            {
                nightAmbientSource.volume = Mathf.Clamp01(nightGain);
                nightAmbientSource.mute = isMuted;
            }
        }

        private void EnsureAudioSources()
        {
            AudioSource[] existing = GetComponents<AudioSource>();
            if (ambientSource == null)
            {
                ambientSource = existing.Length > 0 ? existing[0] : gameObject.AddComponent<AudioSource>();
            }

            if (nightAmbientSource == null)
            {
                nightAmbientSource = existing.Length > 1 ? existing[1] : gameObject.AddComponent<AudioSource>();
            }

            // Dedicated child transform for 3D spatialized SFX so moving the emitter never moves GardenSystems
            Transform existingEmitter = transform.Find("SpatialSfxEmitter");
            if (existingEmitter != null)
            {
                spatialEmitterTransform = existingEmitter;
                if (sfxSource == null || sfxSource.gameObject == gameObject)
                {
                    sfxSource = existingEmitter.GetComponent<AudioSource>();
                }
            }

            if (spatialEmitterTransform == null)
            {
                GameObject emitterObj = new GameObject("SpatialSfxEmitter");
                emitterObj.transform.SetParent(transform, false);
                spatialEmitterTransform = emitterObj.transform;
            }

            if (sfxSource == null || sfxSource == ambientSource || sfxSource == nightAmbientSource)
            {
                sfxSource = spatialEmitterTransform.GetComponent<AudioSource>();
                if (sfxSource == null)
                {
                    sfxSource = spatialEmitterTransform.gameObject.AddComponent<AudioSource>();
                }
            }

            ambientSource.loop = true;
            ambientSource.playOnAwake = false;
            ambientSource.spatialBlend = 0f;
            ambientSource.volume = ambientVolume;
            ambientSource.mute = isMuted;

            nightAmbientSource.loop = true;
            nightAmbientSource.playOnAwake = false;
            nightAmbientSource.spatialBlend = 0f;
            nightAmbientSource.volume = 0f;
            nightAmbientSource.mute = isMuted;

            sfxSource.loop = false;
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = spatialSfxBlend;
            sfxSource.rolloffMode = AudioRolloffMode.Logarithmic;
            sfxSource.minDistance = spatialMinDistance;
            sfxSource.maxDistance = spatialMaxDistance;
            sfxSource.dopplerLevel = 0f;
            sfxSource.volume = sfxVolume;
            sfxSource.mute = isMuted;
        }

        private void StartAmbientLoops()
        {
            if (ambientSource != null && activeDayAmbientClip != null)
            {
                ambientSource.clip = activeDayAmbientClip;
                ambientSource.mute = isMuted;
                if (!ambientSource.isPlaying)
                {
                    ambientSource.Play();
                }
            }

            if (nightAmbientSource != null && activeNightAmbientClip != null)
            {
                nightAmbientSource.clip = activeNightAmbientClip;
                nightAmbientSource.mute = isMuted;
                if (!nightAmbientSource.isPlaying)
                {
                    nightAmbientSource.Play();
                }
            }

            UpdateDayNightAmbientCrossfade(1f);
        }

        private void BuildAudioBank()
        {
            activeDayAmbientClip = customAmbientClip != null ? customAmbientClip : RegisterSynth(SynthesizeDayAmbience(6.0f));
            activeNightAmbientClip = customNightAmbientClip != null ? customNightAmbientClip : RegisterSynth(SynthesizeNightAmbience(6.0f));
            activeWaterClip = customWaterClip != null ? customWaterClip : RegisterSynth(SynthesizeWaterSplash(0.45f));
            activeFertilizeClip = customFertilizeClip != null ? customFertilizeClip : RegisterSynth(SynthesizeSparkleChime(0.55f));
            activePruneClip = customPruneClip != null ? customPruneClip : RegisterSynth(SynthesizePruneSnip(0.18f));
            activeLampClip = customLampClip != null ? customLampClip : RegisterSynth(SynthesizeSwitchClick(0.14f));
            activeBloomChimeClip = customBloomChimeClip != null ? customBloomChimeClip : RegisterSynth(SynthesizeStateChime(true, 0.70f));
            activeWiltChimeClip = customWiltChimeClip != null ? customWiltChimeClip : RegisterSynth(SynthesizeStateChime(false, 0.65f));
        }

        private AudioClip RegisterSynth(AudioClip clip)
        {
            if (clip != null)
            {
                synthesizedClips.Add(clip);
            }

            return clip;
        }

        private void SubscribeAllSimulations()
        {
            if (simulation != null && !subscribedSimulations.Contains(simulation))
            {
                subscribedSimulations.Add(simulation);
            }

            PlantSimulation[] discovered = FindObjectsByType<PlantSimulation>();
            for (int i = 0; i < discovered.Length; i++)
            {
                if (discovered[i] != null && !subscribedSimulations.Contains(discovered[i]))
                {
                    subscribedSimulations.Add(discovered[i]);
                }
            }

            for (int i = 0; i < subscribedSimulations.Count; i++)
            {
                PlantSimulation sim = subscribedSimulations[i];
                if (sim != null)
                {
                    sim.OnStateChanged -= HandlePlantStateChanged;
                    sim.OnStateChanged += HandlePlantStateChanged;
                }
            }
        }

        private void UnsubscribeAllSimulations()
        {
            for (int i = 0; i < subscribedSimulations.Count; i++)
            {
                if (subscribedSimulations[i] != null)
                {
                    subscribedSimulations[i].OnStateChanged -= HandlePlantStateChanged;
                }
            }
        }

        private Vector3 ResolvePlantPosition()
        {
            if (defaultPlantAudioAnchor != null)
            {
                return defaultPlantAudioAnchor.position + Vector3.up * 0.35f;
            }

            if (simulation != null)
            {
                return simulation.transform.position + Vector3.up * 0.35f;
            }

            return new Vector3(0f, 1.0f, 0f);
        }

        private Vector3 ResolveLampPosition()
        {
            if (defaultLampAudioAnchor != null)
            {
                return defaultLampAudioAnchor.position;
            }

            GameObject lampObj = GameObject.Find("GrowLampSpotLight");
            if (lampObj != null)
            {
                defaultLampAudioAnchor = lampObj.transform;
                return defaultLampAudioAnchor.position;
            }

            return new Vector3(-0.08f, 1.82f, -0.02f);
        }

        private void ResolveReferences()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            if (dayNightCycle == null) dayNightCycle = FindAnyObjectByType<DayNightCycle>();
            if (defaultPlantAudioAnchor == null && simulation != null)
            {
                defaultPlantAudioAnchor = simulation.transform;
            }
        }

        private static AudioClip SynthesizeDayAmbience(float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];
            System.Random rng = new System.Random(101);
            float lp = 0f;

            // Two gentle distant birdsong chirp windows inside the 6-second seamless loop
            const float chirp1Start = 1.25f;
            const float chirp2Start = 4.10f;

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.025f * (white - lp);
                float swell = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (i / (float)length));

                float bird = 0f;
                if (t >= chirp1Start && t < chirp1Start + 0.24f)
                {
                    float lt = t - chirp1Start;
                    float env = Mathf.Sin((lt / 0.24f) * Mathf.PI);
                    float freq = 2350f + 520f * Mathf.Sin(lt * 26f);
                    bird += Mathf.Sin(2f * Mathf.PI * freq * lt) * env * 0.055f;
                }
                else if (t >= chirp2Start && t < chirp2Start + 0.30f)
                {
                    float lt = t - chirp2Start;
                    float env = Mathf.Sin((lt / 0.30f) * Mathf.PI);
                    float freq = 2680f - 440f * (lt / 0.30f) + 210f * Mathf.Sin(lt * 34f);
                    bird += Mathf.Sin(2f * Mathf.PI * freq * lt) * env * 0.048f;
                }

                data[i] = Mathf.Clamp(lp * 0.40f * swell + bird, -0.8f, 0.8f);
            }

            return CreateClip("Synth_DayGardenAmbience", data);
        }

        private static AudioClip SynthesizeNightAmbience(float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];
            System.Random rng = new System.Random(404);
            float lp = 0f;

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Softer, deeper nocturnal breeze filter
                lp += 0.014f * (white - lp);
                float swell = 0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * (i / (float)length));

                // Rhythmic soft cricket pulse (4 pulses per 6s loop, seamless wrap)
                float cycle = Mathf.Repeat(t, 1.5f);
                float cricket = 0f;
                if (cycle < 0.22f)
                {
                    float gate = Mathf.Sin((cycle / 0.22f) * Mathf.PI);
                    float trill = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 28f * cycle);
                    cricket = Mathf.Sin(2f * Mathf.PI * 4150f * t) * gate * trill * 0.036f;
                }

                data[i] = Mathf.Clamp(lp * 0.30f * swell + cricket, -0.8f, 0.8f);
            }

            return CreateClip("Synth_NightGardenAmbience", data);
        }

        private static AudioClip SynthesizeWaterSplash(float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];
            System.Random rng = new System.Random(202);
            float bp = 0f;

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Sin(Mathf.Clamp01(t / seconds) * Mathf.PI) * Mathf.Exp(-t * 3.2f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                bp += 0.14f * (white - bp);

                float drop1 = Mathf.Sin(2f * Mathf.PI * (420f + 680f * t) * t) * Mathf.Exp(-t * 14f) * 0.25f;
                float drop2 = t > 0.12f
                    ? Mathf.Sin(2f * Mathf.PI * (520f + 740f * (t - 0.12f)) * (t - 0.12f)) * Mathf.Exp(-(t - 0.12f) * 16f) * 0.22f
                    : 0f;

                data[i] = Mathf.Clamp((bp * 0.55f * env) + drop1 + drop2, -0.9f, 0.9f);
            }

            return CreateClip("Synth_WaterSplash", data);
        }

        private static AudioClip SynthesizeSparkleChime(float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5-E5-G5-C6

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float sample = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float start = n * 0.065f;
                    if (t >= start)
                    {
                        float lt = t - start;
                        float env = Mathf.Exp(-lt * 7.5f) * Mathf.Clamp01(lt / 0.008f);
                        sample += Mathf.Sin(2f * Mathf.PI * notes[n] * lt) * env * 0.22f;
                    }
                }
                data[i] = Mathf.Clamp(sample, -0.9f, 0.9f);
            }

            return CreateClip("Synth_FertilizeChime", data);
        }

        private static AudioClip SynthesizePruneSnip(float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];
            System.Random rng = new System.Random(303);

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float click = Mathf.Sin(2f * Mathf.PI * (2400f - 1200f * t) * t) * Mathf.Exp(-t * 48f) * 0.45f;
                float rustle = white * Mathf.Exp(-t * 24f) * 0.25f;
                data[i] = Mathf.Clamp(click + rustle, -0.9f, 0.9f);
            }

            return CreateClip("Synth_PruneSnip", data);
        }

        private static AudioClip SynthesizeSwitchClick(float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float click = Mathf.Sin(2f * Mathf.PI * 1180f * t) * Mathf.Exp(-t * 60f) * 0.45f;
                float body = Mathf.Sin(2f * Mathf.PI * 240f * t) * Mathf.Exp(-t * 28f) * 0.28f;
                data[i] = Mathf.Clamp(click + body, -0.9f, 0.9f);
            }

            return CreateClip("Synth_LampClick", data);
        }

        private static AudioClip SynthesizeStateChime(bool positive, float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];
            float[] freqs = positive
                ? new[] { 440f, 554.37f, 659.25f, 880f } // A major rising
                : new[] { 440f, 392f, 329.63f };         // gentle descending

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float s = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    float start = n * 0.09f;
                    if (t >= start)
                    {
                        float lt = t - start;
                        float env = Mathf.Exp(-lt * 5.2f) * Mathf.Clamp01(lt / 0.01f);
                        s += Mathf.Sin(2f * Mathf.PI * freqs[n] * lt) * env * 0.22f;
                    }
                }
                data[i] = Mathf.Clamp(s, -0.9f, 0.9f);
            }

            return CreateClip(positive ? "Synth_PositiveChime" : "Synth_WiltChime", data);
        }

        private static AudioClip CreateClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
