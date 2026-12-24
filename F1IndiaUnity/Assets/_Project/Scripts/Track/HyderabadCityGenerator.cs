using System.Collections.Generic;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// Infinite, pooled, center-port modular street-circuit generator for Hyderabad City.
    /// Every 140m x 140m tile exposes 4 exact road ports at N/S/E/W midpoints so all 5
    /// archetypes connect seamlessly:
    ///   0: Sweeping S-Curve / Chicane Boulevard (F1 red/white apex kerbs)
    ///   1: Grand Hyderabad Roundabout Plaza (circular island, monument, palms, kerbs)
    ///   2: Elevated Hyderabad Flyover / Overpass (smooth cosine ramp + underpass!)
    ///   3: Twin 90-Degree High-Speed Sweepers (apex kerbs + central tower island)
    ///   4: Urban Canyon Boulevard with Palm Median & DRS Boost Arch
    /// </summary>
    public class HyderabadCityGenerator : MonoBehaviour
    {
        public enum TileArchetype
        {
            SCurve = 0,
            Roundabout = 1,
            Flyover = 2,
            TwinSweeper = 3,
            BoostBoulevard = 4
        }

        [Header("Streaming Anchor")]
        public Transform Target;
        public Vector3 CityOrigin = new Vector3(2040f, 0f, -213.55f);

        [Header("Grid & Density")]
        public float BlockSize = 140f;
        public float RoadWidth = 24f;
        public float FlyoverHeight = 7.4f;
        public int ViewRadiusChunks = 4;
        public int MaxSpawnsPerFrame = 8;
        [Tooltip("0 expands infinitely East/North/South from NH-65. Set int.MinValue for 4-way infinite standalone city.")]
        public int MinChunkX = 0;
        public int Seed = 202604;

        [Header("Building Prefab Pools")]
        public GameObject[] SupertallPrefabs;
        public GameObject[] MidRisePrefabs;
        public GameObject[] CommercialInfillPrefabs;

        [Header("Street Props & Landmarks")]
        public GameObject[] StreetTreePrefabs;
        public GameObject StreetLampPrefab;
        public GameObject BoostArchPrefab;
        public GameObject RoundaboutMonumentPrefab;
        public GameObject BougainvilleaPrefab;

        [Header("Shared Block Materials")]
        public Material AsphaltMat;
        public Material RoadLineMat;
        public Material SidewalkMat;
        public Material PlazaMat;
        public Material KerbRedMat;
        public Material KerbWhiteMat;

        public int ActiveChunkCount => _activeChunks.Count;
        public int ActiveBuildingCount { get; private set; }

        private struct ChunkState
        {
            public GameObject Root;
            public int Archetype;
            public int RotSteps; // 0..3 (x90 deg)
            public List<PooledItem> Items;
        }

        private struct PooledItem
        {
            public GameObject PrefabKey;
            public GameObject Instance;
        }

        private struct LotSlot
        {
            public Vector3 LocalPos;
            public float MaxXZ;
            public float Yaw;
            public bool PreferTall;
        }

        private struct ArchetypeTemplate
        {
            public Mesh GroundMesh;
            public Mesh FlyoverColliderMesh; // only for Flyover
            public LotSlot[] Lots;
            public Vector3[] TreeSpots;
        }

        private readonly Dictionary<Vector2Int, ChunkState> _activeChunks = new Dictionary<Vector2Int, ChunkState>();
        private readonly Dictionary<GameObject, Stack<GameObject>> _pools = new Dictionary<GameObject, Stack<GameObject>>();
        private readonly Stack<GameObject>[] _chunkPools = new Stack<GameObject>[5];
        private readonly List<Vector2Int> _toRecycle = new List<Vector2Int>();
        private readonly List<Vector2Int> _toSpawn = new List<Vector2Int>();

        private ArchetypeTemplate[] _templates;
        private Material[] _sharedMats;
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

            for (int i = 0; i < 5; i++) _chunkPools[i] = new Stack<GameObject>();
            _sharedMats = new[] { AsphaltMat, RoadLineMat, SidewalkMat, SidewalkMat, KerbRedMat, KerbWhiteMat };
            BuildAllArchetypeTemplates();
        }

        private void Start()
        {
            ResolveTarget();
            // Pre-seed the scenic NH-65 entry showcase corridor
            if (MinChunkX == 0)
            {
                for (int cx = 0; cx <= 3; cx++)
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
            int recycleDist = ViewRadiusChunks + 1;
            _toRecycle.Clear();
            foreach (var kv in _activeChunks)
            {
                Vector2Int c = kv.Key;
                bool keepGateway = (MinChunkX == 0 && center.x < -1 && c.x >= 0 && c.x <= 3 && Mathf.Abs(c.y) <= 2);
                if (!keepGateway && (Mathf.Abs(c.x - center.x) > recycleDist || Mathf.Abs(c.y - center.y) > recycleDist))
                    _toRecycle.Add(c);
            }
            for (int i = 0; i < _toRecycle.Count; i++)
                RecycleChunk(_toRecycle[i]);

            int startX = Mathf.Max(MinChunkX, center.x - ViewRadiusChunks);
            int endX = center.x + ViewRadiusChunks;
            if (center.x < MinChunkX - ViewRadiusChunks) return;

            _toSpawn.Clear();
            for (int cx = startX; cx <= endX; cx++)
                for (int cz = center.y - ViewRadiusChunks; cz <= center.y + ViewRadiusChunks; cz++)
                {
                    var coord = new Vector2Int(cx, cz);
                    if (!_activeChunks.ContainsKey(coord))
                        _toSpawn.Add(coord);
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
        }

        public Vector2Int WorldToChunk(Vector3 worldPos)
        {
            return new Vector2Int(
                Mathf.FloorToInt((worldPos.x - CityOrigin.x) / BlockSize),
                Mathf.FloorToInt((worldPos.z - CityOrigin.z) / BlockSize)
            );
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

        /// <summary>Returns exact road surface height (smoothly tracks elevated flyover cosine ramp).</summary>
        public float SampleRoadHeight(Vector3 worldPos)
        {
            Vector2Int coord = WorldToChunk(worldPos);
            GetChunkLayout(coord.x, coord.y, out int arch, out int rotSteps);
            if (arch != (int)TileArchetype.Flyover) return CityOrigin.y;

            Vector3 center = new Vector3(
                CityOrigin.x + (coord.x + 0.5f) * BlockSize,
                CityOrigin.y,
                CityOrigin.z + (coord.y + 0.5f) * BlockSize
            );
            Vector3 local = Quaternion.Euler(0f, -rotSteps * 90f, 0f) * (worldPos - center);
            if (Mathf.Abs(local.z) <= 10.5f)
            {
                float u = Mathf.Clamp(local.x / (BlockSize * 0.5f), -1f, 1f);
                return CityOrigin.y + FlyoverHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * u));
            }
            return CityOrigin.y;
        }

        private int GetDistrict(int cx, int cz)
        {
            if (cx >= 0 && cx <= 3 && Mathf.Abs(cz) <= 1) return (cz == 0) ? 0 : 1;
            int rx = Mathf.FloorToInt(cx / 3f);
            int rz = Mathf.FloorToInt(cz / 3f);
            return (int)(Hash(Seed ^ 0x51F2A3, rx, rz) % 4u);
        }

        private void GetChunkLayout(int cx, int cz, out int arch, out int rotSteps)
        {
            // Curated thrilling entry sequence straight off NH-65!
            if (cz == 0 && cx == 0) { arch = (int)TileArchetype.Flyover;        rotSteps = 0; return; }
            if (cz == 0 && cx == 1) { arch = (int)TileArchetype.Roundabout;     rotSteps = 0; return; }
            if (cz == 0 && cx == 2) { arch = (int)TileArchetype.SCurve;         rotSteps = 0; return; }
            if (cz == 0 && cx == 3) { arch = (int)TileArchetype.BoostBoulevard; rotSteps = 0; return; }
            if (cz == 0 && cx == 4) { arch = (int)TileArchetype.Flyover;        rotSteps = 0; return; }

            uint h = Hash(Seed ^ 0x2B97C1, cx, cz);
            int roll = (int)(h % 100u);
            if (roll < 26)      arch = (int)TileArchetype.SCurve;
            else if (roll < 46) arch = (int)TileArchetype.Roundabout;
            else if (roll < 64) arch = (int)TileArchetype.Flyover;
            else if (roll < 82) arch = (int)TileArchetype.TwinSweeper;
            else                arch = (int)TileArchetype.BoostBoulevard;
            rotSteps = (int)((h >> 8) % 4u);
        }

        private void SpawnChunk(Vector2Int coord)
        {
            if (_activeChunks.ContainsKey(coord)) return;
            GetChunkLayout(coord.x, coord.y, out int arch, out int rotSteps);

            GameObject root = AcquireChunkRoot(arch);
            root.name = arch == (int)TileArchetype.Flyover
                ? $"Hyderabad_Flyover_{coord.x}_{coord.y}"
                : $"Hyderabad_CityRoad_{coord.x}_{coord.y}";
            Vector3 center = new Vector3(
                CityOrigin.x + (coord.x + 0.5f) * BlockSize,
                CityOrigin.y,
                CityOrigin.z + (coord.y + 0.5f) * BlockSize
            );
            root.transform.position = center;
            root.transform.rotation = Quaternion.Euler(0f, rotSteps * 90f, 0f);
            root.transform.SetParent(_chunkParent, false);
            root.SetActive(true);

            var items = new List<PooledItem>(20);
            PopulateChunk(coord, arch, root.transform, items);
            _activeChunks[coord] = new ChunkState { Root = root, Archetype = arch, RotSteps = rotSteps, Items = items };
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
            _chunkPools[st.Archetype].Push(st.Root);
            _activeChunks.Remove(coord);
        }

        private bool IsBuildingKey(GameObject key)
        {
            if (key == null || key == StreetLampPrefab || key == BoostArchPrefab ||
                key == RoundaboutMonumentPrefab || key == BougainvilleaPrefab) return false;
            if (StreetTreePrefabs != null)
                for (int i = 0; i < StreetTreePrefabs.Length; i++)
                    if (StreetTreePrefabs[i] == key) return false;
            return true;
        }

        private GameObject AcquireChunkRoot(int arch)
        {
            if (_chunkPools[arch].Count > 0)
                return _chunkPools[arch].Pop();

            var tpl = _templates[arch];
            var go = new GameObject($"Hyderabad_CityRoad_A{arch}");
            go.AddComponent<MeshFilter>().sharedMesh = tpl.GroundMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = _sharedMats;
            mr.shadowCastingMode = arch == (int)TileArchetype.Flyover
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            // Smooth flat ground collider for lower city plane
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(BlockSize, 0.4f, BlockSize);
            bc.center = new Vector3(0f, -0.2f, 0f);

            // Smooth curved MeshCollider for elevated Flyover deck!
            if (tpl.FlyoverColliderMesh != null)
            {
                var deckGo = new GameObject("Hyderabad_Flyover_Deck");
                deckGo.transform.SetParent(go.transform, false);
                var mc = deckGo.AddComponent<MeshCollider>();
                mc.sharedMesh = tpl.FlyoverColliderMesh;
                mc.convex = false;
            }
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

        private void PopulateChunk(Vector2Int coord, int arch, Transform root, List<PooledItem> items)
        {
            var tpl = _templates[arch];
            int district = GetDistrict(coord.x, coord.y);
            uint h = Hash(Seed, coord.x, coord.y);
            int ri = 0;
            float Next01()
            {
                h = Hash(Seed + (++ri) * 7919, coord.x ^ (int)h, coord.y + ri * 31);
                return (h & 0x00FFFFFFu) / 16777215f;
            }

            // Place skyscrapers & urban buildings on archetype-safe lots!
            for (int i = 0; i < tpl.Lots.Length; i++)
            {
                var lot = tpl.Lots[i];
                GameObject pf = PickBuildingPrefab(district, lot.PreferTall, Next01(), Next01());
                if (pf == null) continue;

                float scXZ = Mathf.Lerp(lot.MaxXZ * 0.78f, lot.MaxXZ, Next01()) / 38f;
                scXZ = Mathf.Clamp(scXZ, 0.65f, 1.15f);
                float scY = lot.PreferTall ? Mathf.Lerp(0.95f, 1.38f, Next01()) : Mathf.Lerp(0.80f, 1.18f, Next01());

                var inst = AcquirePrefab(pf, root);
                inst.transform.localPosition = lot.LocalPos;
                inst.transform.localRotation = Quaternion.Euler(0f, lot.Yaw + Mathf.Floor(Next01() * 2f) * 180f, 0f);
                inst.transform.localScale = new Vector3(scXZ, scY, scXZ);
                items.Add(new PooledItem { PrefabKey = pf, Instance = inst });
                ActiveBuildingCount++;
            }

            // Archetype signature props!
            if (arch == (int)TileArchetype.Roundabout && RoundaboutMonumentPrefab != null)
            {
                var mon = AcquirePrefab(RoundaboutMonumentPrefab, root);
                mon.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                mon.transform.localRotation = Quaternion.Euler(0f, Next01() * 360f, 0f);
                mon.transform.localScale = Vector3.one;
                items.Add(new PooledItem { PrefabKey = RoundaboutMonumentPrefab, Instance = mon });
            }
            if (arch == (int)TileArchetype.BoostBoulevard && BoostArchPrefab != null)
            {
                var gate = AcquirePrefab(BoostArchPrefab, root);
                gate.transform.localPosition = new Vector3(0f, 0f, 0f);
                gate.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                gate.transform.localScale = Vector3.one;
                if (gate.GetComponent<HyderabadBoostGate>() == null)
                {
                    var trig = gate.AddComponent<BoxCollider>();
                    trig.isTrigger = true;
                    trig.center = new Vector3(0f, 3.0f, 0f);
                    trig.size = new Vector3(24f, 6.0f, 8.0f);
                    gate.AddComponent<HyderabadBoostGate>();
                }
                items.Add(new PooledItem { PrefabKey = BoostArchPrefab, Instance = gate });
            }

            // Sidewalk trees (palms, neem, cypress) + flowering bougainvillea
            if (StreetTreePrefabs != null && StreetTreePrefabs.Length > 0 && tpl.TreeSpots != null)
            {
                for (int i = 0; i < tpl.TreeSpots.Length; i++)
                {
                    var tp = StreetTreePrefabs[(int)(Next01() * StreetTreePrefabs.Length) % StreetTreePrefabs.Length];
                    if (tp == null) continue;
                    var inst = AcquirePrefab(tp, root);
                    inst.transform.localPosition = tpl.TreeSpots[i];
                    inst.transform.localRotation = Quaternion.Euler(0f, Next01() * 360f, 0f);
                    inst.transform.localScale = Vector3.one * Mathf.Lerp(0.86f, 1.18f, Next01());
                    items.Add(new PooledItem { PrefabKey = tp, Instance = inst });
                }
            }
            if (arch == (int)TileArchetype.Roundabout && BougainvilleaPrefab != null)
            {
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f + 0.25f;
                    var b = AcquirePrefab(BougainvilleaPrefab, root);
                    b.transform.localPosition = new Vector3(Mathf.Cos(a) * 12.2f, 0.20f, Mathf.Sin(a) * 12.2f);
                    b.transform.localRotation = Quaternion.Euler(0f, k * 60f, 0f);
                    b.transform.localScale = Vector3.one * 0.95f;
                    items.Add(new PooledItem { PrefabKey = BougainvilleaPrefab, Instance = b });
                }
            }
            if (StreetLampPrefab != null)
            {
                Vector3[] lampPos = arch == (int)TileArchetype.Flyover
                    ? new[] { new Vector3(-28f, 0.18f, -38f), new Vector3(28f, 0.18f, 38f) }
                    : new[] { new Vector3(-16f, 0.18f, -16f), new Vector3(16f, 0.18f, 16f) };
                if (arch != (int)TileArchetype.Roundabout)
                {
                    for (int i = 0; i < lampPos.Length; i++)
                    {
                        var l = AcquirePrefab(StreetLampPrefab, root);
                        l.transform.localPosition = lampPos[i];
                        l.transform.localRotation = Quaternion.Euler(0f, i * 180f, 0f);
                        l.transform.localScale = Vector3.one;
                        items.Add(new PooledItem { PrefabKey = StreetLampPrefab, Instance = l });
                    }
                }
            }
        }

        private GameObject PickBuildingPrefab(int district, bool preferTall, float rCat, float rIdx)
        {
            GameObject[] pool;
            if (preferTall || district == 0)
                pool = rCat < 0.65f ? SupertallPrefabs : MidRisePrefabs;
            else if (district == 1 || district == 2)
                pool = rCat < 0.42f ? SupertallPrefabs : (rCat < 0.85f ? MidRisePrefabs : CommercialInfillPrefabs);
            else
                pool = rCat < 0.22f ? SupertallPrefabs : (rCat < 0.55f ? MidRisePrefabs : CommercialInfillPrefabs);
            if (pool == null || pool.Length == 0)
                pool = (SupertallPrefabs != null && SupertallPrefabs.Length > 0) ? SupertallPrefabs : MidRisePrefabs;
            return (pool != null && pool.Length > 0) ? pool[(int)(rIdx * pool.Length) % pool.Length] : null;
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

        // -------------------------------------------------------------------
        // Shared Procedural Mesh Builder for All 5 Modular Street-Circuit Tiles
        // -------------------------------------------------------------------
        private sealed class MeshBuilder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int>[] T = { new(), new(), new(), new(), new(), new() };
            // 0=Asphalt, 1=RoadLine, 2=Sidewalk, 3=Plaza, 4=KerbRed, 5=KerbWhite

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, float uvScale, int sub)
            {
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                N.Add(n); N.Add(n); N.Add(n); N.Add(n);
                UV.Add(new Vector2(a.x, a.z) * uvScale);
                UV.Add(new Vector2(b.x, b.z) * uvScale);
                UV.Add(new Vector2(c.x, c.z) * uvScale);
                UV.Add(new Vector2(d.x, d.z) * uvScale);
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f)
                {
                    T[sub].Add(i); T[sub].Add(i + 1); T[sub].Add(i + 2);
                    T[sub].Add(i); T[sub].Add(i + 2); T[sub].Add(i + 3);
                }
                else
                {
                    T[sub].Add(i); T[sub].Add(i + 2); T[sub].Add(i + 1);
                    T[sub].Add(i); T[sub].Add(i + 3); T[sub].Add(i + 2);
                }
            }

            public void FlatRect(float cx, float cz, float w, float d, float y, float uvScale, int sub)
            {
                float hw = w * 0.5f, hd = d * 0.5f;
                Quad(new(cx - hw, y, cz - hd), new(cx + hw, y, cz - hd), new(cx + hw, y, cz + hd), new(cx - hw, y, cz + hd), Vector3.up, uvScale, sub);
            }

            public void Box(Vector3 center, Vector3 size, float uvScale, int sub)
            {
                float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
                float cx = center.x, cy = center.y, cz = center.z;
                Quad(new(cx - hx, cy + hy, cz - hz), new(cx + hx, cy + hy, cz - hz), new(cx + hx, cy + hy, cz + hz), new(cx - hx, cy + hy, cz + hz), Vector3.up, uvScale, sub);
                Quad(new(cx - hx, cy - hy, cz - hz), new(cx + hx, cy - hy, cz - hz), new(cx + hx, cy + hy, cz - hz), new(cx - hx, cy + hy, cz - hz), Vector3.back, uvScale, sub);
                Quad(new(cx + hx, cy - hy, cz + hz), new(cx - hx, cy - hy, cz + hz), new(cx - hx, cy + hy, cz + hz), new(cx + hx, cy + hy, cz + hz), Vector3.forward, uvScale, sub);
                Quad(new(cx - hx, cy - hy, cz + hz), new(cx - hx, cy - hy, cz - hz), new(cx - hx, cy + hy, cz - hz), new(cx - hx, cy + hy, cz + hz), Vector3.left, uvScale, sub);
                Quad(new(cx + hx, cy - hy, cz - hz), new(cx + hx, cy - hy, cz + hz), new(cx + hx, cy + hy, cz + hz), new(cx + hx, cy + hy, cz - hz), Vector3.right, uvScale, sub);
            }

            public void Ribbon(Vector3[] pts, float halfWidth, float yOff, int sub, bool dashes = false, bool kerbs = false, bool skipCenterCross = false)
            {
                int n = pts.Length;
                if (n < 2) return;
                // Compute smooth averaged right vector at each station so curved roads have zero seam gaps!
                var rights = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    Vector3 dPrev = i > 0 ? (pts[i] - pts[i - 1]) : (pts[1] - pts[0]);
                    Vector3 dNext = i < n - 1 ? (pts[i + 1] - pts[i]) : (pts[n - 1] - pts[n - 2]);
                    dPrev.y = 0f; dNext.y = 0f;
                    Vector3 d = (dPrev.sqrMagnitude > 1e-6f ? dPrev.normalized : Vector3.zero)
                              + (dNext.sqrMagnitude > 1e-6f ? dNext.normalized : Vector3.zero);
                    if (d.sqrMagnitude < 1e-6f) d = dNext.sqrMagnitude > 1e-6f ? dNext : Vector3.right;
                    rights[i] = new Vector3(-d.z, 0f, d.x).normalized;
                }

                for (int i = 0; i < n - 1; i++)
                {
                    if (dashes && (i % 2 == 1)) continue;
                    Vector3 p0 = pts[i], p1 = pts[i + 1];
                    if (skipCenterCross && Mathf.Abs((p0.x + p1.x) * 0.5f) < 14.5f && Mathf.Abs((p0.z + p1.z) * 0.5f) < 14.5f) continue;
                    Vector3 r0 = rights[i], r1 = rights[i + 1];
                    Vector3 up = Vector3.Cross(p1 - p0, r0).normalized;
                    if (up.y < 0f) up = -up;
                    if (kerbs)
                    {
                        int kSub = (i % 2 == 0) ? 4 : 5;
                        float kw = 1.25f;
                        Quad(p0 - r0 * (halfWidth + kw) + Vector3.up * (yOff + 0.05f),
                             p0 - r0 * halfWidth        + Vector3.up * (yOff + 0.05f),
                             p1 - r1 * halfWidth        + Vector3.up * (yOff + 0.05f),
                             p1 - r1 * (halfWidth + kw) + Vector3.up * (yOff + 0.05f), up, 0.3f, kSub);
                        Quad(p0 + r0 * halfWidth        + Vector3.up * (yOff + 0.05f),
                             p0 + r0 * (halfWidth + kw) + Vector3.up * (yOff + 0.05f),
                             p1 + r1 * (halfWidth + kw) + Vector3.up * (yOff + 0.05f),
                             p1 + r1 * halfWidth        + Vector3.up * (yOff + 0.05f), up, 0.3f, kSub);
                    }
                    else
                    {
                        Quad(p0 - r0 * halfWidth + Vector3.up * yOff,
                             p0 + r0 * halfWidth + Vector3.up * yOff,
                             p1 + r1 * halfWidth + Vector3.up * yOff,
                             p1 - r1 * halfWidth + Vector3.up * yOff, up, 0.08f, sub);
                    }
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
                m.subMeshCount = 6;
                for (int s = 0; s < 6; s++) m.SetTriangles(T[s], s);
                m.RecalculateTangents();
                m.RecalculateBounds();
                return m;
            }
        }

        private void BuildAllArchetypeTemplates()
        {
            _templates = new ArchetypeTemplate[5];
            float half = BlockSize * 0.5f;   // 70m
            float rw = RoadWidth * 0.5f;     // 12m

            // --- 0: Sweeping S-Curve / Chicane Boulevard ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.08f, 0.12f, 3); // urban plaza base
                // Sweeping S-curve West(-70,0) -> East(+70,0) with +-20m lateral chicane swing!
                var ew = new Vector3[25];
                for (int i = 0; i <= 24; i++)
                {
                    float u = (i / 24f) * 2f - 1f;
                    float x = u * half;
                    float z = Mathf.Sin(u * Mathf.PI) * 19f * (1f - u * u * 0.35f);
                    ew[i] = new Vector3(x, 0f, z);
                }
                // Cross sweeping avenue South(0,-70) -> North(0,+70)
                var ns = new Vector3[25];
                for (int i = 0; i <= 24; i++)
                {
                    float u = (i / 24f) * 2f - 1f;
                    float z = u * half;
                    float x = -Mathf.Sin(u * Mathf.PI) * 15f * (1f - u * u * 0.35f);
                    ns[i] = new Vector3(x, 0f, z);
                }
                mb.Ribbon(ew, rw, 0.02f, 0);
                mb.Ribbon(ns, rw, 0.025f, 0);
                mb.Ribbon(ew, 0.22f, 0.06f, 1, dashes: true, skipCenterCross: true);
                mb.Ribbon(ns, 0.22f, 0.06f, 1, dashes: true, skipCenterCross: true);
                mb.Ribbon(ew, rw, 0.02f, 0, kerbs: true, skipCenterCross: true);
                mb.Ribbon(ns, rw, 0.02f, 0, kerbs: true, skipCenterCross: true);
                _templates[0] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_SCurve"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-46f, 0f,  46f), MaxXZ = 36f, Yaw = 0f,   PreferTall = true  },
                        new LotSlot { LocalPos = new( 46f, 0f,  46f), MaxXZ = 36f, Yaw = 90f,  PreferTall = false },
                        new LotSlot { LocalPos = new(-46f, 0f, -46f), MaxXZ = 36f, Yaw = 180f, PreferTall = false },
                        new LotSlot { LocalPos = new( 46f, 0f, -46f), MaxXZ = 36f, Yaw = 270f, PreferTall = true  },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-28f, 0.05f, 34f), new Vector3(28f, 0.05f, -34f),
                        new Vector3(-34f, 0.05f, -28f), new Vector3(34f, 0.05f, 28f),
                    }
                };
            }

            // --- 1: Grand Hyderabad Roundabout Plaza ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.02f, 0.12f, 3);
                // 4 straight approach avenues leading smoothly into the roundabout ring
                mb.FlatRect(-46f, 0f, 48f, RoadWidth, 0.01f, 0.08f, 0);
                mb.FlatRect( 46f, 0f, 48f, RoadWidth, 0.01f, 0.08f, 0);
                mb.FlatRect(0f, -46f, RoadWidth, 48f, 0.01f, 0.08f, 0);
                mb.FlatRect(0f,  46f, RoadWidth, 48f, 0.01f, 0.08f, 0);
                // Wide circular asphalt ring (R_in=17m, R_out=31m)
                const int segs = 32;
                var ringPts = new Vector3[segs + 1];
                var innerKerb = new Vector3[segs + 1];
                for (int i = 0; i <= segs; i++)
                {
                    float a = (i / (float)segs) * Mathf.PI * 2f;
                    ringPts[i] = new Vector3(Mathf.Cos(a) * 24f, 0f, Mathf.Sin(a) * 24f);
                    innerKerb[i] = new Vector3(Mathf.Cos(a) * 16.5f, 0f, Mathf.Sin(a) * 16.5f);
                }
                mb.Ribbon(ringPts, 7.5f, 0.012f, 0);
                mb.Ribbon(ringPts, 0.22f, 0.04f, 1, dashes: true);
                mb.Ribbon(innerKerb, 0.2f, 0.03f, 0, kerbs: true);
                // Central raised granite monument island
                var islandPts = new Vector3[segs + 1];
                for (int i = 0; i < segs; i++)
                {
                    float a0 = (i / (float)segs) * Mathf.PI * 2f;
                    float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                    mb.Quad(
                        Vector3.up * 0.20f,
                        new Vector3(Mathf.Cos(a0) * 15.8f, 0.20f, Mathf.Sin(a0) * 15.8f),
                        new Vector3(Mathf.Cos(a1) * 15.8f, 0.20f, Mathf.Sin(a1) * 15.8f),
                        Vector3.up * 0.20f,
                        Vector3.up, 0.14f, 2);
                }
                var treeRing = new List<Vector3>();
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f;
                    treeRing.Add(new Vector3(Mathf.Cos(a) * 13.0f, 0.20f, Mathf.Sin(a) * 13.0f));
                }
                _templates[1] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_Roundabout"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-48f, 0f,  48f), MaxXZ = 36f, Yaw = 45f,  PreferTall = true  },
                        new LotSlot { LocalPos = new( 48f, 0f,  48f), MaxXZ = 36f, Yaw = 135f, PreferTall = true  },
                        new LotSlot { LocalPos = new(-48f, 0f, -48f), MaxXZ = 36f, Yaw = 225f, PreferTall = false },
                        new LotSlot { LocalPos = new( 48f, 0f, -48f), MaxXZ = 36f, Yaw = 315f, PreferTall = false },
                    },
                    TreeSpots = treeRing.ToArray()
                };
            }

            // --- 2: Elevated Hyderabad Flyover / Overpass ---
            {
                var mb = new MeshBuilder();
                var colMb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.02f, 0.12f, 3);
                // Lower ground cross-avenue passing cleanly UNDER the flyover!
                mb.FlatRect(0f, 0f, RoadWidth, BlockSize, 0.01f, 0.08f, 0);
                mb.FlatRect(0f, 0f, 0.25f, BlockSize, 0.03f, 0.5f, 1);
                // Smooth C1 cosine parabolic flyover ramp along West(-70)->East(+70)
                const int segs = 24;
                var deckPts = new Vector3[segs + 1];
                for (int i = 0; i <= segs; i++)
                {
                    float u = (i / (float)segs) * 2f - 1f;
                    float x = u * half;
                    float y = FlyoverHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * u)) + 0.03f;
                    deckPts[i] = new Vector3(x, y, 0f);
                }
                mb.Ribbon(deckPts, 10.5f, 0f, 0);
                mb.Ribbon(deckPts, 0.24f, 0.04f, 1, dashes: true);
                mb.Ribbon(deckPts, 10.2f, 0.03f, 0, kerbs: true);
                colMb.Ribbon(deckPts, 11.2f, 0f, 0); // smooth driveable ramp collider!

                // Continuous sloped underside deck soffit & jersey barriers (zero stair-steps!)
                float hw = 10.6f, bh = 0.85f, bw = 0.52f, soffitD = 0.72f;
                for (int i = 0; i < segs; i++)
                {
                    Vector3 p0 = deckPts[i], p1 = deckPts[i + 1];
                    // Underside soffit
                    mb.Quad(new(p0.x, p0.y - soffitD, -hw), new(p1.x, p1.y - soffitD, -hw),
                            new(p1.x, p1.y - soffitD,  hw), new(p0.x, p0.y - soffitD,  hw), Vector3.down, 0.14f, 2);
                    // Outer concrete apron walls + jersey barriers on both sides
                    foreach (float s in new[] { -1f, 1f })
                    {
                        float zi = s * hw, zo = s * (hw + bw);
                        Vector3 nOut = new Vector3(0f, 0f, s);
                        mb.Quad(new(p0.x, p0.y - soffitD, zo), new(p1.x, p1.y - soffitD, zo),
                                new(p1.x, p1.y + bh,      zo), new(p0.x, p0.y + bh,      zo), nOut, 0.15f, 2);
                        mb.Quad(new(p0.x, p0.y,      zi), new(p1.x, p1.y,      zi),
                                new(p1.x, p1.y + bh, zi), new(p0.x, p0.y + bh, zi), -nOut, 0.15f, 2);
                        mb.Quad(new(p0.x, p0.y + bh, zi), new(p1.x, p1.y + bh, zi),
                                new(p1.x, p1.y + bh, zo), new(p0.x, p0.y + bh, zo), Vector3.up, 0.15f, 2);
                    }
                }
                // Support piers flanking underpass (never blocking lower road!)
                foreach (float px in new[] { -22f, 22f })
                {
                    float h = FlyoverHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * (px / half)));
                    mb.Box(new Vector3(px, h * 0.5f, -7.2f), new Vector3(2.4f, h, 2.4f), 0.15f, 2);
                    mb.Box(new Vector3(px, h * 0.5f,  7.2f), new Vector3(2.4f, h, 2.4f), 0.15f, 2);
                }

                _templates[2] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_Flyover"),
                    FlyoverColliderMesh = colMb.ToMesh("Hyd_Flyover_Col"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-44f, 0f,  44f), MaxXZ = 38f, Yaw = 0f,   PreferTall = true  },
                        new LotSlot { LocalPos = new( 44f, 0f,  44f), MaxXZ = 38f, Yaw = 90f,  PreferTall = false },
                        new LotSlot { LocalPos = new(-44f, 0f, -44f), MaxXZ = 38f, Yaw = 180f, PreferTall = false },
                        new LotSlot { LocalPos = new( 44f, 0f, -44f), MaxXZ = 38f, Yaw = 270f, PreferTall = true  },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-36f, 0.05f, 20f), new Vector3(36f, 0.05f, -20f),
                        new Vector3(-36f, 0.05f, -20f), new Vector3(36f, 0.05f, 20f),
                    }
                };
            }

            // --- 3: Twin 90-Degree High-Speed Sweepers ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.02f, 0.12f, 3);
                const int segs = 18;
                var nw = new Vector3[segs + 1];
                var se = new Vector3[segs + 1];
                for (int i = 0; i <= segs; i++)
                {
                    float t = i / (float)segs;
                    float a = t * Mathf.PI * 0.5f;
                    // West(-70,0) sweeping up to North(0,+70)
                    nw[i] = new Vector3(-half + Mathf.Sin(a) * half, 0f, half - Mathf.Cos(a) * half);
                    // South(0,-70) sweeping right to East(+70,0)
                    se[i] = new Vector3(half - Mathf.Cos(a) * half, 0f, -half + Mathf.Sin(a) * half);
                }
                mb.Ribbon(nw, rw, 0.01f, 0);
                mb.Ribbon(se, rw, 0.01f, 0);
                mb.Ribbon(nw, 0.22f, 0.04f, 1, dashes: true);
                mb.Ribbon(se, 0.22f, 0.04f, 1, dashes: true);
                mb.Ribbon(nw, rw, 0.02f, 0, kerbs: true);
                mb.Ribbon(se, rw, 0.02f, 0, kerbs: true);

                _templates[3] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_TwinSweeper"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(0f, 0f, 0f),     MaxXZ = 36f, Yaw = 45f,  PreferTall = true  },
                        new LotSlot { LocalPos = new(-48f, 0f,  48f), MaxXZ = 30f, Yaw = 0f,   PreferTall = false },
                        new LotSlot { LocalPos = new( 48f, 0f, -48f), MaxXZ = 30f, Yaw = 180f, PreferTall = false },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-22f, 0.05f, 22f), new Vector3(22f, 0.05f, -22f),
                        new Vector3(-36f, 0.05f, -12f), new Vector3(36f, 0.05f, 12f),
                    }
                };
            }

            // --- 4: Urban Canyon Boulevard with Palm Median & DRS Boost Arch ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.02f, 0.12f, 3);
                mb.FlatRect(0f, 0f, BlockSize, RoadWidth, 0.01f, 0.08f, 0);
                mb.FlatRect(0f, 0f, RoadWidth, BlockSize, 0.012f, 0.08f, 0);
                // Crisp center lane dividers + red/white corner kerbs
                for (float s = -58f; s <= 58f; s += 12f)
                {
                    if (Mathf.Abs(s) < 14f) continue;
                    mb.FlatRect(s, 0f, 5.5f, 0.30f, 0.04f, 0.5f, 1);
                    mb.FlatRect(0f, s, 0.30f, 5.5f, 0.04f, 0.5f, 1);
                }
                mb.FlatRect( 16f,  16f, 2.2f, 2.2f, 0.06f, 0.3f, 4);
                mb.FlatRect(-16f,  16f, 2.2f, 2.2f, 0.06f, 0.3f, 5);
                mb.FlatRect( 16f, -16f, 2.2f, 2.2f, 0.06f, 0.3f, 5);
                mb.FlatRect(-16f, -16f, 2.2f, 2.2f, 0.06f, 0.3f, 4);

                _templates[4] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_BoostBoulevard"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-42f, 0f,  42f), MaxXZ = 38f, Yaw = 0f,   PreferTall = true  },
                        new LotSlot { LocalPos = new( 42f, 0f,  42f), MaxXZ = 38f, Yaw = 90f,  PreferTall = true  },
                        new LotSlot { LocalPos = new(-42f, 0f, -42f), MaxXZ = 38f, Yaw = 180f, PreferTall = false },
                        new LotSlot { LocalPos = new( 42f, 0f, -42f), MaxXZ = 38f, Yaw = 270f, PreferTall = false },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-34f, 0.05f, 16f), new Vector3(34f, 0.05f, 16f),
                        new Vector3(-34f, 0.05f, -16f), new Vector3(34f, 0.05f, -16f),
                    }
                };
            }
        }
    }
}
