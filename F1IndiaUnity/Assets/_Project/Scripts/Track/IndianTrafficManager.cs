using System.Collections.Generic;
using F1India.Core;
using F1India.Hazards;
using F1India.Rendering;
using F1India.Vehicle;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// Drives lightweight stylized Indian NH-65 traffic (Auto-Rickshaws, Cargo Trucks, Hatchbacks)
    /// along both left-hand carriageways of the highway with headlight toggle at Sunset/Night
    /// and playful "HONK BACK!" reactions when the player uses the F1 airhorn within 45m.
    /// </summary>
    public class IndianTrafficManager : MonoBehaviour
    {
        public Vector2[] HighwayWaypoints;
        public int VehicleCount = 14;
        public float LaneOffset = 9.5f;

        [Header("Palette Materials")]
        public Material MatAutoYellow;
        public Material MatAutoGreen;
        public Material MatTruckSaffron;
        public Material MatTruckBlue;
        public Material MatGoalWhite;
        public Material MatSteelCharcoal;
        public Material MatGlazingTeal;
        public Material MatTireRubber;
        public Material MatEmissiveWarm;
        public Material MatBrakeGlow;

        private struct TrafficAgent
        {
            public Transform Root;
            public float Distance;
            public float Speed;
            public float BaseSpeed;
            public int Direction; // +1 toward Hyderabad, -1 toward Zaheerabad
            public float LateralOffset;
            public string Kind;
            public CrashableVehicle Crashable;
        }

        private readonly List<TrafficAgent> _agents = new();
        private float[] _cumLen;
        private float _totalLen;
        private F1CarController _car;
        private WoxsenAtmosphereController _atmo;
        private float _honkCooldown;

        private void Start()
        {
            if (HighwayWaypoints == null || HighwayWaypoints.Length < 2) return;
            BuildPathMetrics();
            _car = FindFirstObjectByType<F1CarController>();
            _atmo = FindFirstObjectByType<WoxsenAtmosphereController>();
            if (_car != null) _car.OnHornPressed += OnPlayerHorn;
            SpawnVehicles();
        }

        private void OnDestroy()
        {
            if (_car != null) _car.OnHornPressed -= OnPlayerHorn;
        }

        private void OnPlayerHorn()
        {
            if (_honkCooldown > 0f || _car == null) return;
            Vector3 cp = _car.transform.position;
            foreach (var ag in _agents)
            {
                if (ag.Root == null) continue;
                if (ag.Crashable != null && ag.Crashable.IsCrashed) continue;
                if ((ag.Root.position - cp).sqrMagnitude <= 45f * 45f)
                {
                    _honkCooldown = 2.5f;
                    var hud = FindFirstObjectByType<F1India.UI.F1TelemetryHUD>();
                    if (hud != null)
                        hud.ShowToast("HONK BACK! 🛺", ag.Kind == "Auto" ? "AUTO-RICKSHAW" : "NH-65 TRAFFIC");
                    break;
                }
            }
        }

        private void Update()
        {
            if (_honkCooldown > 0f) _honkCooldown -= Time.deltaTime;
            if (_agents.Count == 0 || _totalLen < 1f) return;

            float dt = Time.deltaTime;
            Vector3 carPos = _car != null ? _car.transform.position : new Vector3(99999f, 0f, 99999f);

            for (int i = 0; i < _agents.Count; i++)
            {
                TrafficAgent ag = _agents[i];
                if (ag.Root == null) continue;

                if (ag.Crashable != null && ag.Crashable.IsCrashed)
                {
                    if (ag.Crashable.ReadyToRecycle)
                    {
                        ag.Crashable.ResetFromCrash();
                        ag.Distance += 140f * ag.Direction;
                        if (ag.Distance > _totalLen - 30f) ag.Distance = 30f;
                        else if (ag.Distance < 30f) ag.Distance = _totalLen - 30f;
                        _agents[i] = ag;
                    }
                    else
                    {
                        continue;
                    }
                }

                // Gentle slow-down if F1 car is right in front of vehicle
                float targetSpeed = ag.BaseSpeed;
                Vector3 toCar = carPos - ag.Root.position;
                if (toCar.sqrMagnitude < 28f * 28f && Vector3.Dot(ag.Root.forward, toCar.normalized) > 0.65f)
                    targetSpeed = ag.BaseSpeed * 0.35f;

                ag.Speed = Mathf.Lerp(ag.Speed, targetSpeed, dt * 3.5f);
                ag.Distance += ag.Speed * ag.Direction * dt;

                if (ag.Distance > _totalLen - 30f) ag.Distance = 30f;
                else if (ag.Distance < 30f) ag.Distance = _totalLen - 30f;

                EvaluatePath(ag.Distance, out Vector2 pt, out Vector2 fwd2D);
                // Indian left-hand driving: offset left of travel direction
                Vector2 travelFwd = fwd2D * ag.Direction;
                Vector2 leftPerp = new Vector2(-travelFwd.y, travelFwd.x);
                Vector2 posXZ = pt + leftPerp * ag.LateralOffset;

                ag.Root.position = new Vector3(posXZ.x, 0.14f, posXZ.y);
                ag.Root.rotation = Quaternion.LookRotation(new Vector3(travelFwd.x, 0f, travelFwd.y), Vector3.up);
                _agents[i] = ag;
            }
        }

        private void BuildPathMetrics()
        {
            _cumLen = new float[HighwayWaypoints.Length];
            _cumLen[0] = 0f;
            for (int i = 1; i < HighwayWaypoints.Length; i++)
                _cumLen[i] = _cumLen[i - 1] + Vector2.Distance(HighwayWaypoints[i - 1], HighwayWaypoints[i]);
            _totalLen = _cumLen[_cumLen.Length - 1];
        }

        private void EvaluatePath(float d, out Vector2 pos, out Vector2 tangent)
        {
            d = Mathf.Clamp(d, 0f, _totalLen);
            for (int i = 1; i < _cumLen.Length; i++)
            {
                if (d <= _cumLen[i] || i == _cumLen.Length - 1)
                {
                    float segLen = Mathf.Max(0.001f, _cumLen[i] - _cumLen[i - 1]);
                    float t = Mathf.Clamp01((d - _cumLen[i - 1]) / segLen);
                    pos = Vector2.Lerp(HighwayWaypoints[i - 1], HighwayWaypoints[i], t);
                    tangent = (HighwayWaypoints[i] - HighwayWaypoints[i - 1]).normalized;
                    return;
                }
            }
            pos = HighwayWaypoints[0];
            tangent = Vector2.right;
        }

        private void SpawnVehicles()
        {
            var rng = new System.Random(2026);
            string[] kinds = { "Auto", "Truck", "Hatchback", "Auto", "Hatchback", "Truck" };
            var root = new GameObject("NH65_ActiveTraffic").transform;
            root.SetParent(transform, false);

            for (int i = 0; i < VehicleCount; i++)
            {
                string kind = kinds[i % kinds.Length];
                int dir = (i % 2 == 0) ? 1 : -1;
                float dist = Mathf.Lerp(90f, _totalLen - 90f, (i + 0.35f) / VehicleCount);
                float baseSpd = kind switch
                {
                    "Auto" => 11.5f + (float)rng.NextDouble() * 3.5f,
                    "Truck" => 15.0f + (float)rng.NextDouble() * 4.5f,
                    _ => 21.0f + (float)rng.NextDouble() * 6.0f
                };
                float lat = LaneOffset + (kind == "Auto" ? 2.6f : -0.8f);

                GameObject go = kind switch
                {
                    "Auto" => BuildAutoRickshaw($"Traffic_Auto_{i}"),
                    "Truck" => BuildCargoTruck($"Traffic_Truck_{i}", i % 4 == 1),
                    _ => BuildHatchback($"Traffic_Car_{i}", i % 3 == 0)
                };
                go.transform.SetParent(root, false);

                Vector3 colCenter = kind switch
                {
                    "Auto" => new Vector3(0f, 0.92f, 0f),
                    "Truck" => new Vector3(0f, 1.65f, 0f),
                    _ => new Vector3(0f, 0.78f, 0f)
                };
                Vector3 colSize = kind switch
                {
                    "Auto" => new Vector3(1.40f, 1.78f, 2.55f),
                    "Truck" => new Vector3(2.48f, 3.20f, 8.25f),
                    _ => new Vector3(1.80f, 1.48f, 3.92f)
                };
                var cv = go.AddComponent<CrashableVehicle>();
                cv.Configure(kind, 6.5f, colCenter, colSize, forceColliderBounds: true);

                _agents.Add(new TrafficAgent
                {
                    Root = go.transform,
                    Distance = dist,
                    Speed = baseSpd,
                    BaseSpeed = baseSpd,
                    Direction = dir,
                    LateralOffset = lat,
                    Kind = kind,
                    Crashable = cv
                });
            }
        }

        private GameObject BuildAutoRickshaw(string name)
        {
            var go = new GameObject(name);
            AddBox(go, "Body",   new Vector3(0f, 0.72f, 0f),    new Vector3(1.32f, 0.85f, 2.45f), MatAutoGreen);
            AddBox(go, "Canopy", new Vector3(0f, 1.48f, -0.05f),new Vector3(1.34f, 0.72f, 2.35f), MatAutoYellow);
            AddBox(go, "Glass",  new Vector3(0f, 1.32f, 1.12f), new Vector3(1.12f, 0.48f, 0.08f), MatGlazingTeal);
            AddBox(go, "HeadL",  new Vector3(0f, 0.62f, 1.26f), new Vector3(0.32f, 0.16f, 0.06f), MatEmissiveWarm);
            AddBox(go, "TailL",  new Vector3(-0.46f, 0.62f, -1.25f), new Vector3(0.18f, 0.14f, 0.06f), MatBrakeGlow);
            AddBox(go, "TailR",  new Vector3( 0.46f, 0.62f, -1.25f), new Vector3(0.18f, 0.14f, 0.06f), MatBrakeGlow);
            AddBox(go, "WheelF", new Vector3(0f, 0.28f, 0.92f),  new Vector3(0.24f, 0.56f, 0.56f), MatTireRubber);
            AddBox(go, "WheelRL",new Vector3(-0.62f, 0.28f, -0.82f), new Vector3(0.24f, 0.56f, 0.56f), MatTireRubber);
            AddBox(go, "WheelRR",new Vector3( 0.62f, 0.28f, -0.82f), new Vector3(0.24f, 0.56f, 0.56f), MatTireRubber);
            return go;
        }

        private GameObject BuildCargoTruck(string name, bool blueVariant)
        {
            var go = new GameObject(name);
            Material cabMat = blueVariant ? MatTruckBlue : MatTruckSaffron;
            Material boxMat = blueVariant ? MatGoalWhite : MatTruckSaffron;
            AddBox(go, "Chassis",new Vector3(0f, 0.68f, 0f),     new Vector3(2.35f, 0.46f, 8.20f), MatSteelCharcoal);
            AddBox(go, "Cargo",  new Vector3(0f, 2.08f, -1.05f), new Vector3(2.42f, 2.45f, 5.95f), boxMat);
            AddBox(go, "Cab",    new Vector3(0f, 1.82f, 2.95f),  new Vector3(2.32f, 1.88f, 1.98f), cabMat);
            AddBox(go, "Glass",  new Vector3(0f, 2.15f, 3.96f),  new Vector3(2.05f, 0.72f, 0.08f), MatGlazingTeal);
            AddBox(go, "HeadL",  new Vector3(-0.82f, 1.05f, 3.98f), new Vector3(0.32f, 0.22f, 0.08f), MatEmissiveWarm);
            AddBox(go, "HeadR",  new Vector3( 0.82f, 1.05f, 3.98f), new Vector3(0.32f, 0.22f, 0.08f), MatEmissiveWarm);
            AddBox(go, "TailL",  new Vector3(-0.92f, 0.88f, -4.08f), new Vector3(0.28f, 0.18f, 0.08f), MatBrakeGlow);
            AddBox(go, "TailR",  new Vector3( 0.92f, 0.88f, -4.08f), new Vector3(0.28f, 0.18f, 0.08f), MatBrakeGlow);
            foreach (float z in new[] { 2.85f, -1.35f, -2.85f })
            {
                AddBox(go, $"WL_{z}", new Vector3(-1.12f, 0.50f, z), new Vector3(0.34f, 1.0f, 1.0f), MatTireRubber);
                AddBox(go, $"WR_{z}", new Vector3( 1.12f, 0.50f, z), new Vector3(0.34f, 1.0f, 1.0f), MatTireRubber);
            }
            return go;
        }

        private GameObject BuildHatchback(string name, bool bluePaint)
        {
            var go = new GameObject(name);
            Material bodyMat = bluePaint ? MatTruckBlue : MatGoalWhite;
            AddBox(go, "Lower",  new Vector3(0f, 0.62f, 0f),     new Vector3(1.74f, 0.68f, 3.85f), bodyMat);
            AddBox(go, "Cabin",  new Vector3(0f, 1.22f, -0.22f), new Vector3(1.52f, 0.62f, 2.22f), bodyMat);
            AddBox(go, "GlassF", new Vector3(0f, 1.20f, 0.90f),  new Vector3(1.38f, 0.44f, 0.08f), MatGlazingTeal);
            AddBox(go, "GlassR", new Vector3(0f, 1.20f, -1.34f), new Vector3(1.34f, 0.42f, 0.08f), MatGlazingTeal);
            AddBox(go, "HeadL",  new Vector3(-0.62f, 0.65f, 1.94f), new Vector3(0.26f, 0.16f, 0.06f), MatEmissiveWarm);
            AddBox(go, "HeadR",  new Vector3( 0.62f, 0.65f, 1.94f), new Vector3(0.26f, 0.16f, 0.06f), MatEmissiveWarm);
            AddBox(go, "TailL",  new Vector3(-0.62f, 0.68f, -1.94f), new Vector3(0.28f, 0.16f, 0.06f), MatBrakeGlow);
            AddBox(go, "TailR",  new Vector3( 0.62f, 0.68f, -1.94f), new Vector3(0.28f, 0.16f, 0.06f), MatBrakeGlow);
            foreach (float z in new[] { 1.24f, -1.24f })
            {
                AddBox(go, $"WL_{z}", new Vector3(-0.84f, 0.34f, z), new Vector3(0.24f, 0.68f, 0.68f), MatTireRubber);
                AddBox(go, $"WR_{z}", new Vector3( 0.84f, 0.34f, z), new Vector3(0.24f, 0.68f, 0.68f), MatTireRubber);
            }
            return go;
        }

        private static void AddBox(GameObject parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            Destroy(cube.GetComponent<Collider>());
            cube.transform.SetParent(parent.transform, false);
            cube.transform.localPosition = pos;
            cube.transform.localScale = scale;
            var mr = cube.GetComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
