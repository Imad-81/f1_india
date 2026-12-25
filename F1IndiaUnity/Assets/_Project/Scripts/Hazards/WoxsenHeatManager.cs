using System.Collections.Generic;
using F1India.Core;
using F1India.Track;
using F1India.Vehicle;
using UnityEngine;

namespace F1India.Hazards
{
    /// <summary>
    /// GTA-style 1-5 Star Heat & Indian E-Challan chase system.
    /// In Hyderabad City / NH-65: dispatches white/blue Hyderabad Traffic Police Interceptor SUVs
    /// with flashing red/blue Forward+ roof strobes. Inside Woxsen: amber Campus Security SUVs.
    /// Interceptors carry CrashableVehicle so players can ram them off the road!
    /// </summary>
    public class WoxsenHeatManager : MonoBehaviour
    {
        public bool PoliceEnabled = true;
        public int ChallanRupees { get; private set; }
        public int HeatStars { get; private set; }
        public float CooldownProgress { get; private set; }
        public bool IsChased => HeatStars > 0 && PoliceEnabled;
        public readonly List<Transform> ActivePursuers = new();

        private struct Interceptor
        {
            public GameObject Go;
            public CrashableVehicle Crashable;
            public Light StrobeA;
            public Light StrobeB;
            public Renderer BodyRend;
            public bool IsWoxsen;
            public bool Active;
        }

        private readonly List<Interceptor> _pool = new();
        private F1CarController _car;
        private HyderabadCityGenerator _cityGen;
        private Transform _poolRoot;
        private float _overspeedTimer;
        private float _strobePhase;
        private float _escapeTimer;
        private Material _matHydBody;
        private Material _matWoxBody;
        private Material _matGlass;
        private Material _matWheel;
        private Material _matRedBar;
        private Material _matBlueBar;
        private Material _matAmberBar;

        private const int MaxInterceptors = 3;
        private const float EscapeDuration = 16f;

        private void Start()
        {
            _car = FindAnyObjectByType<F1CarController>();
            _cityGen = FindAnyObjectByType<HyderabadCityGenerator>();
            if (_car != null) _car.OnVehicleCrash += HandleVehicleCrash;

            _poolRoot = new GameObject("Police_Interceptor_Pool").transform;
            _poolRoot.SetParent(transform, false);

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material MakeMat(string n, Color c, float smooth, Color? em = null)
            {
                var m = new Material(sh) { name = n, enableInstancing = true };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (em.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", em.Value * 3.2f); }
                return m;
            }
            _matHydBody = MakeMat("Mat_Pol_HydBody", WoxsenPalette.GoalWhite, 0.72f);
            _matWoxBody = MakeMat("Mat_Pol_WoxBody", WoxsenPalette.SteelCharcoal, 0.58f);
            _matGlass   = MakeMat("Mat_Pol_Glass",   WoxsenPalette.GlazingTeal, 0.90f);
            _matWheel   = MakeMat("Mat_Pol_Wheel",   WoxsenPalette.TireRubber, 0.18f);
            _matRedBar  = MakeMat("Mat_Pol_Red",     WoxsenPalette.TaillightRed, 0.5f, WoxsenPalette.TaillightRed);
            _matBlueBar = MakeMat("Mat_Pol_Blue",    WoxsenPalette.DrsFlame, 0.5f, WoxsenPalette.DrsFlame);
            _matAmberBar= MakeMat("Mat_Pol_Amber",   WoxsenPalette.CurbYellow, 0.5f, WoxsenPalette.CurbYellow);

            for (int i = 0; i < MaxInterceptors; i++)
                _pool.Add(BuildInterceptor($"Police_Interceptor_{i}"));
        }

        private void OnDestroy()
        {
            if (_car != null) _car.OnVehicleCrash -= HandleVehicleCrash;
        }

        private Interceptor BuildInterceptor(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_poolRoot, false);

            Renderer Box(string n, Vector3 lp, Vector3 ls, Material m)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                c.name = n;
                Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(go.transform, false);
                c.transform.localPosition = lp;
                c.transform.localScale = ls;
                var mr = c.GetComponent<MeshRenderer>();
                mr.sharedMaterial = m;
                return mr;
            }

            var bodyRend = Box("Body",  new Vector3(0f, 0.72f, 0f),     new Vector3(1.92f, 0.76f, 4.45f), _matHydBody);
            Box("Cabin", new Vector3(0f, 1.38f, -0.25f), new Vector3(1.76f, 0.66f, 2.75f), _matHydBody);
            Box("Stripe",new Vector3(0f, 0.76f, 0f),     new Vector3(1.96f, 0.16f, 4.48f), _matBlueBar);
            Box("Glass", new Vector3(0f, 1.36f, 1.12f),  new Vector3(1.56f, 0.44f, 0.08f), _matGlass);
            Box("BarL",  new Vector3(-0.36f, 1.78f, -0.1f), new Vector3(0.54f, 0.14f, 0.28f), _matRedBar);
            Box("BarR",  new Vector3( 0.36f, 1.78f, -0.1f), new Vector3(0.54f, 0.14f, 0.28f), _matBlueBar);
            foreach (float z in new[] { 1.38f, -1.38f })
            {
                Box($"WL_{z}", new Vector3(-0.92f, 0.36f, z), new Vector3(0.28f, 0.72f, 0.72f), _matWheel);
                Box($"WR_{z}", new Vector3( 0.92f, 0.36f, z), new Vector3(0.28f, 0.72f, 0.72f), _matWheel);
            }

            Light MakeStrobe(string ln, float lx, Color col)
            {
                var lg = new GameObject(ln);
                lg.transform.SetParent(go.transform, false);
                lg.transform.localPosition = new Vector3(lx, 2.15f, -0.1f);
                var pt = lg.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = col;
                pt.range = 28f;
                pt.intensity = 55f;
                pt.shadows = LightShadows.None;
                return pt;
            }

            var sA = MakeStrobe("Strobe_L", -0.55f, WoxsenPalette.TaillightRed);
            var sB = MakeStrobe("Strobe_R",  0.55f, WoxsenPalette.DrsFlame);

            var cv = go.AddComponent<CrashableVehicle>();
            cv.Configure("Sedan", 6.5f, new Vector3(0f, 0.92f, 0f), new Vector3(1.96f, 1.72f, 4.50f), forceColliderBounds: true);
            cv.Mass = 1650f;
            if (cv.Rb != null) cv.Rb.mass = 1650f;

            go.SetActive(false);
            return new Interceptor
            {
                Go = go,
                Crashable = cv,
                StrobeA = sA,
                StrobeB = sB,
                BodyRend = bodyRend,
                Active = false
            };
        }

        private void HandleVehicleCrash(float strength, Vector3 hitPos)
        {
            if (!PoliceEnabled || strength < 0.25f) return;
            int fine = strength > 0.7f ? 15000 : 5000;
            int targetStars = Mathf.Clamp(HeatStars + (strength > 0.65f ? 1 : 0), 1, 5);
            if (ChallanRupees >= 35000) targetStars = Mathf.Max(targetStars, 3);
            if (ChallanRupees >= 75000) targetStars = Mathf.Max(targetStars, 4);
            string toast = (_car != null && _car.transform.position.x > 1800f)
                ? $"HYD E-CHALLAN +₹{fine:N0}!"
                : $"WARDEN ALERT! +₹{fine:N0}";
            TriggerHeat(targetStars, fine, toast);
        }

        public void TriggerHeat(int minStars, int addChallan, string toastMsg = null)
        {
            ChallanRupees += Mathf.Max(0, addChallan);
            if (!PoliceEnabled) return;
            HeatStars = Mathf.Clamp(Mathf.Max(HeatStars, minStars), 1, 5);
            _escapeTimer = 0f;
            CooldownProgress = 0f;
            EnsureActivePursuers();
            if (!string.IsNullOrEmpty(toastMsg) && _car != null)
                _car.TriggerToast(toastMsg, $"HEAT {HeatStars}★");
        }

        public void SetPoliceEnabled(bool enabled)
        {
            PoliceEnabled = enabled;
            if (!enabled) ClearHeat(escaped: false);
        }

        public void ClearHeat(bool escaped)
        {
            HeatStars = 0;
            CooldownProgress = 0f;
            _escapeTimer = 0f;
            ActivePursuers.Clear();
            for (int i = 0; i < _pool.Count; i++)
            {
                var p = _pool[i];
                p.Crashable?.ResetFromCrash();
                p.Go.SetActive(false);
                p.Active = false;
                _pool[i] = p;
            }
            if (escaped && _car != null)
                _car.TriggerToast("HEAT EVADED! CHALLAN DODGED", "ESCAPED");
        }

        private void EnsureActivePursuers()
        {
            if (_car == null) return;
            int desired = Mathf.Clamp(HeatStars >= 4 ? 3 : (HeatStars >= 2 ? 2 : 1), 1, MaxInterceptors);
            Vector3 carPos = _car.transform.position;
            Vector3 carFwd = _car.transform.forward;
            bool inWoxsen = carPos.x < 650f;

            for (int i = 0; i < _pool.Count; i++)
            {
                var p = _pool[i];
                if (i < desired && !p.Active)
                {
                    float backDist = 34f + i * 16f;
                    float sideOff = (i == 0 ? -4.5f : (i == 1 ? 4.5f : 0f));
                    Vector3 spawnPos = carPos - carFwd * backDist + _car.transform.right * sideOff;
                    spawnPos.y = (_cityGen != null && carPos.x > _cityGen.CityOrigin.x - 100f)
                        ? _cityGen.SampleRoadHeight(spawnPos) + 0.08f
                        : 0.25f;
                    p.Crashable?.ResetFromCrash();
                    p.Go.transform.position = spawnPos;
                    p.Go.transform.rotation = Quaternion.LookRotation(carFwd, Vector3.up);
                    p.IsWoxsen = inWoxsen;
                    p.BodyRend.sharedMaterial = inWoxsen ? _matWoxBody : _matHydBody;
                    p.StrobeA.color = inWoxsen ? WoxsenPalette.CurbYellow : WoxsenPalette.TaillightRed;
                    p.StrobeB.color = inWoxsen ? WoxsenPalette.CurbYellow : WoxsenPalette.DrsFlame;
                    p.Go.SetActive(true);
                    p.Active = true;
                    _pool[i] = p;
                }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_car == null) _car = FindAnyObjectByType<F1CarController>();
            if (_car == null) return;

            // Speed-camera overspeed check
            if (PoliceEnabled && _car.SpeedKmh > 195f)
            {
                _overspeedTimer += dt;
                if (_overspeedTimer >= 3.0f)
                {
                    _overspeedTimer = 0f;
                    TriggerHeat(Mathf.Max(HeatStars, 1), 2000, "SPEED CAMERA! ₹2,000 CHALLAN");
                }
            }
            else _overspeedTimer = Mathf.MoveTowards(_overspeedTimer, 0f, dt);

            ActivePursuers.Clear();
            if (!IsChased) return;

            EnsureActivePursuers();
            _strobePhase += dt * 11f;
            bool flashA = Mathf.Sin(_strobePhase) > 0f;

            Vector3 carPos = _car.transform.position;
            float nearestDist = float.MaxValue;
            float chaseSpeed = Mathf.Lerp(26f, 48f, (HeatStars - 1) / 4f);

            for (int i = 0; i < _pool.Count; i++)
            {
                var p = _pool[i];
                if (!p.Active) continue;

                p.StrobeA.enabled = flashA;
                p.StrobeB.enabled = !flashA;
                ActivePursuers.Add(p.Go.transform);

                if (p.Crashable != null && p.Crashable.IsCrashed)
                {
                    if (p.Crashable.ReadyToRecycle)
                    {
                        p.Crashable.ResetFromCrash();
                        p.Go.transform.position = carPos - _car.transform.forward * 48f + Vector3.up * 0.1f;
                    }
                    continue;
                }

                Vector3 pos = p.Go.transform.position;
                Vector3 toCar = carPos - pos;
                toCar.y = 0f;
                float dist = toCar.magnitude;
                if (dist < nearestDist) nearestDist = dist;

                if (dist > 140f)
                {
                    // Catch-up rubber-band spawn out of immediate view when player flees fast
                    pos = carPos - _car.transform.forward * 75f + _car.transform.right * ((i % 2 == 0) ? -5f : 5f);
                }
                else if (dist > 2.5f)
                {
                    Vector3 desiredDir = toCar / dist;
                    Quaternion targetRot = Quaternion.LookRotation(desiredDir, Vector3.up);
                    p.Go.transform.rotation = Quaternion.Slerp(p.Go.transform.rotation, targetRot, dt * 4.5f);
                    float spd = dist > 45f ? chaseSpeed * 1.18f : chaseSpeed;
                    pos += p.Go.transform.forward * (spd * dt);
                }

                pos.y = (_cityGen != null && pos.x > _cityGen.CityOrigin.x - 100f)
                    ? _cityGen.SampleRoadHeight(pos) + 0.05f
                    : 0.18f;
                p.Go.transform.position = pos;
                _pool[i] = p;
            }

            if (nearestDist > 110f)
            {
                _escapeTimer += dt;
                CooldownProgress = Mathf.Clamp01(_escapeTimer / EscapeDuration);
                if (_escapeTimer >= EscapeDuration)
                    ClearHeat(escaped: true);
            }
            else
            {
                _escapeTimer = Mathf.MoveTowards(_escapeTimer, 0f, dt * 2.0f);
                CooldownProgress = Mathf.Clamp01(_escapeTimer / EscapeDuration);
            }
        }
    }
}
