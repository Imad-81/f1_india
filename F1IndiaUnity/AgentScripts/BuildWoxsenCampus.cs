using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using F1India.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the v2 satellite-calibrated, 1.45x-scaled stylized low-poly Woxsen University
/// (Kamkole, NH-65, Hyderabad) scene with:
///   - 15-Floor staggered twin-wing Hostel Towers (~51m tall)
///   - 3-Floor Golden-Ratio The Oval (~17m tall)
///   - Airport-hangar curved barrel-vault glass Admin Block (~110m x 44m x 22m)
///   - Concentric stepped Amphitheater
///   - 2-lane divided roads separated by curbed green medians lined with bushes & flowering shrubs
///   - Dense campus groves, farmland hedgerows, Kamkole village clusters, compound walls, gazebos & pylons
/// </summary>
public static class BuildWoxsenCampus
{
    private const string MatDir = "Assets/_Project/Art/Materials";
    private const string MeshDir = "Assets/_Project/Art/GeneratedMeshes";
    private const string ModelsDir = "Assets/_Project/Art/Models/Campus";
    private const string ScenePath = "Assets/_Project/Scenes/WoxsenCampus.unity";
    private const string VolumePath = "Assets/_Project/Settings/WoxsenVolumeProfile.asset";

    // Overall scale multiplier relative to v1
    private const float S = 1.45f;

    // Terrain grid bounds (scaled generously for 1.45x world + clean distant hills)
    private const float TerrainMinX = -1400f;
    private const float TerrainMaxX = 2400f;
    private const float TerrainMinZ = -1700f;
    private const float TerrainMaxZ = 1050f;
    private const float TerrainStep = 26f;

    private static Vector2 V(float x, float z) => new Vector2(x * S, z * S);

    // Core landmarks (scaled 1.45x, Origin = Roundabout Fountain #1)
    private static readonly Vector2 MainGateJunction = V(101f, 198f);
    private static readonly Vector2 MainGateCenter = V(89f, 174f);
    private static readonly Vector2 MainGatePos = Vector2.Lerp(MainGateJunction, V(52f, 102f), 0.245f);
    private static readonly Vector2 Roundabout1Pos = V(0f, 0f);
    private static readonly Vector2 Roundabout2Pos = V(-53f, -369f);

    private static readonly Vector2[] Nh65Points =
    {
        V(-760f, 390f),
        V(-420f, 314f),
        V(-120f, 247f),
        V(20f, 216f),
        MainGateJunction,
        V(260f, 162f),
        V(520f, 104f),
        V(820f, 36f),
        V(1110f, -29f),
        V(1420f, -99f),
    };

    private static readonly Vector2[] EntranceAvenue =
    {
        MainGateJunction,
        V(52f, 102f),
        V(12f, 23f),
    };

    private static readonly Vector2[] AcademicWestSpine =
    {
        V(0f, -23f),
        V(34f, -55f),
        V(34f, -155f),
    };

    private static readonly Vector2[] AcademicNorthBranch =
    {
        V(34f, -55f),
        V(125f, -52f),
        V(212f, -50f),
    };

    private static readonly Vector2[] AcademicEastBranch =
    {
        V(212f, -50f),
        V(216f, -158f),
    };

    private static readonly Vector2[] AcademicSouthBranch =
    {
        V(216f, -158f),
        V(120f, -158f),
        V(34f, -155f),
    };

    private static readonly Vector2[] MidCampusSpine =
    {
        V(34f, -155f),
        V(-8f, -166f),
        V(-28f, -258f),
        V(-49f, -349f),
    };

    private static readonly Vector2[] LowerCampusSpine =
    {
        V(-57f, -389f),
        V(-74f, -445f),
        V(-94f, -525f),
        V(-107f, -622f),
        V(-120f, -708f),
    };

    private static readonly Vector2[] HostelEastSpur =
    {
        V(-35f, -369f),
        V(62f, -369f),
    };

    private static readonly Vector2[] OffroadShortcut =
    {
        V(112f, -158f),
        V(100f, -200f),
        V(74f, -246f),
        V(48f, -290f),
        V(24f, -326f),
        V(10f, -346f),
    };

    private static readonly Vector2[] OvalApron =
    {
        V(-76f, -456f),
        V(-95f, -482f),
        V(-91f, -516f),
    };

    private static readonly Vector2 CricketCenter = V(-204f, -612f);
    private static readonly Vector2 TurfsCenter = V(-46f, -578f);
    private static readonly Vector2 FootballCenter = V(52f, -586f);
    private static readonly Vector2 OvalCenter = V(-38f, -481f);
    private static readonly Vector2 AmphitheaterPos = V(144f, 4f);
    private const float AmphitheaterYaw = 18f;

    private static Dictionary<string, Material> _mats;
    private static List<Vector2[]> _allRoadsForFlattening;
    private static List<Vector2> _intersections;

    private struct MedianSpot
    {
        public Vector2 Pos;
        public float YawDeg;
    }

    public static string Run()
    {
        EnsureDir(MatDir);
        EnsureDir(MeshDir);
        EnsureDir("Assets/_Project/Scenes");
        EnsureDir("Assets/_Project/Settings");

        // NOTE: HostelEastSpur is intentionally excluded so it drapes smoothly down the -5m hostel slope!
        _allRoadsForFlattening = new List<Vector2[]>
        {
            Nh65Points, EntranceAvenue, AcademicWestSpine, AcademicNorthBranch,
            AcademicEastBranch, AcademicSouthBranch, MidCampusSpine, LowerCampusSpine,
            OvalApron
        };

        _intersections = new List<Vector2>
        {
            MainGateJunction, Roundabout1Pos, Roundabout2Pos,
            V(34f, -55f), V(212f, -50f), V(216f, -158f), V(34f, -155f),
            V(-8f, -166f), V(-74f, -445f),
            V(-76f, -456f), V(-91f, -516f), V(-35f, -369f)
        };

        _mats = BuildAllMaterials();
        Material skyMat = BuildSkyboxMaterial();
        int remapped = RemapAllFbxMaterials();

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Transform rootEnv = new GameObject("Environment_Lighting").transform;
        Transform rootTerrain = new GameObject("Terrain_And_Roads").transform;
        Transform rootAcademic = new GameObject("Campus_Academic").transform;
        Transform rootHostels = new GameObject("Campus_Hostels_Dining").transform;
        Transform rootSports = new GameObject("Campus_Sports_League").transform;
        Transform rootOffroad = new GameObject("Campus_Offroad").transform;
        Transform rootHighway = new GameObject("Highway_NH65_Hyderabad").transform;
        Transform rootProps = new GameObject("Foliage_And_Props").transform;
        Transform rootVillage = new GameObject("Kamkole_Village").transform;
        Transform rootCams = new GameObject("Cameras").transform;

        BuildTerrain(rootTerrain);
        var (nh65Medians, parkwayMedians, campusMedians) = BuildDividedRoadsAndMarkings(rootTerrain);
        BuildOffroadTrack(rootOffroad);
        BuildCampusLawnsAndSports(rootSports, rootTerrain);

        PlaceCampusLandmarks(rootAcademic, rootHostels, rootSports, rootHighway);
        PopulateRoadMedians(nh65Medians, parkwayMedians, campusMedians, rootProps);
        PlaceDensityFoliageAndContext(rootProps, rootOffroad, rootHighway, rootVillage);

        ConfigureUrpAsset();
        SetupLightingAndVolume(rootEnv, rootCams, skyMat);

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        RegisterSceneInBuildSettings(ScenePath);

        string summary = $"WoxsenCampus v2 built. Scale={S}x, Remapped {remapped} FBX models, {_mats.Count} materials, saved {ScenePath}.";
        Debug.Log("[BuildWoxsenCampus] " + summary);
        return summary;
    }

    // -----------------------------------------------------------------------
    // 1. Palette Materials & Skybox
    // -----------------------------------------------------------------------
    private static Dictionary<string, Material> BuildAllMaterials()
    {
        var dict = new Dictionary<string, Material>();
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit")
                        ?? throw new InvalidOperationException("URP/Lit shader not found.");

        void Make(string name, Color col, float smoothness = 0.18f, float metallic = 0f, Color? emission = null)
        {
            string path = $"{MatDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(urpLit) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = urpLit;

            m.SetColor("_BaseColor", col);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value * 2.2f);
            }
            else m.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            dict[name] = m;
        }

        Make("Mat_RawConcrete",       WoxsenPalette.RawConcrete,       0.15f);
        Make("Mat_DarkConcrete",      WoxsenPalette.DarkConcrete,      0.15f);
        Make("Mat_WarmPlaster",       WoxsenPalette.WarmPlaster,       0.18f);
        Make("Mat_SteelCharcoal",     WoxsenPalette.SteelCharcoal,     0.48f, 0.72f);
        Make("Mat_BrushedMetal",      WoxsenPalette.BrushedMetal,      0.60f, 0.62f);
        Make("Mat_GlazingTeal",       WoxsenPalette.GlazingTeal,       0.84f, 0.25f);
        Make("Mat_WoxsenCoral",       WoxsenPalette.WoxsenCoral,       0.35f);
        Make("Mat_WaterTurquoise",    WoxsenPalette.WaterTurquoise,    0.88f, 0.08f);
        Make("Mat_TrackTerracotta",   WoxsenPalette.TrackTerracotta,   0.18f);
        Make("Mat_SolarDark",         WoxsenPalette.SolarDark,         0.80f, 0.55f);
        Make("Mat_FoliageDark",       WoxsenPalette.FoliageDark,       0.12f);
        Make("Mat_FoliageMid",        WoxsenPalette.FoliageMid,        0.14f);
        Make("Mat_HedgeLush",         WoxsenPalette.HedgeLush,         0.10f);
        Make("Mat_Bougainvillea",     WoxsenPalette.Bougainvillea,     0.22f);
        Make("Mat_BarkBrown",         WoxsenPalette.BarkBrown,         0.10f);
        Make("Mat_FlagSaffron",       WoxsenPalette.FlagSaffron,       0.32f);
        Make("Mat_SculptureLime",     WoxsenPalette.SculptureLime,     0.42f);
        Make("Mat_AsphaltRoad",       WoxsenPalette.AsphaltRoad,       0.16f);
        Make("Mat_HighwayAsphalt",    WoxsenPalette.HighwayAsphalt,    0.18f);
        Make("Mat_RoadLine",          WoxsenPalette.RoadLine,          0.22f);
        Make("Mat_AsphaltMedianCurb", WoxsenPalette.AsphaltMedianCurb, 0.16f);
        Make("Mat_DeccanEarth",       WoxsenPalette.DeccanEarth,       0.08f);
        Make("Mat_OffroadDirt",       WoxsenPalette.OffroadDirt,       0.08f);
        Make("Mat_GraniteRock",       WoxsenPalette.GraniteRock,       0.14f);
        Make("Mat_EmissiveWarm",      WoxsenPalette.EmissiveWarm,      0.65f, 0f, WoxsenPalette.EmissiveWarm);
        Make("Mat_SignGreen",         WoxsenPalette.SignGreen,         0.35f);
        Make("Mat_GoalWhite",         WoxsenPalette.GoalWhite,         0.38f);
        Make("Mat_EssarBlue",         WoxsenPalette.EssarBlue,         0.40f);
        Make("Mat_VillageOchre",      WoxsenPalette.VillageOchre,      0.14f);
        Make("Mat_VillageBlue",       WoxsenPalette.VillageBlue,       0.20f);
        Make("Mat_FieldOlive",        WoxsenPalette.FieldOlive,        0.10f);
        Make("Mat_FieldHarvest",      WoxsenPalette.FieldHarvest,      0.10f);
        Make("Mat_FieldDry",          WoxsenPalette.FieldDry,          0.10f);
        Make("Mat_CampusLawn",        WoxsenPalette.CampusLawn,        0.12f);
        Make("Mat_TurfDeep",          WoxsenPalette.TurfDeep,          0.16f);
        Make("Mat_TurfStripeAlt",     WoxsenPalette.TurfStripeAlt,     0.16f);
        Make("Mat_CricketOutfield",   WoxsenPalette.CricketOutfield,   0.14f);
        Make("Mat_CricketRing",       WoxsenPalette.CricketRing,       0.10f);
        Make("Mat_CourtBlue",         WoxsenPalette.CourtBlue,         0.24f);
        Make("Mat_CourtGreen",        WoxsenPalette.CourtGreen,        0.24f);

        string vcPath = $"{MatDir}/Mat_TerrainVertexColor.mat";
        Material vcMat = AssetDatabase.LoadAssetAtPath<Material>(vcPath);
        Shader vcShader = Shader.Find("Universal Render Pipeline/Particles/Simple Lit")
                          ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                          ?? urpLit;
        if (vcMat == null)
        {
            vcMat = new Material(vcShader) { name = "Mat_TerrainVertexColor" };
            AssetDatabase.CreateAsset(vcMat, vcPath);
        }
        else vcMat.shader = vcShader;
        vcMat.SetColor("_BaseColor", WoxsenPalette.GoalWhite);
        if (vcMat.HasProperty("_Smoothness")) vcMat.SetFloat("_Smoothness", 0.08f);
        EditorUtility.SetDirty(vcMat);
        dict["Mat_TerrainVertexColor"] = vcMat;

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static Material BuildSkyboxMaterial()
    {
        string path = $"{MatDir}/Woxsen_Skybox.mat";
        Shader skyShader = Shader.Find("Skybox/Procedural");
        Material sky = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (sky == null)
        {
            sky = new Material(skyShader) { name = "Woxsen_Skybox" };
            AssetDatabase.CreateAsset(sky, path);
        }
        else sky.shader = skyShader;
        sky.SetFloat("_SunDisk", 2f);
        sky.SetFloat("_SunSize", 0.032f);
        sky.SetFloat("_AtmosphereThickness", 0.72f);
        sky.SetColor("_SkyTint", WoxsenPalette.SkyTop);
        sky.SetColor("_GroundColor", WoxsenPalette.DeccanEarth);
        sky.SetFloat("_Exposure", 1.12f);
        EditorUtility.SetDirty(sky);
        return sky;
    }

    private static int RemapAllFbxMaterials()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsDir });
        int count = 0;
        foreach (string guid in guids)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (!assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
            var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null) continue;

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation = ModelImporterMaterialLocation.InPrefab;

            var objs = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            bool changed = false;
            foreach (var obj in objs)
            {
                if (obj is Material subMat && _mats.TryGetValue(subMat.name, out Material targetMat))
                {
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(subMat), targetMat);
                    changed = true;
                }
            }
            if (changed) importer.SaveAndReimport();
            count++;
        }
        return count;
    }

    // -----------------------------------------------------------------------
    // 2. Terrain Height & Faceted Ground Mesh (1.45x scale)
    // -----------------------------------------------------------------------
    private static float GetTerrainHeight(float x, float z)
    {
        Vector2 p = new Vector2(x, z);
        float minRoadDist = 9999f;
        foreach (var poly in _allRoadsForFlattening)
            minRoadDist = Mathf.Min(minRoadDist, DistToPolyline(p, poly));
        minRoadDist = Mathf.Min(minRoadDist, Vector2.Distance(p, Roundabout1Pos) - 37f);
        minRoadDist = Mathf.Min(minRoadDist, Vector2.Distance(p, Roundabout2Pos) - 29f);

        // Hostel Basin Decline: -5.0m drop across a smooth 20m slope away from the elevated main spine!
        float hostelZMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-410f, -455f, z))
                          * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-646f, -674f, z)));
        if (hostelZMask > 0.001f)
        {
            // Keep main spine & Roundabout #2 at Y=0 out to 12.5m, then smoothly decline over 20m (12.5 -> 32.5m)!
            float dSpine = Mathf.Min(
                DistToPolyline(p, MidCampusSpine),
                DistToPolyline(p, LowerCampusSpine));
            float dRound2 = Vector2.Distance(p, Roundabout2Pos) - 16f;
            float dFromMainRoad = Mathf.Min(dSpine, dRound2);
            float slopeMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12.5f, 32.5f, dFromMainRoad));

            // Taper smoothly back toward Y=0 outside the far east/west edges of the hostel terrace
            float outerXMask = (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(190f, 305f, x)))
                             * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-330f, -415f, x)));
            float drop = -5.0f * hostelZMask * slopeMask * outerXMask;
            if (drop < -0.001f)
                return drop;
        }

        // Flat campus & highway pads (excluding Hostel zone so the -5m decline stays intact!)
        if (x >= -30f * S && x <= 265f * S && z >= -170f * S && z <= 58f * S) return 0f;
        if (x >= -315f * S && x <= 155f * S && z >= -730f * S && z <= -465f * S) return 0f;
        if (x >= 1020f * S && x <= 1450f * S && z >= -180f * S && z <= 120f * S) return 0f;
        if (x >= -60f * S && x <= 280f * S && z >= 110f * S && z <= 290f * S) return 0f;
        if (minRoadDist < 22f) return 0f;

        // Offroad Deccan zone (scaled 1.45x)
        if (x >= -8f * S && x <= 235f * S && z >= -335f * S && z <= -165f * S)
        {
            float ux = x / S, uz = z / S;
            float edgeX = Mathf.Clamp01(Mathf.Min(ux + 8f, 235f - ux) / 28f);
            float edgeZ = Mathf.Clamp01(Mathf.Min(uz + 335f, -165f - uz) / 24f);
            float mask = edgeX * edgeZ;
            float wave = Mathf.Sin(ux * 0.045f) * Mathf.Cos(uz * 0.05f) * 2.2f
                       + Mathf.Sin((ux + uz) * 0.025f) * 1.4f;
            float mounds = Bump(ux, uz, 68f, -218f, 20f, 3.0f)
                         + Bump(ux, uz, 138f, -252f, 24f, 3.6f)
                         + Bump(ux, uz, 102f, -295f, 20f, 2.8f)
                         + Bump(ux, uz, 175f, -212f, 18f, 2.4f);
            float h = Mathf.Max(0f, (wave + 1.2f) * 0.85f + mounds) * mask;
            return h * Mathf.Clamp01((minRoadDist - 30f) / 20f);
        }

        // Surrounding Kamkole Deccan rolling hills
        float distCampus = Mathf.Max(0f, Mathf.Max(
            Mathf.Max(-300f * S - x, x - 300f * S),
            Mathf.Max(-750f * S - z, z - 300f * S)
        ));
        if (distCampus > 38f)
        {
            float rise = Mathf.Clamp01((distCampus - 38f) / 260f);
            float noise = Mathf.PerlinNoise(x * 0.0032f + 11.3f, z * 0.0032f + 7.1f);
            float ridge = Mathf.Sin(x * 0.0055f) * Mathf.Cos(z * 0.005f) * 0.5f + 0.5f;
            return (noise * 24f + ridge * 9f) * rise * Mathf.Clamp01((minRoadDist - 36f) / 56f);
        }
        return 0f;
    }

    private static float Bump(float x, float z, float cx, float cz, float r, float height)
    {
        float d = Vector2.Distance(new Vector2(x, z), new Vector2(cx, cz));
        if (d >= r) return 0f;
        float t = 1f - (d / r);
        return height * t * t * (3f - 2f * t);
    }

    private static Color GetTerrainColor(float x, float z)
    {
        float ux = x / S, uz = z / S;
        if (ux >= -10f && ux <= 228f && uz >= -332f && uz <= -166f)
            return WoxsenPalette.OffroadDirt;

        bool inCampus =
            (ux >= -25f && ux <= 245f && uz >= -170f && uz <= 52f) ||
            (ux >= -235f && ux <= 100f && uz >= -480f && uz <= -308f) ||
            (ux >= -305f && ux <= 145f && uz >= -725f && uz <= -455f);
        if (inCampus) return WoxsenPalette.CampusLawn;

        float angle = 0.21f;
        float rx = x * Mathf.Cos(angle) - z * Mathf.Sin(angle);
        float rz = x * Mathf.Sin(angle) + z * Mathf.Cos(angle);
        int cellX = Mathf.FloorToInt(rx / 105f);
        int cellZ = Mathf.FloorToInt(rz / 84f);
        int hash = Mathf.Abs(cellX * 73856093 ^ cellZ * 19349663) % 5;
        return hash switch
        {
            0 => WoxsenPalette.FieldOlive,
            1 => WoxsenPalette.FieldHarvest,
            2 => WoxsenPalette.FieldDry,
            3 => WoxsenPalette.DeccanEarth,
            _ => WoxsenPalette.FieldOlive,
        };
    }

    private static float[] BuildAxisCoords(float min, float max, float fineMin, float fineMax, float fineStep, float coarseStep)
    {
        var coords = new List<float>();
        for (float v = min; v < fineMin; v += coarseStep) coords.Add(v);
        for (float v = fineMin; v < fineMax; v += fineStep) coords.Add(v);
        for (float v = fineMax; v <= max; v += coarseStep) coords.Add(v);
        if (coords[coords.Count - 1] < max) coords.Add(max);
        return coords.ToArray();
    }

    private static void BuildTerrain(Transform parent)
    {
        // Adaptive grid: fine 8m cells inside core campus (silky 20m hostel slope!), 28m outside for WebGL perf
        float[] xs = BuildAxisCoords(TerrainMinX, TerrainMaxX, -460f, 420f, 8f, 28f);
        float[] zs = BuildAxisCoords(TerrainMinZ, TerrainMaxZ, -1120f, 440f, 8f, 28f);
        int nx = xs.Length - 1;
        int nz = zs.Length - 1;

        var verts = new List<Vector3>(nx * nz * 6);
        var cols = new List<Color>(nx * nz * 6);
        var tris = new List<int>(nx * nz * 6);

        Vector3[,] grid = new Vector3[nx + 1, nz + 1];
        for (int ix = 0; ix <= nx; ix++)
        {
            float x = xs[ix];
            for (int iz = 0; iz <= nz; iz++)
            {
                float z = zs[iz];
                grid[ix, iz] = new Vector3(x, GetTerrainHeight(x, z), z);
            }
        }

        for (int ix = 0; ix < nx; ix++)
        {
            for (int iz = 0; iz < nz; iz++)
            {
                Vector3 v00 = grid[ix, iz];
                Vector3 v10 = grid[ix + 1, iz];
                Vector3 v01 = grid[ix, iz + 1];
                Vector3 v11 = grid[ix + 1, iz + 1];
                Vector3 c1 = (v00 + v01 + v11) / 3f;
                Vector3 c2 = (v00 + v11 + v10) / 3f;
                if (!InsideAmphitheaterCutout(c1.x, c1.z))
                    AddFlatTri(verts, cols, tris, v00, v01, v11, GetTerrainColor(c1.x, c1.z));
                if (!InsideAmphitheaterCutout(c2.x, c2.z))
                    AddFlatTri(verts, cols, tris, v00, v11, v10, GetTerrainColor(c2.x, c2.z));
            }
        }

        Mesh m = new Mesh { name = "Woxsen_GroundMesh", indexFormat = IndexFormat.UInt32 };
        m.SetVertices(verts);
        m.SetColors(cols);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        SaveMeshAsset(m, $"{MeshDir}/Woxsen_GroundMesh.asset");

        var go = new GameObject("Woxsen_Ground");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        go.AddComponent<MeshRenderer>().sharedMaterial = _mats["Mat_TerrainVertexColor"];
        go.AddComponent<MeshCollider>().sharedMesh = m;
    }

    private static bool InsideAmphitheaterCutout(float x, float z)
    {
        float dx = x - AmphitheaterPos.x;
        float dz = z - AmphitheaterPos.y;
        float rad = -AmphitheaterYaw * Mathf.Deg2Rad;
        float lx = dx * Mathf.Cos(rad) - dz * Mathf.Sin(rad);
        float lz = dx * Mathf.Sin(rad) + dz * Mathf.Cos(rad);
        // Slightly larger than pit inner ellipse (38.2 x 29.6) while staying well inside collar skirt (55 x 44)
        float rx = 44.0f, rz = 35.0f;
        return (lx * lx) / (rx * rx) + (lz * lz) / (rz * rz) < 1.0f;
    }

    private static void AddFlatTri(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        int i = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c);
        cols.Add(col); cols.Add(col); cols.Add(col);
        tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
    }

    // -----------------------------------------------------------------------
    // 3. 2-Lane Divided Boulevards with Landscaped Bush Medians
    // -----------------------------------------------------------------------
    private static (List<MedianSpot> nh65, List<MedianSpot> parkway, List<MedianSpot> campus) BuildDividedRoadsAndMarkings(Transform parent)
    {
        var roadBuilder = new MeshBuilder();
        var hwyBuilder = new MeshBuilder();
        var curbBuilder = new MeshBuilder();
        var medianLawnBuilder = new MeshBuilder();
        var lineBuilder = new MeshBuilder();

        var nh65Medians = new List<MedianSpot>();
        var parkwayMedians = new List<MedianSpot>();
        var campusMedians = new List<MedianSpot>();

        const float yRoad = 0.14f;
        const float yLine = 0.19f;
        const float yMedianGrass = 0.30f;
        const float yCurbTop = 0.34f;

        // NH-65 4-lane divided highway: two 15.0m carriageways + 3.2m bush median (total 33.2m for multiplayer!)
        AddDividedBoulevard(hwyBuilder, curbBuilder, medianLawnBuilder, lineBuilder,
            Nh65Points, laneWidth: 15.0f, medianWidth: 3.2f, yRoad, yCurbTop, yMedianGrass, yLine,
            sampleStep: 18f, spacing: 15f, hasDoubleLaneDash: true, nh65Medians);

        // Main Entrance Parkway (Main Gate -> Roundabout #1): two 10.5m carriageways + 13.0m lush green median (total 34m!)
        AddDividedBoulevard(roadBuilder, curbBuilder, medianLawnBuilder, lineBuilder,
            EntranceAvenue, laneWidth: 10.5f, medianWidth: 13.0f, yRoad, yCurbTop, yMedianGrass, yLine,
            sampleStep: 10f, spacing: 12f, hasDoubleLaneDash: true, parkwayMedians);

        // Roundabout #1 (Main Gate Fountain — wider 19m drivable ring!)
        AddRing(roadBuilder, Roundabout1Pos, 17.5f, 36.5f, 36, yRoad);
        AddRing(curbBuilder, Roundabout1Pos, 16.5f, 17.7f, 36, yCurbTop);
        AddDisc(medianLawnBuilder, Roundabout1Pos, 16.6f, 32, yMedianGrass);
        AddRing(lineBuilder, Roundabout1Pos, 26.8f, 27.2f, 36, yLine);

        // Primary 2-lane divided campus boulevards: two 9.0m carriageways + 3.0m raised bush median (total 21.0m!)
        Vector2[][] primaryRoads = { AcademicWestSpine, AcademicNorthBranch, AcademicEastBranch, AcademicSouthBranch, MidCampusSpine, LowerCampusSpine };
        foreach (var r in primaryRoads)
        {
            AddDividedBoulevard(roadBuilder, curbBuilder, medianLawnBuilder, lineBuilder,
                r, laneWidth: 9.0f, medianWidth: 3.0f, yRoad, yCurbTop, yMedianGrass, yLine,
                sampleStep: 8f, spacing: 10.5f, hasDoubleLaneDash: false, campusMedians);
        }

        // Sloped East Hostel Spur — draped smoothly down the -5m / 20m hostel decline!
        var spurRoad = new MeshBuilder();
        var spurLines = new MeshBuilder();
        AddTerrainDrapedRibbon(spurRoad, HostelEastSpur, 13.5f, 0.14f, 2.5f);
        AddTerrainDrapedDashedLine(spurLines, HostelEastSpur, 0.26f, 0.19f, 4f, 4f, 2.5f);
        CreateMeshGO("Woxsen_CampusRoads_SlopedSpur", spurRoad.ToMesh("Woxsen_SlopedHostelSpur"), _mats["Mat_AsphaltRoad"], parent, true);
        CreateMeshGO("Woxsen_SlopedSpurMarkings", spurLines.ToMesh("Woxsen_SlopedSpurMarkings"), _mats["Mat_RoadLine"], parent, false);

        // Secondary Oval Apron (widened to 12.0m)
        AddRibbon(roadBuilder, OvalApron, 12.0f, yRoad, 6f);
        AddOffsetDashedLine(lineBuilder, OvalApron, 0f, 0.24f, yLine, 3.5f, 3.5f);

        // Roundabout #2 (Road Fountain overlooking the -5m Hostel decline — wider 15.5m ring!)
        AddRing(roadBuilder, Roundabout2Pos, 13.5f, 29.0f, 32, yRoad);
        AddRing(curbBuilder, Roundabout2Pos, 12.6f, 13.7f, 32, yCurbTop);
        AddDisc(medianLawnBuilder, Roundabout2Pos, 12.7f, 28, yMedianGrass);
        AddRing(lineBuilder, Roundabout2Pos, 21.1f, 21.5f, 32, yLine);

        CreateMeshGO("NH65_Highway", hwyBuilder.ToMesh("Woxsen_NH65"), _mats["Mat_HighwayAsphalt"], parent, true);
        CreateMeshGO("Woxsen_CampusRoads", roadBuilder.ToMesh("Woxsen_CampusRoads"), _mats["Mat_AsphaltRoad"], parent, true);
        CreateMeshGO("Woxsen_RoadMedianCurbs", curbBuilder.ToMesh("Woxsen_RoadCurbs"), _mats["Mat_AsphaltMedianCurb"], parent, true);
        CreateMeshGO("Woxsen_RoadMedianLawns", medianLawnBuilder.ToMesh("Woxsen_MedianLawns"), _mats["Mat_CampusLawn"], parent, false);
        CreateMeshGO("Woxsen_RoadMarkings", lineBuilder.ToMesh("Woxsen_RoadMarkings"), _mats["Mat_RoadLine"], parent, false);

        return (nh65Medians, parkwayMedians, campusMedians);
    }

    private static void AddDividedBoulevard(
        MeshBuilder road, MeshBuilder curb, MeshBuilder lawn, MeshBuilder line,
        Vector2[] pts, float laneWidth, float medianWidth,
        float yRoad, float yCurb, float yLawn, float yLine,
        float sampleStep, float spacing, bool hasDoubleLaneDash,
        List<MedianSpot> medianOut)
    {
        float halfMed = medianWidth * 0.5f;
        float offsetCenter = halfMed + laneWidth * 0.5f;
        float outerEdgeOffset = halfMed + laneWidth - 0.45f;

        // Left & right carriageways
        AddRibbon(road, OffsetPolyline(pts, -offsetCenter), laneWidth, yRoad, sampleStep);
        AddRibbon(road, OffsetPolyline(pts, +offsetCenter), laneWidth, yRoad, sampleStep);

        // Raised concrete median edges + green planted top strip
        AddRibbon(curb, OffsetPolyline(pts, -(halfMed + 0.25f)), 0.55f, yCurb, sampleStep);
        AddRibbon(curb, OffsetPolyline(pts, +(halfMed + 0.25f)), 0.55f, yCurb, sampleStep);
        AddRibbon(lawn, pts, medianWidth, yLawn, sampleStep);

        // White lane markings
        AddOffsetSolidLine(line, pts, -outerEdgeOffset, 0.24f, yLine);
        AddOffsetSolidLine(line, pts, +outerEdgeOffset, 0.24f, yLine);
        AddOffsetSolidLine(line, pts, -(halfMed + 0.7f), 0.20f, yLine);
        AddOffsetSolidLine(line, pts, +(halfMed + 0.7f), 0.20f, yLine);
        if (hasDoubleLaneDash)
        {
            AddOffsetDashedLine(line, pts, -offsetCenter, 0.26f, yLine, 6f, 6f);
            AddOffsetDashedLine(line, pts, +offsetCenter, 0.26f, yLine, 6f, 6f);
        }

        // Collect evenly spaced points along median for bushes/hedges/lamps (skip near intersections!)
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            float segLen = Vector2.Distance(a, b);
            Vector2 dir = (b - a).normalized;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            for (float d = 18f; d < segLen - 18f; d += spacing)
            {
                Vector2 p = a + dir * d;
                bool nearInter = _intersections.Any(inter => Vector2.Distance(p, inter) < 34f);
                if (nearInter) continue;
                if (DistToPolyline(p, OvalApron) < 10f) continue;
                if (DistToPolyline(p, HostelEastSpur) < 11f) continue;
                if (Vector2.Distance(p, MainGatePos) < 14f) continue;
                medianOut.Add(new MedianSpot { Pos = p, YawDeg = yaw });
            }
        }
    }

    private static void BuildOffroadTrack(Transform offroadParent)
    {
        var dirtTrack = new MeshBuilder();
        var samples = SamplePolyline(OffroadShortcut, 2.5f);
        float halfW = 5.4f;
        for (int i = 0; i < samples.Count - 1; i++)
        {
            Vector2 a = samples[i], b = samples[i + 1];
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x) * halfW;
            Vector3 aL = new Vector3(a.x - perp.x, GetTerrainHeight(a.x - perp.x, a.y - perp.y) + 0.28f, a.y - perp.y);
            Vector3 aR = new Vector3(a.x + perp.x, GetTerrainHeight(a.x + perp.x, a.y + perp.y) + 0.28f, a.y + perp.y);
            Vector3 bL = new Vector3(b.x - perp.x, GetTerrainHeight(b.x - perp.x, b.y - perp.y) + 0.28f, b.y - perp.y);
            Vector3 bR = new Vector3(b.x + perp.x, GetTerrainHeight(b.x + perp.x, b.y + perp.y) + 0.28f, b.y + perp.y);
            dirtTrack.AddQuad(aL, aR, bR, bL);
        }
        CreateMeshGO("Offroad_DirtShortcut", dirtTrack.ToMesh("Woxsen_OffroadTrack"), _mats["Mat_DeccanEarth"], offroadParent, false);
    }

    // -----------------------------------------------------------------------
    // 4. Lawns & The League Sports Complexes (1.45x scale)
    // -----------------------------------------------------------------------
    private static void BuildCampusLawnsAndSports(Transform sportsParent, Transform terrainParent)
    {
        var lawnBuilder = new MeshBuilder();
        // Academic quad lawn between west spine & Admin Block + Arrival Mound Lawn
        AddRect(lawnBuilder, V(56f, -104f), new Vector2(40f, 108f), 0.05f, 0f);
        AddRect(lawnBuilder, V(60f, -20f), new Vector2(64f, 68f), 0.06f, 0f);

        // Paved Arrival Promenade (leading from Roundabout #1 east road into Admin glass atrium!)
        var plazaBuilder = new MeshBuilder();
        var plazaAccent = new MeshBuilder();
        AddRect(plazaBuilder, V(94f, -18f), new Vector2(28f, 74f), 0.08f, 0f);
        AddRect(plazaAccent, V(94f, -18f), new Vector2(10f, 74f), 0.10f, 0f);
        // Pedestrian courtyard walkways linking Admin -> VGC Library -> Ink & Water -> Kiran Bedi Hall
        AddRect(plazaBuilder, V(118f, -110f), new Vector2(130f, 12f), 0.07f, 0f);
        AddRect(plazaBuilder, V(172f, -110f), new Vector2(14f, 68f), 0.07f, 0f);
        // Courtyard walkway on the -5m East Hostel terrace connecting the 15F Towers cleanly!
        var hostelWalk = new MeshBuilder();
        AddRect(hostelWalk, V(28f, -382f), new Vector2(16f, 130f), -4.92f, 0f);
        CreateMeshGO("Campus_HostelWalkway", hostelWalk.ToMesh("Woxsen_HostelWalkway"), _mats["Mat_RawConcrete"], terrainParent, true);
        // Walkway linking 3F Oval <-> Turfs (on Y=0 sports terrace)
        AddRect(plazaBuilder, V(-42f, -505f), new Vector2(36f, 10f), 0.07f, 0f);
        CreateMeshGO("Campus_ArrivalPromenade", plazaBuilder.ToMesh("Woxsen_Promenades"), _mats["Mat_RawConcrete"], terrainParent, true);
        CreateMeshGO("Campus_PromenadeBands", plazaAccent.ToMesh("Woxsen_PromenadeBands"), _mats["Mat_DarkConcrete"], terrainParent, false);

        // Street-level zebra crosswalks & parking lot bays (widened for multiplayer roads!)
        var detailLines = new MeshBuilder();
        AddCrosswalk(detailLines, V(26f, -55f), 90f, 21f, 4.5f, 0.21f);
        AddCrosswalk(detailLines, V(34f, -142f), 0f, 21f, 4.5f, 0.21f);
        AddCrosswalk(detailLines, V(-48f, -338f), 12f, 21f, 4.5f, 0.21f);
        AddCrosswalk(detailLines, V(-72f, -448f), 14f, 21f, 4.5f, 0.21f);
        AddCrosswalk(detailLines, V(72f, 138f), -26f, 34f, 5.0f, 0.21f);
        // Parking stall bays beside Main Gate & Academic West Quad
        for (int s = 0; s < 8; s++)
            AddRect(detailLines, V(128f + s * 3.8f, 142f), new Vector2(0.28f, 7.2f), 0.16f, 26f);
        for (int s = 0; s < 10; s++)
            AddRect(detailLines, V(46f, -72f - s * 4.5f), new Vector2(6.8f, 0.28f), 0.16f, 0f);
        CreateMeshGO("Campus_StreetMarkings", detailLines.ToMesh("Woxsen_StreetMarkings"), _mats["Mat_RoadLine"], terrainParent, false);

        // 1) CRICKET STADIUM
        var cRing = new MeshBuilder();
        var cGrass = new MeshBuilder();
        var cPitch = new MeshBuilder();
        var cLines = new MeshBuilder();
        AddDisc(cRing, CricketCenter, 76f * S, 40, 0.06f);
        AddDisc(cGrass, CricketCenter, 66f * S, 40, 0.10f);
        AddRing(cLines, CricketCenter, 58.6f * S, 59.4f * S, 40, 0.14f);
        AddRing(cLines, CricketCenter, 27.1f * S, 27.5f * S, 32, 0.14f);
        AddRect(cPitch, CricketCenter, new Vector2(4.2f, 28f), 0.14f, 0f);

        // 2) THE LEAGUE TURFS (2 cols x 4 rows)
        var turfBase = new MeshBuilder();
        var courtBlue = new MeshBuilder();
        var courtGreen = new MeshBuilder();
        var courtTerra = new MeshBuilder();
        var turfDeep = new MeshBuilder();
        AddRect(turfBase, TurfsCenter, new Vector2(58f * S, 136f * S), 0.05f, 0f);

        float[] colX = { TurfsCenter.x - 14f * S, TurfsCenter.x + 14f * S };
        float startZ = TurfsCenter.y + 47f * S;
        for (int row = 0; row < 4; row++)
        {
            float cz = startZ - row * 31.5f * S;
            for (int col = 0; col < 2; col++)
            {
                Vector2 c = new Vector2(colX[col], cz);
                MeshBuilder target = row switch
                {
                    0 => courtBlue,
                    1 => courtGreen,
                    2 => courtTerra,
                    _ => turfDeep,
                };
                AddRect(target, c, new Vector2(22.5f * S, 26.5f * S), 0.10f, 0f);
                AddRectOutline(cLines, c, 21.5f * S, 25.5f * S, 0.48f, 0.14f);
                AddRect(cLines, c, new Vector2(21.5f * S, 0.42f), 0.14f, 0f);
            }
        }

        // 3) FOOTBALL & ATHLETICS STADIUM
        var fbTrack = new MeshBuilder();
        var fbGrassA = new MeshBuilder();
        var fbGrassB = new MeshBuilder();
        AddStadiumShape(fbTrack, FootballCenter, 44f * S, 52f * S, 0.06f, 30);
        int stripes = 10;
        float pitchW = 64f * S, pitchL = 102f * S;
        float stripeL = pitchL / stripes;
        for (int s = 0; s < stripes; s++)
        {
            float sz = FootballCenter.y - pitchL * 0.5f + (s + 0.5f) * stripeL;
            AddRect(s % 2 == 0 ? fbGrassA : fbGrassB, new Vector2(FootballCenter.x, sz), new Vector2(pitchW, stripeL), 0.10f, 0f);
        }
        AddRectOutline(cLines, FootballCenter, pitchW - 1.0f, pitchL - 1.0f, 0.55f, 0.14f);
        AddRect(cLines, FootballCenter, new Vector2(pitchW - 1.0f, 0.48f), 0.14f, 0f);
        AddRing(cLines, FootballCenter, 8.8f * S, 9.2f * S, 30, 0.14f);
        AddRectOutline(cLines, new Vector2(FootballCenter.x, FootballCenter.y + 42f * S), 32f * S, 16f * S, 0.48f, 0.14f);
        AddRectOutline(cLines, new Vector2(FootballCenter.x, FootballCenter.y - 42f * S), 32f * S, 16f * S, 0.48f, 0.14f);

        CreateMeshGO("Campus_Lawns", lawnBuilder.ToMesh("Woxsen_Lawns"), _mats["Mat_CampusLawn"], terrainParent, false);
        CreateMeshGO("Cricket_OuterRing", cRing.ToMesh("Woxsen_CricketRing"), _mats["Mat_CricketRing"], sportsParent, true);
        CreateMeshGO("Cricket_Outfield", cGrass.ToMesh("Woxsen_CricketGrass"), _mats["Mat_CricketOutfield"], sportsParent, true);
        CreateMeshGO("Cricket_Pitch", cPitch.ToMesh("Woxsen_CricketPitch"), _mats["Mat_DeccanEarth"], sportsParent, true);
        CreateMeshGO("Turfs_BasePad", turfBase.ToMesh("Woxsen_TurfBase"), _mats["Mat_DarkConcrete"], sportsParent, true);
        CreateMeshGO("Turfs_TennisBlue", courtBlue.ToMesh("Woxsen_CourtBlue"), _mats["Mat_CourtBlue"], sportsParent, true);
        CreateMeshGO("Turfs_TennisGreen", courtGreen.ToMesh("Woxsen_CourtGreen"), _mats["Mat_CourtGreen"], sportsParent, true);
        CreateMeshGO("Turfs_BasketballTerra", courtTerra.ToMesh("Woxsen_CourtTerra"), _mats["Mat_TrackTerracotta"], sportsParent, true);
        CreateMeshGO("Turfs_FutsalDeep", turfDeep.ToMesh("Woxsen_TurfDeep"), _mats["Mat_TurfDeep"], sportsParent, true);
        CreateMeshGO("Football_TrackOval", fbTrack.ToMesh("Woxsen_FootballTrack"), _mats["Mat_TrackTerracotta"], sportsParent, true);
        CreateMeshGO("Football_PitchStripeA", fbGrassA.ToMesh("Woxsen_FootballGrassA"), _mats["Mat_TurfDeep"], sportsParent, true);
        CreateMeshGO("Football_PitchStripeB", fbGrassB.ToMesh("Woxsen_FootballGrassB"), _mats["Mat_TurfStripeAlt"], sportsParent, true);
        CreateMeshGO("Sports_WhiteLines", cLines.ToMesh("Woxsen_SportsLines"), _mats["Mat_RoadLine"], sportsParent, false);
    }

    // -----------------------------------------------------------------------
    // 5. Hero Landmarks (15F Hostel Towers, 3F Oval, Airport-Hangar Admin!)
    // -----------------------------------------------------------------------
    private static void PlaceCampusLandmarks(Transform academic, Transform hostels, Transform sports, Transform highway)
    {
        // Grand Main Gate framing the 2-lane landscaped Entrance Parkway (exact centerline & heading!)
        Vector2 gateDir = (V(52f, 102f) - MainGateJunction).normalized;
        float gateYaw = Mathf.Atan2(gateDir.x, gateDir.y) * Mathf.Rad2Deg;
        PlaceFbx("Woxsen_MainGate", "MainGate_Entrance", MainGatePos, gateYaw, highway, true);

        // Roundabout Fountains
        PlaceFbx("Woxsen_Fountain", "Fountain_1_MainRoundabout", Roundabout1Pos, 0f, academic, true);
        PlaceFbx("Woxsen_Fountain", "Fountain_2_HostelRoad", Roundabout2Pos, 0f, hostels, true);

        // TRUE SUNKEN Grass-and-Concrete Amphitheater NE of Roundabout #1 (rim Y=0 -> stage Y=-5.4m!)
        PlaceFbx("Woxsen_Amphitheater", "Woxsen_Amphitheater", AmphitheaterPos, AmphitheaterYaw, academic, true);

        // Photo-Accurate Brutalist Glass-and-Tilted-Oval Admin Block (faces North toward Promenade & Mound Lawn!)
        PlaceFbx("Woxsen_AdminBlock", "AdminBlock", V(114f, -86f), 0f, academic, true);

        // Arrival Mound Lawn (Photo 2!): 6 flat-topped grass mounds, 7 international flagpoles & colorful head sculptures
        var moundSpecs = new (Vector2 pos, float yaw, float sx, float sy)[]
        {
            (V(52f, -16f), 12f, 1.15f, 1.15f),
            (V(68f, -28f), -25f, 1.35f, 1.30f),
            (V(48f, -34f), 40f, 0.95f, 0.95f),
            (V(70f, -8f), 18f, 1.05f, 0.90f),
            (V(54f, -35f), -10f, 0.85f, 0.85f),
            (V(72f, -34f), 32f, 1.10f, 1.05f),
        };
        for (int i = 0; i < moundSpecs.Length; i++)
        {
            var ms = moundSpecs[i];
            var mgo = PlaceFbx("Woxsen_GrassMound", $"Arrival_GrassMound_{i + 1}", ms.pos, ms.yaw, academic, true);
            if (mgo != null) mgo.transform.localScale = new Vector3(ms.sx, ms.sy, ms.sx);
        }
        // Row of 7 international flagpoles lining the NW corner of the Mound Lawn
        PlaceFbx("Woxsen_FlagpoleRow", "Arrival_Flagpoles", V(40f, 2f), -35f, academic, false);
        // Colorful iconic Woxsen lawn head sculptures
        PlaceFbx("Woxsen_Sculpture_Green", "Sculpture_Green_1", V(50f, -4f), -20f, academic, true, 1.2f);
        PlaceFbx("Woxsen_Sculpture_Coral", "Sculpture_Coral_1", V(62f, -10f), 15f, academic, true, 1.1f);
        PlaceFbx("Woxsen_Sculpture_Dark",  "Sculpture_Dark_1",  V(76f, -18f), -12f, academic, true, 1.25f);
        PlaceFbx("Woxsen_Sculpture_Green", "Sculpture_Green_2", V(56f, -26f), 28f, academic, true, 1.15f);
        PlaceFbx("Woxsen_Sculpture_Dark",  "Sculpture_Dark_2",  V(46f, -22f), -8f, academic, true, 1.15f);

        // Modern concrete planter benches lining Arrival Promenade (stops cleanly north of AcademicNorthBranch!)
        for (int i = 0; i < 3; i++)
        {
            float z = -8f - i * 16f;
            PlaceFbx("Woxsen_PlanterBench", $"PromenadeBenchL_{i}", V(82f, z), 90f, academic, true);
            PlaceFbx("Woxsen_PlanterBench", $"PromenadeBenchR_{i}", V(106f, z), -90f, academic, true);
        }

        // Vithal Gandhi Centre (Library) + Ink & Water + Kiran Bedi Hall (shifted slightly east for widened boulevard!)
        PlaceFbx("Woxsen_Library_VGC", "VithalGandhiCentre_Library", V(116f, -128f), 0f, academic, true);
        PlaceFbx("Woxsen_InkAndWater", "Ink_And_Water", V(176f, -138f), 0f, academic, true);
        PlaceFbx("Woxsen_KiranBediHall", "KiranBediHall", V(244f, -94f), -90f, academic, true);

        // West Cluster: Blue Embers poolside cafe + 3 Mid-Rise (6F) Hostels (set back on -5.0m terrace!)
        PlaceFbx("Woxsen_BlueEmbers", "BlueEmbers_Poolside", V(-148f, -366f), 90f, hostels, true);
        PlaceFbx("Woxsen_HostelMidRise", "Hostel_West_North", V(-200f, -330f), 0f, hostels, true);
        PlaceFbx("Woxsen_HostelMidRise", "Hostel_West_Mid", V(-200f, -396f), 180f, hostels, true);
        PlaceFbx("Woxsen_HostelMidRise", "Hostel_West_South", V(-144f, -422f), 0f, hostels, true);

        // East Cluster: FIVE massive 15-Floor Staggered Twin-Wing Hostel Towers (~20m+ from road, seated at Y = -5.0m!)
        PlaceFbx("Woxsen_HostelTower15F", "Hostel_East_Tower_1", V(14f, -328f), 180f, hostels, true);
        PlaceFbx("Woxsen_HostelTower15F", "Hostel_East_Tower_2", V(34f, -386f), 0f, hostels, true);
        PlaceFbx("Woxsen_HostelTower15F", "Hostel_East_Tower_3", V(56f, -434f), 180f, hostels, true);
        PlaceFbx("Woxsen_HostelTower15F", "Hostel_East_Tower_4", V(12f, -424f), 0f, hostels, true);
        PlaceFbx("Woxsen_HostelTower15F", "Hostel_East_Tower_5", V(76f, -436f), 180f, hostels, true);

        // 3-Floor The Oval (Cafe) — iconic Golden-Ratio hub
        PlaceFbx("Woxsen_OvalCafe", "TheOval_Cafe", OvalCenter, -12f, hostels, true);

        // Campus Gazebos for architectural shade plazas
        PlaceFbx("Woxsen_Gazebo", "Gazebo_AcademicQuad", V(62f, -104f), 15f, academic, true);
        PlaceFbx("Woxsen_Gazebo", "Gazebo_HostelPlaza", V(-26f, -408f), 0f, hostels, true);
        PlaceFbx("Woxsen_Gazebo", "Gazebo_OvalLawn", V(-4f, -482f), 25f, hostels, true);
        PlaceFbx("Woxsen_Gazebo", "Gazebo_LeagueEntry", V(-118f, -518f), 0f, sports, true);

        // The League Sports Complex & SportX
        PlaceFbx("Woxsen_SportX", "SportX_IndoorStadium", V(-46f, -674f), 0f, sports, true);
        PlaceFbx("Woxsen_CricketPavilion", "Cricket_Pavilion", V(-204f, -700f), 0f, sports, true);
        PlaceFbx("Woxsen_Goalpost", "Goalpost_North", new Vector2(FootballCenter.x, FootballCenter.y + 50f * S), 0f, sports, false);
        PlaceFbx("Woxsen_Goalpost", "Goalpost_South", new Vector2(FootballCenter.x, FootballCenter.y - 50f * S), 180f, sports, false);

        Vector2[] floodlights =
        {
            CricketCenter + new Vector2(-64f * S, 56f * S),
            CricketCenter + new Vector2(64f * S, 56f * S),
            CricketCenter + new Vector2(-64f * S, -56f * S),
            CricketCenter + new Vector2(64f * S, -56f * S),
            FootballCenter + new Vector2(-60f * S, 78f * S),
            FootballCenter + new Vector2(60f * S, 78f * S),
            FootballCenter + new Vector2(-60f * S, -78f * S),
            FootballCenter + new Vector2(60f * S, -78f * S),
        };
        for (int i = 0; i < floodlights.Length; i++)
        {
            Vector2 c = i < 4 ? CricketCenter : FootballCenter;
            Vector2 toC = c - floodlights[i];
            PlaceFbx("Woxsen_Floodlight", $"Floodlight_{i + 1}", floodlights[i], Mathf.Atan2(toC.x, toC.y) * Mathf.Rad2Deg, sports, false);
        }

        // NH-65 Highway landmarks
        const float hwyYaw = 102.7f;
        PlaceFbx("Highway_Dhaba", "AmrikSingh_PunjabiDhaba", V(14f, 250f), hwyYaw + 90f, highway, true);
        PlaceFbx("Highway_PetrolBunk", "Essar_PetrolBunk", V(202f, 140f), hwyYaw - 90f, highway, true);
        PlaceFbx("Highway_Dhaba", "ZamZam_BiryaniHotel", V(448f, 158f), hwyYaw + 90f, highway, true);
        PlaceFbx("Highway_Dhaba", "Kamkole_HighwayDhaba", V(725f, 94f), hwyYaw + 90f, highway, true);

        Vector2 gWest = SamplePolylineAtX(Nh65Points, -120f * S, out float gWestYaw);
        Vector2 gEast = SamplePolylineAtX(Nh65Points, 310f * S, out float gEastYaw);
        Vector2 gMid  = SamplePolylineAtX(Nh65Points, 760f * S, out float gMidYaw);
        Vector2 gwPos = SamplePolylineAtX(Nh65Points, 1190f * S, out float gwYaw);
        PlaceFbx("Highway_Gantry", "Gantry_WestApproach", gWest, gWestYaw, highway, false, 1.18f);
        PlaceFbx("Highway_Gantry", "Gantry_EastExit", gEast, gEastYaw, highway, false, 1.18f);
        PlaceFbx("Highway_Gantry", "Gantry_MidHighway", gMid, gMidYaw, highway, false, 1.18f);

        PlaceFbx("Hyderabad_Gateway", "Hyderabad_City_Gateway", gwPos, gwYaw, highway, true, 1.08f);
    }

    // -----------------------------------------------------------------------
    // 6. Populate Road Medians with Bushes, Flowering Shrubs, Palms & Lamps
    // -----------------------------------------------------------------------
    private static void PopulateRoadMedians(List<MedianSpot> nh65, List<MedianSpot> parkway, List<MedianSpot> campus, Transform props)
    {
        // NH-65 highway median: dense lush hedges + flowering bougainvillea + double-arm streetlamps (strictly inside 3.2m median!)
        for (int i = 0; i < nh65.Count; i++)
        {
            var s = nh65[i];
            if (i % 3 == 0)
                PlaceFbx("Woxsen_StreetLamp", $"HwyLamp_{i}", s.Pos, s.YawDeg + 90f, props, false);
            else if (i % 2 == 0)
            {
                var h = PlaceFbx("Woxsen_BushHedge", $"HwyHedge_{i}", s.Pos, s.YawDeg + 90f, props, false, 1.0f);
                if (h != null) h.transform.localScale = new Vector3(1.05f, 0.95f, 0.68f);
            }
            else
                PlaceFbx("Woxsen_FloweringBush", $"HwyFlower_{i}", s.Pos, s.YawDeg, props, false, 0.60f);
        }

        // Main Entrance Parkway wide green median: double rows of hedges, flowering bushes, palms & cypresses!
        for (int i = 0; i < parkway.Count; i++)
        {
            var s = parkway[i];
            float rad = s.YawDeg * Mathf.Deg2Rad;
            Vector2 perp = new Vector2(-Mathf.Cos(rad), Mathf.Sin(rad));
            var hL = PlaceFbx("Woxsen_BushHedge", $"PkwyHedgeL_{i}", s.Pos - perp * 3.8f, s.YawDeg + 90f, props, false, 1.0f);
            if (hL != null) hL.transform.localScale = new Vector3(1.0f, 0.95f, 0.78f);
            var hR = PlaceFbx("Woxsen_BushHedge", $"PkwyHedgeR_{i}", s.Pos + perp * 3.8f, s.YawDeg + 90f, props, false, 1.0f);
            if (hR != null) hR.transform.localScale = new Vector3(1.0f, 0.95f, 0.78f);
            if (i % 2 == 0)
            {
                PlaceFbx("Woxsen_Tree_Palm", $"PkwyPalm_{i}", s.Pos, (i * 47f) % 360f, props, false, 1.05f);
            }
            else
            {
                PlaceFbx("Woxsen_FloweringBush", $"PkwyFlower_{i}", s.Pos, (i * 73f) % 360f, props, false, 1.15f);
                PlaceFbx("Woxsen_StreetLamp", $"PkwyLamp_{i}", s.Pos + perp * 1.6f, s.YawDeg + 90f, props, false);
            }
        }

        // Primary 2-lane campus roads: continuous green bush median + rhythmic flowering shrubs & lamps (strictly inside 3.0m median!)
        for (int i = 0; i < campus.Count; i++)
        {
            var s = campus[i];
            if (i % 4 == 0)
                PlaceFbx("Woxsen_StreetLamp", $"CampLamp_{i}", s.Pos, s.YawDeg + 90f, props, false, 0.9f);
            if (i % 2 == 0)
            {
                var h = PlaceFbx("Woxsen_BushHedge", $"CampHedge_{i}", s.Pos, s.YawDeg + 90f, props, false, 1.0f);
                if (h != null) h.transform.localScale = new Vector3(0.92f, 0.90f, 0.62f);
            }
            else
                PlaceFbx("Woxsen_FloweringBush", $"CampFlower_{i}", s.Pos, (i * 61f) % 360f, props, false, 0.54f);
        }
    }

    // -----------------------------------------------------------------------
    // 7. High World Density Pass (Groves, Roadside Avenues, Compound Walls, Village, Pylons)
    // -----------------------------------------------------------------------
    private static void PlaceDensityFoliageAndContext(Transform props, Transform offroad, Transform highway, Transform village)
    {
        var rng = new System.Random(2026);

        // Campus Compound Wall flanking Main Gate along NH-65 frontage (stops before Essar Petrol Bunk driveway!)
        Vector2 wallDir = (V(260f, 162f) - MainGateJunction).normalized;
        float wallYaw = Mathf.Atan2(wallDir.y, wallDir.x) * -Mathf.Rad2Deg;
        for (int i = 1; i <= 5; i++)
            PlaceFbx("Woxsen_CompoundWall", $"Wall_West_{i}", MainGateCenter - wallDir * (44f + i * 24f), wallYaw, highway, true);
        for (int i = 1; i <= 3; i++)
            PlaceFbx("Woxsen_CompoundWall", $"Wall_East_{i}", MainGateCenter + wallDir * (44f + i * 24f), wallYaw, highway, true);

        // Outer Avenue Trees framing Entrance Parkway (exact perpendicular, 25.5m outside 34m parkway!)
        Vector2 pkwyDir = (V(12f, 23f) - MainGatePos).normalized;
        Vector2 pkwyPerp = new Vector2(-pkwyDir.y, pkwyDir.x);
        for (int i = 2; i <= 9; i++)
        {
            float t = i / 10f;
            Vector2 p = Vector2.Lerp(MainGatePos, V(12f, 23f), t);
            string treeType = (i % 2 == 0) ? "Woxsen_Tree_Cypress" : "Woxsen_Tree_Palm";
            Vector2 pL = p - pkwyPerp * 25.5f;
            Vector2 pR = p + pkwyPerp * 25.5f;
            if (!IsOnAnyRoad(pL, 5f))
                PlaceFbx(treeType, $"AveTreeL_{i}", pL, (float)rng.NextDouble() * 360f, props, false, 1.0f);
            if (!IsOnAnyRoad(pR, 5f))
                PlaceFbx(treeType, $"AveTreeR_{i}", pR, (float)rng.NextDouble() * 360f, props, false, 1.0f);
        }

        // Lush green tree grove north of Turfs/Football between East Hostels and The Oval (strictly clear of courts & roads!)
        for (int i = 0; i < 32; i++)
        {
            float x = Mathf.Lerp(-22f, 52f, (float)rng.NextDouble()) * S;
            float z = Mathf.Lerp(-512f, -456f, (float)rng.NextDouble()) * S;
            Vector2 p = new Vector2(x, z);
            if (IsOnAnyRoad(p, 14f) || IsOnAnySportsCourt(p, 14f) || Vector2.Distance(p, OvalCenter) < 46f) continue;
            string t = (i % 4 == 0) ? "Woxsen_Tree_Banyan" : (i % 2 == 0 ? "Woxsen_Tree_Neem" : "Woxsen_Tree_Cypress");
            PlaceFbx(t, $"Grove_Oval_{i}", p, (float)rng.NextDouble() * 360f, props, false, 0.85f + (float)rng.NextDouble() * 0.4f);
        }

        // Palms & flowering bushes encircling 3-Floor The Oval
        for (int i = 0; i < 12; i++)
        {
            float a = i * (360f / 12f) * Mathf.Deg2Rad;
            Vector2 p = OvalCenter + new Vector2(Mathf.Cos(a) * 40f, Mathf.Sin(a) * 28f);
            if (!IsOnAnyRoad(p, 10f) && !IsOnAnySportsCourt(p, 10f))
                PlaceFbx(i % 2 == 0 ? "Woxsen_Tree_Palm" : "Woxsen_FloweringBush", $"OvalRim_{i}", p, (float)rng.NextDouble() * 360f, props, false, 1.0f);
        }

        // Offroad Deccan boulders, neem/banyan scrub & flowering bushes (clear of dirt shortcut!)
        for (int i = 0; i < 55; i++)
        {
            float x = Mathf.Lerp(4f, 215f, (float)rng.NextDouble()) * S;
            float z = Mathf.Lerp(-322f, -172f, (float)rng.NextDouble()) * S;
            Vector2 p = new Vector2(x, z);
            if (DistToPolyline(p, OffroadShortcut) < 12f || IsOnAnyRoad(p, 18f)) continue;
            float s = 0.85f + (float)rng.NextDouble() * 1.1f;
            if (i < 22)
                PlaceFbx("Woxsen_Boulder", $"Offroad_Boulder_{i}", p, (float)rng.NextDouble() * 360f, offroad, true, s);
            else if (i < 42)
                PlaceFbx(i % 3 == 0 ? "Woxsen_Tree_Banyan" : "Woxsen_Tree_Neem", $"Offroad_Tree_{i}", p, (float)rng.NextDouble() * 360f, offroad, false, 0.8f + (float)rng.NextDouble() * 0.5f);
            else
                PlaceFbx("Woxsen_FloweringBush", $"Offroad_Shrub_{i}", p, (float)rng.NextDouble() * 360f, offroad, false, 1.0f);
        }

        // Dense Kamkole farmland hedgerows & perimeter Deccan trees (~220 trees!)
        for (int i = 0; i < 220; i++)
        {
            float x = Mathf.Lerp(-820f, 1320f, (float)rng.NextDouble()) * S;
            float z = Mathf.Lerp(-1020f, 520f, (float)rng.NextDouble()) * S;
            Vector2 p = new Vector2(x, z);
            if (IsOnAnyRoad(p, 24f) || IsInsideBlockedZone(p)) continue;
            int pick = rng.Next(5);
            string treeName = pick switch
            {
                0 => "Woxsen_Tree_Banyan",
                1 => "Woxsen_Tree_Palm",
                2 => "Woxsen_Tree_Cypress",
                _ => "Woxsen_Tree_Neem",
            };
            PlaceFbx(treeName, $"DeccanTree_{i}", p, (float)rng.NextDouble() * 360f, props, false, 0.85f + (float)rng.NextDouble() * 0.7f);
        }

        // Kamkole Village & Market clusters east along NH-65 (38 stylized rural houses!)
        for (int i = 0; i < 38; i++)
        {
            float vx = Mathf.Lerp(560f, 940f, (float)rng.NextDouble()) * S;
            float side = (i % 3 == 0) ? 1f : -1f;
            float vz = (96f - (vx / S - 560f) * 0.22f + side * Mathf.Lerp(45f, 195f, (float)rng.NextDouble())) * S;
            Vector2 p = new Vector2(vx, vz);
            if (IsOnAnyRoad(p, 26f)) continue;
            float yaw = 102.7f + (rng.Next(2) == 0 ? 90f : -90f) + (float)(rng.NextDouble() * 14f - 7f);
            PlaceFbx("Woxsen_VillageHouse", $"KamkoleHouse_{i}", p, yaw, village, true, 0.9f + (float)rng.NextDouble() * 0.4f);
        }

        // Highway power transmission pylons marching across the Deccan plain
        for (int i = 0; i < 8; i++)
        {
            float px = (-380f + i * 210f) * S;
            float pz = (375f - i * 47f) * S;
            PlaceFbx("Woxsen_PowerPylon", $"PowerPylon_{i}", new Vector2(px, pz), 102.7f, highway, false);
        }
    }

    private static bool IsOnAnySportsCourt(Vector2 p, float margin)
    {
        if (Vector2.Distance(p, CricketCenter) < 76f * S + margin) return true;
        if (Mathf.Abs(p.x - CricketCenter.x) < 28f + margin && Mathf.Abs(p.y - (-700f * S)) < 12f + margin) return true;
        if (Mathf.Abs(p.x - TurfsCenter.x) < 29f * S + margin && Mathf.Abs(p.y - TurfsCenter.y) < 68f * S + margin) return true;
        if (Mathf.Abs(p.x - TurfsCenter.x) < 36f + margin && Mathf.Abs(p.y - (-674f * S)) < 22f + margin) return true;
        Vector2 fbSouth = new Vector2(FootballCenter.x, FootballCenter.y - 44f * S);
        Vector2 fbNorth = new Vector2(FootballCenter.x, FootballCenter.y + 44f * S);
        if (DistToSegment(p, fbSouth, fbNorth) < 52f * S + margin) return true;
        return false;
    }

    private static bool IsInsideBlockedZone(Vector2 p)
    {
        float ux = p.x / S, uz = p.y / S;
        if (IsOnAnySportsCourt(p, 16f)) return true;
        if (ux >= 45f && ux <= 265f && uz >= -170f && uz <= 60f) return true;
        if (ux >= -235f && ux <= 105f && uz >= -505f && uz <= -305f) return true;
        if (ux >= -35f && ux <= 260f && uz >= 108f && uz <= 275f) return true;
        if (Vector2.Distance(p, Roundabout1Pos) < 42f) return true;
        if (Vector2.Distance(p, Roundabout2Pos) < 34f) return true;
        if (DistToPolyline(p, OffroadShortcut) < 16f) return true;
        if (Vector2.Distance(p, OvalCenter) < 48f) return true;
        return false;
    }

    private static bool IsOnAnyRoad(Vector2 p, float clearance)
    {
        foreach (var r in _allRoadsForFlattening)
        {
            float halfW = (r == Nh65Points) ? 17f
                        : (r == EntranceAvenue ? 17.5f
                        : (r == OvalApron ? 6.5f : 11f));
            if (DistToPolyline(p, r) < halfW + clearance) return true;
        }
        if (DistToPolyline(p, HostelEastSpur) < 7f + clearance) return true;
        if (Vector2.Distance(p, Roundabout1Pos) < 37f + clearance) return true;
        if (Vector2.Distance(p, Roundabout2Pos) < 30f + clearance) return true;
        return false;
    }

    private static Vector2 SamplePolylineAtX(Vector2[] pts, float targetX, out float segYawDeg)
    {
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            if ((targetX >= a.x && targetX <= b.x) || (targetX <= a.x && targetX >= b.x))
            {
                float t = Mathf.Abs(b.x - a.x) < 1e-5f ? 0f : (targetX - a.x) / (b.x - a.x);
                Vector2 dir = (b - a).normalized;
                segYawDeg = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                return Vector2.Lerp(a, b, t);
            }
        }
        Vector2 fallbackDir = (pts[1] - pts[0]).normalized;
        segYawDeg = Mathf.Atan2(fallbackDir.x, fallbackDir.y) * Mathf.Rad2Deg;
        return pts[0];
    }

    private static GameObject PlaceFbx(string fbxName, string objName, Vector2 posXZ, float yawDeg, Transform parent, bool addCollider, float scale = 1f)
    {
        string path = $"{ModelsDir}/{fbxName}.fbx";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogWarning($"[BuildWoxsenCampus] Missing FBX: {path}");
            return null;
        }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.name = objName;
        go.transform.position = new Vector3(posXZ.x, GetTerrainHeight(posXZ.x, posXZ.y), posXZ.y);
        go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
        go.transform.localScale = Vector3.one * scale;

        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>())
        {
            var shared = mr.sharedMaterials;
            bool dirty = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] != null && _mats.TryGetValue(shared[i].name, out Material pm))
                {
                    if (shared[i] != pm) { shared[i] = pm; dirty = true; }
                }
                else if (shared[i] == null || shared[i].name.Contains("Default-Material"))
                {
                    shared[i] = _mats["Mat_RawConcrete"];
                    dirty = true;
                }
            }
            if (dirty) mr.sharedMaterials = shared;
        }

        if (addCollider)
        {
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null && mf.gameObject.GetComponent<Collider>() == null)
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }
        return go;
    }

    // -----------------------------------------------------------------------
    // 8. URP Lighting, Skybox, Fog, Global Volume & Camera
    // -----------------------------------------------------------------------
    private static void ConfigureUrpAsset()
    {
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            urp.supportsHDR = true;
            urp.shadowDistance = 420f;
            urp.shadowCascadeCount = 4;
            EditorUtility.SetDirty(urp);
        }
    }

    private static void SetupLightingAndVolume(Transform envParent, Transform camParent, Material skyMat)
    {
        RenderSettings.skybox = skyMat;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = WoxsenPalette.SkyTop;
        RenderSettings.ambientEquatorColor = WoxsenPalette.SkyHorizon;
        RenderSettings.ambientGroundColor = WoxsenPalette.GroundBounce;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = WoxsenPalette.FogTint;
        RenderSettings.fogDensity = 0.00028f;

        var lightGO = new GameObject("Sun_KeyLight");
        lightGO.transform.SetParent(envParent, false);
        lightGO.transform.rotation = Quaternion.Euler(36f, 132f, 0f);
        var sun = lightGO.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = WoxsenPalette.SunKey;
        sun.intensity = 1.28f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.82f;
        RenderSettings.sun = sun;

        // Recreate clean VolumeProfile asset so all 4 overrides persist cleanly as sub-assets!
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath) != null)
            AssetDatabase.DeleteAsset(VolumePath);
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, VolumePath);

        var tm = profile.Add<Tonemapping>(true);
        tm.mode.Override(TonemappingMode.ACES);
        AssetDatabase.AddObjectToAsset(tm, profile);

        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.25f);
        bloom.threshold.Override(1.1f);
        AssetDatabase.AddObjectToAsset(bloom, profile);

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.18f);
        AssetDatabase.AddObjectToAsset(vig, profile);

        var ca = profile.Add<ColorAdjustments>(true);
        ca.saturation.Override(6f);
        ca.contrast.Override(6f);
        AssetDatabase.AddObjectToAsset(ca, profile);

        EditorUtility.SetDirty(profile);

        var volGO = new GameObject("Global_Volume");
        volGO.transform.SetParent(envParent, false);
        var vol = volGO.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = profile;

        var camGO = new GameObject("Main Camera");
        camGO.tag = "MainCamera";
        camGO.transform.SetParent(camParent, false);
        camGO.transform.position = new Vector3(-110f, 140f, 260f);
        camGO.transform.LookAt(new Vector3(130f, 12f, -150f));
        var cam = camGO.AddComponent<Camera>();
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 3800f;
        cam.fieldOfView = 52f;
        camGO.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
        camGO.AddComponent<AudioListener>();
    }

    private static void RegisterSceneInBuildSettings(string scenePath)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == scenePath))
        {
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }

    // -----------------------------------------------------------------------
    // Procedural Mesh Helpers (always +Y upward winding!)
    // -----------------------------------------------------------------------
    private class MeshBuilder
    {
        public readonly List<Vector3> Verts = new();
        public readonly List<int> Tris = new();

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            int i = Verts.Count;
            if (n.y < 0f) { Verts.Add(a); Verts.Add(d); Verts.Add(c); Verts.Add(b); }
            else { Verts.Add(a); Verts.Add(b); Verts.Add(c); Verts.Add(d); }
            Tris.Add(i); Tris.Add(i + 1); Tris.Add(i + 2);
            Tris.Add(i); Tris.Add(i + 2); Tris.Add(i + 3);
        }

        public void AddTri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            int i = Verts.Count;
            if (n.y < 0f) { Verts.Add(a); Verts.Add(c); Verts.Add(b); }
            else { Verts.Add(a); Verts.Add(b); Verts.Add(c); }
            Tris.Add(i); Tris.Add(i + 1); Tris.Add(i + 2);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = Verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(Verts);
            m.SetTriangles(Tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            SaveMeshAsset(m, $"{MeshDir}/{name}.asset");
            return m;
        }
    }

    private static void CreateMeshGO(string name, Mesh mesh, Material mat, Transform parent, bool collider)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    private static void SaveMeshAsset(Mesh mesh, string path)
    {
        if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
            AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
    }

    private static List<Vector2> SamplePolyline(Vector2[] pts, float step)
    {
        var res = new List<Vector2>();
        for (int i = 0; i < pts.Length - 1; i++)
        {
            float dist = Vector2.Distance(pts[i], pts[i + 1]);
            int n = Mathf.Max(1, Mathf.CeilToInt(dist / step));
            for (int k = 0; k < n; k++) res.Add(Vector2.Lerp(pts[i], pts[i + 1], (float)k / n));
        }
        res.Add(pts[pts.Length - 1]);
        return res;
    }

    private static void AddTerrainDrapedRibbon(MeshBuilder mb, Vector2[] pts, float width, float yOffset, float step)
    {
        var samples = SamplePolyline(pts, step);
        float hw = width * 0.5f;
        for (int i = 0; i < samples.Count - 1; i++)
        {
            Vector2 a = samples[i], b = samples[i + 1];
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x) * hw;
            Vector3 aL = new Vector3(a.x - perp.x, GetTerrainHeight(a.x - perp.x, a.y - perp.y) + yOffset, a.y - perp.y);
            Vector3 aR = new Vector3(a.x + perp.x, GetTerrainHeight(a.x + perp.x, a.y + perp.y) + yOffset, a.y + perp.y);
            Vector3 bL = new Vector3(b.x - perp.x, GetTerrainHeight(b.x - perp.x, b.y - perp.y) + yOffset, b.y - perp.y);
            Vector3 bR = new Vector3(b.x + perp.x, GetTerrainHeight(b.x + perp.x, b.y + perp.y) + yOffset, b.y + perp.y);
            mb.AddQuad(aL, aR, bR, bL);
        }
    }

    private static void AddTerrainDrapedDashedLine(MeshBuilder mb, Vector2[] pts, float width, float yOffset, float dashLen, float gapLen, float step)
    {
        float hw = width * 0.5f;
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            float len = Vector2.Distance(a, b);
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x) * hw;
            for (float d = 0f; d < len; d += dashLen + gapLen)
            {
                float end = Mathf.Min(len, d + dashLen);
                int sub = Mathf.Max(1, Mathf.CeilToInt((end - d) / step));
                for (int k = 0; k < sub; k++)
                {
                    Vector2 p0 = a + dir * Mathf.Lerp(d, end, (float)k / sub);
                    Vector2 p1 = a + dir * Mathf.Lerp(d, end, (float)(k + 1) / sub);
                    Vector3 aL = new Vector3(p0.x - perp.x, GetTerrainHeight(p0.x - perp.x, p0.y - perp.y) + yOffset, p0.y - perp.y);
                    Vector3 aR = new Vector3(p0.x + perp.x, GetTerrainHeight(p0.x + perp.x, p0.y + perp.y) + yOffset, p0.y + perp.y);
                    Vector3 bL = new Vector3(p1.x - perp.x, GetTerrainHeight(p1.x - perp.x, p1.y - perp.y) + yOffset, p1.y - perp.y);
                    Vector3 bR = new Vector3(p1.x + perp.x, GetTerrainHeight(p1.x + perp.x, p1.y + perp.y) + yOffset, p1.y + perp.y);
                    mb.AddQuad(aL, aR, bR, bL);
                }
            }
        }
    }

    private static void AddRibbon(MeshBuilder mb, Vector2[] pts, float width, float y, float step)
    {
        var samples = SamplePolyline(pts, step);
        float hw = width * 0.5f;
        for (int i = 0; i < samples.Count - 1; i++)
        {
            Vector2 dirPrev = i == 0 ? (samples[1] - samples[0]).normalized : (samples[i + 1] - samples[i - 1]).normalized;
            Vector2 dirNext = i == samples.Count - 2 ? (samples[i + 1] - samples[i]).normalized : (samples[i + 2] - samples[i]).normalized;
            Vector2 n0 = new Vector2(-dirPrev.y, dirPrev.x) * hw;
            Vector2 n1 = new Vector2(-dirNext.y, dirNext.x) * hw;
            Vector2 a = samples[i], b = samples[i + 1];
            mb.AddQuad(
                new Vector3(a.x - n0.x, y, a.y - n0.y),
                new Vector3(b.x - n1.x, y, b.y - n1.y),
                new Vector3(b.x + n1.x, y, b.y + n1.y),
                new Vector3(a.x + n0.x, y, a.y + n0.y)
            );
        }
    }

    private static void AddOffsetSolidLine(MeshBuilder mb, Vector2[] pts, float offset, float width, float y)
        => AddRibbon(mb, OffsetPolyline(pts, offset), width, y, 8f);

    private static void AddOffsetDashedLine(MeshBuilder mb, Vector2[] pts, float offset, float width, float y, float dashLen, float gapLen)
    {
        var shifted = OffsetPolyline(pts, offset);
        float hw = width * 0.5f;
        for (int i = 0; i < shifted.Length - 1; i++)
        {
            Vector2 a = shifted[i], b = shifted[i + 1];
            float len = Vector2.Distance(a, b);
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x) * hw;
            for (float d = 0f; d < len; d += dashLen + gapLen)
            {
                float end = Mathf.Min(len, d + dashLen);
                Vector2 p0 = a + dir * d, p1 = a + dir * end;
                mb.AddQuad(
                    new Vector3(p0.x - perp.x, y, p0.y - perp.y),
                    new Vector3(p1.x - perp.x, y, p1.y - perp.y),
                    new Vector3(p1.x + perp.x, y, p1.y + perp.y),
                    new Vector3(p0.x + perp.x, y, p0.y + perp.y)
                );
            }
        }
    }

    private static Vector2[] OffsetPolyline(Vector2[] pts, float offset)
    {
        if (Mathf.Approximately(offset, 0f)) return pts;
        var outPts = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            Vector2 dir = i == 0 ? (pts[1] - pts[0]).normalized
                        : i == pts.Length - 1 ? (pts[i] - pts[i - 1]).normalized
                        : (pts[i + 1] - pts[i - 1]).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            outPts[i] = pts[i] + perp * offset;
        }
        return outPts;
    }

    private static void AddRing(MeshBuilder mb, Vector2 c, float rIn, float rOut, int segs, float y)
    {
        for (int i = 0; i < segs; i++)
        {
            float a0 = (float)i / segs * Mathf.PI * 2f;
            float a1 = (float)(i + 1) / segs * Mathf.PI * 2f;
            mb.AddQuad(
                new Vector3(c.x + Mathf.Cos(a0) * rIn, y, c.y + Mathf.Sin(a0) * rIn),
                new Vector3(c.x + Mathf.Cos(a1) * rIn, y, c.y + Mathf.Sin(a1) * rIn),
                new Vector3(c.x + Mathf.Cos(a1) * rOut, y, c.y + Mathf.Sin(a1) * rOut),
                new Vector3(c.x + Mathf.Cos(a0) * rOut, y, c.y + Mathf.Sin(a0) * rOut)
            );
        }
    }

    private static void AddDisc(MeshBuilder mb, Vector2 c, float r, int segs, float y)
    {
        Vector3 center = new Vector3(c.x, y, c.y);
        for (int i = 0; i < segs; i++)
        {
            float a0 = (float)i / segs * Mathf.PI * 2f;
            float a1 = (float)(i + 1) / segs * Mathf.PI * 2f;
            mb.AddTri(center, new Vector3(c.x + Mathf.Cos(a1) * r, y, c.y + Mathf.Sin(a1) * r), new Vector3(c.x + Mathf.Cos(a0) * r, y, c.y + Mathf.Sin(a0) * r));
        }
    }

    private static void AddEllipseDisc(MeshBuilder mb, Vector2 c, float rx, float rz, int segs, float y)
    {
        Vector3 center = new Vector3(c.x, y, c.y);
        for (int i = 0; i < segs; i++)
        {
            float a0 = (float)i / segs * Mathf.PI * 2f;
            float a1 = (float)(i + 1) / segs * Mathf.PI * 2f;
            mb.AddTri(center, new Vector3(c.x + Mathf.Cos(a1) * rx, y, c.y + Mathf.Sin(a1) * rz), new Vector3(c.x + Mathf.Cos(a0) * rx, y, c.y + Mathf.Sin(a0) * rz));
        }
    }

    private static void AddStadiumShape(MeshBuilder mb, Vector2 c, float halfStraight, float r, float y, int halfSegs)
    {
        AddRect(mb, c, new Vector2(r * 2f, halfStraight * 2f), y, 0f);
        Vector3 cn = new Vector3(c.x, y, c.y + halfStraight);
        for (int i = 0; i < halfSegs; i++)
        {
            float a0 = (float)i / halfSegs * Mathf.PI;
            float a1 = (float)(i + 1) / halfSegs * Mathf.PI;
            mb.AddTri(cn, new Vector3(cn.x + Mathf.Cos(a1) * r, y, cn.z + Mathf.Sin(a1) * r), new Vector3(cn.x + Mathf.Cos(a0) * r, y, cn.z + Mathf.Sin(a0) * r));
        }
        Vector3 cs = new Vector3(c.x, y, c.y - halfStraight);
        for (int i = 0; i < halfSegs; i++)
        {
            float a0 = Mathf.PI + (float)i / halfSegs * Mathf.PI;
            float a1 = Mathf.PI + (float)(i + 1) / halfSegs * Mathf.PI;
            mb.AddTri(cs, new Vector3(cs.x + Mathf.Cos(a1) * r, y, cs.z + Mathf.Sin(a1) * r), new Vector3(cs.x + Mathf.Cos(a0) * r, y, cs.z + Mathf.Sin(a0) * r));
        }
    }

    private static void AddRect(MeshBuilder mb, Vector2 c, Vector2 size, float y, float yawDeg)
    {
        float hx = size.x * 0.5f, hz = size.y * 0.5f;
        float rad = yawDeg * Mathf.Deg2Rad;
        float cs = Mathf.Cos(rad), sn = Mathf.Sin(rad);
        Vector3 Rot(float lx, float lz) => new Vector3(c.x + lx * cs - lz * sn, y, c.y + lx * sn + lz * cs);
        mb.AddQuad(Rot(-hx, -hz), Rot(-hx, hz), Rot(hx, hz), Rot(hx, -hz));
    }

    private static void AddCrosswalk(MeshBuilder mb, Vector2 c, float yawDeg, float roadWidth, float stripeLen, float y)
    {
        int stripes = Mathf.Max(3, Mathf.FloorToInt(roadWidth / 1.8f));
        float rad = yawDeg * Mathf.Deg2Rad;
        float cs = Mathf.Cos(rad), sn = Mathf.Sin(rad);
        for (int i = 0; i < stripes; i++)
        {
            float offset = -roadWidth * 0.5f + (i + 0.5f) * (roadWidth / stripes);
            Vector2 p = new Vector2(c.x + offset * cs, c.y + offset * sn);
            AddRect(mb, p, new Vector2(0.85f, stripeLen), y, yawDeg);
        }
    }

    private static void AddRectOutline(MeshBuilder mb, Vector2 c, float w, float l, float t, float y)
    {
        AddRect(mb, new Vector2(c.x, c.y + l * 0.5f), new Vector2(w, t), y, 0f);
        AddRect(mb, new Vector2(c.x, c.y - l * 0.5f), new Vector2(w, t), y, 0f);
        AddRect(mb, new Vector2(c.x - w * 0.5f, c.y), new Vector2(t, l), y, 0f);
        AddRect(mb, new Vector2(c.x + w * 0.5f, c.y), new Vector2(t, l), y, 0f);
    }

    private static float DistToPolyline(Vector2 p, Vector2[] pts)
    {
        float best = float.MaxValue;
        for (int i = 0; i < pts.Length - 1; i++)
            best = Mathf.Min(best, DistToSegment(p, pts[i], pts[i + 1]));
        return best;
    }

    private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float l2 = ab.sqrMagnitude;
        if (l2 < 1e-6f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
        return Vector2.Distance(p, a + ab * t);
    }

    private static void EnsureDir(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
        {
            Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), path));
            AssetDatabase.Refresh();
        }
    }
}
