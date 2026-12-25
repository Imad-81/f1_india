using System.Collections.Generic;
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
        Night = 2,
        MonsoonStorm = 3,
        PostRainSunset = 4
    }

    /// <summary>
    /// World-wide atmosphere controller across Woxsen University, NH-65 Highway, and Infinite Hyderabad City:
    ///   - Dynamic Time-of-Day presets ([T] to cycle DAY / SUNSET / NIGHT)
    ///   - Synchronized cloud shadow drift (_WoxsenCloudOffset global shader uniform + light cookie scroll)
    ///   - Procedural Night Window Glow on Woxsen & Hyderabad skyscraper glass/residential facades
    ///   - Pooled warm Night street-lamp PointLights (scans Woxsen lamps AND active Hyderabad lamps!)
    ///   - Dynamic camera-following ReflectionProbe outside Woxsen campus
    ///   - Lightweight floating atmospheric dust motes following the active car/camera
    /// </summary>
    [ExecuteAlways]
    public class WoxsenAtmosphereController : MonoBehaviour
    {
        private static readonly int CloudOffsetId = Shader.PropertyToID("_WoxsenCloudOffset");
        private static readonly int WetnessId = Shader.PropertyToID("_WoxsenWetness");
        private static readonly int RainIntensityId = Shader.PropertyToID("_WoxsenRainIntensity");
        private static readonly int WindParamsId = Shader.PropertyToID("_WoxsenWindParams");
        private static readonly int F1CarWakeId = Shader.PropertyToID("_F1CarWake");
        private static readonly int StormFactorId = Shader.PropertyToID("_StormFactor");
        private static readonly int LightningFlashId = Shader.PropertyToID("_LightningFlash");
        private static readonly int NightGlowId = Shader.PropertyToID("_NightGlow");
        private static readonly int NightGlowColorId = Shader.PropertyToID("_NightGlowColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public TimeOfDayPreset ActivePreset = TimeOfDayPreset.Afternoon;
        public string ActivePresetName => ActivePreset switch
        {
            TimeOfDayPreset.GoldenHour => "SUNSET",
            TimeOfDayPreset.Night => "NEON NIGHT",
            TimeOfDayPreset.MonsoonStorm => "MONSOON",
            TimeOfDayPreset.PostRainSunset => "WET DUSK",
            _ => "DAY"
        };

        public float CurrentWetness { get; private set; }
        public float CurrentRain { get; private set; }
        public float CurrentWindGust { get; private set; } = 1.0f;
        public bool LiveClockEnabled;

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

        [Header("World-Wide Realism")]
        public Material[] NightGlowGlassMats;
        public Material[] NeonAndBillboardMats;
        public ReflectionProbe DynamicFollowProbe;

        [Header("Cloud Shadow Drift")]
        public Vector2 CloudCookieSpeed = new Vector2(6.5f, 3.8f);
        public Vector2 CloudCookieSize = new Vector2(480f, 480f);

        private UniversalAdditionalLightData _sunData;
        private Light[] _lampPool;
        private ParticleSystem _dustMotes;
        private ParticleSystem _rainPs;
        private Material _motesMat;
        private Material _rainMat;
        private ColorAdjustments _colorAdj;
        private float _basePostExposure = 0.04f;
        private float _targetExposureBoost;
        private float _lightningFlash;
        private float _nextLightningTime = 4f;
        private float _clockTimer;
        private F1CarController _carCtrl;
        private Vector2 _cookieOffset;
        private Vector3 _lastFollowProbePos = new Vector3(99999f, 0f, 99999f);
        private float _lastLampRefresh;
        private bool _appliedInitial;
        private readonly List<Vector3> _hydLampCache = new();
        private readonly List<Vector3> _hydNeonCache = new();
        private const int WarmLampCount = 12;
        private const int NeonAccentCount = 8;
        private const int TotalLampPool = WarmLampCount + NeonAccentCount;
        private static readonly Color[] NeonAccentColors =
        {
            new Color(0.00f, 0.91f, 1.00f), // Electric Cyan
            new Color(1.00f, 0.14f, 0.70f), // Hot Magenta
            new Color(1.00f, 0.75f, 0.12f), // Warm Gold
            new Color(0.12f, 1.00f, 0.46f), // Vivid Emerald
        };

        private void Awake()
        {
            EnsureLampPool();
            EnsureDynamicProbe();
            if (SunLight != null)
                _sunData = SunLight.GetComponent<UniversalAdditionalLightData>();
        }

        private void Start()
        {
            if (Application.isPlaying)
            {
                if (Headlights == null || Headlights.Length == 0)
                    DiscoverCarHeadlights();
                var vol = FindAnyObjectByType<Volume>();
                if (vol != null && vol.sharedProfile != null && vol.sharedProfile.TryGet(out _colorAdj))
                    _basePostExposure = _colorAdj.postExposure.value;
                EnsureDustMotes();
                EnsureRainSystem();
                ApplyPreset(ActivePreset, emitToast: false);
                _appliedInitial = true;
            }
        }

        private void Update()
        {
            // Scroll directional cloud shadow cookie + broadcast global cloud drift to sky & volumetric fog
            if (SunLight != null)
            {
                if (_sunData == null) _sunData = SunLight.GetComponent<UniversalAdditionalLightData>();
                if (Application.isPlaying)
                {
                    _cookieOffset += CloudCookieSpeed * Time.deltaTime;
                    _cookieOffset.x = Mathf.Repeat(_cookieOffset.x, CloudCookieSize.x);
                    _cookieOffset.y = Mathf.Repeat(_cookieOffset.y, CloudCookieSize.y);
                    if (_sunData != null && SunLight.cookie != null)
                        _sunData.lightCookieOffset = _cookieOffset;
                }
            }
            Shader.SetGlobalVector(CloudOffsetId, new Vector4(_cookieOffset.x, _cookieOffset.y, 0f, 0f));

            if (!Application.isPlaying) return;

            if (!_appliedInitial)
            {
                EnsureDustMotes();
                EnsureRainSystem();
                ApplyPreset(ActivePreset, emitToast: false);
                _appliedInitial = true;
            }

            var kb = Keyboard.current;
            if (kb != null && kb.tKey.wasPressedThisFrame)
                CyclePreset();
            if (kb != null && kb.kKey.wasPressedThisFrame)
            {
                LiveClockEnabled = !LiveClockEnabled;
                if (_carCtrl == null) _carCtrl = FindAnyObjectByType<F1CarController>();
                _carCtrl?.TriggerToast(LiveClockEnabled ? "DYNAMIC WEATHER CYCLE ON" : "DYNAMIC WEATHER CYCLE OFF", "CLOCK");
            }

            if (LiveClockEnabled)
            {
                _clockTimer += Time.deltaTime;
                if (_clockTimer >= 28f)
                {
                    _clockTimer = 0f;
                    CyclePreset();
                }
            }

            Vector3 focus = GetActiveFocusPosition();

            // Broadcast live global weather & F1 aerodynamic car wake uniforms
            if (_carCtrl == null) _carCtrl = FindAnyObjectByType<F1CarController>();
            float carSpeed = _carCtrl != null ? _carCtrl.SpeedMs : 0f;
            Shader.SetGlobalFloat(WetnessId, CurrentWetness);
            Shader.SetGlobalFloat(RainIntensityId, CurrentRain);
            Shader.SetGlobalVector(WindParamsId, new Vector4(CurrentWindGust, 0.8f, 0.6f, CurrentWetness));
            Shader.SetGlobalVector(F1CarWakeId, new Vector4(focus.x, focus.y, focus.z, carSpeed));

            // Keep lightweight atmospheric motes & GPU rain streaks centered around the active car/camera
            if (_dustMotes != null)
                _dustMotes.transform.position = focus + Vector3.up * 4.5f;
            if (_rainPs != null)
                _rainPs.transform.position = focus + Vector3.up * 16f;

            // Occasional distant sheet-lightning flashes during Monsoon Storm
            if (ActivePreset == TimeOfDayPreset.MonsoonStorm)
            {
                if (Time.unscaledTime >= _nextLightningTime)
                {
                    _lightningFlash = Random.Range(0.75f, 1.0f);
                    _nextLightningTime = Time.unscaledTime + Random.Range(3.2f, 7.5f);
                }
                _lightningFlash = Mathf.MoveTowards(_lightningFlash, 0f, Time.deltaTime * 2.8f);
                Material sky = SkyboxMaterial != null ? SkyboxMaterial : RenderSettings.skybox;
                if (sky != null && sky.HasProperty(LightningFlashId))
                    sky.SetFloat(LightningFlashId, _lightningFlash);
            }
            else if (_lightningFlash > 0.001f)
            {
                _lightningFlash = 0f;
                Material sky = SkyboxMaterial != null ? SkyboxMaterial : RenderSettings.skybox;
                if (sky != null && sky.HasProperty(LightningFlashId))
                    sky.SetFloat(LightningFlashId, 0f);
            }

            // Lightweight Eye-Adaptation / Auto-Exposure under flyovers & porticos
            if (_colorAdj != null)
            {
                bool underCover = Physics.Raycast(focus + Vector3.up * 1.3f, Vector3.up, 22f, ~0, QueryTriggerInteraction.Ignore);
                _targetExposureBoost = underCover ? 0.30f : 0f;
                float targetExp = _basePostExposure + _targetExposureBoost;
                _colorAdj.postExposure.Override(Mathf.Lerp(_colorAdj.postExposure.value, targetExp, Time.deltaTime * 2.5f));
            }

            // Lazy-update dynamic ReflectionProbe outside Woxsen campus (NH-65 & Hyderabad City)
            if (DynamicFollowProbe != null && (focus.x > 360f || Mathf.Abs(focus.z) > 900f))
            {
                DynamicFollowProbe.transform.position = new Vector3(focus.x, Mathf.Max(focus.y + 8f, 10f), focus.z);
                if ((focus - _lastFollowProbePos).sqrMagnitude > 95f * 95f)
                {
                    _lastFollowProbePos = focus;
                    DynamicFollowProbe.RenderProbe();
                }
            }

            bool useLocalLights = ActivePreset == TimeOfDayPreset.Night
                               || ActivePreset == TimeOfDayPreset.MonsoonStorm
                               || ActivePreset == TimeOfDayPreset.PostRainSunset;
            if (useLocalLights && Time.unscaledTime - _lastLampRefresh > 0.25f)
            {
                _lastLampRefresh = Time.unscaledTime;
                UpdateNearestStreetLampLights(focus);
            }
        }

        public void CyclePreset()
        {
            var next = (TimeOfDayPreset)(((int)ActivePreset + 1) % 5);
            ApplyPreset(next, emitToast: true);
        }

        public void ApplyPreset(TimeOfDayPreset preset, bool emitToast = false)
        {
            ActivePreset = preset;
            if (SunLight != null && _sunData == null)
                _sunData = SunLight.GetComponent<UniversalAdditionalLightData>();

            bool headlightsOn = false;
            float glassGlow = 0f;
            float resGlow = 0f;
            float neonGlow = 0.75f;
            float stormFactor = 0f;
            bool poolLights = false;
            Color moteColor = WoxsenPalette.SunKey;

            switch (preset)
            {
                case TimeOfDayPreset.Afternoon:
                    CurrentWetness = 0.0f;
                    CurrentRain = 0.0f;
                    CurrentWindGust = 1.0f;
                    SetSun(new Vector3(36f, 132f, 0f), WoxsenPalette.SunKey, 1.45f, 0.78f);
                    SetSky(WoxsenPalette.SkyTop, WoxsenPalette.SkyHorizon, WoxsenPalette.DeccanEarth,
                           WoxsenPalette.SunKey, WoxsenPalette.GoalWhite, WoxsenPalette.CloudShadowBlue,
                           cloudCov: 0.56f, night: 0.0f, exposure: 1.06f, sunHalo: 0.42f);
                    SetVolFog(WoxsenPalette.VolFogAmbient, WoxsenPalette.VolFogScatter,
                              density: 0.0014f, scatterInt: 0.58f, ambientInt: 0.62f, aniso: 0.72f, farHaze: 0.00052f, skyScatter: 0.24f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.SkyTop;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.SkyHorizon;
                    RenderSettings.ambientGroundColor = WoxsenPalette.GroundBounce;
                    RenderSettings.fogColor = WoxsenPalette.SkyHorizon;
                    RenderSettings.fogDensity = 0.00004f;
                    SetLampEmission(0.35f);
                    if (SunFlare != null) SunFlare.intensity = 0.32f;
                    headlightsOn = false;
                    glassGlow = 0.0f;
                    resGlow = 0.0f;
                    neonGlow = 0.85f;
                    moteColor = new Color(WoxsenPalette.SunKey.r, WoxsenPalette.SunKey.g, WoxsenPalette.SunKey.b, 0.28f);
                    break;

                case TimeOfDayPreset.GoldenHour:
                    CurrentWetness = 0.12f;
                    CurrentRain = 0.0f;
                    CurrentWindGust = 1.15f;
                    SetSun(new Vector3(12f, 118f, 0f), WoxsenPalette.SunsetSunKey, 1.65f, 0.84f);
                    SetSky(WoxsenPalette.SunsetSkyTop, WoxsenPalette.SunsetHorizon, WoxsenPalette.DeccanEarth,
                           WoxsenPalette.SunsetSunKey, WoxsenPalette.SunsetFogScatter, WoxsenPalette.CloudShadowBlue,
                           cloudCov: 0.58f, night: 0.08f, exposure: 1.05f, sunHalo: 0.88f);
                    SetVolFog(Color.Lerp(WoxsenPalette.VolFogAmbient, WoxsenPalette.SunsetHorizon, 0.42f),
                              WoxsenPalette.SunsetFogScatter,
                              density: 0.0017f, scatterInt: 1.15f, ambientInt: 0.52f, aniso: 0.78f, farHaze: 0.00062f, skyScatter: 0.32f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.SunsetSkyTop;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.SunsetHorizon;
                    RenderSettings.ambientGroundColor = WoxsenPalette.GroundBounce;
                    RenderSettings.fogColor = WoxsenPalette.SunsetHorizon;
                    RenderSettings.fogDensity = 0.00005f;
                    SetLampEmission(1.85f);
                    if (SunFlare != null) SunFlare.intensity = 0.55f;
                    headlightsOn = true;
                    glassGlow = 0.45f;
                    resGlow = 0.18f;
                    neonGlow = 2.4f;
                    moteColor = new Color(WoxsenPalette.SunsetFogScatter.r, WoxsenPalette.SunsetFogScatter.g, WoxsenPalette.SunsetFogScatter.b, 0.36f);
                    break;

                case TimeOfDayPreset.Night:
                    CurrentWetness = 0.30f;
                    CurrentRain = 0.0f;
                    CurrentWindGust = 1.05f;
                    SetSun(new Vector3(28f, 300f, 0f), WoxsenPalette.NightMoonKey, 0.30f, 0.65f);
                    SetSky(WoxsenPalette.NightSkyTop, WoxsenPalette.NightHorizon, WoxsenPalette.NightSkyTop,
                           WoxsenPalette.NightMoonKey, WoxsenPalette.NightHorizon, WoxsenPalette.NightSkyTop,
                           cloudCov: 0.36f, night: 1.0f, exposure: 0.88f, sunHalo: 0.25f);
                    SetVolFog(WoxsenPalette.NightFogAmbient, WoxsenPalette.NightMoonKey,
                              density: 0.0013f, scatterInt: 0.25f, ambientInt: 0.42f, aniso: 0.55f, farHaze: 0.00045f, skyScatter: 0.18f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.NightSkyTop;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.NightHorizon;
                    RenderSettings.ambientGroundColor = WoxsenPalette.ContactShadowDark;
                    RenderSettings.fogColor = WoxsenPalette.NightHorizon;
                    RenderSettings.fogDensity = 0.00007f;
                    SetLampEmission(5.8f);
                    if (SunFlare != null) SunFlare.intensity = 0.05f;
                    headlightsOn = true;
                    glassGlow = 1.15f;
                    resGlow = 0.42f;
                    neonGlow = 2.8f;
                    moteColor = new Color(WoxsenPalette.NightMoonKey.r, WoxsenPalette.NightMoonKey.g, WoxsenPalette.NightMoonKey.b, 0.22f);
                    poolLights = true;
                    break;

                case TimeOfDayPreset.MonsoonStorm:
                    CurrentWetness = 1.0f;
                    CurrentRain = 1.0f;
                    CurrentWindGust = 2.65f;
                    stormFactor = 1.0f;
                    SetSun(new Vector3(44f, 145f, 0f), WoxsenPalette.NightMoonKey, 0.55f, 0.38f);
                    SetSky(WoxsenPalette.SteelCharcoal, WoxsenPalette.ShadowAmbient, WoxsenPalette.ContactShadowDark,
                           WoxsenPalette.NightMoonKey, WoxsenPalette.CloudShadowBlue, WoxsenPalette.ContactShadowDark,
                           cloudCov: 0.92f, night: 0.45f, exposure: 0.96f, sunHalo: 0.15f);
                    SetVolFog(WoxsenPalette.ShadowAmbient, WoxsenPalette.NightMoonKey,
                              density: 0.0024f, scatterInt: 0.38f, ambientInt: 0.55f, aniso: 0.55f, farHaze: 0.00085f, skyScatter: 0.20f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.SteelCharcoal;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.ShadowAmbient;
                    RenderSettings.ambientGroundColor = WoxsenPalette.ContactShadowDark;
                    RenderSettings.fogColor = WoxsenPalette.ShadowAmbient;
                    RenderSettings.fogDensity = 0.00008f;
                    SetLampEmission(4.8f);
                    if (SunFlare != null) SunFlare.intensity = 0.02f;
                    headlightsOn = true;
                    glassGlow = 0.85f;
                    resGlow = 0.32f;
                    neonGlow = 3.0f;
                    moteColor = new Color(WoxsenPalette.FresnelSkyRim.r, WoxsenPalette.FresnelSkyRim.g, WoxsenPalette.FresnelSkyRim.b, 0.14f);
                    poolLights = true;
                    _nextLightningTime = Time.unscaledTime + 1.8f;
                    break;

                case TimeOfDayPreset.PostRainSunset:
                    CurrentWetness = 0.92f;
                    CurrentRain = 0.0f;
                    CurrentWindGust = 1.35f;
                    stormFactor = 0.28f;
                    SetSun(new Vector3(9f, 114f, 0f), WoxsenPalette.SunsetSunKey, 1.80f, 0.82f);
                    SetSky(WoxsenPalette.SunsetSkyTop, WoxsenPalette.SunsetHorizon, WoxsenPalette.SteelCharcoal,
                           WoxsenPalette.SunsetSunKey, WoxsenPalette.SssPetalTint, WoxsenPalette.SunsetSkyTop,
                           cloudCov: 0.62f, night: 0.22f, exposure: 1.06f, sunHalo: 0.98f);
                    SetVolFog(Color.Lerp(WoxsenPalette.SunsetSkyTop, WoxsenPalette.SunsetHorizon, 0.48f),
                              WoxsenPalette.SunsetFogScatter,
                              density: 0.0018f, scatterInt: 1.30f, ambientInt: 0.56f, aniso: 0.80f, farHaze: 0.00064f, skyScatter: 0.34f);
                    RenderSettings.ambientSkyColor = WoxsenPalette.SunsetSkyTop;
                    RenderSettings.ambientEquatorColor = WoxsenPalette.SunsetHorizon;
                    RenderSettings.ambientGroundColor = WoxsenPalette.SteelCharcoal;
                    RenderSettings.fogColor = WoxsenPalette.SunsetHorizon;
                    RenderSettings.fogDensity = 0.00006f;
                    SetLampEmission(4.2f);
                    if (SunFlare != null) SunFlare.intensity = 0.62f;
                    headlightsOn = true;
                    glassGlow = 0.92f;
                    resGlow = 0.36f;
                    neonGlow = 3.2f;
                    moteColor = new Color(WoxsenPalette.SunsetFogScatter.r, WoxsenPalette.SunsetFogScatter.g, WoxsenPalette.SunsetFogScatter.b, 0.32f);
                    poolLights = true;
                    break;
            }

            Material activeSky = SkyboxMaterial != null ? SkyboxMaterial : RenderSettings.skybox;
            if (activeSky != null && activeSky.HasProperty(StormFactorId))
                activeSky.SetFloat(StormFactorId, stormFactor);

            Shader.SetGlobalFloat(WetnessId, CurrentWetness);
            Shader.SetGlobalFloat(RainIntensityId, CurrentRain);
            Shader.SetGlobalVector(WindParamsId, new Vector4(CurrentWindGust, 0.8f, 0.6f, CurrentWetness));

            if (_rainPs != null)
            {
                var em = _rainPs.emission;
                em.rateOverTime = CurrentRain > 0.05f ? Mathf.Lerp(0f, 520f, CurrentRain) : 0f;
                if (CurrentRain > 0.05f && !_rainPs.isPlaying) _rainPs.Play();
                else if (CurrentRain <= 0.05f && _rainPs.isPlaying)
                    _rainPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            SetLampPoolActive(poolLights);
            if (poolLights)
                UpdateNearestStreetLampLights(GetActiveFocusPosition());

            ApplyNightWindowGlow(glassGlow, resGlow);
            ApplyNeonGlow(neonGlow);
            if (_dustMotes != null)
            {
                var main = _dustMotes.main;
                main.startColor = moteColor;
            }

            if (emitToast && Application.isPlaying)
            {
                if (_carCtrl == null) _carCtrl = FindAnyObjectByType<F1CarController>();
                _carCtrl?.TriggerToast($"WEATHER: {ActivePresetName}", "ATMOSPHERE");
            }

            // Toggle F1 headlights via VFX controller when present
            if (Headlights == null || Headlights.Length == 0)
                DiscoverCarHeadlights();
            var vfx = FindAnyObjectByType<F1CarVFX>();
            if (vfx != null) vfx.SetHeadlights(headlightsOn);
            else if (Headlights != null)
            {
                foreach (var hl in Headlights)
                    if (hl != null) hl.enabled = headlightsOn;
            }

            // Refresh static campus + dynamic follow reflection probes
            if (ReflectionProbes != null)
            {
                foreach (var p in ReflectionProbes)
                    if (p != null && p.gameObject.activeInHierarchy) p.RenderProbe();
            }
            if (DynamicFollowProbe != null && DynamicFollowProbe.gameObject.activeInHierarchy)
            {
                Vector3 f = GetActiveFocusPosition();
                DynamicFollowProbe.transform.position = new Vector3(f.x, Mathf.Max(f.y + 8f, 10f), f.z);
                _lastFollowProbePos = f;
                DynamicFollowProbe.RenderProbe();
            }

            if (emitToast && Application.isPlaying)
                Debug.Log($"[WoxsenAtmosphereController] Time of day switched to {ActivePresetName}");
        }

        private void ApplyNightWindowGlow(float glassGlow, float resGlow)
        {
            if (NightGlowGlassMats == null) return;
            foreach (var mat in NightGlowGlassMats)
            {
                if (mat == null) continue;
                if (mat.HasProperty(NightGlowId))
                {
                    mat.SetColor(NightGlowColorId, WoxsenPalette.HydNightGlow);
                    mat.SetFloat(NightGlowId, glassGlow);
                }
                else if (mat.HasProperty(EmissionColorId))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor(EmissionColorId, WoxsenPalette.HydNightGlow * resGlow);
                }
            }
        }

        private void ApplyNeonGlow(float mult)
        {
            if (NeonAndBillboardMats == null) return;
            foreach (var mat in NeonAndBillboardMats)
            {
                if (mat == null || !mat.HasProperty(EmissionColorId)) continue;
                mat.EnableKeyword("_EMISSION");
                bool isNeon = mat.name.Contains("Neon");
                float scale = isNeon ? mult : (mult * 0.55f);
                mat.SetColor(EmissionColorId, Color.white * scale);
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

        private void SetVolFog(Color ambient, Color scatter, float density, float scatterInt, float ambientInt, float aniso, float farHaze, float skyScatter)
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
                mat.SetFloat("_SkyScatterScale", skyScatter);
            }
        }

        private void SetLampEmission(float mult)
        {
            if (EmissiveLampMat == null) return;
            EmissiveLampMat.EnableKeyword("_EMISSION");
            EmissiveLampMat.SetColor(EmissionColorId, WoxsenPalette.WindowWarmGlow * mult);
        }

        private Vector3 GetActiveFocusPosition()
        {
            var car = GameObject.Find("WoxsenF1Car");
            if (car != null && Application.isPlaying) return car.transform.position;
            var cam = Camera.main;
            if (cam != null) return cam.transform.position;
            return Vector3.zero;
        }

        private void DiscoverCarHeadlights()
        {
            var car = GameObject.Find("WoxsenF1Car");
            if (car == null) return;
            var l = car.transform.Find("VisualBody/F1_Headlight_L")?.GetComponent<Light>();
            var r = car.transform.Find("VisualBody/F1_Headlight_R")?.GetComponent<Light>();
            if (l != null && r != null) Headlights = new[] { l, r };
        }

        private void EnsureDynamicProbe()
        {
            if (DynamicFollowProbe != null) return;
            var existing = transform.Find("Probe_DynamicFollow");
            if (existing != null)
            {
                DynamicFollowProbe = existing.GetComponent<ReflectionProbe>();
                if (DynamicFollowProbe != null) return;
            }
            var go = new GameObject("Probe_DynamicFollow");
            go.transform.SetParent(transform, false);
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            rp.resolution = 128;
            rp.hdr = true;
            rp.boxProjection = false;
            rp.size = new Vector3(260f, 140f, 260f);
            rp.intensity = 1.0f;
            DynamicFollowProbe = rp;
        }

        private void EnsureDustMotes()
        {
            if (_dustMotes != null) return;
            var existing = transform.Find("__AtmosphericMotes");
            if (existing != null)
            {
                _dustMotes = existing.GetComponent<ParticleSystem>();
                if (_dustMotes != null) return;
            }

            const int sz = 16;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            Color w = WoxsenPalette.GoalWhite;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    tex.SetPixel(x, y, new Color(w.r, w.g, w.b, a * a));
                }
            }
            tex.Apply();

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            _motesMat = new Material(sh) { name = "Woxsen_AtmosphericMotes" };
            _motesMat.mainTexture = tex;
            if (_motesMat.HasProperty("_BaseMap")) _motesMat.SetTexture("_BaseMap", tex);
            if (_motesMat.HasProperty("_Surface")) _motesMat.SetFloat("_Surface", 1f);
            if (_motesMat.HasProperty("_SrcBlend")) _motesMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (_motesMat.HasProperty("_DstBlend")) _motesMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (_motesMat.HasProperty("_ZWrite")) _motesMat.SetInt("_ZWrite", 0);
            _motesMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _motesMat.renderQueue = 3000;

            var go = new GameObject("__AtmosphericMotes") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            _dustMotes = go.AddComponent<ParticleSystem>();
            var main = _dustMotes.main;
            main.startColor = new Color(WoxsenPalette.SunKey.r, WoxsenPalette.SunKey.g, WoxsenPalette.SunKey.b, 0.28f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.maxParticles = 95;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = _dustMotes.emission;
            em.rateOverTime = 22f;
            var shape = _dustMotes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(38f, 14f, 38f);
            var vel = _dustMotes.velocityOverLifetime;
            vel.enabled = true;
            vel.x = 0.55f;
            vel.y = 0.04f;
            vel.z = 0.30f;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = _motesMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void EnsureRainSystem()
        {
            if (_rainPs != null) return;
            var existing = transform.Find("__MonsoonRain");
            if (existing != null)
            {
                _rainPs = existing.GetComponent<ParticleSystem>();
                if (_rainPs != null) return;
            }

            const int w = 4, h = 24;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color c = WoxsenPalette.FresnelSkyRim;
            for (int y = 0; y < h; y++)
            {
                float ay = Mathf.Sin((y / (float)(h - 1)) * Mathf.PI);
                for (int x = 0; x < w; x++)
                {
                    float ax = 1f - Mathf.Abs((x - (w - 1) * 0.5f) / ((w - 1) * 0.5f));
                    tex.SetPixel(x, y, new Color(c.r, c.g, c.b, ay * ax * 0.72f));
                }
            }
            tex.Apply();

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            _rainMat = new Material(sh) { name = "Woxsen_MonsoonRain" };
            _rainMat.mainTexture = tex;
            if (_rainMat.HasProperty("_BaseMap")) _rainMat.SetTexture("_BaseMap", tex);
            if (_rainMat.HasProperty("_Surface")) _rainMat.SetFloat("_Surface", 1f);
            if (_rainMat.HasProperty("_SrcBlend")) _rainMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (_rainMat.HasProperty("_DstBlend")) _rainMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (_rainMat.HasProperty("_ZWrite")) _rainMat.SetInt("_ZWrite", 0);
            _rainMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _rainMat.renderQueue = 3015;

            var go = new GameObject("__MonsoonRain") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            _rainPs = go.AddComponent<ParticleSystem>();
            var main = _rainPs.main;
            main.startColor = new Color(WoxsenPalette.FresnelSkyRim.r, WoxsenPalette.FresnelSkyRim.g, WoxsenPalette.FresnelSkyRim.b, 0.58f);
            main.startSize = 0.08f;
            main.startLifetime = 0.85f;
            main.startSpeed = 0f;
            main.maxParticles = 900;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;

            var em = _rainPs.emission;
            em.rateOverTime = 0f;

            var shape = _rainPs.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(46f, 2f, 46f);

            // Strictly Constant float mode to avoid Unity particle curve-mode mismatch warnings
            var vel = _rainPs.velocityOverLifetime;
            vel.enabled = true;
            vel.x = 2.2f;
            vel.y = -28f;
            vel.z = 1.4f;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.045f;
            pr.lengthScale = 1.8f;
            pr.sharedMaterial = _rainMat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void EnsureLampPool()
        {
            if (_lampPool != null && _lampPool.Length == TotalLampPool && _lampPool[0] != null) return;
            var old = transform.Find("__NightLampPool");
            if (old != null)
            {
                if (Application.isPlaying) Destroy(old.gameObject);
                else DestroyImmediate(old.gameObject);
            }
            var poolRoot = new GameObject("__NightLampPool") { hideFlags = HideFlags.DontSave };
            poolRoot.transform.SetParent(transform, false);
            _lampPool = new Light[TotalLampPool];
            for (int i = 0; i < TotalLampPool; i++)
            {
                bool isNeon = i >= WarmLampCount;
                var go = new GameObject(isNeon ? $"NightNeon_{i - WarmLampCount}" : $"NightLamp_{i}");
                go.transform.SetParent(poolRoot.transform, false);
                var pt = go.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = isNeon ? NeonAccentColors[(i - WarmLampCount) % NeonAccentColors.Length] : WoxsenPalette.WindowWarmGlow;
                pt.range = isNeon ? 38f : 56f;
                pt.intensity = isNeon ? 48f : 92f;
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
            EnsureLampPool();
            Vector3 focus = focusOverride ?? GetActiveFocusPosition();

            // Choose Hyderabad City lamps & neon accents dynamically when inside Hyderabad_InfiniteCity (X > 1950)
            Vector3[] candidates = StreetLampPositions;
            _hydNeonCache.Clear();
            if (focus.x > 1950f)
            {
                _hydLampCache.Clear();
                var activeBlocks = GameObject.Find("Hyderabad_InfiniteCity/Active_Blocks");
                if (activeBlocks != null)
                {
                    foreach (Transform t in activeBlocks.GetComponentsInChildren<Transform>())
                    {
                        if (t.name.Contains("StreetLamp"))
                            _hydLampCache.Add(t.position);
                        else if (t.name.Contains("NeonSign") || t.name.Contains("Billboard"))
                            _hydNeonCache.Add(t.position);
                    }
                }
                if (_hydLampCache.Count == 0)
                {
                    for (int gx = -2; gx <= 2; gx++)
                        for (int gz = 0; gz <= 1; gz++)
                            _hydLampCache.Add(new Vector3(focus.x + gx * 28f, focus.y, focus.z + (gz == 0 ? -12f : 12f)));
                }
                candidates = _hydLampCache.ToArray();
            }

            if (candidates != null && candidates.Length > 0)
            {
                float[] bestDists = new float[WarmLampCount];
                int[] bestIdx = new int[WarmLampCount];
                for (int k = 0; k < WarmLampCount; k++) { bestDists[k] = float.MaxValue; bestIdx[k] = -1; }

                for (int i = 0; i < candidates.Length; i++)
                {
                    float d2 = (candidates[i] - focus).sqrMagnitude;
                    if (d2 >= bestDists[WarmLampCount - 1]) continue;
                    int insertAt = WarmLampCount - 1;
                    while (insertAt > 0 && d2 < bestDists[insertAt - 1])
                    {
                        bestDists[insertAt] = bestDists[insertAt - 1];
                        bestIdx[insertAt] = bestIdx[insertAt - 1];
                        insertAt--;
                    }
                    bestDists[insertAt] = d2;
                    bestIdx[insertAt] = i;
                }

                for (int k = 0; k < WarmLampCount; k++)
                {
                    if (bestIdx[k] >= 0)
                    {
                        _lampPool[k].transform.position = candidates[bestIdx[k]] + Vector3.up * 5.6f;
                        _lampPool[k].enabled = ActivePreset == TimeOfDayPreset.Night
                                            || ActivePreset == TimeOfDayPreset.MonsoonStorm
                                            || ActivePreset == TimeOfDayPreset.PostRainSunset;
                    }
                    else
                    {
                        _lampPool[k].enabled = false;
                    }
                }
            }

            // Drive 8 colored neon accent PointLights onto the nearest neon signs / billboards at Night/Storm/Wet Dusk
            bool neonOn = ActivePreset == TimeOfDayPreset.Night
                       || ActivePreset == TimeOfDayPreset.MonsoonStorm
                       || ActivePreset == TimeOfDayPreset.PostRainSunset;
            float[] bestNeonD = new float[NeonAccentCount];
            int[] bestNeonI = new int[NeonAccentCount];
            for (int k = 0; k < NeonAccentCount; k++) { bestNeonD[k] = float.MaxValue; bestNeonI[k] = -1; }
            for (int i = 0; i < _hydNeonCache.Count; i++)
            {
                float d2 = (_hydNeonCache[i] - focus).sqrMagnitude;
                if (d2 >= bestNeonD[NeonAccentCount - 1]) continue;
                int ins = NeonAccentCount - 1;
                while (ins > 0 && d2 < bestNeonD[ins - 1])
                {
                    bestNeonD[ins] = bestNeonD[ins - 1];
                    bestNeonI[ins] = bestNeonI[ins - 1];
                    ins--;
                }
                bestNeonD[ins] = d2;
                bestNeonI[ins] = i;
            }
            for (int k = 0; k < NeonAccentCount; k++)
            {
                var pt = _lampPool[WarmLampCount + k];
                if (bestNeonI[k] >= 0 && neonOn)
                {
                    pt.transform.position = _hydNeonCache[bestNeonI[k]] + Vector3.up * 2.0f;
                    pt.enabled = true;
                }
                else
                {
                    pt.enabled = false;
                }
            }
        }
    }
}
