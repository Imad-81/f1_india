using F1India.Hazards;
using F1India.Rendering;
using UnityEngine;

namespace F1India.Vehicle
{
    /// <summary>
    /// 3D spatial Doppler audio landscape (WebGL2-safe, zero AudioFilters!):
    ///   - 4 pooled 3D Doppler traffic pass-by AudioSources
    ///   - 1 pooled 3D Indian Police Interceptor siren AudioSource
    ///   - 2D Monsoon rain ambience bed + distant rolling thunder flashes
    /// </summary>
    public class WoxsenWorldAudio : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const int WhooshPoolSize = 4;

        private AudioSource[] _whooshPool;
        private AudioSource _sirenSrc;
        private AudioSource _rainSrc;
        private AudioSource _thunderSrc;
        private AudioClip _thunderClip;

        private WoxsenAtmosphereController _atmo;
        private WoxsenHeatManager _heat;
        private CrashableVehicle[] _vehicles;
        private float _nextScanTime;
        private float _nextThunderTime = 6f;

        private void Awake()
        {
            var root = new GameObject("__WorldAudio").transform;
            root.SetParent(transform, false);

            var whooshClip = BuildTrafficWhooshClip();
            _whooshPool = new AudioSource[WhooshPoolSize];
            for (int i = 0; i < WhooshPoolSize; i++)
            {
                var src = CreateSrc(root, $"TrafficWhoosh_{i}", whooshClip, true, spatial: true, maxDist: 55f);
                src.dopplerLevel = 1.4f;
                src.volume = 0f;
                src.Play();
                _whooshPool[i] = src;
            }

            _sirenSrc = CreateSrc(root, "PoliceSiren", BuildPoliceSirenClip(), true, spatial: true, maxDist: 120f);
            _sirenSrc.dopplerLevel = 1.1f;
            _sirenSrc.volume = 0f;
            _sirenSrc.Play();

            _rainSrc = CreateSrc(root, "MonsoonRainBed", BuildRainAmbienceClip(), true, spatial: false, maxDist: 0f);
            _rainSrc.volume = 0f;
            _rainSrc.Play();

            _thunderClip = BuildThunderClip();
            _thunderSrc = CreateSrc(root, "MonsoonThunder", _thunderClip, false, spatial: false, maxDist: 0f);
            _thunderSrc.volume = 0.45f;
        }

        private void Update()
        {
            if (_atmo == null) _atmo = FindAnyObjectByType<WoxsenAtmosphereController>();
            if (_heat == null) _heat = FindAnyObjectByType<WoxsenHeatManager>();
            float gain = F1AudioSynth.MasterGain * F1AudioSynth.SfxGain;

            // Rain bed + distant rolling thunder in Monsoon Storm
            float rain = _atmo != null ? _atmo.CurrentRain : 0f;
            if (_rainSrc != null)
                _rainSrc.volume = Mathf.Lerp(_rainSrc.volume, rain * 0.34f * gain, Time.deltaTime * 3.5f);

            if (rain > 0.5f && Time.unscaledTime >= _nextThunderTime)
            {
                _nextThunderTime = Time.unscaledTime + Random.Range(7f, 14f);
                if (_thunderSrc != null && _thunderClip != null)
                    _thunderSrc.PlayOneShot(_thunderClip, 0.38f * gain);
            }

            // 3D Doppler police siren on nearest active pursuer
            if (_sirenSrc != null)
            {
                if (_heat != null && _heat.IsChased && _heat.ActivePursuers.Count > 0)
                {
                    Transform best = null;
                    float bestD = float.MaxValue;
                    for (int i = 0; i < _heat.ActivePursuers.Count; i++)
                    {
                        var t = _heat.ActivePursuers[i];
                        if (t == null || !t.gameObject.activeInHierarchy) continue;
                        float d = (t.position - transform.position).sqrMagnitude;
                        if (d < bestD) { bestD = d; best = t; }
                    }
                    if (best != null)
                    {
                        _sirenSrc.transform.position = best.position;
                        _sirenSrc.volume = Mathf.Lerp(_sirenSrc.volume, 0.28f * gain, Time.deltaTime * 5f);
                    }
                    else _sirenSrc.volume = Mathf.Lerp(_sirenSrc.volume, 0f, Time.deltaTime * 5f);
                }
                else _sirenSrc.volume = Mathf.Lerp(_sirenSrc.volume, 0f, Time.deltaTime * 5f);
            }

            // Assign 4 nearest moving vehicles to Doppler pass-by pool
            if (Time.unscaledTime >= _nextScanTime)
            {
                _nextScanTime = Time.unscaledTime + 0.35f;
                _vehicles = FindObjectsByType<CrashableVehicle>(FindObjectsInactive.Exclude);
            }
            if (_vehicles != null)
            {
                float[] bestD = new float[WhooshPoolSize];
                int[] bestI = new int[WhooshPoolSize];
                for (int k = 0; k < WhooshPoolSize; k++) { bestD[k] = 52f * 52f; bestI[k] = -1; }

                Vector3 myPos = transform.position;
                for (int i = 0; i < _vehicles.Length; i++)
                {
                    var cv = _vehicles[i];
                    if (cv == null || !cv.gameObject.activeInHierarchy || cv.IsCrashed || cv.VehicleKind == "ParkedCar") continue;
                    float d2 = (cv.transform.position - myPos).sqrMagnitude;
                    if (d2 >= bestD[WhooshPoolSize - 1]) continue;
                    int ins = WhooshPoolSize - 1;
                    while (ins > 0 && d2 < bestD[ins - 1])
                    {
                        bestD[ins] = bestD[ins - 1];
                        bestI[ins] = bestI[ins - 1];
                        ins--;
                    }
                    bestD[ins] = d2;
                    bestI[ins] = i;
                }

                for (int k = 0; k < WhooshPoolSize; k++)
                {
                    var src = _whooshPool[k];
                    if (bestI[k] >= 0)
                    {
                        src.transform.position = _vehicles[bestI[k]].transform.position;
                        float proximity = 1f - Mathf.Clamp01(Mathf.Sqrt(bestD[k]) / 52f);
                        src.volume = Mathf.Lerp(src.volume, proximity * 0.22f * gain, Time.deltaTime * 6f);
                    }
                    else src.volume = Mathf.Lerp(src.volume, 0f, Time.deltaTime * 6f);
                }
            }
        }

        private static AudioSource CreateSrc(Transform parent, string name, AudioClip clip, bool loop, bool spatial, float maxDist)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = spatial ? 1.0f : 0f;
            if (spatial)
            {
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 4f;
                src.maxDistance = maxDist;
            }
            return src;
        }

        private static AudioClip BuildTrafficWhooshClip()
        {
            int n = SampleRate;
            float[] data = new float[n];
            var rng = new System.Random(501);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.90f + white * 0.10f;
                float hum = Mathf.Sin(t * 74f * Mathf.PI * 2f) * 0.35f + Mathf.Sin(t * 148f * Mathf.PI * 2f) * 0.15f;
                data[i] = (hum + lp * 0.45f) * 0.6f;
            }
            var c = AudioClip.Create("World_TrafficWhoosh", n, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip BuildPoliceSirenClip()
        {
            int n = SampleRate; // 1.0s two-tone wail loop
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float f = t < 0.5f ? 780f : 560f;
                data[i] = Mathf.Sin(t * f * Mathf.PI * 2f) * 0.42f;
            }
            var c = AudioClip.Create("World_PoliceSiren", n, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip BuildRainAmbienceClip()
        {
            int n = SampleRate * 2;
            float[] data = new float[n];
            var rng = new System.Random(808);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.55f + w * 0.45f;
                data[i] = lp * 0.42f;
            }
            var c = AudioClip.Create("World_RainBed", n, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }

        private static AudioClip BuildThunderClip()
        {
            int n = Mathf.RoundToInt(SampleRate * 2.2f);
            float[] data = new float[n];
            var rng = new System.Random(909);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp1 = lp1 * 0.94f + w * 0.06f;
                lp2 = lp2 * 0.96f + lp1 * 0.04f;
                float env = Mathf.Clamp01(t * 8f) * Mathf.Exp(-t * 1.45f);
                data[i] = lp2 * env * 1.8f;
            }
            var c = AudioClip.Create("World_Thunder", n, 1, SampleRate, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
