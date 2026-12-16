using UnityEngine;
using VirtualPlantCaretaker.Simulation;

namespace VirtualPlantCaretaker.Environment
{
    /// <summary>
    /// Procedural PCM audio synthesizer and mixer for ambient garden wind,
    /// care interaction SFX, and FSM state chimes. Works out-of-the-box without
    /// external audio files while supporting drop-in custom AudioClips in Assets/Audio/.
    /// Owned by Member 3 (Care Interactions, Day/Night Lighting &amp; Spatial Audio).
    /// </summary>
    public class GardenAudioManager : MonoBehaviour
    {
        [Header("Simulation Link")]
        [SerializeField] private PlantSimulation simulation;

        [Header("Audio Sources (Auto-created if unassigned)")]
        [SerializeField] private AudioSource ambientSource;
        [SerializeField] private AudioSource sfxSource;

        [Header("Optional Custom Clips (Assets/Audio/)")]
        [SerializeField] private AudioClip customAmbientClip;
        [SerializeField] private AudioClip customWaterClip;
        [SerializeField] private AudioClip customFertilizeClip;
        [SerializeField] private AudioClip customPruneClip;
        [SerializeField] private AudioClip customLampClip;
        [SerializeField] private AudioClip customBloomChimeClip;
        [SerializeField] private AudioClip customWiltChimeClip;

        [Header("Volume & State")]
        [SerializeField, Range(0f, 1f)] private float ambientVolume = 0.22f;
        [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.55f;
        [SerializeField] private bool isMuted = false;

        private AudioClip activeAmbientClip;
        private AudioClip activeWaterClip;
        private AudioClip activeFertilizeClip;
        private AudioClip activePruneClip;
        private AudioClip activeLampClip;
        private AudioClip activeBloomChimeClip;
        private AudioClip activeWiltChimeClip;

        private const int SampleRate = 44100;

        public bool IsMuted => isMuted;

        private void Awake()
        {
            if (simulation == null) simulation = FindAnyObjectByType<PlantSimulation>();
            EnsureAudioSources();
            BuildAudioBank();
            StartAmbientLoop();
        }

        private void OnEnable()
        {
            if (simulation != null)
            {
                simulation.OnStateChanged += HandlePlantStateChanged;
            }
        }

        private void OnDisable()
        {
            if (simulation != null)
            {
                simulation.OnStateChanged -= HandlePlantStateChanged;
            }
        }

        public void ConfigureLinks(PlantSimulation targetSimulation)
        {
            if (simulation != null)
            {
                simulation.OnStateChanged -= HandlePlantStateChanged;
            }

            simulation = targetSimulation;
            if (isActiveAndEnabled && simulation != null)
            {
                simulation.OnStateChanged += HandlePlantStateChanged;
            }
        }

        public void SetMuted(bool muted)
        {
            isMuted = muted;
            if (ambientSource != null) ambientSource.mute = isMuted;
            if (sfxSource != null) sfxSource.mute = isMuted;
        }

        public bool ToggleMute()
        {
            SetMuted(!isMuted);
            return isMuted;
        }

        public void PlayWaterSfx() => PlayClip(activeWaterClip, 0.95f, 1.08f);
        public void PlayFertilizeSfx() => PlayClip(activeFertilizeClip, 0.98f, 1.04f);
        public void PlayPruneSfx() => PlayClip(activePruneClip, 0.95f, 1.10f);
        public void PlayLampToggleSfx(bool turnedOn) => PlayClip(activeLampClip, turnedOn ? 1.06f : 0.88f, turnedOn ? 1.08f : 0.92f);

        private void HandlePlantStateChanged(StateTransitionRecord record)
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (record.toState == PlantState.Wilting || record.toState == PlantState.Dormant)
            {
                PlayClip(activeWiltChimeClip, 1f, 1f);
            }
            else
            {
                PlayClip(activeBloomChimeClip, 1f, 1f);
            }
        }

        private void PlayClip(AudioClip clip, float minPitch, float maxPitch)
        {
            if (isMuted || sfxSource == null || clip == null)
            {
                return;
            }

            sfxSource.pitch = Random.Range(minPitch, maxPitch);
            sfxSource.PlayOneShot(clip, sfxVolume);
        }

        private void EnsureAudioSources()
        {
            AudioSource[] existing = GetComponents<AudioSource>();
            if (ambientSource == null)
            {
                ambientSource = existing.Length > 0 ? existing[0] : gameObject.AddComponent<AudioSource>();
            }

            if (sfxSource == null)
            {
                sfxSource = existing.Length > 1 ? existing[1] : gameObject.AddComponent<AudioSource>();
            }

            ambientSource.loop = true;
            ambientSource.playOnAwake = false;
            ambientSource.spatialBlend = 0f;
            ambientSource.volume = ambientVolume;
            ambientSource.mute = isMuted;

            sfxSource.loop = false;
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.volume = sfxVolume;
            sfxSource.mute = isMuted;
        }

        private void StartAmbientLoop()
        {
            if (ambientSource == null || activeAmbientClip == null)
            {
                return;
            }

            ambientSource.clip = activeAmbientClip;
            ambientSource.volume = ambientVolume;
            ambientSource.mute = isMuted;
            if (!ambientSource.isPlaying)
            {
                ambientSource.Play();
            }
        }

        private void BuildAudioBank()
        {
            activeAmbientClip = customAmbientClip != null ? customAmbientClip : SynthesizeGardenBreeze(4.0f);
            activeWaterClip = customWaterClip != null ? customWaterClip : SynthesizeWaterSplash(0.45f);
            activeFertilizeClip = customFertilizeClip != null ? customFertilizeClip : SynthesizeSparkleChime(0.55f);
            activePruneClip = customPruneClip != null ? customPruneClip : SynthesizePruneSnip(0.18f);
            activeLampClip = customLampClip != null ? customLampClip : SynthesizeSwitchClick(0.14f);
            activeBloomChimeClip = customBloomChimeClip != null ? customBloomChimeClip : SynthesizeStateChime(true, 0.70f);
            activeWiltChimeClip = customWiltChimeClip != null ? customWiltChimeClip : SynthesizeStateChime(false, 0.65f);
        }

        private static AudioClip SynthesizeGardenBreeze(float seconds)
        {
            int length = Mathf.RoundToInt(SampleRate * seconds);
            float[] data = new float[length];
            System.Random rng = new System.Random(101);
            float lp = 0f;

            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                // Smooth low-pass breeze filter
                lp += 0.025f * (white - lp);
                // Gentle looping swell (integer cycles for seamless loop)
                float swell = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (i / (float)length));
                // Subtle distant harmonic wind chime overtone
                float chime = 0.045f * Mathf.Sin(2f * Mathf.PI * 523.25f * t) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * (i / (float)length))), 4f);
                data[i] = Mathf.Clamp(lp * 0.42f * swell + chime, -0.8f, 0.8f);
            }

            return CreateClip("Synth_GardenBreeze", data);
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

                // Bubbly rising droplet harmonics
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
