using System.Collections.Generic;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// Infinite, pooled, edge-consistent 3x3 macro-district procedural Hyderabad City generator.
    /// Replaces wiggly curves with realistic long straight 4-lane boulevards, crisp swept 90-degree
    /// urban corners with F1 apex kerbs, T-junctions, 4-way intersections, occasional elevated
    /// flyovers and grand roundabouts, and solid dense 6-building skyscraper super-blocks.
    ///
    /// Mathematically guaranteed zero dead-ends and zero mismatched seams across the infinite grid.
    /// </summary>
    public class HyderabadCityGenerator : MonoBehaviour
    {
        public enum TileArchetype
        {
            DenseBlock = 0,     // mask 0 (solid 6-building super-block)
            Straight = 1,       // mask E+W (rot=0) or N+S (rot=1)
            StraightBoost = 2,  // mask E+W (rot=0) or N+S (rot=1) with DRS Boost Arch
            Corner90 = 3,       // mask N+E (rot 0..3) — straight entry, R=44m arc, straight exit
            TJunction = 4,      // mask N+E+W (rot 0..3)
            Cross4Way = 5,      // mask N+E+S+W
            Roundabout = 6,     // mask N+E+S+W (grand monument roundabout)
            Flyover = 7         // mask N+E+S+W (elevated cosine overpass + underpass)
        }

        private const int DIR_N = 1;
        private const int DIR_E = 2;
        private const int DIR_S = 4;
        private const int DIR_W = 8;

        [Header("Streaming Anchor")]
        public Transform Target;
        // Origin positioned so macro-district (0,0) cell (0,1) West port aligns dead-center with NH-65 at (2040, 0, -143.55)!
        public Vector3 CityOrigin = new Vector3(2040f, 0f, -353.55f);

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
        public GameObject[] BillboardPrefabs;
        public GameObject[] NeonSignPrefabs;
        public GameObject PowerPolePrefab;
        public GameObject TrafficSignalPrefab;
        public GameObject ShopStallPrefab;

        [Header("Shared Block Materials")]
        public Material AsphaltMat;
        public Material RoadLineMat;
        public Material SidewalkMat;
        public Material PlazaMat;
        public Material KerbRedMat;
        public Material KerbWhiteMat;
        public Material WireMat;

        public int ActiveChunkCount => _activeChunks.Count;
        public int ActiveBuildingCount { get; private set; }

        private struct ChunkState
        {
            public GameObject Root;
            public int Archetype;
            public int RotSteps;
            public int Mask;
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

        private struct PropSpot
        {
            public Vector3 Pos;
            public float Yaw;
            public float Scale;
            public int Variant;
        }

        private struct ArchetypeTemplate
        {
            public Mesh GroundMesh;
            public Mesh FlyoverColliderMesh;
            public LotSlot[] Lots;
            public Vector3[] TreeSpots;
            public Vector3[] LampSpots;
            public float[] LampYaws;
            public PropSpot[] PoleSpots;
            public PropSpot[] BillboardSpots;
            public PropSpot[] NeonSpots;
            public PropSpot[] SignalSpots;
            public PropSpot[] StallSpots;
        }

        private struct MacroCellLayout
        {
            public int Mask;
            public TileArchetype Arch;
            public int RotSteps;
        }

        private struct MacroBlueprint
        {
            // h[lx, lz] connects (lx, lz) <-> (lx+1, lz) for lx in 0..1, lz in 0..2
            // v[lx, lz] connects (lx, lz) <-> (lx, lz+1) for lx in 0..2, lz in 0..1
            public bool[,] H;
            public bool[,] V;
            public int FlyoverLX, FlyoverLZ, FlyoverRot;       // -1 if none
            public int RoundaboutLX, RoundaboutLZ;             // -1 if none
            public int BoostLX, BoostLZ;                       // -1 if none
        }

        private readonly Dictionary<Vector2Int, ChunkState> _activeChunks = new Dictionary<Vector2Int, ChunkState>();
        private readonly Dictionary<GameObject, Stack<GameObject>> _pools = new Dictionary<GameObject, Stack<GameObject>>();
        private readonly Stack<GameObject>[] _chunkPools = new Stack<GameObject>[8];
        private readonly List<Vector2Int> _toRecycle = new List<Vector2Int>();
        private readonly List<Vector2Int> _toSpawn = new List<Vector2Int>();

        private ArchetypeTemplate[] _templates;
        private MacroBlueprint[] _blueprints;
        private Material[] _sharedMats;
        private Transform _chunkParent;
        private Transform _poolParent;
        private GameObject _coneProto;
        private GameObject _crateProto;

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

            for (int i = 0; i < 8; i++) _chunkPools[i] = new Stack<GameObject>();
            _sharedMats = new[] { AsphaltMat, RoadLineMat, SidewalkMat, SidewalkMat, KerbRedMat, KerbWhiteMat, WireMat != null ? WireMat : AsphaltMat };
            BuildDestructiblePrototypes();
            BuildMacroBlueprints();
            BuildAllArchetypeTemplates();
        }

        private void BuildDestructiblePrototypes()
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material MakeMat(string n, Color c)
            {
                var m = new Material(sh) { name = n, enableInstancing = true };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.35f);
                return m;
            }
            var mOrange = MakeMat("Mat_Destr_Cone", F1India.Core.WoxsenPalette.FlagSaffron);
            var mWhite = MakeMat("Mat_Destr_Band", F1India.Core.WoxsenPalette.GoalWhite);
            var mWood = MakeMat("Mat_Destr_Crate", F1India.Core.WoxsenPalette.DeccanEarth);

            _coneProto = new GameObject("Proto_TrafficCone");
            _coneProto.transform.SetParent(_poolParent, false);
            var bc1 = _coneProto.AddComponent<BoxCollider>();
            bc1.center = new Vector3(0f, 0.36f, 0f); bc1.size = new Vector3(0.46f, 0.72f, 0.46f);
            var dp1 = _coneProto.AddComponent<F1India.Hazards.DestructibleProp>();
            dp1.PropKind = "TrafficCone";
            var bBase = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(bBase.GetComponent<Collider>());
            bBase.transform.SetParent(_coneProto.transform, false);
            bBase.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            bBase.transform.localScale = new Vector3(0.46f, 0.10f, 0.46f);
            bBase.GetComponent<MeshRenderer>().sharedMaterial = mOrange;
            var bBody = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(bBody.GetComponent<Collider>());
            bBody.transform.SetParent(_coneProto.transform, false);
            bBody.transform.localPosition = new Vector3(0f, 0.38f, 0f);
            bBody.transform.localScale = new Vector3(0.24f, 0.30f, 0.24f);
            bBody.GetComponent<MeshRenderer>().sharedMaterial = mOrange;
            var bBand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(bBand.GetComponent<Collider>());
            bBand.transform.SetParent(_coneProto.transform, false);
            bBand.transform.localPosition = new Vector3(0f, 0.44f, 0f);
            bBand.transform.localScale = new Vector3(0.26f, 0.07f, 0.26f);
            bBand.GetComponent<MeshRenderer>().sharedMaterial = mWhite;

            _crateProto = new GameObject("Proto_ChaiCrate");
            _crateProto.transform.SetParent(_poolParent, false);
            var bc2 = _crateProto.AddComponent<BoxCollider>();
            bc2.center = new Vector3(0f, 0.42f, 0f); bc2.size = new Vector3(0.84f, 0.84f, 0.84f);
            var dp2 = _crateProto.AddComponent<F1India.Hazards.DestructibleProp>();
            dp2.PropKind = "ChaiCrate";
            var bCrate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(bCrate.GetComponent<Collider>());
            bCrate.transform.SetParent(_crateProto.transform, false);
            bCrate.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            bCrate.transform.localScale = new Vector3(0.84f, 0.84f, 0.84f);
            bCrate.GetComponent<MeshRenderer>().sharedMaterial = mWood;
        }

        private void Start()
        {
            ResolveTarget();
            // Pre-seed the scenic NH-65 gateway macro-district (0,0) + adjacent east block
            if (MinChunkX == 0)
            {
                for (int cx = 0; cx <= 4; cx++)
                    for (int cz = -1; cz <= 3; cz++)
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
                bool keepGateway = (MinChunkX == 0 && center.x < -1 && c.x >= 0 && c.x <= 3 && c.y >= 0 && c.y <= 2);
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

        public bool HasRoadAt(Vector3 worldPos, bool alongX)
        {
            Vector2Int c = WorldToChunk(worldPos);
            if (c.x < MinChunkX) return false;
            var layout = GetChunkLayout(c.x, c.y);
            if (alongX) return (layout.Mask & (DIR_E | DIR_W)) != 0;
            return (layout.Mask & (DIR_N | DIR_S)) != 0;
        }

        public int GetCellMask(int cx, int cz)
        {
            if (cx < MinChunkX) return 0;
            return GetChunkLayout(cx, cz).Mask;
        }

        public void GetCellInfo(int cx, int cz, out int mask, out TileArchetype arch, out int rotSteps)
        {
            if (cx < MinChunkX)
            {
                mask = 0; arch = TileArchetype.DenseBlock; rotSteps = 0;
                return;
            }
            var layout = GetChunkLayout(cx, cz);
            mask = layout.Mask;
            arch = layout.Arch;
            rotSteps = layout.RotSteps;
        }

        public Vector3 CellCenterWorld(int cx, int cz)
        {
            return new Vector3(
                CityOrigin.x + (cx + 0.5f) * BlockSize,
                CityOrigin.y,
                CityOrigin.z + (cz + 0.5f) * BlockSize
            );
        }

        public float SampleRoadHeight(Vector3 worldPos)
        {
            Vector2Int coord = WorldToChunk(worldPos);
            if (coord.x < MinChunkX) return CityOrigin.y;
            var layout = GetChunkLayout(coord.x, coord.y);
            if (layout.Arch != TileArchetype.Flyover) return CityOrigin.y;

            Vector3 center = new Vector3(
                CityOrigin.x + (coord.x + 0.5f) * BlockSize,
                CityOrigin.y,
                CityOrigin.z + (coord.y + 0.5f) * BlockSize
            );
            Vector3 local = Quaternion.Euler(0f, -layout.RotSteps * 90f, 0f) * (worldPos - center);
            if (Mathf.Abs(local.z) <= 10.8f)
            {
                float u = Mathf.Clamp(local.x / (BlockSize * 0.5f), -1f, 1f);
                return CityOrigin.y + FlyoverHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * u));
            }
            return CityOrigin.y;
        }

        private int GetDistrict(int cx, int cz)
        {
            int mx = Mathf.FloorToInt(cx / 3f);
            int mz = Mathf.FloorToInt(cz / 3f);
            if (mx == 0 && mz == 0) return 0; // Financial District straight off NH-65
            return (int)(Hash(Seed ^ 0x51F2A3, mx, mz) % 4u);
        }

        // -------------------------------------------------------------------
        // 6 Guaranteed Zero-Dead-End 3x3 Macro-District Blueprints
        // -------------------------------------------------------------------
        private static MacroBlueprint MakeBP(int[] hPairs, int[] vPairs,
                                             int flyX = -1, int flyZ = -1, int flyRot = 0,
                                             int rndX = -1, int rndZ = -1,
                                             int bstX = -1, int bstZ = -1)
        {
            var bp = new MacroBlueprint
            {
                H = new bool[2, 3],
                V = new bool[3, 2],
                FlyoverLX = flyX, FlyoverLZ = flyZ, FlyoverRot = flyRot,
                RoundaboutLX = rndX, RoundaboutLZ = rndZ,
                BoostLX = bstX, BoostLZ = bstZ,
            };
            for (int i = 0; i < hPairs.Length; i += 2) bp.H[hPairs[i], hPairs[i + 1]] = true;
            for (int i = 0; i < vPairs.Length; i += 2) bp.V[vPairs[i], vPairs[i + 1]] = true;
            return bp;
        }

        private void BuildMacroBlueprints()
        {
            _blueprints = new[]
            {
                // BP 0 (Gateway Showcase at (0,0)): Straight Boost -> Elevated Flyover -> Grand Roundabout + 90° bypasses!
                MakeBP(
                    hPairs: new[] { 0,1, 1,1,  1,0,  1,2 },
                    vPairs: new[] { 1,0, 1,1,  2,0, 2,1 },
                    flyX: 1, flyZ: 1, flyRot: 0,
                    rndX: 2, rndZ: 1,
                    bstX: 0, bstZ: 1
                ),
                // BP 1 (Skyscraper Core Perimeter Ring around central DenseBlock!)
                MakeBP(
                    hPairs: new[] { 0,0, 1,0,  0,2, 1,2 },
                    vPairs: new[] { 0,0, 0,1,  2,0, 2,1 }
                ),
                // BP 2 (High-Speed Expressway Cross + 4 Massive Dense Super-Blocks!)
                MakeBP(
                    hPairs: new[] { 0,1, 1,1 },
                    vPairs: new[] { 1,0, 1,1 },
                    flyX: 1, flyZ: 1, flyRot: 0,
                    bstX: 0, bstZ: 1
                ),
                // BP 3 (Full 3x3 Urban Avenue Grid + Central Grand Roundabout!)
                MakeBP(
                    hPairs: new[] { 0,0, 1,0,  0,1, 1,1,  0,2, 1,2 },
                    vPairs: new[] { 0,0, 1,0, 2,0,  0,1, 1,1, 2,1 },
                    rndX: 1, rndZ: 1,
                    bstX: 0, bstZ: 1
                ),
                // BP 4 (Twin Parallel Straight Boulevards + Dense South Super-Blocks!)
                MakeBP(
                    hPairs: new[] { 0,1, 1,1,  0,2, 1,2 },
                    vPairs: new[] { 0,1,  1,0, 1,1,  2,1 },
                    bstX: 0, bstZ: 2
                ),
                // BP 5 (Staggered 90° Urban Corners + Cross-Avenue Expressway!)
                MakeBP(
                    hPairs: new[] { 0,0,  0,1, 1,1,  1,2 },
                    vPairs: new[] { 0,0,  1,0, 1,1,  2,1 },
                    flyX: 1, flyZ: 1, flyRot: 1
                ),
            };
        }

        private static int RotateMaskCW(int mask)
        {
            int m = 0;
            if ((mask & DIR_N) != 0) m |= DIR_E;
            if ((mask & DIR_E) != 0) m |= DIR_S;
            if ((mask & DIR_S) != 0) m |= DIR_W;
            if ((mask & DIR_W) != 0) m |= DIR_N;
            return m;
        }

        private static void RotateLocalCoordCW(ref int lx, ref int lz)
        {
            // Rotate (lx, lz) in 0..2 clockwise around (1,1): (0,2)->(2,2)->(2,0)->(0,0)
            int nx = lz;
            int nz = 2 - lx;
            lx = nx; lz = nz;
        }

        private MacroCellLayout GetChunkLayout(int cx, int cz)
        {
            int mx = Mathf.FloorToInt(cx / 3f);
            int mz = Mathf.FloorToInt(cz / 3f);
            int lx = cx - mx * 3;
            int lz = cz - mz * 3;

            int bpIdx, macroRot;
            if (mx == 0 && mz == 0)
            {
                bpIdx = 0;
                macroRot = 0;
            }
            else
            {
                uint h = Hash(Seed ^ 0x7A3D11, mx, mz);
                bpIdx = (int)(h % (uint)_blueprints.Length);
                macroRot = (int)((h >> 8) % 4u);
            }

            var bp = _blueprints[bpIdx];

            // Inverse-rotate requested (lx, lz) back into unrotated blueprint space
            int ulx = lx, ulz = lz;
            int invSteps = (4 - macroRot) % 4;
            for (int r = 0; r < invSteps; r++)
                RotateLocalCoordCW(ref ulx, ref ulz);

            // Compute exact unrotated 4-bit connectivity mask (internal edges + 4 mandatory outer ports!)
            int mask = 0;
            if (ulx > 0 && bp.H[ulx - 1, ulz]) mask |= DIR_W;
            if (ulx < 2 && bp.H[ulx, ulz])     mask |= DIR_E;
            if (ulz > 0 && bp.V[ulx, ulz - 1]) mask |= DIR_S;
            if (ulz < 2 && bp.V[ulx, ulz])     mask |= DIR_N;

            // Mandatory outer arterial ports connect seamlessly to every neighbor macro-district!
            if (ulx == 0 && ulz == 1) mask |= DIR_W;
            if (ulx == 2 && ulz == 1) mask |= DIR_E;
            if (ulx == 1 && ulz == 0) mask |= DIR_S;
            if (ulx == 1 && ulz == 2) mask |= DIR_N;

            // Rotate mask forward by macroRot steps
            for (int r = 0; r < macroRot; r++)
                mask = RotateMaskCW(mask);

            // Check special landmarks (only valid on exact matching masks!)
            if (ulx == bp.FlyoverLX && ulz == bp.FlyoverLZ && mask == 15)
                return new MacroCellLayout { Mask = mask, Arch = TileArchetype.Flyover, RotSteps = (bp.FlyoverRot + macroRot) % 2 };
            if (ulx == bp.RoundaboutLX && ulz == bp.RoundaboutLZ && mask == 15)
                return new MacroCellLayout { Mask = mask, Arch = TileArchetype.Roundabout, RotSteps = 0 };

            bool wantBoost = (ulx == bp.BoostLX && ulz == bp.BoostLZ);

            // Map final rotated 4-bit mask -> exact tile archetype & rotation
            return mask switch
            {
                0  => new MacroCellLayout { Mask = mask, Arch = TileArchetype.DenseBlock, RotSteps = 0 },
                10 => new MacroCellLayout { Mask = mask, Arch = wantBoost ? TileArchetype.StraightBoost : TileArchetype.Straight, RotSteps = 0 }, // E+W
                5  => new MacroCellLayout { Mask = mask, Arch = wantBoost ? TileArchetype.StraightBoost : TileArchetype.Straight, RotSteps = 1 }, // N+S
                3  => new MacroCellLayout { Mask = mask, Arch = TileArchetype.Corner90, RotSteps = 0 }, // N+E
                6  => new MacroCellLayout { Mask = mask, Arch = TileArchetype.Corner90, RotSteps = 1 }, // E+S
                12 => new MacroCellLayout { Mask = mask, Arch = TileArchetype.Corner90, RotSteps = 2 }, // S+W
                9  => new MacroCellLayout { Mask = mask, Arch = TileArchetype.Corner90, RotSteps = 3 }, // W+N
                11 => new MacroCellLayout { Mask = mask, Arch = TileArchetype.TJunction, RotSteps = 0 }, // N+E+W
                7  => new MacroCellLayout { Mask = mask, Arch = TileArchetype.TJunction, RotSteps = 1 }, // N+E+S
                14 => new MacroCellLayout { Mask = mask, Arch = TileArchetype.TJunction, RotSteps = 2 }, // E+S+W
                13 => new MacroCellLayout { Mask = mask, Arch = TileArchetype.TJunction, RotSteps = 3 }, // N+S+W
                15 => new MacroCellLayout { Mask = mask, Arch = TileArchetype.Cross4Way, RotSteps = 0 },
                _  => new MacroCellLayout { Mask = mask, Arch = TileArchetype.DenseBlock, RotSteps = 0 },
            };
        }

        private void SpawnChunk(Vector2Int coord)
        {
            if (_activeChunks.ContainsKey(coord)) return;
            var layout = GetChunkLayout(coord.x, coord.y);
            int arch = (int)layout.Arch;

            GameObject root = AcquireChunkRoot(arch);
            root.name = layout.Arch == TileArchetype.Flyover
                ? $"Hyderabad_Flyover_{coord.x}_{coord.y}"
                : $"Hyderabad_CityRoad_{coord.x}_{coord.y}";
            root.transform.position = new Vector3(
                CityOrigin.x + (coord.x + 0.5f) * BlockSize,
                CityOrigin.y,
                CityOrigin.z + (coord.y + 0.5f) * BlockSize
            );
            root.transform.rotation = Quaternion.Euler(0f, layout.RotSteps * 90f, 0f);
            root.transform.SetParent(_chunkParent, false);
            root.SetActive(true);

            var items = new List<PooledItem>(20);
            PopulateChunk(coord, arch, root.transform, items);
            _activeChunks[coord] = new ChunkState { Root = root, Archetype = arch, RotSteps = layout.RotSteps, Mask = layout.Mask, Items = items };
        }

        private void RecycleChunk(Vector2Int coord)
        {
            if (!_activeChunks.TryGetValue(coord, out ChunkState st)) return;
            for (int i = 0; i < st.Items.Count; i++)
            {
                var item = st.Items[i];
                if (item.Instance == null) continue;
                var dp = item.Instance.GetComponent<F1India.Hazards.DestructibleProp>();
                if (dp != null) dp.ResetProp();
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
                key == RoundaboutMonumentPrefab || key == BougainvilleaPrefab ||
                key == PowerPolePrefab || key == TrafficSignalPrefab || key == ShopStallPrefab ||
                key == _coneProto || key == _crateProto) return false;
            if (StreetTreePrefabs != null)
                for (int i = 0; i < StreetTreePrefabs.Length; i++)
                    if (StreetTreePrefabs[i] == key) return false;
            if (BillboardPrefabs != null)
                for (int i = 0; i < BillboardPrefabs.Length; i++)
                    if (BillboardPrefabs[i] == key) return false;
            if (NeonSignPrefabs != null)
                for (int i = 0; i < NeonSignPrefabs.Length; i++)
                    if (NeonSignPrefabs[i] == key) return false;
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

            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(BlockSize, 0.4f, BlockSize);
            bc.center = new Vector3(0f, -0.2f, 0f);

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
            if (stack.Count > 0)
            {
                var inst = stack.Pop();
                inst.transform.SetParent(parent, false);
                inst.SetActive(true);
                return inst;
            }
            return Instantiate(prefab, parent);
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

            for (int i = 0; i < tpl.Lots.Length; i++)
            {
                var lot = tpl.Lots[i];
                GameObject pf = PickBuildingPrefab(district, lot.PreferTall, Next01(), Next01());
                if (pf == null) continue;

                float scXZ = Mathf.Clamp(Mathf.Lerp(lot.MaxXZ * 0.78f, lot.MaxXZ, Next01()) / 38f, 0.62f, 1.12f);
                float scY = lot.PreferTall ? Mathf.Lerp(0.95f, 1.40f, Next01()) : Mathf.Lerp(0.80f, 1.20f, Next01());

                var inst = AcquirePrefab(pf, root);
                inst.transform.localPosition = lot.LocalPos;
                inst.transform.localRotation = Quaternion.Euler(0f, lot.Yaw + Mathf.Floor(Next01() * 2f) * 180f, 0f);
                inst.transform.localScale = new Vector3(scXZ, scY, scXZ);
                items.Add(new PooledItem { PrefabKey = pf, Instance = inst });
                ActiveBuildingCount++;
            }

            if (arch == (int)TileArchetype.Roundabout && RoundaboutMonumentPrefab != null)
            {
                var mon = AcquirePrefab(RoundaboutMonumentPrefab, root);
                mon.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                mon.transform.localRotation = Quaternion.Euler(0f, Next01() * 360f, 0f);
                mon.transform.localScale = Vector3.one;
                items.Add(new PooledItem { PrefabKey = RoundaboutMonumentPrefab, Instance = mon });
            }

            if (arch == (int)TileArchetype.StraightBoost && BoostArchPrefab != null)
            {
                var gate = AcquirePrefab(BoostArchPrefab, root);
                gate.transform.localPosition = Vector3.zero;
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

            if (StreetTreePrefabs != null && StreetTreePrefabs.Length > 0 && tpl.TreeSpots != null)
            {
                for (int i = 0; i < tpl.TreeSpots.Length; i++)
                {
                    var tp = StreetTreePrefabs[(int)(Next01() * StreetTreePrefabs.Length) % StreetTreePrefabs.Length];
                    if (tp == null) continue;
                    var inst = AcquirePrefab(tp, root);
                    inst.transform.localPosition = tpl.TreeSpots[i];
                    inst.transform.localRotation = Quaternion.Euler(0f, Next01() * 360f, 0f);
                    inst.transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.18f, Next01());
                    if (inst.GetComponent<CapsuleCollider>() == null)
                    {
                        var cc = inst.AddComponent<CapsuleCollider>();
                        cc.direction = 1;
                        cc.height = 5.5f;
                        cc.center = new Vector3(0f, 2.65f, 0f);
                        cc.radius = 0.32f;
                    }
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

            if (StreetLampPrefab != null && tpl.LampSpots != null)
            {
                for (int i = 0; i < tpl.LampSpots.Length; i++)
                {
                    var l = AcquirePrefab(StreetLampPrefab, root);
                    l.transform.localPosition = tpl.LampSpots[i];
                    l.transform.localRotation = Quaternion.Euler(0f, tpl.LampYaws[i], 0f);
                    l.transform.localScale = Vector3.one;
                    items.Add(new PooledItem { PrefabKey = StreetLampPrefab, Instance = l });
                }
            }

            if (PowerPolePrefab != null && tpl.PoleSpots != null)
            {
                for (int i = 0; i < tpl.PoleSpots.Length; i++)
                {
                    var sp = tpl.PoleSpots[i];
                    var inst = AcquirePrefab(PowerPolePrefab, root);
                    inst.transform.localPosition = sp.Pos;
                    inst.transform.localRotation = Quaternion.Euler(0f, sp.Yaw, 0f);
                    inst.transform.localScale = Vector3.one * (sp.Scale > 0.01f ? sp.Scale : 1f);
                    items.Add(new PooledItem { PrefabKey = PowerPolePrefab, Instance = inst });
                }
            }

            if (BillboardPrefabs != null && BillboardPrefabs.Length > 0 && tpl.BillboardSpots != null)
            {
                for (int i = 0; i < tpl.BillboardSpots.Length; i++)
                {
                    var sp = tpl.BillboardSpots[i];
                    int bi = ((int)(Next01() * BillboardPrefabs.Length) + sp.Variant) % BillboardPrefabs.Length;
                    var pf = BillboardPrefabs[bi];
                    if (pf == null) continue;
                    var inst = AcquirePrefab(pf, root);
                    inst.transform.localPosition = sp.Pos;
                    inst.transform.localRotation = Quaternion.Euler(0f, sp.Yaw, 0f);
                    inst.transform.localScale = Vector3.one * (sp.Scale > 0.01f ? sp.Scale : 1f);
                    items.Add(new PooledItem { PrefabKey = pf, Instance = inst });
                }
            }

            if (NeonSignPrefabs != null && NeonSignPrefabs.Length > 0 && tpl.NeonSpots != null)
            {
                for (int i = 0; i < tpl.NeonSpots.Length; i++)
                {
                    var sp = tpl.NeonSpots[i];
                    int ni = (sp.Variant >= 0 && sp.Variant < NeonSignPrefabs.Length)
                        ? sp.Variant
                        : ((int)(Next01() * NeonSignPrefabs.Length) % NeonSignPrefabs.Length);
                    var pf = NeonSignPrefabs[ni];
                    if (pf == null) continue;
                    var inst = AcquirePrefab(pf, root);
                    inst.transform.localPosition = sp.Pos;
                    inst.transform.localRotation = Quaternion.Euler(0f, sp.Yaw, 0f);
                    inst.transform.localScale = Vector3.one * (sp.Scale > 0.01f ? sp.Scale : 1f);
                    items.Add(new PooledItem { PrefabKey = pf, Instance = inst });
                }
            }

            if (TrafficSignalPrefab != null && tpl.SignalSpots != null)
            {
                for (int i = 0; i < tpl.SignalSpots.Length; i++)
                {
                    var sp = tpl.SignalSpots[i];
                    var inst = AcquirePrefab(TrafficSignalPrefab, root);
                    inst.transform.localPosition = sp.Pos;
                    inst.transform.localRotation = Quaternion.Euler(0f, sp.Yaw, 0f);
                    inst.transform.localScale = Vector3.one;
                    items.Add(new PooledItem { PrefabKey = TrafficSignalPrefab, Instance = inst });
                }
            }

            if (ShopStallPrefab != null && tpl.StallSpots != null)
            {
                for (int i = 0; i < tpl.StallSpots.Length; i++)
                {
                    var sp = tpl.StallSpots[i];
                    var inst = AcquirePrefab(ShopStallPrefab, root);
                    inst.transform.localPosition = sp.Pos;
                    inst.transform.localRotation = Quaternion.Euler(0f, sp.Yaw, 0f);
                    inst.transform.localScale = Vector3.one * (sp.Scale > 0.01f ? sp.Scale : 1f);
                    items.Add(new PooledItem { PrefabKey = ShopStallPrefab, Instance = inst });
                }
            }

            // Spawn destructible roadside Traffic Cones & Chai Crates on active road tiles
            if (_coneProto != null && _crateProto != null && arch != (int)TileArchetype.DenseBlock && arch != (int)TileArchetype.Flyover)
            {
                float edge = RoadWidth * 0.5f + 1.15f;
                Vector3[] coneSpots =
                {
                    new Vector3(-18f, 0.14f,  edge),
                    new Vector3(-15f, 0.14f,  edge),
                    new Vector3( 16f, 0.14f, -edge),
                };
                for (int ci = 0; ci < coneSpots.Length; ci++)
                {
                    var cone = AcquirePrefab(_coneProto, root);
                    cone.name = $"Destr_Cone_{coord.x}_{coord.y}_{ci}";
                    cone.transform.localPosition = coneSpots[ci];
                    cone.transform.localRotation = Quaternion.identity;
                    cone.transform.localScale = Vector3.one;
                    cone.GetComponent<F1India.Hazards.DestructibleProp>()?.RebaseHere();
                    items.Add(new PooledItem { PrefabKey = _coneProto, Instance = cone });
                }
                var crate = AcquirePrefab(_crateProto, root);
                crate.name = $"Destr_Crate_{coord.x}_{coord.y}";
                crate.transform.localPosition = new Vector3(20f, 0.18f, edge + 1.9f);
                crate.transform.localRotation = Quaternion.Euler(0f, (coord.x * 29 + coord.y * 17) % 360, 0f);
                crate.transform.localScale = Vector3.one;
                crate.GetComponent<F1India.Hazards.DestructibleProp>()?.RebaseHere();
                items.Add(new PooledItem { PrefabKey = _crateProto, Instance = crate });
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
        // Shared Procedural Mesh Builder (Auto-Winding + Smooth Mitered Ribbons)
        // -------------------------------------------------------------------
        private sealed class MeshBuilder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int>[] T = { new(), new(), new(), new(), new(), new(), new() };
            // 0=Asphalt, 1=RoadLine, 2=Sidewalk, 3=Plaza, 4=KerbRed, 5=KerbWhite, 6=Wire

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

            public void Zebra(float cx, float cz, bool alongX, float roadWidth, float y)
            {
                for (int k = -3; k <= 3; k++)
                {
                    float off = k * 3.0f;
                    if (alongX) FlatRect(cx, cz + off, 3.6f, 1.1f, y, 0.4f, 1);
                    else        FlatRect(cx + off, cz, 1.1f, 3.6f, y, 0.4f, 1);
                }
            }

            public void Ribbon(Vector3[] pts, float halfWidth, float yOff, int sub, bool dashes = false, bool kerbs = false)
            {
                int n = pts.Length;
                if (n < 2) return;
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

            public void WireSpan(Vector3 p0, Vector3 p1, float sag, float thickness, int segs = 8)
            {
                Vector3 dir = p1 - p0;
                dir.y = 0f;
                Vector3 side = dir.sqrMagnitude > 1e-4f
                    ? new Vector3(-dir.z, 0f, dir.x).normalized * (thickness * 0.5f)
                    : Vector3.right * (thickness * 0.5f);
                Vector3 upOff = Vector3.up * (thickness * 0.5f);

                for (int i = 0; i < segs; i++)
                {
                    float t0 = i / (float)segs;
                    float t1 = (i + 1) / (float)segs;
                    Vector3 a = Vector3.Lerp(p0, p1, t0) - Vector3.up * (sag * 4f * t0 * (1f - t0));
                    Vector3 b = Vector3.Lerp(p0, p1, t1) - Vector3.up * (sag * 4f * t1 * (1f - t1));
                    // Horizontal + vertical crossed ribbons so thin wires stay visible from every angle
                    Quad(a - side, a + side, b + side, b - side, Vector3.up, 0.2f, 6);
                    Quad(a + side, a - side, b - side, b + side, Vector3.down, 0.2f, 6);
                    Vector3 vNorm = side.normalized;
                    Quad(a - upOff, a + upOff, b + upOff, b - upOff, vNorm, 0.2f, 6);
                    Quad(a + upOff, a - upOff, b - upOff, b + upOff, -vNorm, 0.2f, 6);
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV);
                m.subMeshCount = 7;
                for (int s = 0; s < 7; s++) m.SetTriangles(T[s], s);
                m.RecalculateTangents();
                m.RecalculateBounds();
                return m;
            }
        }

        private void BuildAllArchetypeTemplates()
        {
            _templates = new ArchetypeTemplate[8];
            float half = BlockSize * 0.5f;   // 70m
            float rw = RoadWidth * 0.5f;     // 12m

            // --- 0: DenseBlock (solid 6-building metropolitan super-block) ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, 0.16f, 0.12f, 3);
                // Clean raised curb border around super-block
                mb.Box(new(0f, 0.09f, -half + 1.5f), new(BlockSize, 0.18f, 3f), 0.14f, 2);
                mb.Box(new(0f, 0.09f,  half - 1.5f), new(BlockSize, 0.18f, 3f), 0.14f, 2);
                mb.Box(new(-half + 1.5f, 0.09f, 0f), new(3f, 0.18f, BlockSize - 6f), 0.14f, 2);
                mb.Box(new( half - 1.5f, 0.09f, 0f), new(3f, 0.18f, BlockSize - 6f), 0.14f, 2);
                _templates[0] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_DenseBlock"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-40f, 0.16f,  36f), MaxXZ = 32f, Yaw = 0f,   PreferTall = true  },
                        new LotSlot { LocalPos = new(  0f, 0.16f,  36f), MaxXZ = 32f, Yaw = 90f,  PreferTall = true  },
                        new LotSlot { LocalPos = new( 40f, 0.16f,  36f), MaxXZ = 32f, Yaw = 180f, PreferTall = false },
                        new LotSlot { LocalPos = new(-40f, 0.16f, -36f), MaxXZ = 32f, Yaw = 90f,  PreferTall = false },
                        new LotSlot { LocalPos = new(  0f, 0.16f, -36f), MaxXZ = 32f, Yaw = 0f,   PreferTall = true  },
                        new LotSlot { LocalPos = new( 40f, 0.16f, -36f), MaxXZ = 32f, Yaw = 270f, PreferTall = false },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-20f, 0.18f, 0f), new Vector3(20f, 0.18f, 0f),
                        new Vector3(-62f, 0.18f, 0f), new Vector3(62f, 0.18f, 0f),
                    }
                };
            }

            // Helper for Straight & StraightBoost (base = E+W along X)
            ArchetypeTemplate BuildStraight(string name)
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.06f, 0.12f, 3);
                mb.FlatRect(0f, 0f, BlockSize, RoadWidth, 0.02f, 0.08f, 0);
                // Crisp raised sidewalks hugging both sides of the 4-lane boulevard
                mb.Box(new(0f, 0.09f, -(rw + 4f)), new(BlockSize, 0.18f, 8f), 0.15f, 2);
                mb.Box(new(0f, 0.09f,  (rw + 4f)), new(BlockSize, 0.18f, 8f), 0.15f, 2);
                // Solid double center line + dashed lane dividers + edge lines
                mb.FlatRect(0f, -0.35f, BlockSize, 0.24f, 0.05f, 0.5f, 1);
                mb.FlatRect(0f,  0.35f, BlockSize, 0.24f, 0.05f, 0.5f, 1);
                mb.FlatRect(0f, -rw + 0.45f, BlockSize, 0.28f, 0.05f, 0.5f, 1);
                mb.FlatRect(0f,  rw - 0.45f, BlockSize, 0.28f, 0.05f, 0.5f, 1);
                for (float x = -60f; x <= 60f; x += 12f)
                {
                    mb.FlatRect(x, -6f, 5.2f, 0.24f, 0.05f, 0.5f, 1);
                    mb.FlatRect(x,  6f, 5.2f, 0.24f, 0.05f, 0.5f, 1);
                }
                // Authentic Indian overhead electrical lines along both sidewalks (3 parallel sagging cables per side + 2 cross-street drop wires)
                float[] poleXs = { -70f, -52f, 0f, 52f, 70f };
                foreach (float sideZ in new[] { -15.5f, 15.5f })
                {
                    for (int i = 0; i < poleXs.Length - 1; i++)
                    {
                        float x0 = poleXs[i], x1 = poleXs[i + 1];
                        float sag = Mathf.Abs(x1 - x0) > 35f ? 0.65f : 0.28f;
                        foreach (float zOff in new[] { -1.0f, 0.0f, 1.0f })
                            mb.WireSpan(new Vector3(x0, 8.98f, sideZ + zOff), new Vector3(x1, 8.98f, sideZ + zOff), sag, 0.075f, 6);
                        mb.WireSpan(new Vector3(x0, 7.98f, sideZ - 0.9f), new Vector3(x1, 7.98f, sideZ - 0.9f), sag * 1.15f, 0.075f, 6);
                    }
                }
                // Two diagonal cross-street drop wires (high clearance > 7.8m over buses & trucks!)
                mb.WireSpan(new Vector3(-52f, 8.85f, -15.5f), new Vector3(0f, 8.05f, 15.5f), 0.72f, 0.068f, 8);
                mb.WireSpan(new Vector3(0f, 8.85f, -15.5f), new Vector3(52f, 8.05f, 15.5f), 0.68f, 0.068f, 8);
                return new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh(name),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-36f, 0f,  42f), MaxXZ = 38f, Yaw = 0f,   PreferTall = true  },
                        new LotSlot { LocalPos = new( 36f, 0f,  42f), MaxXZ = 38f, Yaw = 90f,  PreferTall = false },
                        new LotSlot { LocalPos = new(-36f, 0f, -42f), MaxXZ = 38f, Yaw = 180f, PreferTall = false },
                        new LotSlot { LocalPos = new( 36f, 0f, -42f), MaxXZ = 38f, Yaw = 270f, PreferTall = true  },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-42f, 0.18f, -15.5f), new Vector3(0f, 0.18f, -15.5f), new Vector3(42f, 0.18f, -15.5f),
                        new Vector3(-42f, 0.18f,  15.5f), new Vector3(0f, 0.18f,  15.5f), new Vector3(42f, 0.18f,  15.5f),
                    },
                    LampSpots = new[]
                    {
                        new Vector3(-50f, 0.18f, -15.8f), new Vector3(-10f, 0.18f, -15.8f), new Vector3(30f, 0.18f, -15.8f),
                        new Vector3(-30f, 0.18f,  15.8f), new Vector3( 10f, 0.18f,  15.8f), new Vector3(50f, 0.18f,  15.8f),
                    },
                    LampYaws = new[] { 0f, 0f, 0f, 180f, 180f, 180f },
                    PoleSpots = new[]
                    {
                        new PropSpot { Pos = new(-52f, 0.18f, -15.5f), Yaw = 90f,  Scale = 1f },
                        new PropSpot { Pos = new(  0f, 0.18f, -15.5f), Yaw = 90f,  Scale = 1f },
                        new PropSpot { Pos = new( 52f, 0.18f,  15.5f), Yaw = 270f, Scale = 1f },
                    },
                    BillboardSpots = new[]
                    {
                        new PropSpot { Pos = new(-20f, 0.18f,  23.5f), Yaw = 72f,  Scale = 1.0f,  Variant = 0 },
                        new PropSpot { Pos = new( 22f, 0.18f, -23.5f), Yaw = 252f, Scale = 0.95f, Variant = 2 },
                    },
                    NeonSpots = new[]
                    {
                        new PropSpot { Pos = new(-36f, 8.2f,  19.2f), Yaw = 78f,  Scale = 1.05f, Variant = 0 },
                        new PropSpot { Pos = new( 36f, 11.2f, 18.2f), Yaw = 90f,  Scale = 1.05f, Variant = 2 },
                        new PropSpot { Pos = new(-36f, 11.0f,-18.2f), Yaw = 270f, Scale = 1.05f, Variant = 3 },
                        new PropSpot { Pos = new( 36f, 8.0f, -19.2f), Yaw = 258f, Scale = 1.05f, Variant = 1 },
                    },
                    StallSpots = new[]
                    {
                        new PropSpot { Pos = new(-18f, 0.18f, -19.8f), Yaw = 0f,   Scale = 1.0f },
                        new PropSpot { Pos = new( 18f, 0.18f,  19.8f), Yaw = 180f, Scale = 1.0f },
                    },
                };
            }

            // --- 1: Straight ---
            _templates[1] = BuildStraight("Hyd_Tile_Straight");
            // --- 2: StraightBoost ---
            _templates[2] = BuildStraight("Hyd_Tile_StraightBoost");

            // --- 3: Corner90 (mask = N+E: straight from (0,+70) -> smooth R=44m arc -> straight to (+70,0)) ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.06f, 0.12f, 3);
                var pts = new List<Vector3>();
                // Straight entry from N port (0, +70) down to (0, +44)
                pts.Add(new Vector3(0f, 0f, 70f));
                pts.Add(new Vector3(0f, 0f, 57f));
                pts.Add(new Vector3(0f, 0f, 44f));
                // Smooth R=44m 90-degree quarter-circle arc around (44, 44)
                const int arcSegs = 16;
                for (int i = 1; i < arcSegs; i++)
                {
                    float a = Mathf.PI + (i / (float)arcSegs) * (Mathf.PI * 0.5f);
                    pts.Add(new Vector3(44f + Mathf.Cos(a) * 44f, 0f, 44f + Mathf.Sin(a) * 44f));
                }
                // Straight exit from (44, 0) out to E port (+70, 0)
                pts.Add(new Vector3(44f, 0f, 0f));
                pts.Add(new Vector3(57f, 0f, 0f));
                pts.Add(new Vector3(70f, 0f, 0f));

                var arr = pts.ToArray();
                mb.Ribbon(arr, rw, 0.02f, 0);
                mb.Ribbon(arr, 0.24f, 0.06f, 1, dashes: true);
                mb.Ribbon(arr, rw, 0.02f, 0, kerbs: true); // crisp red & white F1 apex kerbs!
                // Corner sagging overhead wires framing the swept turn
                mb.WireSpan(new Vector3(-16f, 8.9f, 52f), new Vector3(-16f, 8.9f, 16f), 0.52f, 0.07f, 6);
                mb.WireSpan(new Vector3(-16f, 8.9f, 16f), new Vector3(16f, 8.9f, -16f), 0.62f, 0.07f, 6);
                mb.WireSpan(new Vector3(16f, 8.9f, -16f), new Vector3(52f, 8.9f, -16f), 0.52f, 0.07f, 6);
                mb.WireSpan(new Vector3(-16f, 8.1f, 52f), new Vector3(24f, 8.5f, 24f), 0.65f, 0.065f, 6);
                mb.WireSpan(new Vector3(24f, 8.5f, 24f), new Vector3(52f, 8.1f, -16f), 0.65f, 0.065f, 6);
                _templates[3] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_Corner90"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-40f, 0f, -40f), MaxXZ = 38f, Yaw = 45f,  PreferTall = true  },
                        new LotSlot { LocalPos = new(-44f, 0f,  26f), MaxXZ = 34f, Yaw = 0f,   PreferTall = false },
                        new LotSlot { LocalPos = new( 26f, 0f, -44f), MaxXZ = 34f, Yaw = 90f,  PreferTall = false },
                        new LotSlot { LocalPos = new( 48f, 0f,  48f), MaxXZ = 32f, Yaw = 225f, PreferTall = true  },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-18f, 0.05f, -18f), new Vector3(26f, 0.05f, 26f),
                        new Vector3(-17f, 0.05f,  52f), new Vector3(52f, 0.05f, -17f),
                    },
                    LampSpots = new[]
                    {
                        new Vector3(-16f, 0.05f, 16f), new Vector3(16f, 0.05f, -16f),
                        new Vector3(-16f, 0.05f, 50f), new Vector3(50f, 0.05f, -16f),
                    },
                    LampYaws = new[] { 45f, 225f, 90f, 0f },
                    PoleSpots = new[]
                    {
                        new PropSpot { Pos = new(-16f, 0.05f, 52f), Yaw = 0f,   Scale = 1f },
                        new PropSpot { Pos = new( 52f, 0.05f,-16f), Yaw = 90f,  Scale = 1f },
                    },
                    BillboardSpots = new[]
                    {
                        new PropSpot { Pos = new(-22f, 0.05f, -22f), Yaw = 45f, Scale = 1.0f, Variant = 1 },
                    },
                    NeonSpots = new[]
                    {
                        new PropSpot { Pos = new(-22f, 9.5f, 18f), Yaw = 45f,  Scale = 1.0f, Variant = 2 },
                        new PropSpot { Pos = new( 18f, 9.5f,-22f), Yaw = 225f, Scale = 1.0f, Variant = 1 },
                    },
                };
            }

            // --- 4: TJunction (mask = N+E+W: straight E<->W + straight N stem) ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.06f, 0.12f, 3);
                mb.FlatRect(0f, 0f, BlockSize, RoadWidth, 0.02f, 0.08f, 0);
                mb.FlatRect(0f, 35f, RoadWidth, 70f, 0.025f, 0.08f, 0);
                // Sidewalk framing the solid south side & NW/NE corners
                mb.Box(new(0f, 0.09f, -(rw + 4f)), new(BlockSize, 0.18f, 8f), 0.15f, 2);
                mb.Box(new(-41f, 0.09f,  (rw + 4f)), new(58f, 0.18f, 8f), 0.15f, 2);
                mb.Box(new( 41f, 0.09f,  (rw + 4f)), new(58f, 0.18f, 8f), 0.15f, 2);
                // Zebra crosswalks on all 3 arms + dashed dividers
                mb.Zebra(-16f, 0f, true, RoadWidth, 0.055f);
                mb.Zebra( 16f, 0f, true, RoadWidth, 0.055f);
                mb.Zebra(0f, 16f, false, RoadWidth, 0.055f);
                for (float s = 26f; s <= 62f; s += 12f)
                {
                    mb.FlatRect(-s, 0f, 5.5f, 0.28f, 0.055f, 0.5f, 1);
                    mb.FlatRect( s, 0f, 5.5f, 0.28f, 0.055f, 0.5f, 1);
                    mb.FlatRect(0f, s, 0.28f, 5.5f, 0.055f, 0.5f, 1);
                }
                // F1 corner kerbs on the two inside NW & NE apexes
                mb.FlatRect(-14f, 14f, 3.0f, 3.0f, 0.06f, 0.3f, 4);
                mb.FlatRect( 14f, 14f, 3.0f, 3.0f, 0.06f, 0.3f, 5);
                // Crisscrossed overhead junction wires (safe clearance > 7.8m)
                mb.WireSpan(new Vector3(-70f, 8.9f, -15.5f), new Vector3(-16f, 8.9f, -15.5f), 0.55f, 0.075f, 6);
                mb.WireSpan(new Vector3( 16f, 8.9f, -15.5f), new Vector3( 70f, 8.9f, -15.5f), 0.55f, 0.075f, 6);
                mb.WireSpan(new Vector3(-16f, 8.9f, -15.5f), new Vector3( 16f, 8.9f, -15.5f), 0.42f, 0.075f, 6);
                mb.WireSpan(new Vector3(-16f, 8.7f,  15.5f), new Vector3( 16f, 8.7f, -15.5f), 0.65f, 0.07f,  8);
                mb.WireSpan(new Vector3( 16f, 8.7f,  15.5f), new Vector3(-16f, 8.7f, -15.5f), 0.65f, 0.07f,  8);
                mb.WireSpan(new Vector3(-16f, 8.8f,  15.5f), new Vector3(-16f, 8.8f,  70f),   0.52f, 0.07f,  6);
                mb.WireSpan(new Vector3( 16f, 8.8f,  15.5f), new Vector3( 16f, 8.8f,  70f),   0.52f, 0.07f,  6);
                _templates[4] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_TJunction"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-36f, 0f, -42f), MaxXZ = 36f, Yaw = 180f, PreferTall = true  },
                        new LotSlot { LocalPos = new( 36f, 0f, -42f), MaxXZ = 36f, Yaw = 180f, PreferTall = false },
                        new LotSlot { LocalPos = new(-42f, 0f,  42f), MaxXZ = 36f, Yaw = 0f,   PreferTall = false },
                        new LotSlot { LocalPos = new( 42f, 0f,  42f), MaxXZ = 36f, Yaw = 90f,  PreferTall = true  },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-36f, 0.18f, -16f), new Vector3(36f, 0.18f, -16f),
                        new Vector3(-22f, 0.18f,  16f), new Vector3(22f, 0.18f,  16f),
                    },
                    LampSpots = new[]
                    {
                        new Vector3(-16f, 0.18f, 16f), new Vector3(16f, 0.18f, -16f),
                        new Vector3(-48f, 0.18f,-16f), new Vector3(48f, 0.18f, -16f),
                    },
                    LampYaws = new[] { 90f, 270f, 0f, 0f },
                    PoleSpots = new[]
                    {
                        new PropSpot { Pos = new(-16f, 0.18f,  15.5f), Yaw = 0f,   Scale = 1f },
                        new PropSpot { Pos = new( 16f, 0.18f, -15.5f), Yaw = 90f,  Scale = 1f },
                    },
                    BillboardSpots = new[]
                    {
                        new PropSpot { Pos = new(0f, 0.18f, -24f), Yaw = 180f, Scale = 1.05f, Variant = 0 },
                    },
                    NeonSpots = new[]
                    {
                        new PropSpot { Pos = new(-24f, 8.8f,  24f), Yaw = 45f,  Scale = 1.05f, Variant = 0 },
                        new PropSpot { Pos = new( 24f, 10.5f, 24f), Yaw = 315f, Scale = 1.0f,  Variant = 3 },
                        new PropSpot { Pos = new(-32f, 9.0f, -22f), Yaw = 180f, Scale = 1.0f,  Variant = 1 },
                    },
                    SignalSpots = new[]
                    {
                        new PropSpot { Pos = new(-14.5f, 0.18f,  14.5f), Yaw = 0f,   Scale = 1f },
                        new PropSpot { Pos = new( 14.5f, 0.18f, -14.5f), Yaw = 180f, Scale = 1f },
                    },
                    StallSpots = new[]
                    {
                        new PropSpot { Pos = new( 26f, 0.18f, -19.8f), Yaw = 0f,   Scale = 1f },
                    },
                };
            }

            // --- 5: Cross4Way (mask = N+E+S+W clean urban intersection) ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.06f, 0.12f, 3);
                mb.FlatRect(0f, 0f, BlockSize, RoadWidth, 0.02f, 0.08f, 0);
                mb.FlatRect(0f, 0f, RoadWidth, BlockSize, 0.025f, 0.08f, 0);
                mb.Zebra(-16f, 0f, true, RoadWidth, 0.055f);
                mb.Zebra( 16f, 0f, true, RoadWidth, 0.055f);
                mb.Zebra(0f, -16f, false, RoadWidth, 0.055f);
                mb.Zebra(0f,  16f, false, RoadWidth, 0.055f);
                for (float s = 26f; s <= 62f; s += 12f)
                {
                    mb.FlatRect(-s, 0f, 5.5f, 0.28f, 0.055f, 0.5f, 1);
                    mb.FlatRect( s, 0f, 5.5f, 0.28f, 0.055f, 0.5f, 1);
                    mb.FlatRect(0f, -s, 0.28f, 5.5f, 0.055f, 0.5f, 1);
                    mb.FlatRect(0f,  s, 0.28f, 5.5f, 0.055f, 0.5f, 1);
                }
                mb.FlatRect(-14f,  14f, 2.8f, 2.8f, 0.06f, 0.3f, 4);
                mb.FlatRect( 14f,  14f, 2.8f, 2.8f, 0.06f, 0.3f, 5);
                mb.FlatRect(-14f, -14f, 2.8f, 2.8f, 0.06f, 0.3f, 5);
                mb.FlatRect( 14f, -14f, 2.8f, 2.8f, 0.06f, 0.3f, 4);
                // Classic Indian 4-way intersection overhead cable spiderweb (>7.8m clearance)
                mb.WireSpan(new Vector3(-16f, 8.9f,  16f), new Vector3( 16f, 8.9f,  16f), 0.48f, 0.075f, 6);
                mb.WireSpan(new Vector3(-16f, 8.9f, -16f), new Vector3( 16f, 8.9f, -16f), 0.48f, 0.075f, 6);
                mb.WireSpan(new Vector3(-16f, 8.9f, -16f), new Vector3(-16f, 8.9f,  16f), 0.48f, 0.075f, 6);
                mb.WireSpan(new Vector3( 16f, 8.9f, -16f), new Vector3( 16f, 8.9f,  16f), 0.48f, 0.075f, 6);
                mb.WireSpan(new Vector3(-16f, 8.4f,  16f), new Vector3( 16f, 8.4f, -16f), 0.62f, 0.07f,  8);
                mb.WireSpan(new Vector3( 16f, 8.4f,  16f), new Vector3(-16f, 8.4f, -16f), 0.62f, 0.07f,  8);
                mb.WireSpan(new Vector3(-70f, 8.9f, -16f), new Vector3(-16f, 8.9f, -16f), 0.56f, 0.075f, 6);
                mb.WireSpan(new Vector3( 16f, 8.9f, -16f), new Vector3( 70f, 8.9f, -16f), 0.56f, 0.075f, 6);
                mb.WireSpan(new Vector3(-16f, 8.9f,  16f), new Vector3(-16f, 8.9f,  70f), 0.56f, 0.075f, 6);
                mb.WireSpan(new Vector3( 16f, 8.9f, -70f), new Vector3( 16f, 8.9f, -16f), 0.56f, 0.075f, 6);
                _templates[5] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_Cross4Way"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-42f, 0f,  42f), MaxXZ = 36f, Yaw = 0f,   PreferTall = true  },
                        new LotSlot { LocalPos = new( 42f, 0f,  42f), MaxXZ = 36f, Yaw = 90f,  PreferTall = false },
                        new LotSlot { LocalPos = new(-42f, 0f, -42f), MaxXZ = 36f, Yaw = 180f, PreferTall = false },
                        new LotSlot { LocalPos = new( 42f, 0f, -42f), MaxXZ = 36f, Yaw = 270f, PreferTall = true  },
                    },
                    TreeSpots = new[]
                    {
                        new Vector3(-22f, 0.05f,  22f), new Vector3(22f, 0.05f,  22f),
                        new Vector3(-22f, 0.05f, -22f), new Vector3(22f, 0.05f, -22f),
                    },
                    LampSpots = new[]
                    {
                        new Vector3(-16f, 0.05f,  16f), new Vector3(16f, 0.05f, -16f),
                        new Vector3( 16f, 0.05f,  16f), new Vector3(-16f, 0.05f,-16f),
                    },
                    LampYaws = new[] { 45f, 225f, 135f, 315f },
                    PoleSpots = new[]
                    {
                        new PropSpot { Pos = new(-16f, 0.05f, -16f), Yaw = 90f, Scale = 1f },
                        new PropSpot { Pos = new( 16f, 0.05f,  16f), Yaw = 0f,  Scale = 1f },
                    },
                    BillboardSpots = new[]
                    {
                        new PropSpot { Pos = new(-25f, 0.05f,  25f), Yaw = 45f,  Scale = 1.0f, Variant = 3 },
                        new PropSpot { Pos = new( 25f, 0.05f, -25f), Yaw = 225f, Scale = 1.0f, Variant = 1 },
                    },
                    NeonSpots = new[]
                    {
                        new PropSpot { Pos = new(-24f, 8.5f,  24f), Yaw = 45f,  Scale = 1.0f, Variant = 1 },
                        new PropSpot { Pos = new( 24f, 11.0f, 24f), Yaw = 315f, Scale = 1.0f, Variant = 2 },
                        new PropSpot { Pos = new(-24f, 11.0f,-24f), Yaw = 135f, Scale = 1.0f, Variant = 3 },
                        new PropSpot { Pos = new( 24f, 8.5f, -24f), Yaw = 225f, Scale = 1.0f, Variant = 0 },
                    },
                    SignalSpots = new[]
                    {
                        new PropSpot { Pos = new(-14.5f, 0.05f,  14.5f), Yaw = 0f,   Scale = 1f },
                        new PropSpot { Pos = new( 14.5f, 0.05f, -14.5f), Yaw = 180f, Scale = 1f },
                    },
                };
            }

            // --- 6: Roundabout (mask = N+E+S+W Grand Hyderabad monument roundabout) ---
            {
                var mb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.06f, 0.12f, 3);
                mb.FlatRect(-46f, 0f, 48f, RoadWidth, 0.02f, 0.08f, 0);
                mb.FlatRect( 46f, 0f, 48f, RoadWidth, 0.02f, 0.08f, 0);
                mb.FlatRect(0f, -46f, RoadWidth, 48f, 0.02f, 0.08f, 0);
                mb.FlatRect(0f,  46f, RoadWidth, 48f, 0.02f, 0.08f, 0);
                const int segs = 32;
                var ringPts = new Vector3[segs + 1];
                var innerKerb = new Vector3[segs + 1];
                for (int i = 0; i <= segs; i++)
                {
                    float a = (i / (float)segs) * Mathf.PI * 2f;
                    ringPts[i] = new Vector3(Mathf.Cos(a) * 24f, 0f, Mathf.Sin(a) * 24f);
                    innerKerb[i] = new Vector3(Mathf.Cos(a) * 16.5f, 0f, Mathf.Sin(a) * 16.5f);
                }
                mb.Ribbon(ringPts, 7.5f, 0.025f, 0);
                mb.Ribbon(ringPts, 0.22f, 0.06f, 1, dashes: true);
                mb.Ribbon(innerKerb, 0.2f, 0.04f, 0, kerbs: true);
                for (int i = 0; i < segs; i++)
                {
                    float a0 = (i / (float)segs) * Mathf.PI * 2f;
                    float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                    mb.Quad(
                        Vector3.up * 0.20f,
                        new Vector3(Mathf.Cos(a0) * 15.8f, 0.20f, Mathf.Sin(a0) * 15.8f),
                        new Vector3(Mathf.Cos(a1) * 15.8f, 0.20f, Mathf.Sin(a1) * 15.8f),
                        Vector3.up * 0.20f, Vector3.up, 0.14f, 2);
                }
                var treeRing = new List<Vector3>();
                var rndLamps = new List<Vector3>();
                var rndLampYaws = new List<float>();
                for (int k = 0; k < 6; k++)
                {
                    float a = k * Mathf.PI / 3f;
                    treeRing.Add(new Vector3(Mathf.Cos(a) * 13.0f, 0.20f, Mathf.Sin(a) * 13.0f));
                    float la = a + 0.52f;
                    rndLamps.Add(new Vector3(Mathf.Cos(la) * 32.5f, 0.05f, Mathf.Sin(la) * 32.5f));
                    rndLampYaws.Add(-(la * Mathf.Rad2Deg) + 90f);
                }
                _templates[6] = new ArchetypeTemplate
                {
                    GroundMesh = mb.ToMesh("Hyd_Tile_Roundabout"),
                    Lots = new[]
                    {
                        new LotSlot { LocalPos = new(-48f, 0f,  48f), MaxXZ = 36f, Yaw = 45f,  PreferTall = true  },
                        new LotSlot { LocalPos = new( 48f, 0f,  48f), MaxXZ = 36f, Yaw = 135f, PreferTall = true  },
                        new LotSlot { LocalPos = new(-48f, 0f, -48f), MaxXZ = 36f, Yaw = 225f, PreferTall = false },
                        new LotSlot { LocalPos = new( 48f, 0f, -48f), MaxXZ = 36f, Yaw = 315f, PreferTall = false },
                    },
                    TreeSpots = treeRing.ToArray(),
                    LampSpots = rndLamps.ToArray(),
                    LampYaws = rndLampYaws.ToArray(),
                    BillboardSpots = new[]
                    {
                        new PropSpot { Pos = new(-34f, 0.05f,  34f), Yaw = 45f,  Scale = 1.1f, Variant = 0 },
                        new PropSpot { Pos = new( 34f, 0.05f, -34f), Yaw = 225f, Scale = 1.1f, Variant = 2 },
                    },
                    NeonSpots = new[]
                    {
                        new PropSpot { Pos = new( 34f, 10.5f, 34f), Yaw = 315f, Scale = 1.1f, Variant = 0 },
                        new PropSpot { Pos = new(-34f, 10.5f,-34f), Yaw = 135f, Scale = 1.1f, Variant = 1 },
                    },
                };
            }

            // --- 7: Flyover (mask = N+E+S+W straight elevated cosine ramp + underpass) ---
            {
                var mb = new MeshBuilder();
                var colMb = new MeshBuilder();
                mb.FlatRect(0f, 0f, BlockSize, BlockSize, -0.06f, 0.12f, 3);
                mb.FlatRect(0f, 0f, RoadWidth, BlockSize, 0.02f, 0.08f, 0);
                mb.FlatRect(0f, 0f, 0.28f, BlockSize, 0.05f, 0.5f, 1);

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
                mb.Ribbon(deckPts, 0.24f, 0.05f, 1, dashes: true);
                mb.Ribbon(deckPts, 10.2f, 0.03f, 0, kerbs: true);
                colMb.Ribbon(deckPts, 11.2f, 0f, 0);

                float hw = 10.6f, bh = 0.85f, bw = 0.52f, soffitD = 0.72f;
                for (int i = 0; i < segs; i++)
                {
                    Vector3 p0 = deckPts[i], p1 = deckPts[i + 1];
                    mb.Quad(new(p0.x, p0.y - soffitD, -hw), new(p1.x, p1.y - soffitD, -hw),
                            new(p1.x, p1.y - soffitD,  hw), new(p0.x, p0.y - soffitD,  hw), Vector3.down, 0.14f, 2);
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
                foreach (float px in new[] { -22f, 22f })
                {
                    float h = FlyoverHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * (px / half)));
                    mb.Box(new Vector3(px, h * 0.5f, -7.2f), new Vector3(2.4f, h, 2.4f), 0.15f, 2);
                    mb.Box(new Vector3(px, h * 0.5f,  7.2f), new Vector3(2.4f, h, 2.4f), 0.15f, 2);
                }

                float flyLampY = FlyoverHeight * 0.5f * (1f + Mathf.Cos(Mathf.PI * (32f / half))) + 0.85f;
                _templates[7] = new ArchetypeTemplate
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
                        new Vector3(-36f, 0.05f,  20f), new Vector3(36f, 0.05f, -20f),
                        new Vector3(-36f, 0.05f, -20f), new Vector3(36f, 0.05f,  20f),
                    },
                    LampSpots = new[]
                    {
                        new Vector3(-28f, 0.05f, -38f), new Vector3(28f, 0.05f, 38f),
                        new Vector3(-32f, flyLampY, -10.8f), new Vector3(32f, flyLampY, -10.8f),
                        new Vector3(-32f, flyLampY,  10.8f), new Vector3(32f, flyLampY,  10.8f),
                    },
                    LampYaws = new[] { 0f, 180f, 0f, 0f, 180f, 180f },
                    BillboardSpots = new[]
                    {
                        new PropSpot { Pos = new(0f, 0.05f,  28f), Yaw = 0f,   Scale = 1.05f, Variant = 1 },
                        new PropSpot { Pos = new(0f, 0.05f, -28f), Yaw = 180f, Scale = 1.05f, Variant = 3 },
                    },
                    NeonSpots = new[]
                    {
                        new PropSpot { Pos = new(-24f, 11.5f, 24f), Yaw = 0f,   Scale = 1.0f, Variant = 2 },
                        new PropSpot { Pos = new( 24f, 11.5f,-24f), Yaw = 180f, Scale = 1.0f, Variant = 3 },
                    },
                };
            }
        }
    }
}
