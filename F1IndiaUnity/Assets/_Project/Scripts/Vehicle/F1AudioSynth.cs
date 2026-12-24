using System;
using UnityEngine;

namespace F1India.Vehicle
{
    /// <summary>
    /// Procedural PCM synthesizer for WebGL-ready zero-download F1 audio:
    /// multi-harmonic screaming F1 engine loop, tire screech / gravel slip loop,
    /// iconic Indian multi-tone musical airhorn fanfare, and punchy impact thud.
    /// </summary>
    [RequireComponent(typeof(F1CarController))]
    public class F1AudioSynth : MonoBehaviour
    {
        public static float MasterGain = 0.72f;
        public static float EngineGain = 0.34f;
        public static float SfxGain = 0.65f;

        private const int SampleRate = 44100;

        private F1CarController _car;
        private AudioSource _engineSrc;
        private AudioSource _skidSrc;
        private AudioSource _sfxSrc;
        private AudioClip _hornClip;
        private AudioClip _impactClip;
        private float _shiftBlip;

        public bool EngineIsPlaying => _engineSrc != null && _engineSrc.isPlaying;

        private void Awake()
        {
            _car = GetComponent<F1CarController>();

            _engineSrc = CreateSource("Audio_Engine", true);
            _engineSrc.clip = BuildEngineLoopClip();
            _engineSrc.volume = EngineGain * MasterGain;

            _skidSrc = CreateSource("Audio_Skid", true);
            _skidSrc.clip = BuildSkidLoopClip();
            _skidSrc.volume = 0f;

            _sfxSrc = CreateSource("Audio_SFX", false);
            _hornClip = BuildIndianHornClip();
            _impactClip = BuildImpactClip();

            _car.OnHornPressed += PlayHorn;
            _car.OnImpact += PlayImpact;
            _car.OnGearShifted += OnGearShift;
        }

        private void Start()
        {
            _engineSrc.Play();
            _skidSrc.Play();
        }

        private void OnDestroy()
        {
            if (_car == null) return;
            _car.OnHornPressed -= PlayHorn;
            _car.OnImpact -= PlayImpact;
            _car.OnGearShifted -= OnGearShift;
        }

        private void Update()
        {
            if (_car == null) return;
            _shiftBlip = Mathf.MoveTowards(_shiftBlip, 0f, Time.deltaTime * 5f);

            float rpmT = _car.NormalizedRpm;
            float targetPitch = Mathf.Lerp(0.58f, 2.15f, rpmT) + _shiftBlip * 0.14f + (_car.IsDrsActive ? 0.12f : 0f);
            _engineSrc.pitch = Mathf.Lerp(_engineSrc.pitch, targetPitch, Time.deltaTime * 12f);
            float throttleBoost = 0.55f + 0.45f * Mathf.Clamp01(Mathf.Abs(_car.ThrottleInput));
            _engineSrc.volume = EngineGain * MasterGain * throttleBoost;

            float skidTarget = 0f;
            if (_car.IsGrounded && _car.SpeedKmh > 24f)
            {
                float slip = Mathf.Max(_car.LateralSlipRatio, _car.HandbrakeInput ? 0.85f : 0f);
                if (slip > 0.24f)
                    skidTarget = Mathf.Clamp01((slip - 0.24f) / 0.5f) * 0.35f * SfxGain * MasterGain;
                if (_car.CurrentSurface != DriveSurface.Asphalt)
                    skidTarget = Mathf.Max(skidTarget, Mathf.Clamp01(_car.SpeedKmh / 160f) * 0.16f * SfxGain * MasterGain);
            }
            _skidSrc.volume = Mathf.Lerp(_skidSrc.volume, skidTarget, Time.deltaTime * 10f);
            _skidSrc.pitch = _car.CurrentSurface == DriveSurface.Asphalt ? 1.15f : 0.45f;
        }

        private void OnGearShift(int gear)
        {
            if (gear > 1) _shiftBlip = 1f;
        }

        public void PlayHorn()
        {
            if (_sfxSrc != null && _hornClip != null)
                _sfxSrc.PlayOneShot(_hornClip, SfxGain * MasterGain);
        }

        public void PlayImpact(float intensity)
        {
            if (_sfxSrc != null && _impactClip != null)
                _sfxSrc.PlayOneShot(_impactClip, Mathf.Clamp(0.25f + intensity * 0.75f, 0.2f, 1f) * SfxGain * MasterGain);
        }

        private AudioSource CreateSource(string name, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = 0f;
            return src;
        }

        private static AudioClip BuildEngineLoopClip()
        {
            const float freq = 148f;
            const int samples = SampleRate; // exact 1s seamless harmonic loop
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float phase = t * freq * Mathf.PI * 2f;
                // Layered F1 V10-style harmonics
                float w = Mathf.Sin(phase) * 0.36f
                        + Mathf.Sin(phase * 2f) * 0.26f
                        + Mathf.Sin(phase * 3f) * 0.16f
                        + Mathf.Sin(phase * 4.5f) * 0.10f
                        + Mathf.Sin(phase * 0.5f) * 0.18f;
                // Subtle soft saturation grit
                data[i] = (float)Math.Tanh(w * 1.45) * 0.55f;
            }
            var clip = AudioClip.Create("F1_EngineLoop", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildSkidLoopClip()
        {
            const int samples = SampleRate;
            float[] data = new float[samples];
            var rng = new System.Random(42);
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.72f + white * 0.28f;
                float chirp = Mathf.Sin((float)i / SampleRate * 1420f * Mathf.PI * 2f) * 0.18f;
                data[i] = (lp * 0.7f + chirp) * 0.45f;
            }
            ApplyFade(data, 220);
            var clip = AudioClip.Create("F1_SkidLoop", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildIndianHornClip()
        {
            // Classic Indian highway musical multi-tone fanfare ("La Cucaracha / Desi Airhorn" vibe)
            float[] notes = { 523.25f, 523.25f, 659.25f, 783.99f, 659.25f, 880.00f };
            float[] durs  = { 0.09f,   0.09f,   0.11f,   0.14f,   0.09f,   0.26f };
            int total = 0;
            for (int n = 0; n < durs.Length; n++) total += Mathf.RoundToInt(durs[n] * SampleRate);
            float[] data = new float[total];
            int cursor = 0;
            for (int n = 0; n < notes.Length; n++)
            {
                int len = Mathf.RoundToInt(durs[n] * SampleRate);
                float f = notes[n];
                for (int i = 0; i < len && cursor + i < total; i++)
                {
                    float t = (float)i / SampleRate;
                    float env = Mathf.Clamp01(i / 220f) * Mathf.Clamp01((len - i) / 440f);
                    float p = t * f * Mathf.PI * 2f;
                    float wave = Mathf.Sin(p) * 0.50f + Mathf.Sin(p * 2f) * 0.30f + Mathf.Sin(p * 3f) * 0.18f;
                    data[cursor + i] = (float)Math.Tanh(wave * 1.5) * 0.55f * env;
                }
                cursor += len;
            }
            ApplyFade(data, 220);
            var clip = AudioClip.Create("Indian_Airhorn", total, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildImpactClip()
        {
            int samples = Mathf.RoundToInt(0.18f * SampleRate);
            float[] data = new float[samples];
            var rng = new System.Random(99);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 22f);
                float thud = Mathf.Sin(t * (120f - t * 320f) * Mathf.PI * 2f) * 0.7f;
                float grit = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.3f * Mathf.Exp(-t * 35f);
                data[i] = (thud + grit) * env * 0.7f;
            }
            ApplyFade(data, 120);
            var clip = AudioClip.Create("F1_Impact", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static void ApplyFade(float[] data, int fadeSamples)
        {
            int n = Mathf.Min(fadeSamples, data.Length / 2);
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                data[i] *= k;
                data[data.Length - 1 - i] *= k;
            }
        }
    }
}
