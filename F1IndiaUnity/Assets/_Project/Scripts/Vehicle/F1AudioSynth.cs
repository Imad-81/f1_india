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
        private AudioSource _echoSrc;
        private AudioSource _windSrc;
        private AudioSource _skidSrc;
        private AudioSource _sfxSrc;
        private AudioClip _hornClip;
        private AudioClip _impactClip;
        private AudioClip _crashCrunchClip;
        private AudioClip _shiftPopClip;
        private AudioClip _boostWhooshClip;
        private AudioClip _crackleClip;
        private float _shiftBlip;
        private float _prevThrottle;
        private float _crackleCooldown;
        private bool _echoStarted;

        // Underpass/portico echo zones (Main Gate, Admin Block, Hyderabad Gateway)
        private static readonly Vector3[] EchoZones =
        {
            new Vector3(124.7f, 0f, 218.3f),   // Woxsen Main Gate canopy
            new Vector3(165.3f, 0f, -124.7f),  // Admin Block portico
            new Vector3(1957.0f, 0f, -135.0f), // Hyderabad City Gateway
        };

        public bool EngineIsPlaying => _engineSrc != null && _engineSrc.isPlaying;

        private void Awake()
        {
            _car = GetComponent<F1CarController>();

            var engineClip = BuildEngineLoopClip();
            _engineSrc = CreateSource("Audio_Engine", true);
            _engineSrc.clip = engineClip;
            _engineSrc.volume = EngineGain * MasterGain;

            // WebGL2-safe underpass echo (detuned offset duplicate — no AudioReverbFilter!)
            _echoSrc = CreateSource("Audio_EngineEcho", true);
            _echoSrc.clip = engineClip;
            _echoSrc.volume = 0f;

            // Speed-coupled Deccan wind & road rush
            _windSrc = CreateSource("Audio_WindRush", true);
            _windSrc.clip = BuildWindRushClip();
            _windSrc.volume = 0f;

            _skidSrc = CreateSource("Audio_Skid", true);
            _skidSrc.clip = BuildSkidLoopClip();
            _skidSrc.volume = 0f;

            _sfxSrc = CreateSource("Audio_SFX", false);
            _hornClip = BuildIndianHornClip();
            _impactClip = BuildImpactClip();
            _crashCrunchClip = BuildCrashCrunchClip();
            _shiftPopClip = BuildShiftPopClip();
            _boostWhooshClip = BuildBoostWhooshClip();
            _crackleClip = BuildShiftPopClip();

            _car.OnHornPressed += PlayHorn;
            _car.OnImpact += PlayImpact;
            _car.OnVehicleCrash += OnVehicleCrash;
            _car.OnGearShifted += OnGearShift;
            _car.OnDriftBoost += OnDriftBoost;
        }

        private void Start()
        {
            _engineSrc.Play();
            _windSrc.Play();
            _skidSrc.Play();
            if (!_echoStarted)
            {
                _echoSrc.time = 0.045f;
                _echoSrc.Play();
                _echoStarted = true;
            }
        }

        private void OnDestroy()
        {
            if (_car == null) return;
            _car.OnHornPressed -= PlayHorn;
            _car.OnImpact -= PlayImpact;
            _car.OnVehicleCrash -= OnVehicleCrash;
            _car.OnGearShifted -= OnGearShift;
            _car.OnDriftBoost -= OnDriftBoost;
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

            // Underpass/portico echo volume boost under Main Gate, Admin, or Hyderabad Gateway
            float echoFactor = 0f;
            Vector3 cp = _car.transform.position;
            for (int i = 0; i < EchoZones.Length; i++)
            {
                float d = Vector2.Distance(new Vector2(cp.x, cp.z), new Vector2(EchoZones[i].x, EchoZones[i].z));
                echoFactor = Mathf.Max(echoFactor, 1f - Mathf.Clamp01((d - 14f) / 36f));
            }
            if (_echoSrc != null)
            {
                _echoSrc.pitch = Mathf.Lerp(_echoSrc.pitch, targetPitch * 0.992f, Time.deltaTime * 10f);
                _echoSrc.volume = Mathf.Lerp(_echoSrc.volume, EngineGain * MasterGain * throttleBoost * (0.48f * echoFactor), Time.deltaTime * 6f);
            }

            // Soft Deccan wind & road rush scaling smoothly with speed (drops 25% inside slipstream pocket!)
            if (_windSrc != null)
            {
                float spdT = Mathf.Clamp01(_car.SpeedKmh / 320f);
                float draftDuck = 1f - 0.25f * _car.SlipstreamFactor;
                _windSrc.volume = Mathf.Lerp(_windSrc.volume, spdT * spdT * 0.24f * draftDuck * SfxGain * MasterGain, Time.deltaTime * 5f);
                _windSrc.pitch = Mathf.Lerp(0.70f, 1.35f, spdT);
            }

            // Off-throttle exhaust overrun crackles/pops on lift from high RPM
            if (_crackleCooldown > 0f) _crackleCooldown -= Time.deltaTime;
            if (_prevThrottle > 0.55f && _car.ThrottleInput < 0.1f && _car.NormalizedRpm > 0.62f && _crackleCooldown <= 0f)
            {
                _crackleCooldown = 0.55f;
                if (_sfxSrc != null && _crackleClip != null)
                    _sfxSrc.PlayOneShot(_crackleClip, 0.26f * SfxGain * MasterGain);
            }
            _prevThrottle = _car.ThrottleInput;

            float skidTarget = 0f;
            if (_car.IsGrounded && _car.SpeedKmh > 24f)
            {
                float slip = Mathf.Max(_car.LateralSlipRatio, _car.HandbrakeInput ? 0.85f : 0f);
                if (slip > 0.16f)
                    skidTarget = Mathf.Clamp01((slip - 0.16f) / 0.5f) * 0.36f * SfxGain * MasterGain;
                if (_car.CurrentSurface != DriveSurface.Asphalt)
                    skidTarget = Mathf.Max(skidTarget, Mathf.Clamp01(_car.SpeedKmh / 160f) * 0.16f * SfxGain * MasterGain);
                else if (_car.CurrentWetness > 0.25f && _car.SpeedKmh > 35f)
                    skidTarget = Mathf.Max(skidTarget, Mathf.Clamp01(_car.SpeedKmh / 170f) * _car.CurrentWetness * 0.22f * SfxGain * MasterGain);
            }
            _skidSrc.volume = Mathf.Lerp(_skidSrc.volume, skidTarget, Time.deltaTime * 10f);
            _skidSrc.pitch = _car.CurrentSurface == DriveSurface.Asphalt
                ? (_car.CurrentWetness > 0.25f ? 0.78f : 1.15f)
                : 0.45f;
        }

        private void OnGearShift(int gear)
        {
            if (gear > 1)
            {
                _shiftBlip = 1f;
                if (_sfxSrc != null && _shiftPopClip != null && _car != null && _car.SpeedKmh > 35f)
                    _sfxSrc.PlayOneShot(_shiftPopClip, 0.35f * SfxGain * MasterGain);
            }
        }

        private void OnDriftBoost(int tier)
        {
            if (_sfxSrc != null && _boostWhooshClip != null)
                _sfxSrc.PlayOneShot(_boostWhooshClip, (tier == 2 ? 0.72f : 0.48f) * SfxGain * MasterGain);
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

        private void OnVehicleCrash(float intensity, Vector3 hitPos)
        {
            if (_sfxSrc != null && _crashCrunchClip != null)
            {
                _sfxSrc.pitch = UnityEngine.Random.Range(0.88f, 1.14f);
                _sfxSrc.PlayOneShot(_crashCrunchClip, Mathf.Clamp(0.45f + intensity * 0.55f, 0.35f, 1f) * SfxGain * MasterGain);
            }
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

        private static AudioClip BuildWindRushClip()
        {
            const int samples = SampleRate * 2;
            float[] data = new float[samples];
            var rng = new System.Random(1337);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < samples; i++)
            {
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 = lp1 * 0.88f + white * 0.12f;
                lp2 = lp2 * 0.96f + lp1 * 0.04f;
                data[i] = lp2 * 0.65f;
            }
            ApplyFade(data, 600);
            var clip = AudioClip.Create("F1_WindRush", samples, 1, SampleRate, false);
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

        private static AudioClip BuildShiftPopClip()
        {
            int samples = Mathf.RoundToInt(0.11f * SampleRate);
            float[] data = new float[samples];
            var rng = new System.Random(314);
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 36f);
                float pop = Mathf.Sin(t * (165f - t * 620f) * Mathf.PI * 2f) * 0.55f;
                float crackle = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.45f;
                data[i] = (pop + crackle) * env * 0.85f;
            }
            ApplyFade(data, 60);
            var clip = AudioClip.Create("F1_ShiftPop", samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildBoostWhooshClip()
        {
            int samples = Mathf.RoundToInt(0.45f * SampleRate);
            float[] data = new float[samples];
            var rng = new System.Random(271);
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Clamp01(t * 14f) * Mathf.Exp(-t * 5.2f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.82f + white * 0.18f;
                float sweep = Mathf.Sin(t * (220f + t * 920f) * Mathf.PI * 2f) * 0.35f;
                data[i] = (lp * 0.9f + sweep) * env * 0.72f;
            }
            ApplyFade(data, 180);
            var clip = AudioClip.Create("F1_BoostWhoosh", samples, 1, SampleRate, false);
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

        private static AudioClip BuildCrashCrunchClip()
        {
            int samples = Mathf.RoundToInt(0.38f * SampleRate);
            float[] data = new float[samples];
            var rng = new System.Random(777);
            float hpPrev = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float envLow = Mathf.Exp(-t * 14f);
                float envMetal = Mathf.Exp(-t * 9.5f);
                float envGlass = Mathf.Exp(-t * 16f) * Mathf.Clamp01((t - 0.015f) * 120f);

                // Low chassis crunch thud (95Hz -> 32Hz)
                float fLow = Mathf.Lerp(95f, 32f, Mathf.Clamp01(t / 0.22f));
                float thud = Mathf.Sin(t * fLow * Mathf.PI * 2f) * envLow * 0.62f;

                // Inharmonic crumpled sheet-metal ring (310Hz + 580Hz + 890Hz)
                float metal = (Mathf.Sin(t * 310f * Mathf.PI * 2f) * 0.28f
                             + Mathf.Sin(t * 580f * Mathf.PI * 2f) * 0.22f
                             + Mathf.Sin(t * 890f * Mathf.PI * 2f) * 0.14f) * envMetal;

                // High-frequency glass / debris shatter bursts
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = white - hpPrev * 0.85f;
                hpPrev = white;
                float tinkle = (Mathf.Sin(t * 3400f * Mathf.PI * 2f) * 0.2f + 0.8f);
                float shatter = hp * tinkle * envGlass * 0.48f;

                data[i] = (float)Math.Tanh((thud + metal + shatter) * 1.45) * 0.82f;
            }
            ApplyFade(data, 160);
            var clip = AudioClip.Create("F1_CrashCrunch", samples, 1, SampleRate, false);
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
