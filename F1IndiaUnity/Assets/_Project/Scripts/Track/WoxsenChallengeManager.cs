using System;
using F1India.Core;
using F1India.Hazards;
using F1India.Vehicle;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// 4 seamless drive-through open-world events (3 primary in Hyderabad City, 1 in Woxsen Campus).
    /// Zero-clutter translucent beacon portals — drive right through to start, saves Personal Bests
    /// in PlayerPrefs, and drives the GPS target dot on F1MinimapHUD.
    /// </summary>
    public class WoxsenChallengeManager : MonoBehaviour
    {
        public bool EventActive { get; private set; }
        public int ActiveEventIndex { get; private set; } = -1;
        public string ActiveEventTitle { get; private set; } = "";
        public string ActiveEventStatus { get; private set; } = "";
        public Vector3? ActiveGpsTarget { get; private set; }
        public int PortalCount => _startPortals != null ? _startPortals.Length : 0;

        private struct EventDef
        {
            public string Title;
            public string Key;
            public Vector3 StartPos;
            public Vector3[] Gates;
            public bool IsDrift;
            public bool IsEscape;
        }

        private EventDef[] _events;
        private GameObject[] _startPortals;
        private GameObject _activeGate;
        private F1CarController _car;
        private WoxsenHeatManager _heat;
        private Material _matStart;
        private Material _matGate;

        private int _gateIndex;
        private float _timer;
        private float _driftScore;
        private float _rearmCooldown;

        private void Start()
        {
            _car = FindAnyObjectByType<F1CarController>();
            _heat = FindAnyObjectByType<WoxsenHeatManager>();
            if (_car != null) _car.OnDriftBoost += OnDriftBoost;

            _events = new[]
            {
                new EventDef
                {
                    Title = "HYDERABAD FINANCIAL SPRINT",
                    Key = "HydSprint",
                    StartPos = new Vector3(2165f, 0.2f, -143.55f),
                    Gates = new[]
                    {
                        new Vector3(2260f, 7.4f, -143.55f),
                        new Vector3(2390f, 0.2f, -143.55f),
                        new Vector3(2530f, 0.2f, -143.55f),
                        new Vector3(2530f, 0.2f,  136.45f),
                        new Vector3(2390f, 0.2f,  136.45f),
                    }
                },
                new EventDef
                {
                    Title = "ROUNDABOUT DRIFT KING",
                    Key = "HydDrift",
                    StartPos = new Vector3(2390f, 0.2f, -143.55f),
                    IsDrift = true,
                    Gates = Array.Empty<Vector3>()
                },
                new EventDef
                {
                    Title = "5-STAR HITEC ESCAPE",
                    Key = "HydEscape",
                    StartPos = new Vector3(2530f, 0.2f, 136.45f),
                    IsEscape = true,
                    Gates = new[] { new Vector3(2085f, 0.2f, -143.55f) }
                },
                new EventDef
                {
                    Title = "WOXSEN CAMPUS GP",
                    Key = "WoxsenGP",
                    StartPos = new Vector3(118f, 0.2f, 226f),
                    Gates = new[]
                    {
                        new Vector3(0f, 0.2f, 0f),
                        new Vector3(95f, 0.2f, -72f),
                        new Vector3(-52f, 0.2f, -535f),
                        new Vector3(118f, 0.2f, 226f),
                    }
                }
            };

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material MakePortalMat(string n, Color c)
            {
                var m = new Material(sh) { name = n };
                c.a = 0.50f;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
                if (m.HasProperty("_SrcBlend")) m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (m.HasProperty("_DstBlend")) m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_ZWrite")) m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = 3012;
                return m;
            }
            _matStart = MakePortalMat("Mat_Portal_Start", WoxsenPalette.RpmGreen);
            _matGate  = MakePortalMat("Mat_Portal_Gate",  WoxsenPalette.DrsFlame);

            var root = new GameObject("Challenge_Portals").transform;
            root.SetParent(transform, false);
            _startPortals = new GameObject[_events.Length];
            for (int i = 0; i < _events.Length; i++)
            {
                _startPortals[i] = BuildPortal($"Portal_Start_{i}_{_events[i].Key}", _events[i].StartPos, _matStart, root, 10f);
            }
            _activeGate = BuildPortal("Portal_ActiveCheckpoint", Vector3.zero, _matGate, root, 13f);
            _activeGate.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_car != null) _car.OnDriftBoost -= OnDriftBoost;
        }

        private void OnDriftBoost(int tier)
        {
            if (EventActive && ActiveEventIndex >= 0 && _events[ActiveEventIndex].IsDrift)
                _driftScore += tier == 2 ? 1200f : 600f;
        }

        private GameObject BuildPortal(string name, Vector3 pos, Material mat, Transform parent, float diam)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Beacon";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(go.transform, false);
            ring.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            ring.transform.localScale = new Vector3(diam, 3.2f, diam);
            var mr = ring.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_rearmCooldown > 0f) _rearmCooldown -= dt;
            if (_car == null) _car = FindAnyObjectByType<F1CarController>();
            if (_car == null) return;
            Vector3 cp = _car.transform.position;

            if (!EventActive)
            {
                // Point GPS at nearest event start portal
                float bestD = float.MaxValue;
                Vector3 bestPos = _events[0].StartPos;
                for (int i = 0; i < _events.Length; i++)
                {
                    float d = (cp - _events[i].StartPos).sqrMagnitude;
                    if (d < bestD) { bestD = d; bestPos = _events[i].StartPos; }
                    if (_rearmCooldown <= 0f && d < 12f * 12f)
                    {
                        StartEvent(i);
                        return;
                    }
                }
                ActiveGpsTarget = bestPos;
                return;
            }

            // Active event update
            var ev = _events[ActiveEventIndex];
            _timer += dt;

            if (ev.IsDrift)
            {
                float remain = Mathf.Max(0f, 40f - _timer);
                if (_car.IsDrifting) _driftScore += _car.SpeedKmh * dt * 2.2f;
                ActiveEventStatus = $"SCORE {Mathf.RoundToInt(_driftScore):N0}  ·  {remain:F1}s";
                ActiveGpsTarget = ev.StartPos;
                if (remain <= 0f)
                    FinishEvent(Mathf.RoundToInt(_driftScore), isHigherBetter: true);
                return;
            }

            Vector3 gatePos = ev.Gates[_gateIndex];
            ActiveGpsTarget = gatePos;
            float gd = Vector2.Distance(new Vector2(cp.x, cp.z), new Vector2(gatePos.x, gatePos.z));
            if (ev.IsEscape)
                ActiveEventStatus = $"ESCAPE TO EXTRACTION  ·  {_timer:F1}s";
            else
                ActiveEventStatus = $"GATE {_gateIndex + 1}/{ev.Gates.Length}  ·  {_timer:F1}s";

            if (gd < 18f)
            {
                _gateIndex++;
                if (_gateIndex >= ev.Gates.Length)
                {
                    FinishEvent(_timer, isHigherBetter: false);
                }
                else
                {
                    _activeGate.transform.position = ev.Gates[_gateIndex];
                    _car.TriggerToast($"GATE {_gateIndex}/{ev.Gates.Length}!", ev.Title);
                }
            }
        }

        public void StartEvent(int idx)
        {
            if (idx < 0 || idx >= _events.Length) return;
            EventActive = true;
            ActiveEventIndex = idx;
            ActiveEventTitle = _events[idx].Title;
            _gateIndex = 0;
            _timer = 0f;
            _driftScore = 0f;

            for (int i = 0; i < _startPortals.Length; i++) _startPortals[i].SetActive(false);

            var ev = _events[idx];
            if (ev.IsEscape)
            {
                _heat?.TriggerHeat(4, 25000, "5-STAR HITEC ESCAPE STARTED!");
                _activeGate.transform.position = ev.Gates[0];
                _activeGate.SetActive(true);
            }
            else if (ev.IsDrift)
            {
                _activeGate.SetActive(false);
                _car?.TriggerToast("HOLD SPACE TO DRIFT!", ev.Title);
            }
            else
            {
                _activeGate.transform.position = ev.Gates[0];
                _activeGate.SetActive(true);
                _car?.TriggerToast("EVENT STARTED! GO!", ev.Title);
            }
        }

        private void FinishEvent(float value, bool isHigherBetter)
        {
            var ev = _events[ActiveEventIndex];
            string prefKey = $"F1Hyd_Best_{ev.Key}";
            float prev = PlayerPrefs.GetFloat(prefKey, isHigherBetter ? 0f : 9999f);
            bool newBest = isHigherBetter ? (value > prev) : (value < prev);
            if (newBest) { PlayerPrefs.SetFloat(prefKey, value); PlayerPrefs.Save(); }

            string medal = isHigherBetter
                ? (value >= 10000f ? "GOLD" : value >= 5000f ? "SILVER" : "BRONZE")
                : (value <= 32f ? "GOLD" : value <= 44f ? "SILVER" : "BRONZE");
            string summary = isHigherBetter ? $"{Mathf.RoundToInt(value):N0} PTS" : $"{value:F1}s";
            _car?.TriggerToast($"{medal} MEDAL · {summary}" + (newBest ? " (PB!)" : ""), ev.Title);

            EventActive = false;
            ActiveEventIndex = -1;
            ActiveEventTitle = "";
            ActiveEventStatus = "";
            _rearmCooldown = 6.0f;
            _activeGate.SetActive(false);
            for (int i = 0; i < _startPortals.Length; i++) _startPortals[i].SetActive(true);
        }
    }
}
