using System;
using System.Collections.Generic;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// WebGL2-safe spatial trunk collider manager for all ~10,871 baked forest & mountain trees.
    /// Indexes trunk (Position, Radius) entries into a 32m spatial hash and dynamically places
    /// a reusable pool of 32 CapsuleColliders on the closest trunks within 45m of the car.
    /// </summary>
    public class WoxsenForestColliderManager : MonoBehaviour
    {
        [Serializable]
        public struct TreeTrunk
        {
            public Vector3 Position;
            public float Radius;
        }

        public TreeTrunk[] Trunks;
        public float CellSize = 32f;
        public float ActivationRadius = 45f;
        public int PoolSize = 32;
        public float TrunkHeight = 5.5f;

        private readonly Dictionary<Vector2Int, List<int>> _grid = new();
        private GameObject[] _poolObjects;
        private CapsuleCollider[] _poolColliders;
        private Transform _carTransform;
        private Vector3 _lastQueryPos = new Vector3(99999f, 0f, 99999f);
        private int _tickCounter;

        public int ActiveColliderCount { get; private set; }
        public int TotalTrunkCount => Trunks != null ? Trunks.Length : 0;

        private void Awake()
        {
            BuildSpatialGrid();
            BuildPool();
        }

        private void Start()
        {
            var car = GameObject.Find("WoxsenF1Car");
            if (car != null) _carTransform = car.transform;
            if (_carTransform != null) RefreshPool(_carTransform.position);
        }

        private void FixedUpdate()
        {
            if (_carTransform == null)
            {
                var car = GameObject.Find("WoxsenF1Car");
                if (car != null) _carTransform = car.transform;
                if (_carTransform == null) return;
            }

            _tickCounter++;
            Vector3 p = _carTransform.position;
            if (_tickCounter % 2 == 0 || (p - _lastQueryPos).sqrMagnitude > 2.5f * 2.5f)
            {
                _lastQueryPos = p;
                RefreshPool(p);
            }
        }

        private void BuildSpatialGrid()
        {
            _grid.Clear();
            if (Trunks == null) return;
            float inv = 1f / Mathf.Max(4f, CellSize);
            for (int i = 0; i < Trunks.Length; i++)
            {
                Vector3 pos = Trunks[i].Position;
                Vector2Int key = new Vector2Int(Mathf.FloorToInt(pos.x * inv), Mathf.FloorToInt(pos.z * inv));
                if (!_grid.TryGetValue(key, out var list))
                {
                    list = new List<int>(8);
                    _grid[key] = list;
                }
                list.Add(i);
            }
        }

        private void BuildPool()
        {
            var existing = transform.Find("__TrunkColliderPool");
            if (existing != null) Destroy(existing.gameObject);

            var root = new GameObject("__TrunkColliderPool").transform;
            root.SetParent(transform, false);

            _poolObjects = new GameObject[PoolSize];
            _poolColliders = new CapsuleCollider[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject($"ForestTrunkCollider_{i}");
                go.transform.SetParent(root, false);
                var cc = go.AddComponent<CapsuleCollider>();
                cc.direction = 1; // Y-axis
                cc.height = TrunkHeight;
                cc.center = new Vector3(0f, TrunkHeight * 0.5f - 0.1f, 0f);
                cc.radius = 0.36f;
                go.SetActive(false);
                _poolObjects[i] = go;
                _poolColliders[i] = cc;
            }
        }

        public void RefreshPool(Vector3 focusPos)
        {
            if (_poolObjects == null || _poolObjects.Length == 0 || Trunks == null || Trunks.Length == 0)
                return;

            float inv = 1f / Mathf.Max(4f, CellSize);
            int cx = Mathf.FloorToInt(focusPos.x * inv);
            int cz = Mathf.FloorToInt(focusPos.z * inv);
            int cellSpan = Mathf.CeilToInt(ActivationRadius * inv);
            float maxDistSq = ActivationRadius * ActivationRadius;

            float[] bestD2 = new float[PoolSize];
            int[] bestIdx = new int[PoolSize];
            for (int k = 0; k < PoolSize; k++) { bestD2[k] = maxDistSq; bestIdx[k] = -1; }

            for (int dz = -cellSpan; dz <= cellSpan; dz++)
            {
                for (int dx = -cellSpan; dx <= cellSpan; dx++)
                {
                    if (!_grid.TryGetValue(new Vector2Int(cx + dx, cz + dz), out var bucket)) continue;
                    for (int bi = 0; bi < bucket.Count; bi++)
                    {
                        int ti = bucket[bi];
                        Vector3 tp = Trunks[ti].Position;
                        float ddx = tp.x - focusPos.x;
                        float ddz = tp.z - focusPos.z;
                        float d2 = ddx * ddx + ddz * ddz;
                        if (d2 >= bestD2[PoolSize - 1]) continue;

                        int ins = PoolSize - 1;
                        while (ins > 0 && d2 < bestD2[ins - 1])
                        {
                            bestD2[ins] = bestD2[ins - 1];
                            bestIdx[ins] = bestIdx[ins - 1];
                            ins--;
                        }
                        bestD2[ins] = d2;
                        bestIdx[ins] = ti;
                    }
                }
            }

            int active = 0;
            for (int k = 0; k < PoolSize; k++)
            {
                if (bestIdx[k] >= 0)
                {
                    var tr = Trunks[bestIdx[k]];
                    _poolObjects[k].transform.position = tr.Position;
                    _poolColliders[k].radius = Mathf.Clamp(tr.Radius, 0.22f, 1.15f);
                    if (!_poolObjects[k].activeSelf) _poolObjects[k].SetActive(true);
                    active++;
                }
                else if (_poolObjects[k].activeSelf)
                {
                    _poolObjects[k].SetActive(false);
                }
            }
            ActiveColliderCount = active;
        }
    }
}
