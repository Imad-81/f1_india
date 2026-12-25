using System.Collections.Generic;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// Zero-GC world sector streamer keeping active triangles under budget across
    /// Hyderabad City (primary star), NH-65 Expressway, and Woxsen University Campus.
    /// Sleeps campus macro-groups & distance-culls baked forest chunks when deep on NH-65 or in Hyderabad.
    /// </summary>
    public class WoxsenSectorStreamer : MonoBehaviour
    {
        public Transform Target;
        public float ForestCullRadius = 640f;
        public float CampusSleepX = 1250f;
        public float CampusWakeX = 1150f;
        public bool IsInHyderabad => Target != null && Target.position.x > 1850f;
        public bool IsCampusSleeping { get; private set; }
        public int ActiveForestChunks { get; private set; }
        public int TotalForestChunks => _forestChunks.Count;

        private struct ForestEntry
        {
            public GameObject Go;
            public Vector3 Center;
        }

        private readonly List<GameObject> _campusGroups = new();
        private readonly List<ForestEntry> _forestChunks = new();
        private float _nextCheckTime;
        private bool _initialized;

        private static readonly string[] CampusGroupNames =
        {
            "Campus_Academic",
            "Campus_Hostels_Dining",
            "Campus_Sports_League",
            "Campus_Offroad",
            "Kamkole_Village",
            "Foliage_And_Props"
        };

        private void Start()
        {
            InitializeCache();
            EvaluateSectors(force: true);
        }

        public void InitializeCache()
        {
            if (_initialized) return;
            _initialized = true;

            ResolveTarget();

            _campusGroups.Clear();
            foreach (string gName in CampusGroupNames)
            {
                var go = GameObject.Find(gName);
                if (go != null) _campusGroups.Add(go);
            }

            _forestChunks.Clear();
            foreach (var mr in FindObjectsByType<MeshRenderer>())
            {
                if (mr.gameObject.name.StartsWith("Woxsen_ForestChunk_"))
                {
                    _forestChunks.Add(new ForestEntry
                    {
                        Go = mr.gameObject,
                        Center = mr.bounds.center
                    });
                }
            }
        }

        private void ResolveTarget()
        {
            if (Target != null) return;
            var car = GameObject.Find("WoxsenF1Car");
            if (car != null) { Target = car.transform; return; }
            if (Camera.main != null) Target = Camera.main.transform;
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextCheckTime) return;
            _nextCheckTime = Time.unscaledTime + 0.25f;
            ResolveTarget();
            EvaluateSectors(force: false);
        }

        public void ForceRefresh()
        {
            InitializeCache();
            ResolveTarget();
            EvaluateSectors(force: true);
        }

        private void EvaluateSectors(bool force)
        {
            if (Target == null) return;
            Vector3 tp = Target.position;
            float px = tp.x;

            // Hysteresis prevents thrashing on the NH-65 boundary
            bool wantSleep = IsCampusSleeping ? (px > CampusWakeX) : (px > CampusSleepX);
            if (force || wantSleep != IsCampusSleeping)
            {
                IsCampusSleeping = wantSleep;
                bool active = !IsCampusSleeping;
                for (int i = 0; i < _campusGroups.Count; i++)
                {
                    var go = _campusGroups[i];
                    if (go != null && go.activeSelf != active)
                        go.SetActive(active);
                }
            }

            // Distance-cull each baked Woxsen forest chunk cleanly
            int activeCount = 0;
            float cullSq = ForestCullRadius * ForestCullRadius;
            for (int i = 0; i < _forestChunks.Count; i++)
            {
                var entry = _forestChunks[i];
                if (entry.Go == null) continue;
                bool show = false;
                if (!IsCampusSleeping)
                {
                    float dx = entry.Center.x - tp.x;
                    float dz = entry.Center.z - tp.z;
                    show = (dx * dx + dz * dz) <= cullSq;
                }
                if (entry.Go.activeSelf != show)
                    entry.Go.SetActive(show);
                if (show) activeCount++;
            }
            ActiveForestChunks = activeCount;
        }
    }
}
