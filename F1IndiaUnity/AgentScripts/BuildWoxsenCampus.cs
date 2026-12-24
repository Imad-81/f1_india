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
/// Builds the satellite-calibrated, stylized low-poly Woxsen University (Kamkole, NH-65, Hyderabad)
/// scene, terrain, road network, offroad zone, sports complexes, skybox, lighting, and global Volume.
///
/// Run via:
///   unity command script run --file AgentScripts/BuildWoxsenCampus.cs --entry BuildWoxsenCampus.Run
/// </summary>
public static class BuildWoxsenCampus
{
    private const string MatDir = "Assets/_Project/Art/Materials";
    private const string MeshDir = "Assets/_Project/Art/GeneratedMeshes";
    private const string ModelsDir = "Assets/_Project/Art/Models/Campus";
    private const string ScenePath = "Assets/_Project/Scenes/WoxsenCampus.unity";
    private const string VolumePath = "Assets/_Project/Settings/WoxsenVolumeProfile.asset";

    // Terrain grid bounds (meters) - generous so no dark horizon edge is visible from high vistas
    private const float TerrainMinX = -980f;
    private const float TerrainMaxX = 1680f;
    private const float TerrainMinZ = -1180f;
    private const float TerrainMaxZ = 760f;
    private const float TerrainStep = 20f;

    // Road centerlines (satellite-calibrated: Origin = Roundabout Fountain #1)
    private static readonly Vector2 MainGatePos = new Vector2(101f, 198f);
    private static readonly Vector2 Roundabout1Pos = new Vector2(0f, 0f);
    private static readonly Vector2 Roundabout2Pos = new Vector2(-53f, -369f);

    private static readonly Vector2[] Nh65Points =
    {
        new Vector2(-580f, 350f),
        new Vector2(-300f, 288f),
        new Vector2(20f, 216f),
        MainGatePos,
        new Vector2(260f, 162f),
        new Vector2(520f, 104f),
        new Vector2(820f, 36f),
        new Vector2(1110f, -29f),
        new Vector2(1300f, -72f),
    };

    private static readonly Vector2[] EntranceAvenue =
    {
        MainGatePos,
        new Vector2(54f, 106f),
        new Vector2(10f, 20f),
    };

    private static readonly Vector2[] AcademicWestSpine =
    {
        new Vector2(0f, -21f),
        new Vector2(34f, -55f),
        new Vector2(34f, -155f),
    };

    private static readonly Vector2[] AcademicNorthBranch =
    {
        new Vector2(34f, -55f),
        new Vector2(120f, -52f),
        new Vector2(198f, -50f),
    };

    private static readonly Vector2[] AcademicEastBranch =
    {
        new Vector2(198f, -50f),
        new Vector2(202f, -152f),
    };

    private static readonly Vector2[] AcademicSouthBranch =
    {
        new Vector2(202f, -152f),
        new Vector2(110f, -154f),
        new Vector2(34f, -155f),
    };

    private static readonly Vector2[] MidCampusSpine =
    {
        new Vector2(34f, -155f),
        new Vector2(-8f, -165f),
        new Vector2(-28f, -255f),
        new Vector2(-49f, -352f),
    };

    private static readonly Vector2[] LowerCampusSpine =
    {
        new Vector2(-57f, -385f),
        new Vector2(-74f, -445f),
        new Vector2(-92f, -525f),
        new Vector2(-105f, -620f),
        new Vector2(-118f, -700f),
    };

    private static readonly Vector2[] HostelEastSpur =
    {
        new Vector2(-37f, -369f),
        new Vector2(38f, -369f),
    };

    private static readonly Vector2[] OffroadShortcut =
    {
        new Vector2(105f, -154f),
        new Vector2(96f, -195f),
        new Vector2(68f, -242f),
        new Vector2(44f, -285f),
        new Vector2(18f, -328f),
        new Vector2(-18f, -369f),
    };

    // Oval access apron (curves cleanly west of The Oval plinth)
    private static readonly Vector2[] OvalApron =
    {
        new Vector2(-78f, -456f),
        new Vector2(-95f, -482f),
        new Vector2(-90f, -514f),
    };

    // Cricket stadium & Football stadium centers
    private static readonly Vector2 CricketCenter = new Vector2(-175f, -611f);
    private static readonly Vector2 TurfsCenter = new Vector2(-66f, -578f);
    private static readonly Vector2 FootballCenter = new Vector2(36f, -586f);
    private static readonly Vector2 OvalCenter = new Vector2(-62f, -481f);

    private static Dictionary<string, Material> _mats;
    private static List<Vector2[]> _allRoadsForFlattening;

    public static string Run()
    {
        EnsureDir(MatDir);
        EnsureDir(MeshDir);
        EnsureDir("Assets/_Project/Scenes");
        EnsureDir("Assets/_Project/Settings");

        _allRoadsForFlattening = new List<Vector2[]>
        {
            Nh65Points, EntranceAvenue, AcademicWestSpine, AcademicNorthBranch,
            AcademicEastBranch, AcademicSouthBranch, MidCampusSpine, LowerCampusSpine,
            HostelEastSpur, OvalApron
        };

        // 1. Materials & Skybox from single-source WoxsenPalette
        _mats = BuildAllMaterials();
        Material skyMat = BuildSkyboxMaterial();

        // 2. Remap FBX materials to our WoxsenPalette URP materials
        int remapped = RemapAllFbxMaterials();

        // 3. Create fresh scene
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Transform rootEnv = new GameObject("Environment_Lighting").transform;
        Transform rootTerrain = new GameObject("Terrain_And_Roads").transform;
        Transform rootAcademic = new GameObject("Campus_Academic").transform;
        Transform rootHostels = new GameObject("Campus_Hostels_Dining").transform;
        Transform rootSports = new GameObject("Campus_Sports_League").transform;
        Transform rootOffroad = new GameObject("Campus_Offroad").transform;
        Transform rootHighway = new GameObject("Highway_NH65_Hyderabad").transform;
        Transform rootProps = new GameObject("Foliage_And_Props").transform;
        Transform rootCams = new GameObject("Cameras").transform;

        // 4. Procedural terrain, farmland, roads, curbs, markings, offroad dirt track, sports surfaces
        BuildTerrain(rootTerrain);
        BuildRoadsAndMarkings(rootTerrain);
        BuildOffroadTrackAndZones(rootTerrain, rootOffroad);
        BuildCampusLawnsAndSports(rootSports, rootTerrain);

        // 5. Place all Blender campus landmarks, highway structures, and Hyderabad Gateway
        PlaceCampusLandmarks(rootAcademic, rootHostels, rootSports, rootHighway);

        // 6. Scatter Deccan trees, palms, granite boulders, and streetlamps (avoiding roads & fields!)
        PlaceFoliageAndProps(rootProps, rootOffroad);

        // 7. Lighting, Skybox, Fog, URP asset settings, Global Volume, and Hero Camera
        ConfigureUrpAsset();
        SetupLightingAndVolume(rootEnv, rootCams, skyMat);

        // 8. Save scene & register in Build Settings
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        RegisterSceneInBuildSettings(ScenePath);

        string summary = $"WoxsenCampus built successfully. Remapped {remapped} FBX models, created {_mats.Count} palette materials, saved {ScenePath}.";
        Debug.Log("[BuildWoxsenCampus] " + summary);
        return summary;
    }

    // -----------------------------------------------------------------------
    // 1. Materials & Skybox
    // -----------------------------------------------------------------------
    private static Dictionary<string, Material> BuildAllMaterials()
    {
        var dict = new Dictionary<string, Material>();
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
            throw new InvalidOperationException("Universal Render Pipeline/Lit shader not found.");

        void Make(string name, Color col, float smoothness = 0.18f, float metallic = 0f, Color? emission = null)
        {
            string path = $"{MatDir}/{name}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(urpLit) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else
            {
                m.shader = urpLit;
            }
            m.SetColor("_BaseColor", col);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value * 2.2f);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(m);
            dict[name] = m;
        }

        // Architectural FBX materials
        Make("Mat_RawConcrete",     WoxsenPalette.RawConcrete,     0.15f);
        Make("Mat_DarkConcrete",    WoxsenPalette.DarkConcrete,    0.15f);
        Make("Mat_WarmPlaster",     WoxsenPalette.WarmPlaster,     0.18f);
        Make("Mat_SteelCharcoal",   WoxsenPalette.SteelCharcoal,   0.48f, 0.7f);
        Make("Mat_GlazingTeal",     WoxsenPalette.GlazingTeal,     0.80f, 0.25f);
        Make("Mat_WoxsenCoral",     WoxsenPalette.WoxsenCoral,     0.35f);
        Make("Mat_WaterTurquoise",  WoxsenPalette.WaterTurquoise,  0.88f, 0.08f);
        Make("Mat_TrackTerracotta", WoxsenPalette.TrackTerracotta, 0.18f);
        Make("Mat_SolarDark",       WoxsenPalette.SolarDark,       0.78f, 0.55f);
        Make("Mat_FoliageDark",     WoxsenPalette.FoliageDark,     0.12f);
        Make("Mat_FoliageMid",      WoxsenPalette.FoliageMid,      0.14f);
        Make("Mat_BarkBrown",       WoxsenPalette.BarkBrown,       0.10f);
        Make("Mat_AsphaltRoad",     WoxsenPalette.AsphaltRoad,     0.16f);
        Make("Mat_HighwayAsphalt",  WoxsenPalette.HighwayAsphalt,  0.18f);
        Make("Mat_RoadLine",        WoxsenPalette.RoadLine,        0.22f);
        Make("Mat_DeccanEarth",     WoxsenPalette.DeccanEarth,     0.08f);
        Make("Mat_OffroadDirt",     WoxsenPalette.OffroadDirt,     0.08f);
        Make("Mat_GraniteRock",     WoxsenPalette.GraniteRock,     0.14f);
        Make("Mat_EmissiveWarm",    WoxsenPalette.EmissiveWarm,    0.65f, 0f, WoxsenPalette.EmissiveWarm);
        Make("Mat_SignGreen",       WoxsenPalette.SignGreen,       0.35f);
        Make("Mat_GoalWhite",       WoxsenPalette.GoalWhite,       0.38f);
        Make("Mat_EssarBlue",       WoxsenPalette.EssarBlue,       0.40f);

        // Landscape & Sports materials
        Make("Mat_FieldOlive",      WoxsenPalette.FieldOlive,      0.10f);
        Make("Mat_FieldHarvest",    WoxsenPalette.FieldHarvest,    0.10f);
        Make("Mat_FieldDry",        WoxsenPalette.FieldDry,        0.10f);
        Make("Mat_CampusLawn",      WoxsenPalette.CampusLawn,      0.12f);
        Make("Mat_TurfDeep",        WoxsenPalette.TurfDeep,        0.16f);
        Make("Mat_TurfStripeAlt",   WoxsenPalette.TurfStripeAlt,   0.16f);
        Make("Mat_CricketOutfield", WoxsenPalette.CricketOutfield, 0.14f);
        Make("Mat_CricketRing",     WoxsenPalette.CricketRing,     0.10f);
        Make("Mat_CourtBlue",       WoxsenPalette.CourtBlue,       0.24f);
        Make("Mat_CourtGreen",      WoxsenPalette.CourtGreen,      0.24f);

        // Vertex-colored ground shader material (keeps flat-shaded low-poly farmland patchwork in ONE draw call!)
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
        else
        {
            vcMat.shader = vcShader;
        }
        // Fallback base color white so vertex colors multiply cleanly; if Simple Lit ignores vertex colors, swap to URP/Particles/Simple Lit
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
        else
        {
            sky.shader = skyShader;
        }
        sky.SetFloat("_SunDisk", 2f); // High quality
        sky.SetFloat("_SunSize", 0.032f);
        sky.SetFloat("_AtmosphereThickness", 0.72f);
        sky.SetColor("_SkyTint", WoxsenPalette.SkyTop);
        sky.SetColor("_GroundColor", WoxsenPalette.DeccanEarth);
        sky.SetFloat("_Exposure", 1.12f);
        EditorUtility.SetDirty(sky);
        return sky;
    }

    // -----------------------------------------------------------------------
    // 2. FBX Material Remap
    // -----------------------------------------------------------------------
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

            // Remove old remaps, remap every sub-material by exact name
            var objs = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            bool changed = false;
            foreach (var obj in objs)
            {
                if (obj is Material subMat && _mats.TryGetValue(subMat.name, out Material targetMat))
                {
                    var id = new AssetImporter.SourceAssetIdentifier(subMat);
                    importer.AddRemap(id, targetMat);
                    changed = true;
                }
            }
            if (changed)
            {
                importer.SaveAndReimport();
            }
            count++;
        }
        return count;
    }

    // -----------------------------------------------------------------------
    // 3. Terrain Height Function & Faceted Low-Poly Ground Mesh
    // -----------------------------------------------------------------------
    private static float GetTerrainHeight(float x, float z)
    {
        // Distance to any road polyline
        float minRoadDist = 9999f;
        foreach (var poly in _allRoadsForFlattening)
        {
            float d = DistToPolyline(new Vector2(x, z), poly);
            if (d < minRoadDist) minRoadDist = d;
        }
        // Roundabouts
        minRoadDist = Mathf.Min(minRoadDist, Vector2.Distance(new Vector2(x, z), Roundabout1Pos) - 18f);
        minRoadDist = Mathf.Min(minRoadDist, Vector2.Distance(new Vector2(x, z), Roundabout2Pos) - 14f);

        // Flat pads: Academic Core, Hostels, Oval, Cricket, Turfs, Football, Hyderabad Gateway
        if (x >= -10f && x <= 230f && z >= -165f && z <= -30f) return 0f;     // Academic core
        if (x >= -225f && x <= 75f && z >= -475f && z <= -310f) return 0f;    // Hostels + Blue Embers
        if (x >= -265f && x <= 115f && z >= -720f && z <= -455f) return 0f;   // Oval + League sports
        if (x >= 1040f && x <= 1320f && z >= -140f && z <= 80f) return 0f;    // Hyderabad Gateway
        if (x >= -40f && x <= 240f && z >= 120f && z <= 275f) return 0f;      // Main Gate + Dhaba + Petrol Bunk
        if (minRoadDist < 22f) return 0f;

        // Explicitly sculpted & drivable Offroad Area (X = 0..215, Z = -175..-325)
        float h = 0f;
        if (x >= -8f && x <= 235f && z >= -335f && z <= -165f)
        {
            float edgeX = Mathf.Clamp01(Mathf.Min(x - (-8f), 235f - x) / 28f);
            float edgeZ = Mathf.Clamp01(Mathf.Min(z - (-335f), -165f - z) / 24f);
            float mask = edgeX * edgeZ;

            // Gentle undulating Deccan mounds (smooth enough for an F1 car to rip across!)
            float wave = Mathf.Sin(x * 0.045f) * Mathf.Cos(z * 0.05f) * 1.6f
                       + Mathf.Sin((x + z) * 0.025f) * 1.1f;
            float mounds = 0f;
            // 3 fun gentle jump bumps
            mounds += Bump(x, z, 68f, -218f, 18f, 2.2f);
            mounds += Bump(x, z, 138f, -252f, 22f, 2.6f);
            mounds += Bump(x, z, 102f, -295f, 19f, 2.0f);
            h = Mathf.Max(0f, (wave + 1.0f) * 0.85f + mounds) * mask;
            // Smooth road transition
            h *= Mathf.Clamp01((minRoadDist - 18f) / 14f);
            return h;
        }

        // Surrounding Kamkole farmland rolling hills outside campus
        float outerDist = Mathf.Max(0f, Mathf.Min(
            Mathf.Abs(x - 10f) - 290f,
            Mathf.Abs(z + 250f) - 520f
        ));
        float distCampus = Mathf.Max(
            0f,
            Mathf.Max(
                Mathf.Max(-280f - x, x - 260f),
                Mathf.Max(-730f - z, z - 280f)
            )
        );
        if (distCampus > 25f)
        {
            float rise = Mathf.Clamp01((distCampus - 25f) / 190f);
            float noise = Mathf.PerlinNoise(x * 0.0045f + 11.3f, z * 0.0045f + 7.1f);
            float ridge = Mathf.Sin(x * 0.008f) * Mathf.Cos(z * 0.007f) * 0.5f + 0.5f;
            h = (noise * 14f + ridge * 6f) * rise;
            h *= Mathf.Clamp01((minRoadDist - 22f) / 38f);
        }
        return h;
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
        // Offroad area: warm Deccan red-ochre dirt
        if (x >= -10f && x <= 225f && z >= -332f && z <= -166f)
            return WoxsenPalette.OffroadDirt;

        // Campus interior lawn base
        if (x >= -245f && x <= 230f && z >= -715f && z <= 185f)
        {
            bool inCampusCore =
                (x >= -15f && x <= 225f && z >= -165f && z <= 25f) ||
                (x >= -220f && x <= 80f && z >= -470f && z <= -315f) ||
                (x >= -255f && x <= 110f && z >= -710f && z <= -460f);
            if (inCampusCore) return WoxsenPalette.CampusLawn;
        }

        // Kamkole agricultural patchwork grid (distinct satellite-inspired Deccan plots!)
        float angle = 0.21f; // ~12 deg field alignment matching satellite map
        float rx = x * Mathf.Cos(angle) - z * Mathf.Sin(angle);
        float rz = x * Mathf.Sin(angle) + z * Mathf.Cos(angle);
        int cellX = Mathf.FloorToInt(rx / 72f);
        int cellZ = Mathf.FloorToInt(rz / 58f);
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

    private static void BuildTerrain(Transform parent)
    {
        int nx = Mathf.CeilToInt((TerrainMaxX - TerrainMinX) / TerrainStep);
        int nz = Mathf.CeilToInt((TerrainMaxZ - TerrainMinZ) / TerrainStep);

        var verts = new List<Vector3>(nx * nz * 6);
        var cols = new List<Color>(nx * nz * 6);
        var tris = new List<int>(nx * nz * 6);

        Vector3[,] grid = new Vector3[nx + 1, nz + 1];
        for (int ix = 0; ix <= nx; ix++)
        {
            float x = TerrainMinX + ix * TerrainStep;
            for (int iz = 0; iz <= nz; iz++)
            {
                float z = TerrainMinZ + iz * TerrainStep;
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

                // Flat-shaded split triangles (each triangle gets uniform face color + normal)
                AddFlatTri(verts, cols, tris, v00, v01, v11, GetTerrainColor((v00.x + v01.x + v11.x) / 3f, (v00.z + v01.z + v11.z) / 3f));
                AddFlatTri(verts, cols, tris, v00, v11, v10, GetTerrainColor((v00.x + v11.x + v10.x) / 3f, (v00.z + v11.z + v10.z) / 3f));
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
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = _mats["Mat_TerrainVertexColor"];
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = m;
    }

    private static void AddFlatTri(List<Vector3> verts, List<Color> cols, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        int i = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c);
        cols.Add(col); cols.Add(col); cols.Add(col);
        tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
    }

    // -----------------------------------------------------------------------
    // 4. Road Network, Roundabouts, Curbs & Markings
    // -----------------------------------------------------------------------
    private static void BuildRoadsAndMarkings(Transform parent)
    {
        var roadBuilder = new MeshBuilder();
        var hwyBuilder = new MeshBuilder();
        var curbBuilder = new MeshBuilder();
        var lineBuilder = new MeshBuilder();

        const float yRoad = 0.12f;
        const float yLine = 0.16f;
        const float yCurbTop = 0.30f;

        // NH-65 4-lane divided highway (24m wide + central median barrier)
        AddRibbon(hwyBuilder, Nh65Points, 24f, yRoad, 16f);
        AddRibbon(curbBuilder, Nh65Points, 1.4f, yCurbTop, 16f); // median barrier top
        AddOffsetDashedLine(lineBuilder, Nh65Points, -6.0f, 0.30f, yLine, 5f, 5f);
        AddOffsetDashedLine(lineBuilder, Nh65Points, 6.0f, 0.30f, yLine, 5f, 5f);
        AddOffsetSolidLine(lineBuilder, Nh65Points, -11.4f, 0.28f, yLine);
        AddOffsetSolidLine(lineBuilder, Nh65Points, 11.4f, 0.28f, yLine);

        // Main Gate Entrance Boulevard (13m wide + planted/concrete median)
        AddRibbon(roadBuilder, EntranceAvenue, 13.5f, yRoad, 8f);
        AddRibbon(curbBuilder, EntranceAvenue, 1.1f, yCurbTop, 8f);
        AddOffsetSolidLine(lineBuilder, EntranceAvenue, -6.2f, 0.24f, yLine);
        AddOffsetSolidLine(lineBuilder, EntranceAvenue, 6.2f, 0.24f, yLine);

        // Roundabout #1 (Main Gate Fountain)
        AddRing(roadBuilder, Roundabout1Pos, 13f, 23.5f, 32, yRoad);
        AddRing(curbBuilder, Roundabout1Pos, 12.2f, 13.1f, 32, yCurbTop);
        AddDisc(roadBuilder, Roundabout1Pos, 12.2f, 24, yRoad + 0.04f); // Inner plaza placeholder (lawn placed above)
        AddRing(lineBuilder, Roundabout1Pos, 18.2f, 18.5f, 32, yLine);

        // Academic Loop (9m wide campus roads)
        Vector2[][] campusRoads = { AcademicWestSpine, AcademicNorthBranch, AcademicEastBranch, AcademicSouthBranch, MidCampusSpine, LowerCampusSpine, HostelEastSpur, OvalApron };
        foreach (var r in campusRoads)
        {
            float w = (r == HostelEastSpur || r == OvalApron) ? 7.5f : 9.5f;
            AddRibbon(roadBuilder, r, w, yRoad, 6f);
            AddOffsetDashedLine(lineBuilder, r, 0f, 0.22f, yLine, 3.5f, 3.5f);
            AddOffsetSolidLine(lineBuilder, r, -(w * 0.5f - 0.35f), 0.18f, yLine);
            AddOffsetSolidLine(lineBuilder, r, (w * 0.5f - 0.35f), 0.18f, yLine);
        }

        // Roundabout #2 (Road Fountain near Hostels & Blue Embers)
        AddRing(roadBuilder, Roundabout2Pos, 9.2f, 17.2f, 28, yRoad);
        AddRing(curbBuilder, Roundabout2Pos, 8.6f, 9.3f, 28, yCurbTop);
        AddRing(lineBuilder, Roundabout2Pos, 13.0f, 13.3f, 28, yLine);

        // Roundabout lawn islands
        var islandBuilder = new MeshBuilder();
        AddDisc(islandBuilder, Roundabout1Pos, 12.3f, 28, 0.31f);
        AddDisc(islandBuilder, Roundabout2Pos, 8.6f, 24, 0.31f);

        CreateMeshGO("NH65_Highway", hwyBuilder.ToMesh("Woxsen_NH65"), _mats["Mat_HighwayAsphalt"], parent, true);
        CreateMeshGO("Woxsen_CampusRoads", roadBuilder.ToMesh("Woxsen_CampusRoads"), _mats["Mat_AsphaltRoad"], parent, true);
        CreateMeshGO("Woxsen_RoadCurbs", curbBuilder.ToMesh("Woxsen_RoadCurbs"), _mats["Mat_RawConcrete"], parent, true);
        CreateMeshGO("Woxsen_RoadMarkings", lineBuilder.ToMesh("Woxsen_RoadMarkings"), _mats["Mat_RoadLine"], parent, false);
        CreateMeshGO("Woxsen_RoundaboutLawns", islandBuilder.ToMesh("Woxsen_RoundaboutLawns"), _mats["Mat_CampusLawn"], parent, false);
    }

    private static void BuildOffroadTrackAndZones(Transform terrainParent, Transform offroadParent)
    {
        // Offroad dirt shortcut ribbon following terrain height (+0.26m sampled every 2m so zero terrain clipping!)
        var dirtTrack = new MeshBuilder();
        var samples = SamplePolyline(OffroadShortcut, 2f);
        float halfW = 4.2f;
        for (int i = 0; i < samples.Count - 1; i++)
        {
            Vector2 a = samples[i];
            Vector2 b = samples[i + 1];
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x) * halfW;
            Vector3 aL = new Vector3(a.x - perp.x, GetTerrainHeight(a.x - perp.x, a.y - perp.y) + 0.26f, a.y - perp.y);
            Vector3 aR = new Vector3(a.x + perp.x, GetTerrainHeight(a.x + perp.x, a.y + perp.y) + 0.26f, a.y + perp.y);
            Vector3 bL = new Vector3(b.x - perp.x, GetTerrainHeight(b.x - perp.x, b.y - perp.y) + 0.26f, b.y - perp.y);
            Vector3 bR = new Vector3(b.x + perp.x, GetTerrainHeight(b.x + perp.x, b.y + perp.y) + 0.26f, b.y + perp.y);
            dirtTrack.AddQuad(aL, aR, bR, bL);
        }
        CreateMeshGO("Offroad_DirtShortcut", dirtTrack.ToMesh("Woxsen_OffroadTrack"), _mats["Mat_DeccanEarth"], offroadParent, false);
    }

    // -----------------------------------------------------------------------
    // 5. Campus Lawns & The League Sports Complexes
    // -----------------------------------------------------------------------
    private static void BuildCampusLawnsAndSports(Transform parent, Transform terrainParent)
    {
        var lawnBuilder = new MeshBuilder();
        // Academic central green lawn & crescent entry lawn north of Admin
        AddRect(lawnBuilder, new Vector2(58f, -104f), new Vector2(36f, 82f), 0.05f, 0f);
        AddEllipseDisc(lawnBuilder, new Vector2(110f, -22f), 34f, 22f, 24, 0.05f);

        // 1) CRICKET STADIUM at (-175, -611)
        var cRing = new MeshBuilder();
        var cGrass = new MeshBuilder();
        var cPitch = new MeshBuilder();
        var cLines = new MeshBuilder();
        AddDisc(cRing, CricketCenter, 76f, 36, 0.05f);
        AddDisc(cGrass, CricketCenter, 66f, 36, 0.08f);
        AddRing(cLines, CricketCenter, 58.6f, 59.4f, 36, 0.11f);
        AddRing(cLines, CricketCenter, 27.1f, 27.5f, 32, 0.11f); // 30-yard inner circle
        AddRect(cPitch, CricketCenter, new Vector2(3.6f, 22f), 0.11f, 0f);

        // 2) THE LEAGUE TURFS at (-66, -578) — 2 cols × 4 rows grid
        var turfBase = new MeshBuilder();
        var courtBlue = new MeshBuilder();
        var courtGreen = new MeshBuilder();
        var courtTerra = new MeshBuilder();
        var turfDeep = new MeshBuilder();

        // Dark concrete apron under entire turfs zone
        AddRect(turfBase, TurfsCenter, new Vector2(56f, 134f), 0.04f, 0f);

        float[] colX = { TurfsCenter.x - 13.5f, TurfsCenter.x + 13.5f };
        float startZ = TurfsCenter.y + 46f;
        for (int row = 0; row < 4; row++)
        {
            float cz = startZ - row * 31f;
            for (int col = 0; col < 2; col++)
            {
                Vector2 c = new Vector2(colX[col], cz);
                MeshBuilder target = row switch
                {
                    0 => courtBlue,   // ITF Tennis courts
                    1 => courtGreen,  // Tennis / Padel courts
                    2 => courtTerra,  // FIBA Basketball courts
                    _ => turfDeep,    // Synthetic Futsal / Box cricket turfs
                };
                AddRect(target, c, new Vector2(22f, 26f), 0.08f, 0f);
                // Crisp white border lines
                AddRectOutline(cLines, c, 21.0f, 25.0f, 0.35f, 0.11f);
                // Center line
                AddRect(cLines, c, new Vector2(21.0f, 0.30f), 0.11f, 0f);
            }
        }

        // 3) FOOTBALL & ATHLETICS STADIUM at (36, -586) — 180m N-S x 110m E-W
        var fbTrack = new MeshBuilder();
        var fbGrassA = new MeshBuilder();
        var fbGrassB = new MeshBuilder();
        // Track capsule/stadium shape: straight 94m + semicircular ends R=46m (total height = 186m!)
        AddStadiumShape(fbTrack, FootballCenter, 43f, 52f, 0.05f, 28);
        // Inner FIFA pitch with alternating mowed turf stripes (68m × 104m)
        int stripes = 10;
        float pitchW = 64f, pitchL = 102f;
        float stripeL = pitchL / stripes;
        for (int s = 0; s < stripes; s++)
        {
            float sz = FootballCenter.y - pitchL * 0.5f + (s + 0.5f) * stripeL;
            AddRect(s % 2 == 0 ? fbGrassA : fbGrassB, new Vector2(FootballCenter.x, sz), new Vector2(pitchW, stripeL), 0.09f, 0f);
        }
        // Track lane line & pitch lines
        AddRectOutline(cLines, FootballCenter, pitchW - 0.8f, pitchL - 0.8f, 0.4f, 0.12f);
        AddRect(cLines, FootballCenter, new Vector2(pitchW - 0.8f, 0.35f), 0.12f, 0f);
        AddRing(cLines, FootballCenter, 8.8f, 9.2f, 28, 0.12f);
        AddRectOutline(cLines, new Vector2(FootballCenter.x, FootballCenter.y + 42f), 32f, 16f, 0.35f, 0.12f);
        AddRectOutline(cLines, new Vector2(FootballCenter.x, FootballCenter.y - 42f), 32f, 16f, 0.35f, 0.12f);

        CreateMeshGO("Campus_Lawns", lawnBuilder.ToMesh("Woxsen_Lawns"), _mats["Mat_CampusLawn"], terrainParent, false);
        CreateMeshGO("Cricket_OuterRing", cRing.ToMesh("Woxsen_CricketRing"), _mats["Mat_CricketRing"], parent, true);
        CreateMeshGO("Cricket_Outfield", cGrass.ToMesh("Woxsen_CricketGrass"), _mats["Mat_CricketOutfield"], parent, true);
        CreateMeshGO("Cricket_Pitch", cPitch.ToMesh("Woxsen_CricketPitch"), _mats["Mat_DeccanEarth"], parent, true);
        CreateMeshGO("Turfs_BasePad", turfBase.ToMesh("Woxsen_TurfBase"), _mats["Mat_DarkConcrete"], parent, true);
        CreateMeshGO("Turfs_TennisBlue", courtBlue.ToMesh("Woxsen_CourtBlue"), _mats["Mat_CourtBlue"], parent, true);
        CreateMeshGO("Turfs_TennisGreen", courtGreen.ToMesh("Woxsen_CourtGreen"), _mats["Mat_CourtGreen"], parent, true);
        CreateMeshGO("Turfs_BasketballTerra", courtTerra.ToMesh("Woxsen_CourtTerra"), _mats["Mat_TrackTerracotta"], parent, true);
        CreateMeshGO("Turfs_FutsalDeep", turfDeep.ToMesh("Woxsen_TurfDeep"), _mats["Mat_TurfDeep"], parent, true);
        CreateMeshGO("Football_TrackOval", fbTrack.ToMesh("Woxsen_FootballTrack"), _mats["Mat_TrackTerracotta"], parent, true);
        CreateMeshGO("Football_PitchStripeA", fbGrassA.ToMesh("Woxsen_FootballGrassA"), _mats["Mat_TurfDeep"], parent, true);
        CreateMeshGO("Football_PitchStripeB", fbGrassB.ToMesh("Woxsen_FootballGrassB"), _mats["Mat_TurfStripeAlt"], parent, true);
        CreateMeshGO("Sports_WhiteLines", cLines.ToMesh("Woxsen_SportsLines"), _mats["Mat_RoadLine"], parent, false);
    }

    // -----------------------------------------------------------------------
    // 6. Place Blender Landmarks
    // -----------------------------------------------------------------------
    private static void PlaceCampusLandmarks(Transform academic, Transform hostels, Transform sports, Transform highway)
    {
        // Main Gate placed just south of NH-65 junction along Entrance Avenue (so NH-65 stays 100% clear!)
        PlaceFbx("Woxsen_MainGate", "MainGate_Entrance", new Vector2(88f, 172f), 206f, highway, true);

        // Roundabout Fountains
        PlaceFbx("Woxsen_Fountain", "Fountain_1_MainRoundabout", Roundabout1Pos, 0f, academic, true);
        PlaceFbx("Woxsen_Fountain", "Fountain_2_HostelRoad", Roundabout2Pos, 0f, hostels, true);

        // Academic Core (matches satellite layout & blue loop)
        PlaceFbx("Woxsen_AdminBlock", "AdminBlock", new Vector2(114f, -78f), 180f, academic, true);       // faces North toward Fountain #1
        PlaceFbx("Woxsen_Library_VGC", "VithalGandhiCentre_Library", new Vector2(116f, -124f), 0f, academic, true);
        PlaceFbx("Woxsen_InkAndWater", "Ink_And_Water", new Vector2(170f, -135f), 0f, academic, true);
        PlaceFbx("Woxsen_KiranBediHall", "KiranBediHall", new Vector2(215f, -86f), -90f, academic, true); // east side facing Academic core

        // Hostels & Blue Embers
        PlaceFbx("Woxsen_BlueEmbers", "BlueEmbers_Poolside", new Vector2(-132f, -365f), 90f, hostels, true);
        PlaceFbx("Woxsen_HostelBlock", "Hostel_West_North", new Vector2(-182f, -334f), 0f, hostels, true);
        PlaceFbx("Woxsen_HostelBlock", "Hostel_West_Mid", new Vector2(-182f, -395f), 180f, hostels, true);
        PlaceFbx("Woxsen_HostelBlock", "Hostel_West_South", new Vector2(-128f, -424f), 0f, hostels, true);

        PlaceFbx("Woxsen_HostelBlock", "Hostel_East_1", new Vector2(-4f, -334f), 180f, hostels, true);
        PlaceFbx("Woxsen_HostelBlock", "Hostel_East_2", new Vector2(12f, -396f), 0f, hostels, true);
        PlaceFbx("Woxsen_HostelBlock", "Hostel_East_3", new Vector2(36f, -432f), 180f, hostels, true);
        PlaceFbx("Woxsen_HostelBlock", "Hostel_East_4", new Vector2(46f, -468f), 0f, hostels, true);

        // The Oval (Cafe) — Golden-ratio ellipse pavilion
        PlaceFbx("Woxsen_OvalCafe", "TheOval_Cafe", OvalCenter, -12f, hostels, true);

        // The League Sports Complex & SportX
        PlaceFbx("Woxsen_SportX", "SportX_IndoorStadium", new Vector2(-64f, -672f), 0f, sports, true);
        PlaceFbx("Woxsen_CricketPavilion", "Cricket_Pavilion", new Vector2(-175f, -698f), 0f, sports, true);

        // Football goalposts
        PlaceFbx("Woxsen_Goalpost", "Goalpost_North", new Vector2(36f, -535f), 0f, sports, false);
        PlaceFbx("Woxsen_Goalpost", "Goalpost_South", new Vector2(36f, -637f), 180f, sports, false);

        // Stadium Floodlights (4 Cricket + 4 Football — generous clearance outside tracks!)
        Vector2[] floodlights =
        {
            CricketCenter + new Vector2(-64f, 56f),
            CricketCenter + new Vector2(64f, 56f),
            CricketCenter + new Vector2(-64f, -56f),
            CricketCenter + new Vector2(64f, -56f),
            FootballCenter + new Vector2(-58f, 76f),
            FootballCenter + new Vector2(58f, 76f),
            FootballCenter + new Vector2(-58f, -76f),
            FootballCenter + new Vector2(58f, -76f),
        };
        for (int i = 0; i < floodlights.Length; i++)
        {
            Vector2 center = i < 4 ? CricketCenter : FootballCenter;
            Vector2 toCenter = center - floodlights[i];
            float yaw = Mathf.Atan2(toCenter.x, toCenter.y) * Mathf.Rad2Deg;
            PlaceFbx("Woxsen_Floodlight", $"Floodlight_{i + 1}", floodlights[i], yaw, sports, false);
        }

        // NH-65 Highway landmarks (angle matches highway heading ~102.7° ESE)
        const float hwyYaw = 102.7f;
        PlaceFbx("Highway_Dhaba", "AmrikSingh_PunjabiDhaba", new Vector2(18f, 244f), hwyYaw + 90f, highway, true);
        PlaceFbx("Highway_PetrolBunk", "Essar_PetrolBunk", new Vector2(196f, 146f), hwyYaw - 90f, highway, true);
        PlaceFbx("Highway_Dhaba", "ZamZam_BiryaniHotel", new Vector2(445f, 152f), hwyYaw + 90f, highway, true);

        // Overhead NH-65 Sign Gantries
        PlaceFbx("Highway_Gantry", "Gantry_WestApproach", new Vector2(-110f, 245f), hwyYaw, highway, false);
        PlaceFbx("Highway_Gantry", "Gantry_EastExit", new Vector2(310f, 151f), hwyYaw, highway, false);
        PlaceFbx("Highway_Gantry", "Gantry_MidHighway", new Vector2(760f, 49f), hwyYaw, highway, false);

        // Stylized Hyderabad Gateway + Charminar & Cyber Towers skyline vista
        PlaceFbx("Hyderabad_Gateway", "Hyderabad_City_Gateway", new Vector2(1140f, -36f), hwyYaw, highway, true);
    }

    // -----------------------------------------------------------------------
    // 7. Foliage, Boulders & Streetlamps
    // -----------------------------------------------------------------------
    private static void PlaceFoliageAndProps(Transform props, Transform offroad)
    {
        var rng = new System.Random(2026);

        // Palm avenue lining Main Gate Entrance Boulevard
        for (int i = 1; i <= 7; i++)
        {
            float t = i / 8f;
            Vector2 p = Vector2.Lerp(MainGatePos, new Vector2(10f, 20f), t);
            Vector2 perp = new Vector2(-0.89f, 0.45f);
            PlaceFbx("Woxsen_Tree_Palm", $"Palm_AveL_{i}", p - perp * 9.5f, (float)rng.NextDouble() * 360f, props, false, 0.95f + (float)rng.NextDouble() * 0.25f);
            PlaceFbx("Woxsen_Tree_Palm", $"Palm_AveR_{i}", p + perp * 9.5f, (float)rng.NextDouble() * 360f, props, false, 0.95f + (float)rng.NextDouble() * 0.25f);
            if (i % 2 == 1)
                PlaceFbx("Woxsen_StreetLamp", $"Lamp_Ave_{i}", p, 116f, props, false);
        }

        // Palms framing The Oval & Academic entry lawn
        for (int i = 0; i < 8; i++)
        {
            float a = i * (360f / 8f) * Mathf.Deg2Rad;
            Vector2 p = OvalCenter + new Vector2(Mathf.Cos(a) * 29f, Mathf.Sin(a) * 20f);
            if (!IsOnAnyRoad(p, 7.5f))
                PlaceFbx("Woxsen_Tree_Palm", $"Palm_Oval_{i}", p, (float)rng.NextDouble() * 360f, props, false, 1.0f);
        }

        // Streetlamps along Mid-Campus Spine
        var spineSamples = SamplePolyline(MidCampusSpine, 42f);
        for (int i = 1; i < spineSamples.Count; i++)
        {
            Vector2 p = spineSamples[i] + new Vector2(-6.5f, 0f);
            PlaceFbx("Woxsen_StreetLamp", $"Lamp_Spine_{i}", p, -90f, props, false);
        }

        // Offroad boulders & dry scrub neem trees (keeping dirt shortcut clear!)
        for (int i = 0; i < 22; i++)
        {
            float x = Mathf.Lerp(5f, 205f, (float)rng.NextDouble());
            float z = Mathf.Lerp(-315f, -175f, (float)rng.NextDouble());
            Vector2 p = new Vector2(x, z);
            if (DistToPolyline(p, OffroadShortcut) < 10f) continue;
            if (IsOnAnyRoad(p, 12f)) continue;
            float s = 0.85f + (float)rng.NextDouble() * 1.15f;
            if (i < 11)
                PlaceFbx("Woxsen_Boulder", $"Offroad_Boulder_{i}", p, (float)rng.NextDouble() * 360f, offroad, true, s);
            else
                PlaceFbx("Woxsen_Tree_Neem", $"Offroad_Neem_{i}", p, (float)rng.NextDouble() * 360f, offroad, false, 0.8f + (float)rng.NextDouble() * 0.55f);
        }

        // Campus & Kamkole farmland Deccan Neem tree clusters
        for (int i = 0; i < 110; i++)
        {
            float x = Mathf.Lerp(-420f, 920f, (float)rng.NextDouble());
            float z = Mathf.Lerp(-760f, 310f, (float)rng.NextDouble());
            Vector2 p = new Vector2(x, z);
            if (IsOnAnyRoad(p, 18f)) continue;
            if (IsInsideBlockedZone(p)) continue;
            float s = 0.9f + (float)rng.NextDouble() * 0.7f;
            PlaceFbx("Woxsen_Tree_Neem", $"Tree_Neem_{i}", p, (float)rng.NextDouble() * 360f, props, false, s);
        }
    }

    private static bool IsInsideBlockedZone(Vector2 p)
    {
        // Academic buildings
        if (p.x >= 55f && p.x <= 240f && p.y >= -160f && p.y <= -40f) return true;
        // Hostels & Blue Embers
        if (p.x >= -220f && p.x <= 80f && p.y >= -495f && p.y <= -310f) return true;
        // Cricket Stadium
        if (Vector2.Distance(p, CricketCenter) < 88f) return true;
        // Turfs + SportX
        if (p.x >= -105f && p.x <= -22f && p.y >= -705f && p.y <= -490f) return true;
        // Football Stadium
        if (p.x >= -20f && p.x <= 92f && p.y >= -695f && p.y <= -480f) return true;
        // Main Gate / Dhaba / Petrol Bunk pads
        if (p.x >= -25f && p.x <= 240f && p.y >= 115f && p.y <= 265f) return true;
        // Roundabouts
        if (Vector2.Distance(p, Roundabout1Pos) < 28f) return true;
        if (Vector2.Distance(p, Roundabout2Pos) < 22f) return true;
        // Offroad shortcut
        if (DistToPolyline(p, OffroadShortcut) < 12f) return true;
        // Oval
        if (Vector2.Distance(p, OvalCenter) < 34f) return true;
        return false;
    }

    private static bool IsOnAnyRoad(Vector2 p, float clearance)
    {
        foreach (var r in _allRoadsForFlattening)
        {
            float halfW = (r == Nh65Points) ? 14f : (r == EntranceAvenue ? 9f : 6.5f);
            if (DistToPolyline(p, r) < halfW + clearance) return true;
        }
        return false;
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
        float y = GetTerrainHeight(posXZ.x, posXZ.y);
        go.transform.position = new Vector3(posXZ.x, y, posXZ.y);
        go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
        go.transform.localScale = Vector3.one * scale;

        // Enforce palette materials on every renderer (guarantees zero Default-Material)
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
            {
                if (mf.sharedMesh != null && mf.gameObject.GetComponent<Collider>() == null)
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
            }
        }
        return go;
    }

    // -----------------------------------------------------------------------
    // 8. URP Settings, Lighting, Skybox, Fog, Global Volume & Camera
    // -----------------------------------------------------------------------
    private static void ConfigureUrpAsset()
    {
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            urp.supportsHDR = true;
            urp.shadowDistance = 280f;
            urp.shadowCascadeCount = 4;
            EditorUtility.SetDirty(urp);
        }
    }

    private static void SetupLightingAndVolume(Transform envParent, Transform camParent, Material skyMat)
    {
        // Skybox & Trilight Gradient Ambient (no dead gray shadows!)
        RenderSettings.skybox = skyMat;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = WoxsenPalette.SkyTop;
        RenderSettings.ambientEquatorColor = WoxsenPalette.SkyHorizon;
        RenderSettings.ambientGroundColor = WoxsenPalette.GroundBounce;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = WoxsenPalette.FogTint;
        RenderSettings.fogDensity = 0.00055f;

        // Warm late-afternoon key light
        var lightGO = new GameObject("Sun_KeyLight");
        lightGO.transform.SetParent(envParent, false);
        lightGO.transform.rotation = Quaternion.Euler(38f, 135f, 0f);
        var sun = lightGO.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = WoxsenPalette.SunKey;
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.82f;
        RenderSettings.sun = sun;

        // Global Post-Processing Volume
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumePath);
        }
        profile.components.Clear();

        var tm = profile.Add<Tonemapping>(true);
        tm.mode.Override(TonemappingMode.ACES);

        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.25f);
        bloom.threshold.Override(1.1f);

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.18f);

        var ca = profile.Add<ColorAdjustments>(true);
        ca.saturation.Override(6f);
        ca.contrast.Override(6f);

        EditorUtility.SetDirty(profile);

        var volGO = new GameObject("Global_Volume");
        volGO.transform.SetParent(envParent, false);
        var vol = volGO.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = profile;

        // Hero Main Camera overlooking Main Gate -> Roundabout -> Admin/Library
        var camGO = new GameObject("Main Camera");
        camGO.tag = "MainCamera";
        camGO.transform.SetParent(camParent, false);
        camGO.transform.position = new Vector3(-75f, 95f, 190f);
        camGO.transform.LookAt(new Vector3(95f, 6f, -95f));
        var cam = camGO.AddComponent<Camera>();
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 2600f;
        cam.fieldOfView = 52f;
        var camData = camGO.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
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
    // Procedural Mesh Helpers
    // -----------------------------------------------------------------------
    private class MeshBuilder
    {
        public readonly List<Vector3> Verts = new();
        public readonly List<int> Tris = new();

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            // Automatically enforce upward-facing (+Y) winding for all horizontal world surfaces
            Vector3 n = Vector3.Cross(b - a, c - a);
            int i = Verts.Count;
            if (n.y < 0f)
            {
                Verts.Add(a); Verts.Add(d); Verts.Add(c); Verts.Add(b);
            }
            else
            {
                Verts.Add(a); Verts.Add(b); Verts.Add(c); Verts.Add(d);
            }
            Tris.Add(i); Tris.Add(i + 1); Tris.Add(i + 2);
            Tris.Add(i); Tris.Add(i + 2); Tris.Add(i + 3);
        }

        public void AddTri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            int i = Verts.Count;
            if (n.y < 0f)
            {
                Verts.Add(a); Verts.Add(c); Verts.Add(b);
            }
            else
            {
                Verts.Add(a); Verts.Add(b); Verts.Add(c);
            }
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
        if (collider)
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    private static void SaveMeshAsset(Mesh mesh, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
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
            for (int k = 0; k < n; k++)
                res.Add(Vector2.Lerp(pts[i], pts[i + 1], (float)k / n));
        }
        res.Add(pts[pts.Length - 1]);
        return res;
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
            Vector2 a = samples[i];
            Vector2 b = samples[i + 1];
            mb.AddQuad(
                new Vector3(a.x - n0.x, y, a.y - n0.y),
                new Vector3(b.x - n1.x, y, b.y - n1.y),
                new Vector3(b.x + n1.x, y, b.y + n1.y),
                new Vector3(a.x + n0.x, y, a.y + n0.y)
            );
        }
    }

    private static void AddOffsetSolidLine(MeshBuilder mb, Vector2[] pts, float offset, float width, float y)
    {
        var shifted = OffsetPolyline(pts, offset);
        AddRibbon(mb, shifted, width, y, 8f);
    }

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
            float d = 0f;
            while (d < len)
            {
                float end = Mathf.Min(len, d + dashLen);
                Vector2 p0 = a + dir * d;
                Vector2 p1 = a + dir * end;
                mb.AddQuad(
                    new Vector3(p0.x - perp.x, y, p0.y - perp.y),
                    new Vector3(p1.x - perp.x, y, p1.y - perp.y),
                    new Vector3(p1.x + perp.x, y, p1.y + perp.y),
                    new Vector3(p0.x + perp.x, y, p0.y + perp.y)
                );
                d += dashLen + gapLen;
            }
        }
    }

    private static Vector2[] OffsetPolyline(Vector2[] pts, float offset)
    {
        if (Mathf.Approximately(offset, 0f)) return pts;
        var outPts = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++)
        {
            Vector2 dir;
            if (i == 0) dir = (pts[1] - pts[0]).normalized;
            else if (i == pts.Length - 1) dir = (pts[i] - pts[i - 1]).normalized;
            else dir = (pts[i + 1] - pts[i - 1]).normalized;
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
            Vector3 p0i = new Vector3(c.x + Mathf.Cos(a0) * rIn, y, c.y + Mathf.Sin(a0) * rIn);
            Vector3 p0o = new Vector3(c.x + Mathf.Cos(a0) * rOut, y, c.y + Mathf.Sin(a0) * rOut);
            Vector3 p1o = new Vector3(c.x + Mathf.Cos(a1) * rOut, y, c.y + Mathf.Sin(a1) * rOut);
            Vector3 p1i = new Vector3(c.x + Mathf.Cos(a1) * rIn, y, c.y + Mathf.Sin(a1) * rIn);
            mb.AddQuad(p0i, p1i, p1o, p0o);
        }
    }

    private static void AddDisc(MeshBuilder mb, Vector2 c, float r, int segs, float y)
    {
        Vector3 center = new Vector3(c.x, y, c.y);
        for (int i = 0; i < segs; i++)
        {
            float a0 = (float)i / segs * Mathf.PI * 2f;
            float a1 = (float)(i + 1) / segs * Mathf.PI * 2f;
            mb.AddTri(
                center,
                new Vector3(c.x + Mathf.Cos(a1) * r, y, c.y + Mathf.Sin(a1) * r),
                new Vector3(c.x + Mathf.Cos(a0) * r, y, c.y + Mathf.Sin(a0) * r)
            );
        }
    }

    private static void AddEllipseDisc(MeshBuilder mb, Vector2 c, float rx, float rz, int segs, float y)
    {
        Vector3 center = new Vector3(c.x, y, c.y);
        for (int i = 0; i < segs; i++)
        {
            float a0 = (float)i / segs * Mathf.PI * 2f;
            float a1 = (float)(i + 1) / segs * Mathf.PI * 2f;
            mb.AddTri(
                center,
                new Vector3(c.x + Mathf.Cos(a1) * rx, y, c.y + Mathf.Sin(a1) * rz),
                new Vector3(c.x + Mathf.Cos(a0) * rx, y, c.y + Mathf.Sin(a0) * rz)
            );
        }
    }

    private static void AddStadiumShape(MeshBuilder mb, Vector2 c, float halfStraight, float r, float y, int halfSegs)
    {
        // Middle rectangle
        AddRect(mb, c, new Vector2(r * 2f, halfStraight * 2f), y, 0f);
        // North semicircle
        Vector3 cn = new Vector3(c.x, y, c.y + halfStraight);
        for (int i = 0; i < halfSegs; i++)
        {
            float a0 = (float)i / halfSegs * Mathf.PI;
            float a1 = (float)(i + 1) / halfSegs * Mathf.PI;
            mb.AddTri(cn, new Vector3(cn.x + Mathf.Cos(a1) * r, y, cn.z + Mathf.Sin(a1) * r), new Vector3(cn.x + Mathf.Cos(a0) * r, y, cn.z + Mathf.Sin(a0) * r));
        }
        // South semicircle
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
        {
            float d = DistToSegment(p, pts[i], pts[i + 1]);
            if (d < best) best = d;
        }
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
