using System;
using F1India.Core;
using F1India.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace F1India.Rendering
{
    public enum TimeOfDayPreset
    {
        Afternoon = 0,
        GoldenHour = 1,
        Night = 2
    }

    /// <summary>
    /// Controls dynamic Time-of-Day presets (Afternoon / Golden Hour / Night),
    /// scrolling procedural cloud shadow cookie on Sun_KeyLight, pooled night street-lamp
    /// lights (max 6 WebGL2-safe non-shadow PointLights), and ReflectionProbe refreshes.
    /// Cycle in Play Mode with [T].
    /// </summary>
    [ExecuteAlways]
    public class WoxsenAtmosphereController : MonoBehaviour
    {
        public TimeOfDayPreset ActivePreset = TimeOfDayPreset.Afternoon;
        public string ActivePresetName => ActivePreset switch
        {
            TimeOfDayPreset.GoldenHour => "SUNSET",
            TimeOfDayPreset.Night => "NIGHT",
            _ => "DAY"
        };

        [Header("Scene References")]
        public Light SunLight;
        public Material SkyboxMaterial;
        public Material VolumetricFogPcMat;
        public Material VolumetricFogMobileMat;
        public Material EmissiveLampMat;
        public LensFlareComponentSRP SunFlare;
        public ReflectionProbe[] ReflectionProbes;
        public Light[] Headlights;
        public Vector3[] StreetLampPositions;

        [Header("Cloud Shadow Drift")]
        public Vector2 CloudCookieSpeed = new Vector2(6.5f, 3.8f);
        public Vector2 CloudCookieSize = new Vector2(480f, 480f);

        private UniversalAdditionalLightData _sunData;
        private Light[] _lampPool;
        private Vector2 _cookieOffset;
        private float _lastLampRefresh;
        private bool _appliedInitial;

        private void Awake()
        {
            EnsureLampPool();
            if (SunLight != null)
                _sunData = SunLight.GetComponent<UniversalAdditionalLightData>();
        }

        private void Start()
        {
            if (Application.isPlaying)
            {
                if (Headlights == null || Headlights.Length == 0)
                    DiscoverCarHeadlights();
                ApplyPreset(ActivePreset, emitToast: false);
                _appliedInitial = true;
            }
        }

        private void Update()
        {
            // Scroll directional cloud shadow cookie smoothly
            if (SunLight != null)
            {
                if (_sunData == null) _sunData = SunLight.GetComponent<UniversalAdditionalLightData>();
                if (_sunData != null && SunLight.cookie != null && Application.isPlaying)
                {
                    _cookieOffset += CloudCookieSpeed * Time.deltaTime;
                    _cookieOffset.x = Mathf.Repeat(_cookieOffset.x, CloudCookieSize.x);
                    _cookieOffset.y = Mathf.Repeat(_cookieOffset.y, CloudCookieSize.y);
                    _sunData.lightCookieOffset = _cookieOffset;
                }
            }

            if (!Application.isPlaying) return;

            if (!_appliedInitial)
            {
                ApplyPreset(ActivePreset, emitToast: false);
                _appliedInitial = true;
            }

            var kb = Keyboard.current;
            if (kb != null && kb.tKey.wasPressedThisFrame)
                CyclePreset();

            if (ActivePreset == TimeOfDayPreset.Night && Time.unscaledTime - _lastLampRefresh > 0.25f)
            {
                _lastLampRefresh = Time.unscaledTime;
                UpdateNearestStreetLampLights();
            }
        }

        public void CyclePreset()
        {
            var next = (TimeOfDayPreset)(((int)ActivePreset + 1) % 3);
            ApplyPreset(next, emitToast: true);
        }

        public void ApplyPreset(TimeOfDayPreset preset, bool emitToast = false)
        {
            ActivePreset = preset;
            if (SunLight != null && _sunData == null)
                _sunData = SunLight.GetComponent<UniversalAdditionalLightData>();

            bool headlightsOn = false;
            switch (preset)
            {
                case TimeOfDayPreset.Afternoon:
                    SetSun(new Vector3(36f, 132f, 0f), WoxsenPalette.SunKey, 1.45f, 0.78f);
                    SetSky(WoxsenPalette.SkyTop, WoxsenPalette.SkyHorizon, WoxsenPalette.DeccanEarth,
                           WoxsenPalette.SunKey, WoxsenPalette.GoalWhite, WoxsenPalette.ShadowAmbient,
                           cloudCov: 0.48f, night: 0.0f, exposure: 1.08f, sunHalo: 0.42f);
                    SetVolFog(WoxsenPalette.VolFogAmbient, WoxsenPalette.VolFogScatter,
                              density: 0.0014f, scatterInt: 0.58f, ambientInt: 0.62f, aniso: 0.72f, farHaze: 0.00052f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.SkyTop;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.SkyHorizon;
                    RenderSettings.ambientGroundColor = WoxsenPalette.GroundBounce;
                    RenderSettings.fogColor = WoxsenPalette.FogTint;
                    RenderSettings.fogDensity = 0.00005f;
                    SetLampEmission(0.35f);
                    if (SunFlare != null) SunFlare.intensity = 0.32f;
                    headlightsOn = false;
                    SetLampPoolActive(false);
                    break;

                case TimeOfDayPreset.GoldenHour:
                    SetSun(new Vector3(12f, 118f, 0f), WoxsenPalette.SunsetSunKey, 1.65f, 0.84f);
                    SetSky(WoxsenPalette.SunsetSkyTop, WoxsenPalette.SunsetHorizon, WoxsenPalette.DeccanEarth,
                           WoxsenPalette.SunsetSunKey, WoxsenPalette.SunsetFogScatter, WoxsenPalette.ShadowAmbient,
                           cloudCov: 0.56f, night: 0.08f, exposure: 1.05f, sunHalo: 0.88f);
                    SetVolFog(Color.Lerp(WoxsenPalette.VolFogAmbient, WoxsenPalette.SunsetHorizon, 0.42f),
                              WoxsenPalette.SunsetFogScatter,
                              density: 0.0017f, scatterInt: 1.15f, ambientInt: 0.52f, aniso: 0.78f, farHaze: 0.00062f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.SunsetSkyTop;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.SunsetHorizon;
                    RenderSettings.ambientGroundColor = WoxsenPalette.GroundBounce;
                    RenderSettings.fogColor = WoxsenPalette.SunsetHorizon;
                    RenderSettings.fogDensity = 0.00006f;
                    SetLampEmission(1.85f);
                    if (SunFlare != null) SunFlare.intensity = 0.55f;
                    headlightsOn = true;
                    SetLampPoolActive(false);
                    break;

                case TimeOfDayPreset.Night:
                    SetSun(new Vector3(28f, 300f, 0f), WoxsenPalette.NightMoonKey, 0.30f, 0.65f);
                    SetSky(WoxsenPalette.NightSkyTop, WoxsenPalette.NightHorizon, WoxsenPalette.NightSkyTop,
                           WoxsenPalette.NightMoonKey, WoxsenPalette.NightHorizon, WoxsenPalette.NightSkyTop,
                           cloudCov: 0.32f, night: 1.0f, exposure: 0.85f, sunHalo: 0.25f);
                    SetVolFog(WoxsenPalette.NightFogAmbient, WoxsenPalette.NightMoonKey,
                              density: 0.0013f, scatterInt: 0.25f, ambientInt: 0.42f, aniso: 0.55f, farHaze: 0.00045f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.NightSkyTop;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.NightHorizon;
                    RenderSettings.ambientGroundColor = WoxsenPalette.ContactShadowDark;
                    RenderSettings.fogColor = WoxsenPalette.NightHorizon;
                    RenderSettings.fogDensity = 0.00008f;
                    SetLampEmission(5.5f);
                    if (SunFlare != null) SunFlare.intensity = 0.05f;
                    headlightsOn = true;
                    SetLampPoolActive(true);
                    UpdateNearestStreetLampLights();
                    break;
            }

            // Toggle F1 headlights via VFX controller when present
            if (Headlights == null || Headlights.Length == 0)
                DiscoverCarHeadlights();
            var vfx = FindFirstObjectByType<F1CarVFX>();
            if (vfx != null) vfx.SetHeadlights(headlightsOn);
            else if (Headlights != null)
            {
                foreach (var hl in Headlights)
                    if (hl != null) hl.enabled = headlightsOn;
            }

            // Refresh local box-projected reflection probes so livery/glass match the sky mood
            if (ReflectionProbes != null)
            {
                foreach (var p in ReflectionProbes)
                    if (p != null && p.gameObject.activeInHierarchy) p.RenderProbe();
            }

            if (emitToast && Application.isPlaying)
            {
                var car = FindFirstObjectByType<F1CarController>();
                if (car != null)
                    Debug.Log($"[WoxsenAtmosphereController] Time of day switched to {ActivePresetName}");
            }
        }

        private void SetSun(Vector3 euler, Color color, float intensity, float shadowStr)
        {
            if (SunLight == null) return;
            SunLight.transform.rotation = Quaternion.Euler(euler);
            SunLight.color = color;
            SunLight.intensity = intensity;
            SunLight.shadowStrength = shadowStr;
            if (_sunData != null)
                _sunData.lightCookieSize = CloudCookieSize;
        }

        private void SetSky(Color zenith, Color horizon, Color ground, Color sunCol, Color cloudLit, Color cloudShd,
                            float cloudCov, float night, float exposure, float sunHalo)
        {
            Material sky = SkyboxMaterial != null ? SkyboxMaterial : RenderSettings.skybox;
            if (sky == null) return;
            if (sky.HasProperty("_SkyZenithColor")) sky.SetColor("_SkyZenithColor", zenith);
            if (sky.HasProperty("_SkyHorizonColor")) sky.SetColor("_SkyHorizonColor", horizon);
            if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", ground);
            if (sky.HasProperty("_SunColor")) sky.SetColor("_SunColor", sunCol);
            if (sky.HasProperty("_CloudColor")) sky.SetColor("_CloudColor", cloudLit);
            if (sky.HasProperty("_CloudShadowColor")) sky.SetColor("_CloudShadowColor", cloudShd);
            if (sky.HasProperty("_CloudCoverage")) sky.SetFloat("_CloudCoverage", cloudCov);
            if (sky.HasProperty("_NightFactor")) sky.SetFloat("_NightFactor", night);
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", exposure);
            if (sky.HasProperty("_SunHalo")) sky.SetFloat("_SunHalo", sunHalo);
        }

        private void SetVolFog(Color ambient, Color scatter, float density, float scatterInt, float ambientInt, float aniso, float farHaze)
        {
            foreach (var mat in new[] { VolumetricFogPcMat, VolumetricFogMobileMat })
            {
                if (mat == null) continue;
                mat.SetColor("_FogAmbientColor", ambient);
                mat.SetColor("_FogScatterColor", scatter);
                mat.SetFloat("_FogDensity", density);
                mat.SetFloat("_ScatterIntensity", scatterInt);
                mat.SetFloat("_AmbientIntensity", ambientInt);
                mat.SetFloat("_Anisotropy", aniso);
                mat.SetFloat("_FarHazeDensity", farHaze);
            }
        }

        private void SetLampEmission(float mult)
        {
            if (EmissiveLampMat == null) return;
            EmissiveLampMat.EnableKeyword("_EMISSION");
            EmissiveLampMat.SetColor("_EmissionColor", WoxsenPalette.WindowWarmGlow * mult);
        }

        private void DiscoverCarHeadlights()
        {
            var car = GameObject.Find("WoxsenF1Car");
            if (car == null) return;
            var l = car.transform.Find("VisualBody/F1_Headlight_L")?.GetComponent<Light>();
            var r = car.transform.Find("VisualBody/F1_Headlight_R")?.GetComponent<Light>();
            if (l != null && r != null) Headlights = new[] { l, r };
        }

        private void EnsureLampPool()
        {
            if (_lampPool != null && _lampPool.Length == 6 && _lampPool[0] != null) return;
            var old = transform.Find("__NightLampPool");
            if (old != null)
            {
                if (Application.isPlaying) Destroy(old.gameObject);
                else DestroyImmediate(old.gameObject);
            }
            var poolRoot = new GameObject("__NightLampPool") { hideFlags = HideFlags.DontSave };
            poolRoot.transform.SetParent(transform, false);
            _lampPool = new Light[6];
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject($"NightLamp_{i}");
                go.transform.SetParent(poolRoot.transform, false);
                var pt = go.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = WoxsenPalette.WindowWarmGlow;
                pt.range = 36f;
                pt.intensity = 32f;
                pt.shadows = LightShadows.None;
                pt.enabled = false;
                _lampPool[i] = pt;
            }
        }

        private void SetLampPoolActive(bool active)
        {
            EnsureLampPool();
            for (int i = 0; i < _lampPool.Length; i++)
                if (_lampPool[i] != null) _lampPool[i].enabled = active;
        }

        public void UpdateNearestStreetLampLights(Vector3? focusOverride = null)
        {
            if (StreetLampPositions == null || StreetLampPositions.Length == 0) return;
            EnsureLampPool();

            Vector3 focus = focusOverride ?? Vector3.zero;
            if (!focusOverride.HasValue)
            {
                var cam = Camera.main;
                var car = GameObject.Find("WoxsenF1Car");
                if (car != null && Application.isPlaying) focus = car.transform.position;
                else if (cam != null) focus = cam.transform.position;
            }

            int poolCount = _lampPool.Length;
            float[] bestDists = new float[poolCount];
            int[] bestIdx = new int[poolCount];
            for (int k = 0; k < poolCount; k++) { bestDists[k] = float.MaxValue; bestIdx[k] = -1; }

            for (int i = 0; i < StreetLampPositions.Length; i++)
            {
                float d2 = (StreetLampPositions[i] - focus).sqrMagnitude;
                if (d2 >= bestDists[poolCount - 1]) continue;
                int insertAt = poolCount - 1;
                while (insertAt > 0 && d2 < bestDists[insertAt - 1])
                {
                    bestDists[insertAt] = bestDists[insertAt - 1];
                    bestIdx[insertAt] = bestIdx[insertAt - 1];
                    insertAt--;
                }
                bestDists[insertAt] = d2;
                bestIdx[insertAt] = i;
            }

            for (int k = 0; k < poolCount; k++)
            {
                if (bestIdx[k] >= 0)
                {
                    _lampPool[k].transform.position = StreetLampPositions[bestIdx[k]] + Vector3.up * 6.5f;
                    _lampPool[k].enabled = ActivePreset == TimeOfDayPreset.Night;
                }
                else
                {
                    _lampPool[k].enabled = false;
                }
            }
        }
    }
}
