using System.Collections.Generic;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// Deterministic, infinite, pooled grid-based procedural city generator for Hyderabad.
    /// Every BlockSize x BlockSize cell shares one 4-submesh road/sidewalk/plaza mesh and
    /// streams dense multi-district blocks (Financial District, HITEC City, Kokapet,
    /// Jubilee Hills / Madhapur) seamlessly around the player with zero GC churn.
    /// </summary>
    public class HyderabadCityGenerator : MonoBehaviour
    {
        [Header("Streaming Anchor")]
        public Transform Target;
        public Vector3 CityOrigin = new Vector3(2040f, 0f, -143.55f);

        [Header("Grid & Density")]
        public float BlockSize = 140f;
        public float RoadWidth = 24f;
        public int ViewRadiusChunks = 4;
        public int MaxSpawnsPerFrame = 8;
        [Tooltip("0 expands infinitely East/North/South from NH-65. Set int.MinValue for 4-way infinite standalone city.")]
        public int MinChunkX = 0;
        public int Seed = 202604;

        [Header("Building Prefab Pools")]
        public GameObject[] SupertallPrefabs;
        public GameObject[] MidRisePrefabs;
        public GameObject[] CommercialInfillPrefabs;

        [Header("Street Props")]
        public GameObject[] StreetTreePrefabs;
        public GameObject StreetLampPrefab;

        [Header("Shared Block Materials")]
        public Material AsphaltMat;
        public Material SidewalkMat;
        public Material RoadLineMat;
        public Material PlazaMat;

        public int ActiveChunkCount => _activeChunks.Count;
        public int ActiveBuildingCount { get; private set; }

        private struct ChunkState
        {
            public GameObject Root;
            public List<PooledItem> Items;
        }

        private struct PooledItem
        {
            public GameObject PrefabKey;
            public GameObject Instance;
        }

        private readonly Dictionary<Vector2Int, ChunkState> _activeChunks = new Dictionary<Vector2Int, ChunkState>();
        private readonly Dictionary<GameObject, Stack<GameObject>> _pools = new Dictionary<GameObject, Stack<GameObject>>();
        private readonly Stack<GameObject> _chunkRootPool = new Stack<GameObject>();
        private readonly List<Vector2Int> _toRecycle = new List<Vector2Int>();
        private readonly List<Vector2Int> _toSpawn = new List<Vector2Int>();

        private Mesh _sharedBlockMesh;
        private Material[] _sharedBlockMats;
        private Vector2Int _lastCenter = new Vector2Int(int.MinValue, int.MinValue);
        private Transform _chunkParent;
        private Transform _poolParent;

        private static readonly string[] DistrictNames =
        {
            "FINANCIAL DISTRICT",
            "HITEC CITY",
            "KOKAPET HIGH-RISES",
            "JUBILEE HILLS / MADHAPUR"
        };

        private void Awake()
        {
            _chunkParent = new GameObject("Active_Blocks").transform;
            _chunkParent.SetParent(transform, false);
            _poolParent = new GameObject("Pooled_Instances").transform;
            _poolParent.SetParent(transform, false);
            _poolParent.gameObject.SetActive(false);

            BuildSharedBlockMesh();
            _sharedBlockMats = new[] { AsphaltMat, RoadLineMat, SidewalkMat, PlazaMat };
        }

        private void Start()
        {
            ResolveTarget();
            // Always pre-seed the NH-65 gateway horizon blocks so the skyline greets players driving east
            if (MinChunkX == 0)
            {
                for (int cx = 0; cx <= 2; cx++)
                    for (int cz = -2; cz <= 2; cz++)
                        SpawnChunk(new Vector2Int(cx, cz));
            }
            if (Target != null)
                ForceSyncAround(Target.position, 2);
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
            ResolveTarget();
            if (Target == null) return;

            Vector2Int center = WorldToChunk(Target.position);
            int minValidX = MinChunkX;

            // Recycle far chunks beyond ViewRadiusChunks + 1
            int recycleDist = ViewRadiusChunks + 1;
            _toRecycle.Clear();
            foreach (var kv in _activeChunks)
            {
                Vector2Int c = kv.Key;
                bool keepGateway = (MinChunkX == 0 && center.x < -1 && c.x >= 0 && c.x <= 2 && Mathf.Abs(c.y) <= 2);
                if (!keepGateway && (Mathf.Abs(c.x - center.x) > recycleDist || Mathf.Abs(c.y - center.y) > recycleDist))
                    _toRecycle.Add(c);
            }
            for (int i = 0; i < _toRecycle.Count; i++)
                RecycleChunk(_toRecycle[i]);

            // Gather missing chunks inside ViewRadiusChunks, sorted closest-first
            int startX = Mathf.Max(minValidX, center.x - ViewRadiusChunks);
            int endX = center.x + ViewRadiusChunks;
            if (center.x < minValidX - ViewRadiusChunks) return;

            _toSpawn.Clear();
            for (int cx = startX; cx <= endX; cx++)
            {
                for (int cz = center.y - ViewRadiusChunks; cz <= center.y + ViewRadiusChunks; cz++)
                {
                    var coord = new Vector2Int(cx, cz);
                    if (!_activeChunks.ContainsKey(coord))
                        _toSpawn.Add(coord);
                }
            }

            if (_toSpawn.Count == 0) return;
            _toSpawn.Sort((a, b) =>
            {
                int da = (a.x - center.x) * (a.x - center.x) + (a.y - center.y) * (a.y - center.y);
                int db = (b.x - center.x) * (b.x - center.x) + (b.y - center.y) * (b.y - center.y);
                return da.CompareTo(db);
            });

            int spawned = 0;
            for (int i = 0; i < _toSpawn.Count && spawned < MaxSpawnsPerFrame; i++)
            {
                SpawnChunk(_toSpawn[i]);
                spawned++;
            }
            _lastCenter = center;
        }

        public Vector2Int WorldToChunk(Vector3 worldPos)
        {
            float lx = worldPos.x - CityOrigin.x;
            float lz = worldPos.z - CityOrigin.z;
            return new Vector2Int(Mathf.FloorToInt(lx / BlockSize), Mathf.FloorToInt(lz / BlockSize));
        }

        public void ForceSyncAround(Vector3 worldPos, int radius = 2)
        {
            Vector2Int center = WorldToChunk(worldPos);
            int startX = Mathf.Max(MinChunkX, center.x - radius);
            int endX = center.x + radius;
            for (int cx = startX; cx <= endX; cx++)
                for (int cz = center.y - radius; cz <= center.y + radius; cz++)
                    SpawnChunk(new Vector2Int(cx, cz));
        }

        public string GetDistrictName(Vector3 worldPos)
        {
            Vector2Int c = WorldToChunk(worldPos);
            return DistrictNames[GetDistrict(c.x, c.y)];
        }

        private int GetDistrict(int cx, int cz)
        {
            // Smooth regional zoning across 3x3-ish clusters so districts feel coherent
            int rx = Mathf.FloorToInt(cx / 3f);
            int rz = Mathf.FloorToInt(cz / 3f);
            uint h = Hash(Seed ^ 0x51F2A3, rx, rz);
            // Keep Financial District / HITEC City prominent right at the NH-65 gateway!
            if (cx >= 0 && cx <= 2 && Mathf.Abs(cz) <= 1) return (Mathf.Abs(cz) == 0) ? 0 : 1;
            return (int)(h % 4u);
        }

        private void SpawnChunk(Vector2Int coord)
        {
            if (_activeChunks.ContainsKey(coord)) return;

            GameObject root = AcquireChunkRoot();
            root.name = $"Hyderabad_CityRoad_{coord.x}_{coord.y}";
            Vector3 center = new Vector3(
                CityOrigin.x + (coord.x + 0.5f) * BlockSize,
                CityOrigin.y,
                CityOrigin.z + (coord.y + 0.5f) * BlockSize
            );
            root.transform.position = center;
            root.transform.rotation = Quaternion.identity;
            root.transform.SetParent(_chunkParent, false);
            root.SetActive(true);

            var items = new List<PooledItem>(16);
            PopulateChunk(coord, root.transform, items);
            _activeChunks[coord] = new ChunkState { Root = root, Items = items };
        }

        private void RecycleChunk(Vector2Int coord)
        {
            if (!_activeChunks.TryGetValue(coord, out ChunkState st)) return;
            for (int i = 0; i < st.Items.Count; i++)
            {
                var item = st.Items[i];
                if (item.Instance == null) continue;
                if (IsBuildingKey(item.PrefabKey)) ActiveBuildingCount--;
                item.Instance.transform.SetParent(_poolParent, false);
                if (!_pools.TryGetValue(item.PrefabKey, out var stack))
                {
                    stack = new Stack<GameObject>();
                    _pools[item.PrefabKey] = stack;
                }
                stack.Push(item.Instance);
            }
            st.Items.Clear();
            st.Root.SetActive(false);
            st.Root.transform.SetParent(_poolParent, false);
            _chunkRootPool.Push(st.Root);
            _activeChunks.Remove(coord);
        }

        private bool IsBuildingKey(GameObject key)
        {
            if (key == null) return false;
            if (key == StreetLampPrefab) return false;
            if (StreetTreePrefabs != null)
                for (int i = 0; i < StreetTreePrefabs.Length; i++)
                    if (StreetTreePrefabs[i] == key) return false;
            return true;
        }

        private GameObject AcquireChunkRoot()
        {
            if (_chunkRootPool.Count > 0)
                return _chunkRootPool.Pop();

            var go = new GameObject("Hyderabad_CityRoad");
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _sharedBlockMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = _sharedBlockMats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(BlockSize, 0.4f, BlockSize);
            bc.center = new Vector3(0f, -0.2f, 0f);
            return go;
        }

        private GameObject AcquirePrefab(GameObject prefab, Transform parent)
        {
            if (!_pools.TryGetValue(prefab, out var stack))
            {
                stack = new Stack<GameObject>();
                _pools[prefab] = stack;
            }
            GameObject inst;
            if (stack.Count > 0)
            {
                inst = stack.Pop();
                inst.transform.SetParent(parent, false);
                inst.SetActive(true);
            }
            else
            {
                inst = Instantiate(prefab, parent);
            }
            return inst;
        }

        private void PopulateChunk(Vector2Int coord, Transform root, List<PooledItem> items)
        {
            int district = GetDistrict(coord.x, coord.y);
            uint h = Hash(Seed, coord.x, coord.y);
            int rngIdx = 0;
            float Next01()
            {
                h = Hash(Seed + (++rngIdx) * 7919, coord.x ^ (int)h, coord.y + rngIdx * 31);
                return (h & 0x00FFFFFFu) / 16777215f;
            }

            float innerHalf = (BlockSize - RoadWidth) * 0.5f - 6f; // ~52m (104m x 104m parcel)
            bool use3x2 = (district == 3 || district == 1) && Next01() > 0.35f;
            int cols = use3x2 ? 3 : 2;
            int rows = 2;
            float lotW = (innerHalf * 2f) / cols;
            float lotD = (innerHalf * 2f) / rows;
            float baseY = 0.18f;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    GameObject prefab = PickBuildingPrefab(district, Next01(), Next01());
                    if (prefab == null) continue;

                    float lx = -innerHalf + (c + 0.5f) * lotW + (Next01() - 0.5f) * 3.5f;
                    float lz = -innerHalf + (r + 0.5f) * lotD + (Next01() - 0.5f) * 3.5f;
                    float yaw = Mathf.Floor(Next01() * 4f) * 90f;

                    float scXZ = use3x2 ? Mathf.Lerp(0.76f, 0.90f, Next01()) : Mathf.Lerp(0.88f, 1.12f, Next01());
                    float scY = district switch
                    {
                        0 => Mathf.Lerp(0.95f, 1.38f, Next01()), // soaring Financial District
                        1 => Mathf.Lerp(0.85f, 1.24f, Next01()), // HITEC City
                        2 => Mathf.Lerp(0.92f, 1.28f, Next01()), // Kokapet high-rise towers
                        _ => Mathf.Lerp(0.82f, 1.14f, Next01()), // Jubilee Hills / Madhapur commercial
                    };

                    var inst = AcquirePrefab(prefab, root);
                    inst.transform.localPosition = new Vector3(lx, baseY, lz);
                    inst.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    inst.transform.localScale = new Vector3(scXZ, scY, scXZ);
                    items.Add(new PooledItem { PrefabKey = prefab, Instance = inst });
                    ActiveBuildingCount++;
                }
            }

            // Sidewalk trees along all 4 perimeter avenues
            float curbOff = (BlockSize - RoadWidth) * 0.5f - 2.2f;
            if (StreetTreePrefabs != null && StreetTreePrefabs.Length > 0)
            {
                Vector3[] treeSlots =
                {
                    new Vector3(-curbOff, baseY, -28f), new Vector3(-curbOff, baseY, 28f),
                    new Vector3( curbOff, baseY, -28f), new Vector3( curbOff, baseY, 28f),
                    new Vector3(-28f, baseY, -curbOff), new Vector3(28f, baseY, -curbOff),
                    new Vector3(-28f, baseY,  curbOff), new Vector3(28f, baseY,  curbOff),
                };
                for (int i = 0; i < treeSlots.Length; i++)
                {
                    if (Next01() < 0.25f) continue;
                    var tp = StreetTreePrefabs[(int)(Next01() * StreetTreePrefabs.Length) % StreetTreePrefabs.Length];
                    if (tp == null) continue;
                    var inst = AcquirePrefab(tp, root);
                    inst.transform.localPosition = treeSlots[i];
                    inst.transform.localRotation = Quaternion.Euler(0f, Next01() * 360f, 0f);
                    float ts = Mathf.Lerp(0.85f, 1.18f, Next01());
                    inst.transform.localScale = Vector3.one * ts;
                    items.Add(new PooledItem { PrefabKey = tp, Instance = inst });
                }
            }

            // 4 corner street lamps
            if (StreetLampPrefab != null)
            {
                Vector3[] lampSlots =
                {
                    new Vector3(-curbOff, baseY, 0f), new Vector3(curbOff, baseY, 0f),
                    new Vector3(0f, baseY, -curbOff), new Vector3(0f, baseY, curbOff),
                };
                float[] lampYaws = { 90f, -90f, 0f, 180f };
                for (int i = 0; i < lampSlots.Length; i++)
                {
                    var inst = AcquirePrefab(StreetLampPrefab, root);
                    inst.transform.localPosition = lampSlots[i];
                    inst.transform.localRotation = Quaternion.Euler(0f, lampYaws[i], 0f);
                    inst.transform.localScale = Vector3.one;
                    items.Add(new PooledItem { PrefabKey = StreetLampPrefab, Instance = inst });
                }
            }
        }

        private GameObject PickBuildingPrefab(int district, float rollCat, float rollIdx)
        {
            GameObject[] pool;
            if (district == 0)
                pool = rollCat < 0.58f ? SupertallPrefabs : (rollCat < 0.90f ? MidRisePrefabs : CommercialInfillPrefabs);
            else if (district == 1)
                pool = rollCat < 0.36f ? SupertallPrefabs : (rollCat < 0.85f ? MidRisePrefabs : CommercialInfillPrefabs);
            else if (district == 2)
                pool = rollCat < 0.48f ? SupertallPrefabs : (rollCat < 0.78f ? MidRisePrefabs : CommercialInfillPrefabs);
            else
                pool = rollCat < 0.16f ? SupertallPrefabs : (rollCat < 0.50f ? MidRisePrefabs : CommercialInfillPrefabs);

            if (pool == null || pool.Length == 0)
                pool = (SupertallPrefabs != null && SupertallPrefabs.Length > 0) ? SupertallPrefabs : MidRisePrefabs;
            if (pool == null || pool.Length == 0) return null;
            return pool[(int)(rollIdx * pool.Length) % pool.Length];
        }

        private static uint Hash(int seed, int x, int z)
        {
            unchecked
            {
                uint h = (uint)(seed * 374761393 + x * 668265263 + z * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return h ^ (h >> 16);
            }
        }

        private void BuildSharedBlockMesh()
        {
            float half = BlockSize * 0.5f;
            float innerSidewalk = half - RoadWidth * 0.5f; // 58m
            float innerPlaza = innerSidewalk - 4.0f;       // 54m

            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tAsphalt = new List<int>();
            var tLines = new List<int>();
            var tSidewalk = new List<int>();
            var tPlaza = new List<int>();

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, float uvScale, List<int> tris)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                uvs.Add(new Vector2(a.x, a.z) * uvScale);
                uvs.Add(new Vector2(b.x, b.z) * uvScale);
                uvs.Add(new Vector2(c.x, c.z) * uvScale);
                uvs.Add(new Vector2(d.x, d.z) * uvScale);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }

            void AddFlatRect(float cx, float cz, float w, float d, float y, float uvScale, List<int> tris)
            {
                float hw = w * 0.5f, hd = d * 0.5f;
                AddQuad(
                    new Vector3(cx - hw, y, cz - hd),
                    new Vector3(cx + hw, y, cz - hd),
                    new Vector3(cx + hw, y, cz + hd),
                    new Vector3(cx - hw, y, cz + hd),
                    Vector3.up, uvScale, tris
                );
            }

            // 0: Seamless asphalt roadbed covering entire block
            AddFlatRect(0f, 0f, BlockSize, BlockSize, 0f, 0.08f, tAsphalt);

            // 1: Crisp lane markings along all 4 perimeter road edges (dashed center & solid shoulder)
            float edge = half - 0.16f;
            float laneOff = RoadWidth * 0.25f;
            float spanStart = -innerSidewalk + 4f;
            float spanEnd = innerSidewalk - 4f;
            for (float s = spanStart; s < spanEnd - 3f; s += 10f)
            {
                // North/South avenue dashed lane dividers
                AddFlatRect(s + 2.5f,  half - laneOff, 4.5f, 0.24f, 0.025f, 0.5f, tLines);
                AddFlatRect(s + 2.5f, -half + laneOff, 4.5f, 0.24f, 0.025f, 0.5f, tLines);
                // East/West avenue dashed lane dividers
                AddFlatRect( half - laneOff, s + 2.5f, 0.24f, 4.5f, 0.025f, 0.5f, tLines);
                AddFlatRect(-half + laneOff, s + 2.5f, 0.24f, 4.5f, 0.025f, 0.5f, tLines);
                // Subtle center edge dashes near seam
                AddFlatRect(s + 2.5f,  edge, 4.5f, 0.20f, 0.025f, 0.5f, tLines);
                AddFlatRect(s + 2.5f, -edge, 4.5f, 0.20f, 0.025f, 0.5f, tLines);
                AddFlatRect( edge, s + 2.5f, 0.20f, 4.5f, 0.025f, 0.5f, tLines);
                AddFlatRect(-edge, s + 2.5f, 0.20f, 4.5f, 0.025f, 0.5f, tLines);
            }
            // Crosswalk zebra stripes approaching each corner intersection
            for (int k = -2; k <= 2; k++)
            {
                float off = k * 2.1f;
                AddFlatRect( innerSidewalk - 1.5f,  half - 6f + off * 0.8f, 3.0f, 0.75f, 0.028f, 0.5f, tLines);
                AddFlatRect(-innerSidewalk + 1.5f, -half + 6f + off * 0.8f, 3.0f, 0.75f, 0.028f, 0.5f, tLines);
                AddFlatRect( half - 6f + off * 0.8f, -innerSidewalk + 1.5f, 0.75f, 3.0f, 0.028f, 0.5f, tLines);
                AddFlatRect(-half + 6f + off * 0.8f,  innerSidewalk - 1.5f, 0.75f, 3.0f, 0.028f, 0.5f, tLines);
            }

            // 2: Raised concrete sidewalk deck + 4 curb walls
            float curbH = 0.18f;
            AddFlatRect(0f, 0f, innerSidewalk * 2f, innerSidewalk * 2f, curbH, 0.15f, tSidewalk);
            float sw = innerSidewalk;
            AddQuad(new Vector3(-sw, 0, -sw), new Vector3(sw, 0, -sw), new Vector3(sw, curbH, -sw), new Vector3(-sw, curbH, -sw), Vector3.back, 0.15f, tSidewalk);
            AddQuad(new Vector3(sw, 0, sw), new Vector3(-sw, 0, sw), new Vector3(-sw, curbH, sw), new Vector3(sw, curbH, sw), Vector3.forward, 0.15f, tSidewalk);
            AddQuad(new Vector3(-sw, 0, sw), new Vector3(-sw, 0, -sw), new Vector3(-sw, curbH, -sw), new Vector3(-sw, curbH, sw), Vector3.left, 0.15f, tSidewalk);
            AddQuad(new Vector3(sw, 0, -sw), new Vector3(sw, 0, sw), new Vector3(sw, curbH, sw), new Vector3(sw, curbH, -sw), Vector3.right, 0.15f, tSidewalk);

            // 3: Inner granite/precast urban plaza pad
            AddFlatRect(0f, 0f, innerPlaza * 2f, innerPlaza * 2f, curbH + 0.015f, 0.12f, tPlaza);

            _sharedBlockMesh = new Mesh { name = "Hyderabad_SharedBlockMesh" };
            _sharedBlockMesh.SetVertices(verts);
            _sharedBlockMesh.SetNormals(norms);
            _sharedBlockMesh.SetUVs(0, uvs);
            _sharedBlockMesh.subMeshCount = 4;
            _sharedBlockMesh.SetTriangles(tAsphalt, 0);
            _sharedBlockMesh.SetTriangles(tLines, 1);
            _sharedBlockMesh.SetTriangles(tSidewalk, 2);
            _sharedBlockMesh.SetTriangles(tPlaza, 3);
            _sharedBlockMesh.RecalculateTangents();
            _sharedBlockMesh.RecalculateBounds();
        }
    }
}
