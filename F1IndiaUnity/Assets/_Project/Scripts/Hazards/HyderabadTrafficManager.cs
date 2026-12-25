using System.Collections.Generic;
using F1India.Track;
using F1India.Vehicle;
using UnityEngine;

namespace F1India.Hazards
{
    /// <summary>
    /// Dense, road-locked AI Indian city traffic system for Hyderabad City.
    /// Strictly follows procedural road-graph geometry (Straight, Corner90, TJunction,
    /// Cross4Way, Roundabout, Flyover overpass/underpass) in Indian left-hand lanes with
    /// car-following spacing, player proximity caution, near-miss toasts, and airhorn response.
    /// </summary>
    public class HyderabadTrafficManager : MonoBehaviour
    {
        private const int DIR_N = 1;
        private const int DIR_E = 2;
        private const int DIR_S = 4;
        private const int DIR_W = 8;

        public HyderabadCityGenerator CityGen;
        [Tooltip("Optional multi-type vehicle pool: Auto, Sedan, Bus, Truck, Scooter")]
        public GameObject[] VehiclePrefabs;
        public GameObject AutoPrefab;
        public GameObject SedanPrefab;
        public int TrafficCount = 52;
        public float MinSpawnDistance = 65f;
        public float MaxSpawnDistance = 300f;
        public float DespawnDistance = 330f;

        private struct Agent
        {
            public GameObject Go;
            public string Kind;
            public int CX, CZ;
            public int EntryDir, ExitDir;
            public int LaneSlot; // 0 = inner left (4.2m), 1 = outer left (8.0m)
            public float T;
            public float BaseSpeed;
            public float CurrentSpeed;
            public float Length;
            public bool NearMissTriggered;
            public float EvasiveOffset;
            public CrashableVehicle Crashable;
        }

        private readonly List<Agent> _agents = new List<Agent>();
        private readonly List<int> _exitCandidates = new List<int>(4);
        private F1CarController _car;
        private F1India.Rendering.WoxsenAtmosphereController _atmo;
        private Transform _poolRoot;
        private float _nearMissCooldown;
        private float _hornToastCooldown;
        private Light[] _trafficHeadlights;
        private Light[] _trafficBrakelights;
        private float _nextLightAssignTime;

        public int ActiveVehicleCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _agents.Count; i++)
                    if (_agents[i].Go != null && _agents[i].Go.activeSelf) c++;
                return c;
            }
        }

        public int OffRoadVehicleCount
        {
            get
            {
                if (CityGen == null) return 0;
                int bad = 0;
                for (int i = 0; i < _agents.Count; i++)
                {
                    if (_agents[i].Go == null || !_agents[i].Go.activeSelf) continue;
                    if (_agents[i].Crashable != null && _agents[i].Crashable.IsCrashed) continue;
                    var cell = CityGen.WorldToChunk(_agents[i].Go.transform.position);
                    if (CityGen.GetCellMask(cell.x, cell.y) == 0) bad++;
                }
                return bad;
            }
        }

        private void Start()
        {
            if (CityGen == null) CityGen = GetComponent<HyderabadCityGenerator>();
            _poolRoot = new GameObject("Traffic_Pool").transform;
            _poolRoot.SetParent(transform, false);
            EnsureTrafficLightPool();
            SpawnPool();
        }

        private void EnsureTrafficLightPool()
        {
            var root = new GameObject("__TrafficLightPool").transform;
            root.SetParent(transform, false);
            _trafficHeadlights = new Light[6];
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject($"TrafHL_{i}");
                go.transform.SetParent(root, false);
                var pt = go.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = F1India.Core.WoxsenPalette.HeadlightWhite;
                pt.range = 24f;
                pt.intensity = 32f;
                pt.shadows = LightShadows.None;
                pt.enabled = false;
                _trafficHeadlights[i] = pt;
            }
            _trafficBrakelights = new Light[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject($"TrafBL_{i}");
                go.transform.SetParent(root, false);
                var pt = go.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = F1India.Core.WoxsenPalette.TaillightRed;
                pt.range = 14f;
                pt.intensity = 20f;
                pt.shadows = LightShadows.None;
                pt.enabled = false;
                _trafficBrakelights[i] = pt;
            }
        }

        private void OnDestroy()
        {
            if (_car != null) _car.OnHornPressed -= HandlePlayerHorn;
        }

        private void SpawnPool()
        {
            if (CityGen == null) return;
            var prefabs = CollectPrefabs();
            if (prefabs.Count == 0) return;

            for (int i = 0; i < TrafficCount; i++)
            {
                var (pf, kind, speed, len) = PickWeighted(prefabs, i);
                var go = Instantiate(pf, _poolRoot);
                go.name = $"Traffic_{kind}_{i}";
                go.isStatic = false;
                var cv = go.GetComponent<CrashableVehicle>();
                if (cv == null) cv = go.AddComponent<CrashableVehicle>();
                var bc = go.GetComponent<BoxCollider>();
                Vector3 cCenter = Vector3.zero;
                Vector3 cSize = new Vector3(1.8f, 1.5f, len);
                if (bc != null)
                {
                    cCenter = bc.center;
                    cSize = bc.size;
                }
                else
                {
                    var mrs = go.GetComponentsInChildren<MeshRenderer>();
                    if (mrs.Length > 0)
                    {
                        var bnds = mrs[0].bounds;
                        for (int m = 1; m < mrs.Length; m++) bnds.Encapsulate(mrs[m].bounds);
                        cCenter = go.transform.InverseTransformPoint(bnds.center);
                        cSize = bnds.size;
                    }
                }
                cv.Configure(kind, 6.5f, cCenter, cSize, forceColliderBounds: false);
                go.SetActive(false);
                _agents.Add(new Agent
                {
                    Go = go,
                    Kind = kind,
                    BaseSpeed = speed,
                    CurrentSpeed = speed,
                    Length = len,
                    LaneSlot = (kind == "Bus" || kind == "Truck") ? 1 : (i % 2),
                    Crashable = cv,
                });
            }
        }

        private List<(GameObject pf, string kind, float minSpd, float maxSpd, float len, int weight)> CollectPrefabs()
        {
            var list = new List<(GameObject, string, float, float, float, int)>();
            void TryAdd(GameObject pf)
            {
                if (pf == null) return;
                string n = pf.name;
                if (n.Contains("Auto"))         list.Add((pf, "Auto",    10f, 14f, 2.9f, 30));
                else if (n.Contains("Sedan"))   list.Add((pf, "Sedan",   15f, 22f, 4.5f, 25));
                else if (n.Contains("Bus"))     list.Add((pf, "Bus",     11f, 15f, 9.6f, 15));
                else if (n.Contains("Truck"))   list.Add((pf, "Truck",    9f, 13f, 7.6f, 12));
                else if (n.Contains("Scooter")) list.Add((pf, "Scooter", 12f, 18f, 2.0f, 18));
                else                            list.Add((pf, "Sedan",   14f, 20f, 4.5f, 10));
            }
            if (VehiclePrefabs != null && VehiclePrefabs.Length > 0)
            {
                foreach (var pf in VehiclePrefabs) TryAdd(pf);
            }
            else
            {
                TryAdd(AutoPrefab);
                TryAdd(SedanPrefab);
            }
            return list;
        }

        private (GameObject pf, string kind, float speed, float len) PickWeighted(
            List<(GameObject pf, string kind, float minSpd, float maxSpd, float len, int weight)> list, int idx)
        {
            int total = 0;
            for (int i = 0; i < list.Count; i++) total += list[i].weight;
            int r = (idx * 37 + Random.Range(0, total)) % Mathf.Max(1, total);
            int acc = 0;
            for (int i = 0; i < list.Count; i++)
            {
                acc += list[i].weight;
                if (r < acc)
                {
                    var item = list[i];
                    return (item.pf, item.kind, Random.Range(item.minSpd, item.maxSpd), item.len);
                }
            }
            var f = list[0];
            return (f.pf, f.kind, Random.Range(f.minSpd, f.maxSpd), f.len);
        }

        private void HandlePlayerHorn()
        {
            if (_car == null || _hornToastCooldown > 0f) return;
            Vector3 cp = _car.transform.position;
            for (int i = 0; i < _agents.Count; i++)
            {
                var ag = _agents[i];
                if (!ag.Go.activeSelf) continue;
                if (ag.Crashable != null && ag.Crashable.IsCrashed) continue;
                if ((ag.Go.transform.position - cp).sqrMagnitude < 45f * 45f)
                {
                    var m = ag;
                    m.EvasiveOffset = 1.6f;
                    _agents[i] = m;
                    _hornToastCooldown = 2.5f;
                    _car.TriggerToast("HORN OK PLEASE!", "HYDERABAD TRAFFIC");
                    return;
                }
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_nearMissCooldown > 0f) _nearMissCooldown -= dt;
            if (_hornToastCooldown > 0f) _hornToastCooldown -= dt;

            if (_car == null)
            {
                _car = FindAnyObjectByType<F1CarController>();
                if (_car != null) _car.OnHornPressed += HandlePlayerHorn;
            }
            if (_atmo == null) _atmo = FindAnyObjectByType<F1India.Rendering.WoxsenAtmosphereController>();
            if (_car == null || CityGen == null || _agents.Count == 0) return;

            // Deterministic 14s intersection traffic signal cycle (NS green 0..6.5s, EW green 7..13.5s)
            float sigCycle = Time.time % 14f;
            bool nsGreen = sigCycle < 6.5f;
            bool ewGreen = sigCycle >= 7.0f && sigCycle < 13.5f;

            Vector3 carPos = _car.transform.position;
            Vector3 carFwd = _car.transform.forward;
            bool inCity = carPos.x > CityGen.CityOrigin.x - 160f;
            float b = CityGen.BlockSize;

            if (inCity && Time.unscaledTime >= _nextLightAssignTime)
            {
                _nextLightAssignTime = Time.unscaledTime + 0.15f;
                AssignMovingTrafficLights(carPos);
            }
            else if (!inCity)
            {
                DisableTrafficLights();
            }

            for (int i = 0; i < _agents.Count; i++)
            {
                var ag = _agents[i];
                if (!inCity)
                {
                    if (ag.Go.activeSelf)
                    {
                        ag.Crashable?.ResetFromCrash();
                        ag.Go.SetActive(false);
                    }
                    continue;
                }

                if (ag.Crashable != null && ag.Crashable.IsCrashed)
                {
                    if (ag.Crashable.ReadyToRecycle || Vector3.Distance(ag.Go.transform.position, carPos) > DespawnDistance)
                    {
                        ag.Crashable.ResetFromCrash();
                        RespawnOnRoadCell(ref ag, carPos, carFwd, i);
                        _agents[i] = ag;
                    }
                    continue;
                }

                if (!ag.Go.activeSelf || Vector3.Distance(ag.Go.transform.position, carPos) > DespawnDistance)
                {
                    RespawnOnRoadCell(ref ag, carPos, carFwd, i);
                    _agents[i] = ag;
                    if (!ag.Go.activeSelf) continue;
                }

                // Car-following spacing + gentle caution for F1 car ahead
                float targetSpeed = ag.BaseSpeed;
                Vector3 myPos = ag.Go.transform.position;
                Vector3 myFwd = ag.Go.transform.forward;
                for (int j = 0; j < _agents.Count; j++)
                {
                    if (j == i || !_agents[j].Go.activeSelf) continue;
                    Vector3 delta = _agents[j].Go.transform.position - myPos;
                    float d2 = delta.sqrMagnitude;
                    if (d2 > 289f || d2 < 0.01f) continue; // > 17m
                    float dist = Mathf.Sqrt(d2);
                    float minGap = 14f + (ag.Length + _agents[j].Length) * 0.35f;
                    if (dist < minGap)
                    {
                        float dot = Vector3.Dot(myFwd, delta / dist);
                        if (dot > 0.72f)
                        {
                            float factor = Mathf.Clamp01((dist - (ag.Length * 0.65f + 3.2f)) / 9f);
                            targetSpeed = Mathf.Min(targetSpeed, _agents[j].CurrentSpeed * factor);
                        }
                    }
                }
                Vector3 toCar = carPos - myPos;
                float carDistSq = toCar.sqrMagnitude;
                if (carDistSq < 18f * 18f && carDistSq > 0.01f)
                {
                    float cd = Mathf.Sqrt(carDistSq);
                    if (Vector3.Dot(myFwd, toCar / cd) > 0.75f)
                        targetSpeed = Mathf.Min(targetSpeed, ag.BaseSpeed * Mathf.Clamp01((cd - 4.5f) / 10f));
                }
                // Reactive evasion toward shoulder when player charges within 28m
                if (carDistSq < 28f * 28f && _car.SpeedKmh > 55f)
                    ag.EvasiveOffset = Mathf.MoveTowards(ag.EvasiveOffset, 1.55f, dt * 3.5f);
                else
                    ag.EvasiveOffset = Mathf.MoveTowards(ag.EvasiveOffset, 0f, dt * 0.85f);

                CityGen.GetCellInfo(ag.CX, ag.CZ, out int mask, out var arch, out int rotSteps);
                if (mask == 0)
                {
                    RespawnOnRoadCell(ref ag, carPos, carFwd, i);
                    _agents[i] = ag;
                    continue;
                }

                // Smart intersection traffic signals (Cross4Way & TJunction)
                if ((arch == HyderabadCityGenerator.TileArchetype.Cross4Way || arch == HyderabadCityGenerator.TileArchetype.TJunction)
                    && ag.T >= 0.08f && ag.T <= 0.24f)
                {
                    bool entryNS = (ag.EntryDir == DIR_N || ag.EntryDir == DIR_S);
                    bool green = entryNS ? nsGreen : ewGreen;
                    if (!green) targetSpeed = 0f;
                }

                ag.CurrentSpeed = Mathf.Lerp(ag.CurrentSpeed, targetSpeed, dt * 6f);

                float segLen = EstimateSegmentLength(arch, ag.EntryDir, ag.ExitDir, b);
                ag.T += (ag.CurrentSpeed * dt) / Mathf.Max(20f, segLen);

                while (ag.T >= 1f)
                {
                    ag.T -= 1f;
                    StepToNextCell(ref ag);
                    CityGen.GetCellInfo(ag.CX, ag.CZ, out mask, out arch, out rotSteps);
                    if (mask == 0)
                    {
                        RespawnOnRoadCell(ref ag, carPos, carFwd, i);
                        break;
                    }
                }

                if (!ag.Go.activeSelf)
                {
                    _agents[i] = ag;
                    continue;
                }

                float laneOff = ((ag.LaneSlot == 0) ? 4.2f : 8.0f) + ag.EvasiveOffset;
                Vector3 pos = EvaluateTilePoint(ag.CX, ag.CZ, arch, rotSteps, ag.EntryDir, ag.ExitDir, laneOff, Mathf.Clamp01(ag.T));
                Vector3 ahead = EvaluateTilePoint(ag.CX, ag.CZ, arch, rotSteps, ag.EntryDir, ag.ExitDir, laneOff, Mathf.Clamp01(ag.T + 0.035f));
                Vector3 lookDir = ahead - pos;
                if (lookDir.sqrMagnitude < 0.0001f)
                {
                    Vector3 back = EvaluateTilePoint(ag.CX, ag.CZ, arch, rotSteps, ag.EntryDir, ag.ExitDir, laneOff, Mathf.Clamp01(ag.T - 0.035f));
                    lookDir = pos - back;
                }
                if (lookDir.sqrMagnitude > 0.0001f)
                    ag.Go.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                ag.Go.transform.position = pos;

                // High-speed near-miss toast!
                if (!ag.NearMissTriggered && _nearMissCooldown <= 0f && _car.SpeedKmh > 135f)
                {
                    float dist = Vector3.Distance(pos, carPos);
                    if (dist < 4.8f && dist > 1.8f)
                    {
                        ag.NearMissTriggered = true;
                        _nearMissCooldown = 1.6f;
                        string msg = ag.Kind switch
                        {
                            "Auto"    => "CLOSE CALL! AUTO DODGED",
                            "Bus"     => "TSRTC BUS FLYBY!",
                            "Truck"   => "LORRY OVERTAKE! HORN OK PLEASE",
                            "Scooter" => "SCOOTER SWERVE! CLOSE ONE",
                            _         => "HIGH-SPEED NEAR MISS!",
                        };
                        _car.TriggerToast(msg, "NEAR MISS");
                    }
                }

                _agents[i] = ag;
            }
        }

        private void StepToNextCell(ref Agent ag)
        {
            var step = DirToDelta(ag.ExitDir);
            ag.CX += step.x;
            ag.CZ += step.y;
            ag.EntryDir = OppositeDir(ag.ExitDir);
            ag.NearMissTriggered = false;

            CityGen.GetCellInfo(ag.CX, ag.CZ, out int mask, out var arch, out int rotSteps);
            if (mask == 0) return;

            // On a Flyover overpass/underpass, stay strictly on the straight deck or underpass road!
            if (arch == HyderabadCityGenerator.TileArchetype.Flyover)
            {
                int straightOut = OppositeDir(ag.EntryDir);
                if ((mask & straightOut) != 0)
                {
                    ag.ExitDir = straightOut;
                    return;
                }
            }

            _exitCandidates.Clear();
            int opp = OppositeDir(ag.EntryDir);
            int[] allDirs = { DIR_N, DIR_E, DIR_S, DIR_W };
            bool canGoStraight = false;
            for (int k = 0; k < 4; k++)
            {
                int d = allDirs[k];
                if (d == ag.EntryDir) continue;
                if ((mask & d) != 0)
                {
                    _exitCandidates.Add(d);
                    if (d == opp) canGoStraight = true;
                }
            }

            if (_exitCandidates.Count == 0)
            {
                ag.ExitDir = ag.EntryDir;
                return;
            }
            if (canGoStraight && _exitCandidates.Count > 1 && Random.value < 0.65f)
            {
                ag.ExitDir = opp;
                return;
            }
            ag.ExitDir = _exitCandidates[Random.Range(0, _exitCandidates.Count)];
        }

        private void RespawnOnRoadCell(ref Agent ag, Vector3 carPos, Vector3 carFwd, int idx)
        {
            float b = CityGen.BlockSize;
            float ox = CityGen.CityOrigin.x;
            float oz = CityGen.CityOrigin.z;
            int ccx = Mathf.Max(CityGen.MinChunkX, Mathf.FloorToInt((carPos.x - ox) / b));
            int ccz = Mathf.FloorToInt((carPos.z - oz) / b);
            int[] allDirs = { DIR_N, DIR_E, DIR_S, DIR_W };

            for (int attempt = 0; attempt < 24; attempt++)
            {
                int rx = Mathf.Max(CityGen.MinChunkX, ccx + Random.Range(-2, 3));
                int rz = ccz + Random.Range(-2, 3);
                CityGen.GetCellInfo(rx, rz, out int mask, out var arch, out int rotSteps);
                if (mask == 0) continue;

                // Pick valid entry & exit dirs
                int startIdx = (idx + attempt) % 4;
                int entryDir = 0;
                for (int k = 0; k < 4; k++)
                {
                    int d = allDirs[(startIdx + k) % 4];
                    if ((mask & d) != 0) { entryDir = d; break; }
                }
                if (entryDir == 0) continue;

                int opp = OppositeDir(entryDir);
                int exitDir = 0;
                if ((mask & opp) != 0)
                {
                    exitDir = opp;
                }
                else
                {
                    for (int k = 0; k < 4; k++)
                    {
                        int d = allDirs[(startIdx + k) % 4];
                        if (d != entryDir && (mask & d) != 0) { exitDir = d; break; }
                    }
                }
                if (exitDir == 0) continue;

                float t = Random.Range(0.08f, 0.88f);
                float laneOff = (ag.LaneSlot == 0) ? 4.2f : 8.0f;
                Vector3 pos = EvaluateTilePoint(rx, rz, arch, rotSteps, entryDir, exitDir, laneOff, t);
                float dist = Vector3.Distance(pos, carPos);
                if (attempt < 14 && (dist < MinSpawnDistance || dist > MaxSpawnDistance)) continue;
                if (dist > DespawnDistance) continue;

                // Avoid spawning right on top of another active vehicle
                bool blocked = false;
                for (int j = 0; j < _agents.Count; j++)
                {
                    if (j == idx || !_agents[j].Go.activeSelf) continue;
                    if ((_agents[j].Go.transform.position - pos).sqrMagnitude < 16f * 16f)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked) continue;

                Vector3 ahead = EvaluateTilePoint(rx, rz, arch, rotSteps, entryDir, exitDir, laneOff, Mathf.Clamp01(t + 0.04f));
                Vector3 look = ahead - pos;
                ag.CX = rx;
                ag.CZ = rz;
                ag.EntryDir = entryDir;
                ag.ExitDir = exitDir;
                ag.T = t;
                ag.CurrentSpeed = ag.BaseSpeed;
                ag.NearMissTriggered = false;
                ag.Crashable?.ResetFromCrash();
                ag.Go.transform.position = pos;
                if (look.sqrMagnitude > 0.001f)
                    ag.Go.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
                ag.Go.SetActive(true);
                return;
            }
            ag.Go.SetActive(false);
        }

        private float EstimateSegmentLength(HyderabadCityGenerator.TileArchetype arch, int entryDir, int exitDir, float blockSize)
        {
            if (arch == HyderabadCityGenerator.TileArchetype.Roundabout) return blockSize * 1.18f;
            if (entryDir == OppositeDir(exitDir)) return blockSize;
            if (arch == HyderabadCityGenerator.TileArchetype.Corner90) return 52f + 44f * (Mathf.PI * 0.5f);
            return blockSize * 0.90f;
        }

        private Vector3 EvaluateTilePoint(int cx, int cz, HyderabadCityGenerator.TileArchetype arch, int rotSteps,
                                          int entryDir, int exitDir, float laneOff, float t)
        {
            float half = CityGen.BlockSize * 0.5f;
            Vector3 center = CityGen.CellCenterWorld(cx, cz);

            Vector3 PortCenter(int dir) => dir switch
            {
                DIR_N => new Vector3(0f, 0f,  half),
                DIR_E => new Vector3( half, 0f, 0f),
                DIR_S => new Vector3(0f, 0f, -half),
                _     => new Vector3(-half, 0f, 0f),
            };
            Vector3 OutDir(int dir) => dir switch
            {
                DIR_N => Vector3.forward,
                DIR_E => Vector3.right,
                DIR_S => Vector3.back,
                _     => Vector3.left,
            };
            // Unity left-hand perpendicular of travel direction (Indian left-hand driving!)
            Vector3 LeftOf(Vector3 fwd) => new Vector3(-fwd.z, 0f, fwd.x);

            Vector3 inFwd = -OutDir(entryDir);
            Vector3 outFwd = OutDir(exitDir);
            Vector3 pStart = PortCenter(entryDir) + LeftOf(inFwd) * laneOff;
            Vector3 pEnd   = PortCenter(exitDir)  + LeftOf(outFwd) * laneOff;

            Vector3 localPos;
            float yOff = 0f;

            if (arch == HyderabadCityGenerator.TileArchetype.Corner90)
            {
                // Transform into unrotated Corner90 space (ports N & E, arc centered at (44, 0, 44), R=44)
                Quaternion invRot = Quaternion.Euler(0f, -rotSteps * 90f, 0f);
                Quaternion fwdRot = Quaternion.Euler(0f,  rotSteps * 90f, 0f);
                Vector3 ls = invRot * pStart;
                Vector3 le = invRot * pEnd;
                bool fromNorth = ls.z > ls.x; // starts at N port (z=70) -> goes to E port (x=70)
                float arcR = fromNorth ? (44f - laneOff) : (44f + laneOff);
                const float straightLen = 26f;
                float arcLen = arcR * (Mathf.PI * 0.5f);
                float totalLen = straightLen * 2f + arcLen;
                float d = t * totalLen;

                Vector3 unrot;
                if (fromNorth)
                {
                    if (d < straightLen)
                        unrot = new Vector3(laneOff, 0f, half - d);
                    else if (d < straightLen + arcLen)
                    {
                        float a = Mathf.PI + ((d - straightLen) / arcLen) * (Mathf.PI * 0.5f);
                        unrot = new Vector3(44f + Mathf.Cos(a) * arcR, 0f, 44f + Mathf.Sin(a) * arcR);
                    }
                    else
                        unrot = new Vector3(44f + (d - straightLen - arcLen), 0f, laneOff);
                }
                else
                {
                    if (d < straightLen)
                        unrot = new Vector3(half - d, 0f, -laneOff);
                    else if (d < straightLen + arcLen)
                    {
                        float a = (Mathf.PI * 1.5f) - ((d - straightLen) / arcLen) * (Mathf.PI * 0.5f);
                        unrot = new Vector3(44f + Mathf.Cos(a) * arcR, 0f, 44f + Mathf.Sin(a) * arcR);
                    }
                    else
                        unrot = new Vector3(-laneOff, 0f, 44f + (d - straightLen - arcLen));
                }
                localPos = fwdRot * unrot;
            }
            else if (arch == HyderabadCityGenerator.TileArchetype.Roundabout)
            {
                // Indian left-hand roundabout flows CLOCKWISE around (0, 0) on ring R = 21.6m / 26.4m
                float ringR = (laneOff < 6f) ? 21.6f : 26.4f;
                float aStart = Mathf.Atan2(pStart.z, pStart.x);
                float aEnd   = Mathf.Atan2(pEnd.z, pEnd.x);
                // Ensure clockwise angular travel (negative delta between -2*PI and -0.25)
                float dAng = aEnd - aStart;
                while (dAng > -0.25f) dAng -= Mathf.PI * 2f;
                while (dAng < -Mathf.PI * 2.15f) dAng += Mathf.PI * 2f;

                Vector3 ringStart = new Vector3(Mathf.Cos(aStart) * ringR, 0f, Mathf.Sin(aStart) * ringR);
                Vector3 ringEnd   = new Vector3(Mathf.Cos(aEnd)   * ringR, 0f, Mathf.Sin(aEnd)   * ringR);

                if (t < 0.22f)
                {
                    float u = t / 0.22f;
                    localPos = Vector3.Lerp(pStart, ringStart, u);
                }
                else if (t <= 0.78f)
                {
                    float u = (t - 0.22f) / 0.56f;
                    float a = aStart + dAng * u;
                    localPos = new Vector3(Mathf.Cos(a) * ringR, 0f, Mathf.Sin(a) * ringR);
                }
                else
                {
                    float u = (t - 0.78f) / 0.22f;
                    localPos = Vector3.Lerp(ringEnd, pEnd, u);
                }
            }
            else if (entryDir == OppositeDir(exitDir))
            {
                // Straight / StraightBoost / Flyover (overpass vs underpass strictly separated!)
                localPos = Vector3.Lerp(pStart, pEnd, t);
                if (arch == HyderabadCityGenerator.TileArchetype.Flyover)
                {
                    bool ewTravel = (entryDir == DIR_E || entryDir == DIR_W);
                    bool overpassIsEW = (rotSteps % 2 == 0);
                    if (ewTravel == overpassIsEW)
                    {
                        float coord = ewTravel ? localPos.x : localPos.z;
                        float u = Mathf.Clamp(coord / half, -1f, 1f);
                        yOff = CityGen.FlyoverHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * u)) + 0.03f;
                    }
                    else
                    {
                        yOff = 0.02f; // underpass strictly stays on ground!
                    }
                }
            }
            else
            {
                // TJunction / Cross4Way smooth quadratic Bezier turning inside central intersection asphalt!
                Vector3 ctrl;
                if (entryDir == DIR_N || entryDir == DIR_S)
                    ctrl = new Vector3(pStart.x, 0f, pEnd.z);
                else
                    ctrl = new Vector3(pEnd.x, 0f, pStart.z);
                float omt = 1f - t;
                localPos = (omt * omt) * pStart + (2f * omt * t) * ctrl + (t * t) * pEnd;
            }

            return new Vector3(center.x + localPos.x, center.y + yOff, center.z + localPos.z);
        }

        private static int OppositeDir(int d) => d switch
        {
            DIR_N => DIR_S,
            DIR_E => DIR_W,
            DIR_S => DIR_N,
            DIR_W => DIR_E,
            _     => 0,
        };

        private static Vector2Int DirToDelta(int d) => d switch
        {
            DIR_N => new Vector2Int(0,  1),
            DIR_E => new Vector2Int(1,  0),
            DIR_S => new Vector2Int(0, -1),
            DIR_W => new Vector2Int(-1, 0),
            _     => Vector2Int.zero,
        };

        private void DisableTrafficLights()
        {
            if (_trafficHeadlights != null)
                for (int i = 0; i < _trafficHeadlights.Length; i++)
                    if (_trafficHeadlights[i] != null) _trafficHeadlights[i].enabled = false;
            if (_trafficBrakelights != null)
                for (int i = 0; i < _trafficBrakelights.Length; i++)
                    if (_trafficBrakelights[i] != null) _trafficBrakelights[i].enabled = false;
        }

        private void AssignMovingTrafficLights(Vector3 carPos)
        {
            bool lightsOn = _atmo != null && _atmo.ActivePreset != F1India.Rendering.TimeOfDayPreset.Afternoon;
            if (!lightsOn) { DisableTrafficLights(); return; }

            int[] bestIdx = new int[6];
            float[] bestD = new float[6];
            for (int k = 0; k < 6; k++) { bestIdx[k] = -1; bestD[k] = 140f * 140f; }

            for (int i = 0; i < _agents.Count; i++)
            {
                var ag = _agents[i];
                if (ag.Go == null || !ag.Go.activeSelf) continue;
                if (ag.Crashable != null && ag.Crashable.IsCrashed) continue;
                float d2 = (ag.Go.transform.position - carPos).sqrMagnitude;
                if (d2 >= bestD[5]) continue;
                int ins = 5;
                while (ins > 0 && d2 < bestD[ins - 1])
                {
                    bestD[ins] = bestD[ins - 1];
                    bestIdx[ins] = bestIdx[ins - 1];
                    ins--;
                }
                bestD[ins] = d2;
                bestIdx[ins] = i;
            }

            if (_trafficHeadlights != null)
            {
                for (int k = 0; k < _trafficHeadlights.Length; k++)
                {
                    var pt = _trafficHeadlights[k];
                    if (pt == null) continue;
                    if (bestIdx[k] >= 0)
                    {
                        Transform tr = _agents[bestIdx[k]].Go.transform;
                        pt.transform.position = tr.position + tr.forward * 2.8f + Vector3.up * 1.15f;
                        pt.enabled = true;
                    }
                    else pt.enabled = false;
                }
            }

            if (_trafficBrakelights != null)
            {
                for (int k = 0; k < _trafficBrakelights.Length; k++)
                {
                    var pt = _trafficBrakelights[k];
                    if (pt == null) continue;
                    if (bestIdx[k] >= 0)
                    {
                        var ag = _agents[bestIdx[k]];
                        Transform tr = ag.Go.transform;
                        pt.transform.position = tr.position - tr.forward * (ag.Length * 0.55f) + Vector3.up * 0.95f;
                        pt.intensity = ag.CurrentSpeed < 3f ? 32f : 16f;
                        pt.enabled = true;
                    }
                    else pt.enabled = false;
                }
            }
        }
    }
}
