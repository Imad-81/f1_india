using System.Collections.Generic;
using F1India.Track;
using F1India.Vehicle;
using UnityEngine;

namespace F1India.Hazards
{
    /// <summary>
    /// Pooled AI Indian city traffic (auto-rickshaws & sedans) cruising along
    /// Hyderabad City avenues, smoothly following flyover elevation and triggering
    /// near-miss toasts when the F1 car flashes past at high speed.
    /// </summary>
    public class HyderabadTrafficManager : MonoBehaviour
    {
        public HyderabadCityGenerator CityGen;
        public GameObject AutoPrefab;
        public GameObject SedanPrefab;
        public int TrafficCount = 20;
        public float DespawnDistance = 360f;

        private struct Agent
        {
            public GameObject Go;
            public Vector3 Dir;
            public float Speed;
            public float LaneCoord; // Z for E/W traffic, X for N/S traffic
            public bool AlongX;
            public bool NearMissTriggered;
        }

        private readonly List<Agent> _agents = new List<Agent>();
        private F1CarController _car;
        private Transform _poolRoot;
        private float _nearMissCooldown;

        private void Start()
        {
            if (CityGen == null) CityGen = GetComponent<HyderabadCityGenerator>();
            _poolRoot = new GameObject("Traffic_Pool").transform;
            _poolRoot.SetParent(transform, false);
            SpawnPool();
        }

        private void SpawnPool()
        {
            if (CityGen == null || (AutoPrefab == null && SedanPrefab == null)) return;
            for (int i = 0; i < TrafficCount; i++)
            {
                bool useAuto = (AutoPrefab != null) && (SedanPrefab == null || (i % 2 == 0));
                var pf = useAuto ? AutoPrefab : SedanPrefab;
                var go = Instantiate(pf, _poolRoot);
                go.name = useAuto ? $"Traffic_Auto_{i}" : $"Traffic_Sedan_{i}";
                go.SetActive(false);
                _agents.Add(new Agent { Go = go, Speed = useAuto ? Random.Range(9f, 13f) : Random.Range(14f, 19f) });
            }
        }

        private void Update()
        {
            if (_nearMissCooldown > 0f) _nearMissCooldown -= Time.deltaTime;
            if (_car == null) _car = FindAnyObjectByType<F1CarController>();
            if (_car == null || CityGen == null || _agents.Count == 0) return;

            Vector3 carPos = _car.transform.position;
            bool inCity = carPos.x > CityGen.CityOrigin.x - 40f;
            float dt = Time.deltaTime;

            for (int i = 0; i < _agents.Count; i++)
            {
                var ag = _agents[i];
                if (!inCity)
                {
                    if (ag.Go.activeSelf) ag.Go.SetActive(false);
                    continue;
                }

                if (!ag.Go.activeSelf || Vector3.Distance(ag.Go.transform.position, carPos) > DespawnDistance)
                {
                    RespawnAhead(ref ag, carPos, i);
                }

                Vector3 pos = ag.Go.transform.position + ag.Dir * (ag.Speed * dt);
                if (!CityGen.HasRoadAt(pos, ag.AlongX))
                {
                    RespawnAhead(ref ag, carPos, i);
                    _agents[i] = ag;
                    continue;
                }
                float targetY = CityGen.SampleRoadHeight(pos);
                float prevY = ag.Go.transform.position.y;
                pos.y = Mathf.Lerp(prevY, targetY, dt * 14f);

                // Pitch smoothly along elevated flyovers
                Vector3 ahead = pos + ag.Dir * 3.5f;
                ahead.y = CityGen.SampleRoadHeight(ahead);
                Vector3 lookDir = (ahead - pos);
                if (lookDir.sqrMagnitude > 0.01f)
                    ag.Go.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                ag.Go.transform.position = pos;

                // Near-miss adrenaline check!
                if (!ag.NearMissTriggered && _nearMissCooldown <= 0f && _car.SpeedKmh > 140f)
                {
                    float dist = Vector3.Distance(pos, carPos);
                    if (dist < 4.6f && dist > 1.8f)
                    {
                        ag.NearMissTriggered = true;
                        _nearMissCooldown = 1.6f;
                        string msg = ag.Go.name.Contains("Auto") ? "CLOSE CALL! AUTO DODGED" : "HIGH-SPEED NEAR MISS!";
                        _car.TriggerToast(msg, "NEAR MISS");
                    }
                }
                _agents[i] = ag;
            }
        }

        private void RespawnAhead(ref Agent ag, Vector3 carPos, int idx)
        {
            float b = CityGen.BlockSize;
            float ox = CityGen.CityOrigin.x;
            float oz = CityGen.CityOrigin.z;
            int cx = Mathf.Max(CityGen.MinChunkX, Mathf.FloorToInt((carPos.x - ox) / b));
            int cz = Mathf.FloorToInt((carPos.z - oz) / b);

            for (int attempt = 0; attempt < 12; attempt++)
            {
                bool alongX = ((idx + attempt) % 2 == 0);
                int dirSign = (Random.value > 0.45f) ? 1 : -1;
                float laneOff = dirSign * 5.8f;

                Vector3 cand;
                if (alongX)
                {
                    int row = cz + Random.Range(-1, 2);
                    float seamZ = oz + (row + 0.5f) * b;
                    float spawnX = Mathf.Max(ox + 15f, carPos.x + Random.Range(70f, 280f) * (attempt < 6 ? 1f : -0.5f));
                    cand = new Vector3(spawnX, 0f, seamZ + laneOff);
                }
                else
                {
                    int col = Mathf.Max(CityGen.MinChunkX, cx + Random.Range(0, 3));
                    float seamX = ox + (col + 0.5f) * b;
                    float spawnZ = carPos.z + Random.Range(-220f, 220f);
                    cand = new Vector3(seamX - laneOff, 0f, spawnZ);
                }

                if (!CityGen.HasRoadAt(cand, alongX)) continue;
                cand.y = CityGen.SampleRoadHeight(cand);
                ag.Dir = alongX ? new Vector3(dirSign, 0f, 0f) : new Vector3(0f, 0f, dirSign);
                ag.AlongX = alongX;
                ag.NearMissTriggered = false;
                ag.Go.transform.position = cand;
                ag.Go.transform.rotation = Quaternion.LookRotation(ag.Dir, Vector3.up);
                ag.Go.SetActive(true);
                return;
            }
            ag.Go.SetActive(false);
        }
    }
}
