using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using F1India.Core;
using F1India.Rendering;
using F1India.Track;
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
    private const string TexDir = "Assets/_Project/Art/GeneratedTextures";
    private const string MeshDir = "Assets/_Project/Art/GeneratedMeshes";
    private const string ModelsDir = "Assets/_Project/Art/Models/Campus";
    private const string ScenePath = "Assets/_Project/Scenes/WoxsenCampus.unity";
    private const string VolumePath = "Assets/_Project/Settings/WoxsenVolumeProfile.asset";

    // Overall scale multiplier relative to v1
    private const float S = 1.45f;

    // Terrain grid bounds (expanded for unbroken 360° Deccan mountain bowl)
    private const float TerrainMinX = -1850f;
    private const float TerrainMaxX = 2750f;
    private const float TerrainMinZ = -2100f;
    private const float TerrainMaxZ = 1450f;
    private const float TerrainStep = 34f;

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
        V(112f, -165f),  // (162.4, -239.25) — joins AcademicSouthBranch south lane cleanly!
        V(102f, -200f),  // (147.9, -290.0)
        V(80f,  -242f),  // (116.0, -350.9)
        V(48f,  -276f),  // (69.6,  -400.2)
        V(12f,  -292f),  // (17.4,  -423.4)  — 40m north of Hostel_East_Tower_1!
        V(-30f, -296f),  // (-43.5, -429.2)  — joins MidCampusSpine east lane cleanly!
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
    private static List<Vector3> _streetLampPositions = new();
    private static Material _volFogPcMat;
    private static Material _volFogMobileMat;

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

        _streetLampPositions.Clear();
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
        int bakedForest = PlaceDensityFoliageAndContext(rootProps, rootOffroad, rootHighway, rootVillage);

        BuildRoadWearSpeedBreakersAndProps(rootTerrain, rootProps, rootHighway);
        int grassTufts = BuildGrassTuftsChunk(rootProps);
        SetupIndianTraffic(rootHighway);

        ConfigureUrpAsset();
        SetupLightingAndVolume(rootEnv, rootCams, skyMat);

        // Attach sector culling & dynamic quality manager (Hyderabad is primary focus!)
        if (rootEnv.GetComponent<WoxsenSectorStreamer>() == null)
            rootEnv.gameObject.AddComponent<WoxsenSectorStreamer>();
        if (rootEnv.GetComponent<WoxsenQualityManager>() == null)
            rootEnv.gameObject.AddComponent<WoxsenQualityManager>();

        // Apply BatchingStatic to immovable Woxsen architecture (skip dynamic cars, flags, traffic & Hyderabad)
        foreach (var g in new[] { rootAcademic, rootHostels, rootSports, rootVillage })
        {
            foreach (Transform t in g.GetComponentsInChildren<Transform>(true))
            {
                string tn = t.name;
                if (tn.StartsWith("Parked") || tn.Contains("Flagpole") || tn.Contains("Traffic_")) continue;
                if (t.GetComponent<Rigidbody>() != null) continue;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        RegisterSceneInBuildSettings(ScenePath);

        string summary = $"WoxsenCampus v2 built. Scale={S}x, Remapped {remapped} FBX models, {_mats.Count} materials, BakedForest={bakedForest} trees, GrassTufts={grassTufts}, StreetLamps={_streetLampPositions.Count}, saved {ScenePath}.";
        Debug.Log("[BuildWoxsenCampus] " + summary);
        return summary;
    }

    // -----------------------------------------------------------------------
    // 1. Procedural Noise, Seamless Textures, Palette Materials & Skybox
    // -----------------------------------------------------------------------
    #region Procedural Noise & Seamless Texture Generation
    private static float Hash01(int ix, int iy, int seed)
    {
        unchecked
        {
            uint h = (uint)(ix * 374761393 + iy * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215f;
        }
    }

    private static float PeriodicHash(int ix, int iy, int period, int seed)
    {
        int wx = ((ix % period) + period) % period;
        int wy = ((iy % period) + period) % period;
        return Hash01(wx, wy, seed);
    }

    private static float Quintic(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    private static float PeriodicValueNoise(float u, float v, int period, int seed)
    {
        float x = u * period;
        float y = v * period;
        int ix = Mathf.FloorToInt(x);
        int iy = Mathf.FloorToInt(y);
        float fx = Quintic(x - ix);
        float fy = Quintic(y - iy);
        float a = PeriodicHash(ix, iy, period, seed);
        float b = PeriodicHash(ix + 1, iy, period, seed);
        float c = PeriodicHash(ix, iy + 1, period, seed);
        float d = PeriodicHash(ix + 1, iy + 1, period, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    private static float PeriodicFbm(float u, float v, int basePeriod, int octaves, int seed, float persistence = 0.5f)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        int period = basePeriod;
        for (int o = 0; o < octaves; o++)
        {
            sum += PeriodicValueNoise(u, v, period, seed + o * 31) * amp;
            norm += amp;
            amp *= persistence;
            period *= 2;
        }
        return norm > 0f ? sum / norm : 0f;
    }

    private static float PeriodicWorley(float u, float v, int cells, int seed)
    {
        float x = u * cells;
        float y = v * cells;
        int ix = Mathf.FloorToInt(x);
        int iy = Mathf.FloorToInt(y);
        float minD = 999f;
        for (int oy = -1; oy <= 1; oy++)
        {
            for (int ox = -1; ox <= 1; ox++)
            {
                int cx = ix + ox;
                int cy = iy + oy;
                float px = cx + PeriodicHash(cx, cy, cells, seed) * 0.85f + 0.075f;
                float py = cy + PeriodicHash(cx, cy, cells, seed + 17) * 0.85f + 0.075f;
                float dx = px - x;
                float dy = py - y;
                float d2 = dx * dx + dy * dy;
                if (d2 < minD) minD = d2;
            }
        }
        return Mathf.Clamp01(Mathf.Sqrt(minD));
    }

    private static float WorldValueNoise(float x, float z, int seed)
    {
        int ix = Mathf.FloorToInt(x);
        int iz = Mathf.FloorToInt(z);
        float fx = Quintic(x - ix);
        float fz = Quintic(z - iz);
        float a = Hash01(ix, iz, seed);
        float b = Hash01(ix + 1, iz, seed);
        float c = Hash01(ix, iz + 1, seed);
        float d = Hash01(ix + 1, iz + 1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
    }

    private static float WorldFbm(float x, float z, float freq, int octaves, int seed, float persistence = 0.5f)
    {
        float sum = 0f, amp = 1f, norm = 0f, f = freq;
        for (int o = 0; o < octaves; o++)
        {
            sum += WorldValueNoise(x * f, z * f, seed + o * 53) * amp;
            norm += amp;
            amp *= persistence;
            f *= 2.03f;
        }
        return norm > 0f ? sum / norm : 0f;
    }

    private static float WorldRidged(float x, float z, float freq, int octaves, int seed)
    {
        float sum = 0f, amp = 1f, norm = 0f, f = freq;
        for (int o = 0; o < octaves; o++)
        {
            float n = WorldValueNoise(x * f, z * f, seed + o * 71) * 2f - 1f;
            float r = 1f - Mathf.Abs(n);
            sum += r * r * amp;
            norm += amp;
            amp *= 0.5f;
            f *= 2.07f;
        }
        return norm > 0f ? sum / norm : 0f;
    }

    private struct PbrTexSet
    {
        public Texture2D Albedo;
        public Texture2D Normal;
        public Texture2D MetallicGloss; // RGB = metallic, A = smoothness (1 - roughness)
        public Texture2D Occlusion;     // multi-scale cavity ambient occlusion
    }

    private static float PeriodicValueNoiseAniso(float u, float v, int periodU, int periodV, int seed)
    {
        float x = u * periodU;
        float y = v * periodV;
        int ix = Mathf.FloorToInt(x);
        int iy = Mathf.FloorToInt(y);
        float fx = Quintic(x - ix);
        float fy = Quintic(y - iy);
        int x0 = ((ix % periodU) + periodU) % periodU;
        int x1 = (x0 + 1) % periodU;
        int y0 = ((iy % periodV) + periodV) % periodV;
        int y1 = (y0 + 1) % periodV;
        float a = Hash01(x0, y0, seed);
        float b = Hash01(x1, y0, seed);
        float c = Hash01(x0, y1, seed);
        float d = Hash01(x1, y1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    private static PbrTexSet BuildSeamlessPbrSet(
        string baseName, int size, Func<float, float, float> heightFn,
        float albedoMin, float albedoMax, float normalStrength,
        float roughMin, float roughMax, float metallicBase, float aoMin,
        bool invertRoughnessFromHeight = true)
    {
        EnsureDir(TexDir);
        string albPath = $"{TexDir}/{baseName}_Albedo.png";
        string nrmPath = $"{TexDir}/{baseName}_Normal.png";
        string rghPath = $"{TexDir}/{baseName}_Roughness.png";
        string aoPath  = $"{TexDir}/{baseName}_AO.png";

        var h = new float[size, size];
        float hMin = float.MaxValue, hMax = float.MinValue;
        for (int y = 0; y < size; y++)
        {
            float v = (float)y / size;
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size;
                float val = heightFn(u, v);
                h[x, y] = val;
                if (val < hMin) hMin = val;
                if (val > hMax) hMax = val;
            }
        }
        float invSpan = (hMax - hMin) > 1e-5f ? 1f / (hMax - hMin) : 1f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                h[x, y] = (h[x, y] - hMin) * invSpan;

        int pxCount = size * size;
        var albCols = new Color[pxCount];
        var nrmCols = new Color[pxCount];
        var rghCols = new Color[pxCount];
        var aoCols  = new Color[pxCount];

        // Multi-scale ring offsets for crisp periodic cavity ambient occlusion
        int[] rOff = { -4, -2, 0, 2, 4 };
        for (int y = 0; y < size; y++)
        {
            int ym = (y - 1 + size) % size;
            int yp = (y + 1) % size;
            for (int x = 0; x < size; x++)
            {
                int xm = (x - 1 + size) % size;
                int xp = (x + 1) % size;
                float hv = h[x, y];
                int idx = y * size + x;

                // 1) Albedo modulation (neutral grayscale preserving exact WoxsenPalette hues)
                float g = Mathf.Lerp(albedoMin, albedoMax, hv);
                albCols[idx] = new Color(g, g, g, 1f);

                // 2) Tangent-space Normal map
                float dx = h[xp, y] - h[xm, y];
                float dy = h[x, yp] - h[x, ym];
                Vector3 n = new Vector3(-dx * normalStrength, -dy * normalStrength, 1f).normalized;
                nrmCols[idx] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);

                // 3) URP Metallic-Smoothness packed map (RGB = metallic, A = 1 - roughness)
                float rough = Mathf.Lerp(roughMin, roughMax, invertRoughnessFromHeight ? (1f - hv) : hv);
                float smooth = Mathf.Clamp01(1f - rough);
                rghCols[idx] = new Color(metallicBase, metallicBase, metallicBase, smooth);

                // 4) Multi-scale cavity Ambient Occlusion (pits & crevices darken naturally)
                float sum = 0f;
                int cnt = 0;
                for (int oy = 0; oy < rOff.Length; oy++)
                {
                    int sy = (y + rOff[oy] + size) % size;
                    for (int ox = 0; ox < rOff.Length; ox++)
                    {
                        if (ox == 2 && oy == 2) continue;
                        int sx = (x + rOff[ox] + size) % size;
                        sum += h[sx, sy];
                        cnt++;
                    }
                }
                float avgNbr = sum / cnt;
                float cavity = Mathf.Clamp01(0.5f + (hv - avgNbr) * 3.2f);
                float ao = Mathf.Lerp(aoMin, 1.0f, Mathf.Clamp01(cavity * 0.72f + hv * 0.28f));
                aoCols[idx] = new Color(ao, ao, ao, 1f);
            }
        }

        void WritePng(string path, Color[] cols, bool linear)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, linear);
            tex.SetPixels(cols);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(Directory.GetCurrentDirectory(), path), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        WritePng(albPath, albCols, false);
        WritePng(nrmPath, nrmCols, true);
        WritePng(rghPath, rghCols, true);
        WritePng(aoPath,  aoCols,  true);

        void ConfigureImp(string path, TextureImporterType type, bool srgb, bool keepAlpha)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = type;
            if (type == TextureImporterType.Default) imp.sRGBTexture = srgb;
            if (keepAlpha)
            {
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = false;
            }
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 4;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
        }

        ConfigureImp(albPath, TextureImporterType.Default, true,  false);
        ConfigureImp(nrmPath, TextureImporterType.NormalMap, false, false);
        ConfigureImp(rghPath, TextureImporterType.Default, false, true);
        ConfigureImp(aoPath,  TextureImporterType.Default, false, false);

        return new PbrTexSet
        {
            Albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albPath),
            Normal = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath),
            MetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>(rghPath),
            Occlusion = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath),
        };
    }

    private static void ConfigureTexImp(string path, TextureImporterType type, bool srgb, bool keepAlpha,
                                        bool alphaIsTrans, TextureWrapMode wrap, int maxSize = 1024, float mipBias = 0f)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp == null) return;
        imp.textureType = type;
        if (type == TextureImporterType.Default) imp.sRGBTexture = srgb;
        imp.alphaSource = keepAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        imp.alphaIsTransparency = alphaIsTrans;
        imp.wrapMode = wrap;
        imp.filterMode = FilterMode.Trilinear;
        imp.anisoLevel = 4;
        imp.maxTextureSize = maxSize;
        imp.mipMapBias = mipBias;
        imp.mipmapEnabled = true;
        if (alphaIsTrans)
        {
            imp.mipMapsPreserveCoverage = true;
            imp.alphaTestReferenceValue = 0.25f;
        }
        imp.crunchedCompression = true;
        imp.compressionQuality = 65;
        imp.SaveAndReimport();
    }

    private static PbrTexSet LoadExistingPbrSet(string dir, string baseName, string rghSuffix = "Roughness", int maxSize = 1024, TextureWrapMode wrap = TextureWrapMode.Repeat)
    {
        string albPath = $"{dir}/{baseName}_Albedo.png";
        string nrmPath = $"{dir}/{baseName}_Normal.png";
        string rghPath = $"{dir}/{baseName}_{rghSuffix}.png";
        string aoPath  = $"{dir}/{baseName}_AO.png";
        ConfigureTexImp(albPath, TextureImporterType.Default,   true,  false, false, wrap, maxSize);
        ConfigureTexImp(nrmPath, TextureImporterType.NormalMap, false, false, false, wrap, maxSize);
        ConfigureTexImp(rghPath, TextureImporterType.Default,   false, true,  false, wrap, maxSize);
        ConfigureTexImp(aoPath,  TextureImporterType.Default,   false, false, false, wrap, maxSize);
        return new PbrTexSet
        {
            Albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albPath),
            Normal = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath),
            MetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>(rghPath),
            Occlusion = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath),
        };
    }
    #endregion

    private static Dictionary<string, Material> BuildAllMaterials()
    {
        const string realTexDir = "Assets/_Project/Art/Textures/Realistic";
        var dict = new Dictionary<string, Material>();
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit")
                        ?? throw new InvalidOperationException("URP/Lit shader not found.");

        // Use downloaded Poly Haven CC0 textures for Asphalt, GrassTurf & Bark (never overwrite!)
        var tAsphalt = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), $"{TexDir}/Tex_Asphalt_Albedo.png"))
            ? LoadExistingPbrSet(TexDir, "Tex_Asphalt", "Roughness", 1024)
            : BuildSeamlessPbrSet("Tex_Asphalt", 512,
                (u, v) => 0.45f * (1f - PeriodicWorley(u, v, 44, 101))
                        + 0.35f * PeriodicFbm(u, v, 24, 4, 109)
                        + 0.20f * PeriodicFbm(u, v, 4, 2, 127),
                0.80f, 1.00f, 3.2f, 0.56f, 0.92f, 0.0f, 0.42f, true);

        var tConcrete = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), $"{TexDir}/Tex_Concrete_Albedo.png"))
            ? LoadExistingPbrSet(TexDir, "Tex_Concrete", "Roughness", 512)
            : BuildSeamlessPbrSet("Tex_Concrete", 512,
                (u, v) => 0.50f * PeriodicFbm(u, v, 6, 4, 211)
                        + 0.25f * PeriodicFbm(u, v, 20, 3, 223)
                        + 0.15f * (1f - PeriodicWorley(u, v, 28, 239))
                        + 0.10f * Mathf.Abs(Mathf.Sin(v * Mathf.PI * 8f)),
                0.85f, 1.00f, 2.4f, 0.68f, 0.94f, 0.0f, 0.48f, true);

        var tGround = BuildSeamlessPbrSet("Tex_DeccanGround", 512,
            (u, v) => 0.52f * PeriodicFbm(u, v, 8, 5, 307)
                    + 0.30f * (1f - PeriodicWorley(u, v, 22, 317))
                    + 0.18f * PeriodicFbm(u, v, 32, 2, 331),
            0.83f, 1.00f, 3.2f, 0.78f, 0.97f, 0.0f, 0.40f, true);

        var tGrass = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), $"{TexDir}/Tex_GrassTurf_Albedo.png"))
            ? LoadExistingPbrSet(TexDir, "Tex_GrassTurf", "Roughness", 512)
            : BuildSeamlessPbrSet("Tex_GrassTurf", 256,
                (u, v) => 0.55f * PeriodicFbm(u, v, 18, 4, 401)
                        + 0.25f * PeriodicFbm(u, v, 5, 2, 419)
                        + 0.20f * (1f - PeriodicWorley(u, v, 30, 431)),
                0.86f, 1.00f, 2.2f, 0.72f, 0.95f, 0.0f, 0.48f, true);

        var tTrack = BuildSeamlessPbrSet("Tex_TrackRubber", 256,
            (u, v) => 0.60f * (1f - PeriodicWorley(u, v, 36, 503))
                    + 0.40f * PeriodicFbm(u, v, 20, 3, 521),
            0.88f, 1.00f, 2.0f, 0.68f, 0.90f, 0.0f, 0.52f, true);

        var tFoliage = BuildSeamlessPbrSet("Tex_Foliage", 256,
            (u, v) => 0.52f * (1f - PeriodicWorley(u, v, 16, 601))
                    + 0.48f * PeriodicFbm(u, v, 10, 4, 613),
            0.80f, 1.00f, 2.8f, 0.66f, 0.94f, 0.0f, 0.38f, true);

        var tBark = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), $"{TexDir}/Tex_Bark_Albedo.png"))
            ? LoadExistingPbrSet(TexDir, "Tex_Bark", "Roughness", 512)
            : BuildSeamlessPbrSet("Tex_Bark", 256,
                (u, v) => {
                    float r = 1f - Mathf.Abs(PeriodicValueNoiseAniso(u, v, 20, 6, 701) * 2f - 1f);
                    return 0.65f * r + 0.35f * PeriodicFbm(u, v, 8, 3, 719);
                },
                0.78f, 1.00f, 3.6f, 0.76f, 0.97f, 0.0f, 0.35f, true);

        var tPalmBark = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), $"{realTexDir}/Tex_PalmBark_Albedo.png"))
            ? LoadExistingPbrSet(realTexDir, "Tex_PalmBark", "MetallicGloss", 512)
            : tBark;

        // Vehicle & architectural metal PBR sets (uses downloaded Poly Haven metal_plate_02!)
        var tMetal = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), $"{TexDir}/Tex_BrushedMetal_Albedo.png"))
            ? LoadExistingPbrSet(TexDir, "Tex_BrushedMetal", "Roughness", 512)
            : BuildSeamlessPbrSet("Tex_BrushedMetal", 256,
                (u, v) => 0.60f * PeriodicValueNoiseAniso(u, v, 6, 64, 811)
                        + 0.25f * PeriodicValueNoiseAniso(u, v, 10, 96, 827)
                        + 0.15f * PeriodicFbm(u, v, 8, 2, 839),
                0.86f, 1.00f, 1.6f, 0.24f, 0.52f, 0.78f, 0.68f, true);

        // New realistic Poly Haven architectural & Hyderabad skyscraper PBR texture sets
        var tWarmPlaster   = LoadExistingPbrSet(realTexDir, "Tex_WarmPlaster",        "MetallicGloss", 512);
        var tPrecastFacade = LoadExistingPbrSet(realTexDir, "Tex_PrecastFacade",      "MetallicGloss", 512);
        var tGranite       = LoadExistingPbrSet(realTexDir, "Tex_Granite",            "MetallicGloss", 512);
        var tGlassCampus   = LoadExistingPbrSet(realTexDir, "Tex_GlassCurtainWall",   "MetallicGloss", 1024);
        var tSolarPanel    = LoadExistingPbrSet(realTexDir, "Tex_SolarPanel",         "MetallicGloss", 512);
        var tHydBlue       = LoadExistingPbrSet(realTexDir, "Tex_HydGlassBlue",       "MetallicGloss", 1024);
        var tHydGold       = LoadExistingPbrSet(realTexDir, "Tex_HydGlassGold",       "MetallicGloss", 1024);
        var tHydRes        = LoadExistingPbrSet(realTexDir, "Tex_HydResidentialFacade","MetallicGloss", 1024);

        BuildSeamlessPbrSet("Tex_CarbonWeave", 256,
            (u, v) => {
                float fu = u * 8f * Mathf.PI * 2f;
                float fv = v * 8f * Mathf.PI * 2f;
                float twill = Mathf.Sin(fu + fv) * 0.5f + 0.5f;
                float cross = Mathf.Cos(fu - fv) * 0.5f + 0.5f;
                float weave = Mathf.Max(twill * 0.85f, cross * 0.55f);
                return weave * 0.86f + 0.14f * PeriodicFbm(u, v, 24, 2, 907);
            },
            0.76f, 1.00f, 2.6f, 0.26f, 0.64f, 0.28f, 0.45f, true);

        BuildSeamlessPbrSet("Tex_TireTread", 256,
            (u, v) => {
                float rib = Mathf.Pow(Mathf.Abs(Mathf.Sin(u * 6f * Mathf.PI)), 0.55f);
                float sipe = 0.85f + 0.15f * Mathf.Sin((v * 18f + u * 2f) * Mathf.PI * 2f);
                float grain = 0.65f * (1f - PeriodicWorley(u, v, 36, 953))
                            + 0.35f * PeriodicFbm(u, v, 24, 3, 971);
                return 0.58f * rib * sipe + 0.42f * grain;
            },
            0.80f, 1.00f, 2.6f, 0.74f, 0.95f, 0.0f, 0.42f, true);

        void Make(string name, Color col, float smoothness = 0.18f, float metallic = 0f, Color? emission = null,
                  PbrTexSet? pbr = null, float bumpScale = 0.55f, float aoStrength = 0.80f, float tileScale = 1f)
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
            m.enableInstancing = true;

            if (pbr.HasValue)
            {
                var set = pbr.Value;
                Vector2 sc = Vector2.one * tileScale;

                m.SetTexture("_BaseMap", set.Albedo);
                m.SetTextureScale("_BaseMap", sc);

                m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_BumpMap", set.Normal);
                m.SetFloat("_BumpScale", bumpScale);
                m.SetTextureScale("_BumpMap", sc);

                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_MetallicGlossMap", set.MetallicGloss);
                m.SetTextureScale("_MetallicGlossMap", sc);
                if (m.HasProperty("_SmoothnessTextureChannel")) m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetFloat("_Smoothness", 1.0f);

                m.EnableKeyword("_OCCLUSIONMAP");
                m.SetTexture("_OcclusionMap", set.Occlusion);
                m.SetFloat("_OcclusionStrength", aoStrength);
                m.SetTextureScale("_OcclusionMap", sc);
            }
            else
            {
                m.SetTexture("_BaseMap", null);
                m.DisableKeyword("_NORMALMAP");
                m.SetTexture("_BumpMap", null);
                m.DisableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_MetallicGlossMap", null);
                m.DisableKeyword("_OCCLUSIONMAP");
                m.SetTexture("_OcclusionMap", null);
            }

            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value * 2.2f);
            }
            else m.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            dict[name] = m;
        }

        Make("Mat_RawConcrete",       new Color(0.84f, 0.82f, 0.78f),    0.20f, 0f,    null, tConcrete,      0.65f, 0.82f, 1.0f);
        Make("Mat_DarkConcrete",      new Color(0.46f, 0.45f, 0.43f),    0.20f, 0f,    null, tConcrete,      0.68f, 0.86f, 1.0f);
        Make("Mat_WarmPlaster",       new Color(0.95f, 0.92f, 0.86f),    0.18f, 0f,    null, tWarmPlaster,   0.52f, 0.78f, 1.0f);
        Make("Mat_PrecastFacade",     new Color(0.76f, 0.74f, 0.70f),    0.24f, 0f,    null, tPrecastFacade, 0.75f, 0.84f, 1.0f);
        Make("Mat_SteelCharcoal",     new Color(0.28f, 0.31f, 0.35f),    0.50f, 0.76f, null, tMetal,         0.45f, 0.80f, 1.5f);
        Make("Mat_BrushedMetal",      new Color(0.78f, 0.81f, 0.84f),    0.62f, 0.78f, null, tMetal,         0.40f, 0.78f, 1.5f);
        Make("Mat_GlazingTeal",       Color.white,                       0.92f, 0.35f, null, tGlassCampus,   0.65f, 0.80f, 0.9f);
        Make("Mat_WoxsenCoral",       WoxsenPalette.WoxsenCoral,       0.35f);
        Make("Mat_WaterTurquoise",    WoxsenPalette.WaterTurquoise,    0.88f, 0.08f);
        Make("Mat_TrackTerracotta",   WoxsenPalette.TrackTerracotta,   0.18f, 0f,    null, tTrack,    0.45f, 0.72f, 1.8f);
        Make("Mat_SolarDark",         Color.white,                       0.85f, 0.50f, null, tSolarPanel,    0.55f, 0.82f, 1.8f);
        // Reusable Hyderabad Skyscraper Facade Materials
        Make("Mat_HydGlassBlue",         Color.white, 0.94f, 0.45f, null, tHydBlue, 0.72f, 0.82f, 1.0f);
        Make("Mat_HydGlassGold",         Color.white, 0.94f, 0.48f, null, tHydGold, 0.72f, 0.82f, 1.0f);
        Make("Mat_HydResidentialFacade", Color.white, 0.65f, 0.12f, null, tHydRes,  0.75f, 0.84f, 1.0f);

        // Indian Roadside Billboards & Glowing Neon Signs (URP/Lit with _BaseMap + _EmissionMap)
        void MakeSignMat(string matName, string texFile, float smoothness, float emissionMult)
        {
            string texPath = $"{realTexDir}/{texFile}";
            ConfigureTexImp(texPath, TextureImporterType.Default, true, false, false, TextureWrapMode.Clamp, 1024);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            string mPath = $"{MatDir}/{matName}.mat";
            Material sm = AssetDatabase.LoadAssetAtPath<Material>(mPath);
            if (sm == null)
            {
                sm = new Material(urpLit) { name = matName };
                AssetDatabase.CreateAsset(sm, mPath);
            }
            else sm.shader = urpLit;
            sm.enableInstancing = true;
            sm.SetColor("_BaseColor", Color.white);
            sm.SetTexture("_BaseMap", tex);
            sm.SetFloat("_Smoothness", smoothness);
            sm.SetFloat("_Metallic", 0f);
            sm.EnableKeyword("_EMISSION");
            sm.SetTexture("_EmissionMap", tex);
            sm.SetColor("_EmissionColor", Color.white * emissionMult);
            EditorUtility.SetDirty(sm);
            dict[matName] = sm;
        }
        MakeSignMat("Mat_HydBillboard_0", "Tex_HydBillboard_Biryani.png",  0.30f, 0.42f);
        MakeSignMat("Mat_HydBillboard_1", "Tex_HydBillboard_TechPark.png", 0.30f, 0.42f);
        MakeSignMat("Mat_HydBillboard_2", "Tex_HydBillboard_Cinema.png",   0.30f, 0.42f);
        MakeSignMat("Mat_HydBillboard_3", "Tex_HydBillboard_Chai.png",     0.30f, 0.42f);
        MakeSignMat("Mat_HydNeon_0",      "Tex_HydNeon_Cyan.png",          0.55f, 0.90f);
        MakeSignMat("Mat_HydNeon_1",      "Tex_HydNeon_Magenta.png",       0.55f, 0.90f);
        MakeSignMat("Mat_HydNeon_2",      "Tex_HydNeon_Gold.png",          0.55f, 0.90f);
        MakeSignMat("Mat_HydNeon_3",      "Tex_HydNeon_Green.png",         0.55f, 0.90f);
        Make("Mat_FoliageDark",       WoxsenPalette.FoliageDark,       0.12f, 0f,    null, tFoliage,  0.60f, 0.85f, 1.5f);
        Make("Mat_FoliageMid",        WoxsenPalette.FoliageMid,        0.14f, 0f,    null, tFoliage,  0.58f, 0.85f, 1.5f);
        Make("Mat_HedgeLush",         WoxsenPalette.HedgeLush,         0.10f, 0f,    null, tFoliage,  0.62f, 0.88f, 1.6f);
        Make("Mat_Bougainvillea",     WoxsenPalette.Bougainvillea,     0.22f, 0f,    null, tFoliage,  0.52f, 0.80f, 1.6f);
        Make("Mat_BarkBrown",         Color.white,                       0.12f, 0f,    null, tBark,     0.95f, 0.92f, 1.0f);
        Make("Mat_PalmBark",          Color.white,                       0.14f, 0f,    null, tPalmBark, 0.95f, 0.90f, 1.0f);
        Make("Mat_FlagSaffron",       WoxsenPalette.FlagSaffron,       0.32f);
        Make("Mat_SculptureLime",     WoxsenPalette.SculptureLime,     0.42f);
        Make("Mat_AsphaltRoad",       new Color(0.58f, 0.59f, 0.61f),    0.20f, 0f,    null, tAsphalt,  0.90f, 0.88f, 1.8f);
        Make("Mat_HighwayAsphalt",    new Color(0.54f, 0.55f, 0.58f),    0.22f, 0f,    null, tAsphalt,  0.90f, 0.88f, 1.6f);
        Make("Mat_RoadLine",          WoxsenPalette.RoadLine,          0.22f);
        Make("Mat_AsphaltMedianCurb", WoxsenPalette.AsphaltMedianCurb, 0.16f, 0f,    null, tConcrete, 0.50f, 0.78f, 1.4f);
        Make("Mat_DeccanEarth",       WoxsenPalette.DeccanEarth,       0.08f, 0f,    null, tGround,   0.65f, 0.85f, 0.9f);
        Make("Mat_OffroadDirt",       WoxsenPalette.OffroadDirt,       0.08f, 0f,    null, tGround,   0.65f, 0.85f, 0.9f);
        Make("Mat_GraniteRock",       Color.white,                       0.18f, 0f,    null, tGranite,  0.85f, 0.88f, 1.0f);
        Make("Mat_EmissiveWarm",      WoxsenPalette.EmissiveWarm,      0.65f, 0f, WoxsenPalette.EmissiveWarm);
        Make("Mat_SignGreen",         WoxsenPalette.SignGreen,         0.35f);
        Make("Mat_GoalWhite",         WoxsenPalette.GoalWhite,         0.38f);
        Make("Mat_EssarBlue",         WoxsenPalette.EssarBlue,         0.40f);
        Make("Mat_VillageOchre",      WoxsenPalette.VillageOchre,      0.14f, 0f,    null, tConcrete, 0.42f, 0.72f, 1.0f);
        Make("Mat_VillageBlue",       WoxsenPalette.VillageBlue,       0.20f, 0f,    null, tConcrete, 0.40f, 0.70f, 1.0f);
        Make("Mat_FieldOlive",        WoxsenPalette.FieldOlive,        0.10f, 0f,    null, tGround,   0.52f, 0.80f, 1.0f);
        Make("Mat_FieldHarvest",      WoxsenPalette.FieldHarvest,      0.10f, 0f,    null, tGround,   0.52f, 0.80f, 1.0f);
        Make("Mat_FieldDry",          WoxsenPalette.FieldDry,          0.10f, 0f,    null, tGround,   0.52f, 0.80f, 1.0f);
        Make("Mat_CampusLawn",        WoxsenPalette.CampusLawn,        0.12f, 0f,    null, tGrass,    0.48f, 0.78f, 1.6f);
        Make("Mat_TurfDeep",          WoxsenPalette.TurfDeep,          0.16f, 0f,    null, tGrass,    0.48f, 0.78f, 1.8f);
        Make("Mat_TurfStripeAlt",     WoxsenPalette.TurfStripeAlt,     0.16f, 0f,    null, tGrass,    0.48f, 0.78f, 1.8f);
        Make("Mat_CricketOutfield",   WoxsenPalette.CricketOutfield,   0.14f, 0f,    null, tGrass,    0.48f, 0.78f, 1.6f);
        Make("Mat_CricketRing",       WoxsenPalette.CricketRing,       0.10f, 0f,    null, tGround,   0.56f, 0.82f, 1.2f);
        Make("Mat_CourtBlue",         WoxsenPalette.CourtBlue,         0.24f, 0f,    null, tTrack,    0.44f, 0.70f, 1.8f);
        Make("Mat_CourtGreen",        WoxsenPalette.CourtGreen,        0.24f, 0f,    null, tTrack,    0.44f, 0.70f, 1.8f);

        // Switch organic/translucent materials onto Woxsen/SubsurfaceLit (all 8,031 baked forest trees inherit this!)
        Shader sssLit = Shader.Find("Woxsen/SubsurfaceLit");
        if (sssLit == null)
        {
            Debug.LogWarning("[BuildWoxsenCampus] Woxsen/SubsurfaceLit shader not found; falling back to URP/Lit.");
        }
        else
        {
            void EnableSss(string matName, Color sssColor, float distortion, float power, float scale, float wrap, float wrapStrength)
            {
                if (!dict.TryGetValue(matName, out Material m) || m == null) return;
                // Snapshot PBR textures/settings before switching shader
                var baseCol = m.GetColor("_BaseColor");
                var baseMap = m.GetTexture("_BaseMap");
                var baseSc = m.GetTextureScale("_BaseMap");
                var nrmMap = m.GetTexture("_BumpMap");
                float bumpSc = m.GetFloat("_BumpScale");
                var mgMap = m.GetTexture("_MetallicGlossMap");
                float smooth = m.GetFloat("_Smoothness");
                float metal = m.GetFloat("_Metallic");
                var occMap = m.GetTexture("_OcclusionMap");
                float occStr = m.GetFloat("_OcclusionStrength");

                m.shader = sssLit;
                m.enableInstancing = true;
                m.SetColor("_BaseColor", baseCol);
                m.SetTexture("_BaseMap", baseMap);
                m.SetTextureScale("_BaseMap", baseSc);
                m.SetFloat("_Metallic", metal);
                m.SetFloat("_Smoothness", smooth);

                if (nrmMap != null) { m.EnableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", nrmMap); m.SetFloat("_BumpScale", bumpSc); }
                else m.DisableKeyword("_NORMALMAP");
                if (mgMap != null) { m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_MetallicGlossMap", mgMap); }
                else m.DisableKeyword("_METALLICSPECGLOSSMAP");
                if (occMap != null) { m.EnableKeyword("_OCCLUSIONMAP"); m.SetTexture("_OcclusionMap", occMap); m.SetFloat("_OcclusionStrength", occStr); }
                else m.DisableKeyword("_OCCLUSIONMAP");

                m.SetColor("_SSSColor", sssColor);
                m.SetFloat("_SSSDistortion", distortion);
                m.SetFloat("_SSSPower", power);
                m.SetFloat("_SSSScale", scale);
                m.SetFloat("_SSSWrap", wrap);
                m.SetFloat("_SSSWrapStrength", wrapStrength);
                EditorUtility.SetDirty(m);
            }

            EnableSss("Mat_FoliageDark",     WoxsenPalette.SssFoliageTint, 0.45f, 2.8f, 1.45f, 0.55f, 0.42f);
            EnableSss("Mat_FoliageMid",      WoxsenPalette.SssFoliageTint, 0.45f, 2.6f, 1.55f, 0.58f, 0.45f);
            EnableSss("Mat_HedgeLush",       WoxsenPalette.SssFoliageTint, 0.45f, 2.8f, 1.40f, 0.55f, 0.40f);
            EnableSss("Mat_Bougainvillea",   WoxsenPalette.SssPetalTint,   0.40f, 2.4f, 1.70f, 0.65f, 0.50f);
            EnableSss("Mat_CampusLawn",      WoxsenPalette.SssFoliageTint, 0.50f, 3.5f, 0.72f, 0.35f, 0.24f);
            EnableSss("Mat_TurfDeep",        WoxsenPalette.SssFoliageTint, 0.50f, 3.5f, 0.72f, 0.35f, 0.24f);
            EnableSss("Mat_TurfStripeAlt",   WoxsenPalette.SssFoliageTint, 0.50f, 3.5f, 0.72f, 0.35f, 0.24f);
            EnableSss("Mat_CricketOutfield", WoxsenPalette.SssFoliageTint, 0.50f, 3.5f, 0.72f, 0.35f, 0.24f);
            EnableSss("Mat_FlagSaffron",     WoxsenPalette.SssFabricTint,  0.35f, 2.2f, 1.60f, 0.60f, 0.45f);
            EnableSss("Mat_SculptureLime",   WoxsenPalette.SssFoliageTint, 0.42f, 3.0f, 0.90f, 0.45f, 0.30f);

            // Subtle sunlit Fresnel rim sheen + GPU wind sway on foliage canopies & bougainvillea petals
            var windMap = new Dictionary<string, float>
            {
                { "Mat_FoliageDark",   0.10f },
                { "Mat_FoliageMid",    0.12f },
                { "Mat_HedgeLush",     0.06f },
                { "Mat_Bougainvillea", 0.08f },
            };
            foreach (string fmName in windMap.Keys)
            {
                if (!dict.TryGetValue(fmName, out Material fm) || fm == null) continue;
                fm.SetColor("_FresnelColor", WoxsenPalette.FresnelWarmRim);
                fm.SetFloat("_FresnelPower", 3.8f);
                fm.SetFloat("_FresnelStrength", 0.26f);
                fm.SetFloat("_WindStrength", windMap[fmName]);
                fm.SetFloat("_WindSpeed", 1.45f);
                fm.SetFloat("_WindHeightMin", 0.6f);
                EditorUtility.SetDirty(fm);
            }
            foreach (string flatName in new[] { "Mat_CampusLawn", "Mat_TurfDeep", "Mat_TurfStripeAlt", "Mat_CricketOutfield", "Mat_FlagSaffron", "Mat_SculptureLime" })
            {
                if (!dict.TryGetValue(flatName, out Material fm) || fm == null) continue;
                fm.SetFloat("_WindStrength", 0.0f);
                EditorUtility.SetDirty(fm);
            }
        }

        // Planar Reflections + Animated Voronoi Caustics Water Shader
        Shader waterShader = Shader.Find("Woxsen/WaterPlanarCaustics");
        if (waterShader != null && dict.TryGetValue("Mat_WaterTurquoise", out Material waterMat) && waterMat != null)
        {
            waterMat.shader = waterShader;
            waterMat.enableInstancing = true;
            waterMat.SetColor("_ShallowColor", WoxsenPalette.WaterTurquoise);
            waterMat.SetColor("_DeepColor", WoxsenPalette.WaterDeepTeal);
            waterMat.SetColor("_CausticColor", WoxsenPalette.CausticGlow);
            waterMat.SetColor("_SkyTopColor", WoxsenPalette.SkyTop);
            waterMat.SetColor("_SkyHorizonColor", WoxsenPalette.SkyHorizon);
            waterMat.SetFloat("_WaveSpeed", 0.85f);
            waterMat.SetFloat("_ReflectionDistortion", 0.028f);
            waterMat.SetFloat("_ReflectionStrength", 1.0f);
            waterMat.SetFloat("_CausticIntensity", 0.95f);
            waterMat.SetFloat("_FresnelPower", 4.2f);
            EditorUtility.SetDirty(waterMat);
        }

        // Fresnel Rim Light PBR Shader on architectural glass, solar panels, metals & accents
        Shader fresnelShader = Shader.Find("Woxsen/FresnelLit");
        if (fresnelShader != null)
        {
            void EnableFresnel(string matName, Color rimCol, float power, float strength)
            {
                if (!dict.TryGetValue(matName, out Material m) || m == null) return;
                var baseCol = m.GetColor("_BaseColor");
                var baseMap = m.GetTexture("_BaseMap");
                var baseSc = m.GetTextureScale("_BaseMap");
                var nrmMap = m.GetTexture("_BumpMap");
                float bumpSc = m.GetFloat("_BumpScale");
                var mgMap = m.GetTexture("_MetallicGlossMap");
                float smooth = m.GetFloat("_Smoothness");
                float metal = m.GetFloat("_Metallic");
                var occMap = m.GetTexture("_OcclusionMap");
                float occStr = m.GetFloat("_OcclusionStrength");

                m.shader = fresnelShader;
                m.enableInstancing = true;
                m.SetColor("_BaseColor", baseCol);
                m.SetTexture("_BaseMap", baseMap);
                m.SetTextureScale("_BaseMap", baseSc);
                m.SetFloat("_Metallic", metal);
                m.SetFloat("_Smoothness", smooth);

                if (nrmMap != null) { m.EnableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", nrmMap); m.SetFloat("_BumpScale", bumpSc); }
                else m.DisableKeyword("_NORMALMAP");
                if (mgMap != null) { m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_MetallicGlossMap", mgMap); }
                else m.DisableKeyword("_METALLICSPECGLOSSMAP");
                if (occMap != null) { m.EnableKeyword("_OCCLUSIONMAP"); m.SetTexture("_OcclusionMap", occMap); m.SetFloat("_OcclusionStrength", occStr); }
                else m.DisableKeyword("_OCCLUSIONMAP");

                m.SetColor("_FresnelColor", rimCol);
                m.SetFloat("_FresnelPower", power);
                m.SetFloat("_FresnelStrength", strength);
                EditorUtility.SetDirty(m);
            }

            EnableFresnel("Mat_GlazingTeal",   WoxsenPalette.FresnelSkyRim,  2.8f, 0.78f);
            EnableFresnel("Mat_HydGlassBlue",  WoxsenPalette.FresnelSkyRim,  2.8f, 0.78f);
            EnableFresnel("Mat_HydGlassGold",  WoxsenPalette.FresnelWarmRim, 2.8f, 0.72f);
            EnableFresnel("Mat_SolarDark",     WoxsenPalette.FresnelSkyRim,  3.2f, 0.55f);
            EnableFresnel("Mat_BrushedMetal",  WoxsenPalette.FresnelSkyRim,  3.5f, 0.45f);
            EnableFresnel("Mat_SteelCharcoal", WoxsenPalette.FresnelSkyRim,  3.5f, 0.45f);
            EnableFresnel("Mat_WoxsenCoral",   WoxsenPalette.FresnelWarmRim, 3.2f, 0.52f);
            EnableFresnel("Mat_GoalWhite",     WoxsenPalette.FresnelSkyRim,  3.6f, 0.35f);
            // Prepare Hyderabad residential facade for runtime Sunset/Night window glow
            if (dict.TryGetValue("Mat_HydResidentialFacade", out Material resMat) && resMat != null)
            {
                resMat.EnableKeyword("_EMISSION");
                resMat.SetColor("_EmissionColor", WoxsenPalette.ContactShadowDark * 0f);
                EditorUtility.SetDirty(resMat);
            }
        }

        // Upgrade asphalt road materials to Woxsen/RoadPBR (wet reflections, puddles & rain ripples!)
        Shader roadPbrShader = Shader.Find("Woxsen/RoadPBR");
        if (roadPbrShader != null)
        {
            foreach (string roadMatName in new[] { "Mat_AsphaltRoad", "Mat_HighwayAsphalt" })
            {
                if (!dict.TryGetValue(roadMatName, out Material rm) || rm == null) continue;
                var baseCol = rm.GetColor("_BaseColor");
                var baseMap = rm.GetTexture("_BaseMap");
                var baseSc = rm.GetTextureScale("_BaseMap");
                var nrmMap = rm.GetTexture("_BumpMap");
                float bumpSc = rm.GetFloat("_BumpScale");
                var mgMap = rm.GetTexture("_MetallicGlossMap");
                float smooth = rm.GetFloat("_Smoothness");
                float metal = rm.GetFloat("_Metallic");
                var occMap = rm.GetTexture("_OcclusionMap");
                float occStr = rm.GetFloat("_OcclusionStrength");

                rm.shader = roadPbrShader;
                rm.enableInstancing = true;
                rm.SetColor("_BaseColor", baseCol);
                rm.SetTexture("_BaseMap", baseMap);
                rm.SetTextureScale("_BaseMap", baseSc);
                rm.SetFloat("_Metallic", metal);
                rm.SetFloat("_Smoothness", smooth);
                if (nrmMap != null) { rm.EnableKeyword("_NORMALMAP"); rm.SetTexture("_BumpMap", nrmMap); rm.SetFloat("_BumpScale", bumpSc); rm.SetTextureScale("_BumpMap", baseSc); }
                else rm.DisableKeyword("_NORMALMAP");
                if (mgMap != null) { rm.EnableKeyword("_METALLICSPECGLOSSMAP"); rm.SetTexture("_MetallicGlossMap", mgMap); rm.SetTextureScale("_MetallicGlossMap", baseSc); }
                else rm.DisableKeyword("_METALLICSPECGLOSSMAP");
                if (occMap != null) { rm.EnableKeyword("_OCCLUSIONMAP"); rm.SetTexture("_OcclusionMap", occMap); rm.SetFloat("_OcclusionStrength", occStr); rm.SetTextureScale("_OcclusionMap", baseSc); }
                else rm.DisableKeyword("_OCCLUSIONMAP");
                rm.SetFloat("_WheelTrackGloss", 0.42f);
                rm.SetFloat("_PuddleScale", 0.045f);
                rm.SetFloat("_WetDarken", 0.62f);
                rm.SetFloat("_WetReflectionBoost", 1.45f);
                EditorUtility.SetDirty(rm);
            }
        }

        // Realistic Double-Sided Alpha-Cutout Subsurface Foliage Materials
        Shader foliageShader = Shader.Find("Woxsen/FoliageCutout");
        void MakeCutoutFoliage(string matName, string texBase, Color tint, Color sssCol, float cutoff, float windStr, float smoothness = 0.24f)
        {
            string albPath = $"{realTexDir}/{texBase}_Albedo.png";
            string nrmPath = $"{realTexDir}/{texBase}_Normal.png";
            ConfigureTexImp(albPath, TextureImporterType.Default,   true,  true,  true,  TextureWrapMode.Clamp, 1024, -0.55f);
            ConfigureTexImp(nrmPath, TextureImporterType.NormalMap, false, false, false, TextureWrapMode.Clamp, 1024, -0.35f);
            var alb = AssetDatabase.LoadAssetAtPath<Texture2D>(albPath);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath);

            string mPath = $"{MatDir}/{matName}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(mPath);
            Shader useShader = foliageShader != null ? foliageShader : urpLit;
            if (m == null)
            {
                m = new Material(useShader) { name = matName };
                AssetDatabase.CreateAsset(m, mPath);
            }
            else m.shader = useShader;

            m.enableInstancing = true;
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseMap", alb);
            m.SetFloat("_Cutoff", cutoff);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smoothness);
            if (nrm != null)
            {
                m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_BumpMap", nrm);
                m.SetFloat("_BumpScale", 0.90f);
            }
            if (foliageShader != null)
            {
                m.SetColor("_SSSColor", sssCol);
                m.SetFloat("_SSSDistortion", 0.48f);
                m.SetFloat("_SSSPower", 2.6f);
                m.SetFloat("_SSSScale", 1.25f);
                m.SetFloat("_SSSWrap", 0.56f);
                m.SetFloat("_SSSWrapStrength", 0.44f);
                m.SetFloat("_WindStrength", windStr);
                m.SetFloat("_WindSpeed", 1.45f);
            }
            else
            {
                m.SetFloat("_AlphaClip", 1f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_Cull", 0f);
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            EditorUtility.SetDirty(m);
            dict[matName] = m;
        }

        MakeCutoutFoliage("Mat_Leaf_Broadleaf",     "Tex_Leaf_Broadleaf",     new Color(0.95f, 0.98f, 0.92f), WoxsenPalette.SssFoliageTint, 0.25f, 0.055f, 0.22f);
        MakeCutoutFoliage("Mat_Leaf_Cypress",       "Tex_Leaf_Cypress",       new Color(0.92f, 0.96f, 0.90f), WoxsenPalette.SssFoliageTint, 0.24f, 0.038f, 0.20f);
        MakeCutoutFoliage("Mat_Leaf_Palm",          "Tex_Leaf_Palm",          new Color(0.96f, 0.98f, 0.92f), WoxsenPalette.SssFoliageTint, 0.26f, 0.075f, 0.28f);
        MakeCutoutFoliage("Mat_Leaf_Bougainvillea", "Tex_Leaf_Bougainvillea", new Color(1.00f, 0.98f, 0.98f), WoxsenPalette.SssPetalTint,   0.25f, 0.048f, 0.26f);

        // Yellow-black painted Indian median curbs texture
        Texture2D curbTex = BuildIndianCurbTexture();
        if (dict.TryGetValue("Mat_AsphaltMedianCurb", out Material curbMat) && curbTex != null)
        {
            curbMat.SetColor("_BaseColor", WoxsenPalette.GoalWhite);
            curbMat.SetTexture("_BaseMap", curbTex);
            curbMat.SetTextureScale("_BaseMap", new Vector2(1.5f, 1.5f));
            EditorUtility.SetDirty(curbMat);
        }

        // Traffic & roadside prop palette materials
        Make("Mat_AutoYellow",   WoxsenPalette.AutoRickshawYellow, 0.42f, 0.12f);
        Make("Mat_AutoGreen",    WoxsenPalette.AutoRickshawGreen,  0.38f, 0.08f);
        Make("Mat_TruckSaffron", WoxsenPalette.TruckSaffron,       0.32f, 0.10f);
        Make("Mat_TruckBlue",    WoxsenPalette.TruckBlue,          0.36f, 0.18f);

        // Speed breaker yellow/white chevron material
        Texture2D sbTex = BuildSpeedBreakerTexture();
        Make("Mat_SpeedBreaker", WoxsenPalette.GoalWhite, 0.26f, 0f);
        if (dict.TryGetValue("Mat_SpeedBreaker", out Material sbMat) && sbTex != null)
        {
            sbMat.SetTexture("_BaseMap", sbTex);
            sbMat.SetTextureScale("_BaseMap", new Vector2(4f, 1f));
            EditorUtility.SetDirty(sbMat);
        }

        // Road skid marks & monsoon puddles (transparent decals, zero extra fullscreen passes)
        dict["Mat_RoadSkid"] = BuildTransparentDecalMaterial("Mat_RoadSkid", BuildSkidMarkTexture(), 0.08f, 0.0f);
        dict["Mat_RoadPuddle"] = BuildTransparentDecalMaterial("Mat_RoadPuddle", BuildPuddleTexture(), 0.96f, 0.08f);

        // GPU-animated crossed-quad grass & scrub tuft material
        Texture2D grassTuftTex = BuildGrassTuftTexture();
        string gtPath = $"{MatDir}/Mat_GrassTuft.mat";
        Material gtMat = AssetDatabase.LoadAssetAtPath<Material>(gtPath);
        Shader gtShader = foliageShader != null ? foliageShader : urpLit;
        if (gtMat == null) { gtMat = new Material(gtShader) { name = "Mat_GrassTuft" }; AssetDatabase.CreateAsset(gtMat, gtPath); }
        else gtMat.shader = gtShader;
        gtMat.enableInstancing = true;
        gtMat.SetColor("_BaseColor", WoxsenPalette.GoalWhite);
        gtMat.SetTexture("_BaseMap", grassTuftTex);
        gtMat.SetFloat("_Cutoff", 0.24f);
        gtMat.SetFloat("_Smoothness", 0.18f);
        if (foliageShader != null)
        {
            gtMat.SetColor("_SSSColor", WoxsenPalette.SssFoliageTint);
            gtMat.SetFloat("_WindStrength", 0.07f);
            gtMat.SetFloat("_WindSpeed", 1.85f);
        }
        EditorUtility.SetDirty(gtMat);
        dict["Mat_GrassTuft"] = gtMat;

        string vcPath = $"{MatDir}/Mat_TerrainVertexColor.mat";
        Material vcMat = AssetDatabase.LoadAssetAtPath<Material>(vcPath);
        Shader vcShader = Shader.Find("Woxsen/TerrainDetail")
                          ?? Shader.Find("Universal Render Pipeline/Particles/Simple Lit")
                          ?? urpLit;
        if (vcMat == null)
        {
            vcMat = new Material(vcShader) { name = "Mat_TerrainVertexColor" };
            AssetDatabase.CreateAsset(vcMat, vcPath);
        }
        else vcMat.shader = vcShader;
        vcMat.SetColor("_BaseColor", WoxsenPalette.GoalWhite);
        vcMat.SetTexture("_BaseMap", tGround.Albedo);
        vcMat.SetTextureScale("_BaseMap", Vector2.one);
        vcMat.EnableKeyword("_NORMALMAP");
        vcMat.SetTexture("_BumpMap", tGround.Normal);
        vcMat.SetTextureScale("_BumpMap", Vector2.one);
        vcMat.SetFloat("_BumpScale", 0.65f);
        vcMat.EnableKeyword("_SPECGLOSSMAP");
        vcMat.SetTexture("_SpecGlossMap", tGround.MetallicGloss);
        vcMat.SetTextureScale("_SpecGlossMap", Vector2.one);
        if (vcMat.HasProperty("_Metallic")) vcMat.SetFloat("_Metallic", 0f);
        if (vcMat.HasProperty("_Smoothness")) vcMat.SetFloat("_Smoothness", 0.18f);
        if (vcMat.HasProperty("_DetailScale")) vcMat.SetFloat("_DetailScale", 0.085f);
        if (vcMat.HasProperty("_MacroBreakup")) vcMat.SetFloat("_MacroBreakup", 0.12f);
        if (vcMat.HasProperty("_RockColor")) vcMat.SetColor("_RockColor", WoxsenPalette.GraniteRock);
        if (vcMat.HasProperty("_RockStrataScale")) vcMat.SetFloat("_RockStrataScale", 0.85f);
        if (vcMat.HasProperty("_FresnelColor")) vcMat.SetColor("_FresnelColor", WoxsenPalette.FresnelWarmRim);
        if (vcMat.HasProperty("_FresnelStrength")) vcMat.SetFloat("_FresnelStrength", 0.12f);
        EditorUtility.SetDirty(vcMat);
        dict["Mat_TerrainVertexColor"] = vcMat;

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static Material BuildSkyboxMaterial()
    {
        string path = $"{MatDir}/Woxsen_Skybox.mat";
        Shader skyShader = Shader.Find("Woxsen/ProceduralCloudSky") ?? Shader.Find("Skybox/Procedural");
        Material sky = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (sky == null)
        {
            sky = new Material(skyShader) { name = "Woxsen_Skybox" };
            AssetDatabase.CreateAsset(sky, path);
        }
        else sky.shader = skyShader;
        if (sky.shader.name == "Woxsen/ProceduralCloudSky")
        {
            sky.SetColor("_SkyZenithColor", WoxsenPalette.SkyTop);
            sky.SetColor("_SkyHorizonColor", WoxsenPalette.SkyHorizon);
            sky.SetColor("_GroundColor", WoxsenPalette.DeccanEarth);
            sky.SetColor("_SunColor", WoxsenPalette.SunKey);
            sky.SetColor("_CloudColor", WoxsenPalette.GoalWhite);
            sky.SetColor("_CloudShadowColor", WoxsenPalette.CloudShadowBlue);
            sky.SetFloat("_SunSize", 0.028f);
            sky.SetFloat("_SunHalo", 0.42f);
            sky.SetFloat("_CloudCoverage", 0.56f);
            sky.SetFloat("_CloudSpeed", 0.012f);
            sky.SetFloat("_CloudScale", 1.20f);
            sky.SetFloat("_NightFactor", 0.0f);
            sky.SetFloat("_Exposure", 1.06f);
        }
        else
        {
            sky.SetFloat("_SunDisk", 2f);
            sky.SetFloat("_SunSize", 0.032f);
            sky.SetFloat("_AtmosphereThickness", 0.72f);
            sky.SetColor("_SkyTint", WoxsenPalette.SkyTop);
            sky.SetColor("_GroundColor", WoxsenPalette.DeccanEarth);
            sky.SetFloat("_Exposure", 1.12f);
        }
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
            bool needsUvs = false;
            foreach (var obj in objs)
            {
                if (obj is Material subMat && _mats.TryGetValue(subMat.name, out Material targetMat))
                {
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(subMat), targetMat);
                    changed = true;
                }
                else if (obj is Mesh m && (m.uv == null || m.uv.Length == 0 || m.tangents == null || m.tangents.Length == 0))
                {
                    needsUvs = true;
                }
            }
            if (changed || needsUvs) importer.SaveAndReimport();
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

        // Smoothly flatten eastern terrain behind the NH-65 gateway so the infinite Hyderabad city grid never clips hills
        if (x >= 1880f)
        {
            float flatT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1880f, 2000f, x));
            if (flatT >= 0.999f) return -0.15f;
            float baseH = 0f;
            return Mathf.Lerp(baseH, -0.15f, flatT);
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
            h += (WorldFbm(x, z, 0.032f, 3, 77) - 0.5f) * 1.15f * mask;
            return Mathf.Max(0f, h) * Mathf.Clamp01((minRoadDist - 30f) / 20f);
        }

        // Surrounding Kamkole Deccan rolling hills & broad flat-topped mesas (360° horizon bowl!)
        float distCampus = Mathf.Max(0f, Mathf.Max(
            Mathf.Max(-315f * S - x, x - 310f * S),
            Mathf.Max(-740f * S - z, z - 310f * S)
        ));
        if (distCampus > 25f)
        {
            float roadPassMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(45f, 190f, minRoadDist));
            float villageMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(220f, 440f, Vector2.Distance(p, new Vector2(1080f, 80f))));
            float hydMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(260f, 520f, Vector2.Distance(p, new Vector2(1750f, -60f))));
            float envMask = roadPassMask * villageMask * hydMask;
            if (envMask > 0.001f)
            {
                float ruralMask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, 110f, distCampus));
                float ruralSwell = (WorldFbm(x, z, 0.006f, 3, 91) - 0.5f) * 2.6f * ruralMask;
                if (distCampus <= 60f)
                    return ruralSwell * envMask;

                float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(70f, 460f, distCampus));
                float n1 = WorldFbm(x, z, 0.0015f, 3, 11);
                float n2 = WorldFbm(x, z, 0.0030f, 2, 31);
                float nBlend = Mathf.Clamp01(n1 * 0.72f + n2 * 0.28f);
                float mesa = 1f - Mathf.Pow(1f - nBlend, 1.65f);
                float baseRidge = Mathf.Lerp(26f, 76f, mesa) * rise;

                // Domain-warp coordinates by +/-55m fBm so mesa silhouettes curve organically!
                float wx = x + (WorldFbm(x, z, 0.0016f, 2, 17) - 0.5f) * 110f;
                float wz = z + (WorldFbm(x, z, 0.0016f, 2, 29) - 0.5f) * 110f;

                float hillMax = 0f;
                // West range (behind Cricket & Hostels)
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, -980f, -320f, 420f, 340f, 15f, 88f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, -1180f, -880f, 460f, 360f, -20f, 96f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, -920f, 260f, 380f, 290f, 25f, 72f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, -1450f, -100f, 480f, 400f, 10f, 108f));
                // South range (behind Football & SportX)
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, -480f, -1480f, 460f, 340f, -12f, 92f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 220f, -1520f, 500f, 360f, 18f, 104f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 920f, -1380f, 460f, 350f, -25f, 86f));
                // East / SE range (behind Admin & Offroad)
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 820f, -780f, 420f, 340f, 22f, 94f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 1360f, -860f, 480f, 380f, -15f, 105f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 1880f, -1080f, 520f, 380f, 12f, 96f));
                // North range (beyond NH-65)
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, -640f, 960f, 460f, 340f, -18f, 84f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 120f, 920f, 480f, 330f, 10f, 92f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 840f, 860f, 440f, 340f, -14f, 82f));
                hillMax = Mathf.Max(hillMax, FlatTopHill(wx, wz, 1580f, 740f, 480f, 350f, 20f, 90f));

                float strata = (WorldRidged(x, z, 0.0042f, 3, 43) - 0.35f) * 11f * Mathf.Clamp01(hillMax / 45f);
                float hillVaried = hillMax > 0.1f ? hillMax + (n2 - 0.5f) * 14f * Mathf.Clamp01(hillMax / 40f) + strata : 0f;
                return Mathf.Clamp(Mathf.Max(baseRidge, hillVaried) + ruralSwell, -2f, 116f) * envMask;
            }
        }
        return 0f;
    }

    private static float FlatTopHill(float x, float z, float cx, float cz, float rx, float rz, float yawDeg, float height, float flatTopFrac = 0.38f)
    {
        float dx = x - cx, dz = z - cz;
        float rad = -yawDeg * Mathf.Deg2Rad;
        float cs = Mathf.Cos(rad), sn = Mathf.Sin(rad);
        float lx = (dx * cs - dz * sn) / rx;
        float lz = (dx * sn + dz * cs) / rz;
        float d = Mathf.Sqrt(lx * lx + lz * lz);
        if (d >= 1f) return 0f;
        if (d <= flatTopFrac) return height;
        float t = 1f - (d - flatTopFrac) / (1f - flatTopFrac);
        return height * t * t * (3f - 2f * t);
    }

    private static float Bump(float x, float z, float cx, float cz, float r, float height)
    {
        float d = Vector2.Distance(new Vector2(x, z), new Vector2(cx, cz));
        if (d >= r) return 0f;
        float t = 1f - (d / r);
        return height * t * t * (3f - 2f * t);
    }

    private static Color GetTerrainColor(float x, float z, float h, float normalY)
    {
        float ux = x / S, uz = z / S;
        float micro = WorldFbm(x, z, 0.018f, 3, 61);
        if (ux >= -10f && ux <= 228f && uz >= -332f && uz <= -166f)
            return Color.Lerp(WoxsenPalette.OffroadDirt, WoxsenPalette.DeccanEarth, (micro - 0.5f) * 0.25f + 0.15f);

        bool inCampus =
            (ux >= -25f && ux <= 245f && uz >= -170f && uz <= 52f) ||
            (ux >= -235f && ux <= 100f && uz >= -480f && uz <= -308f) ||
            (ux >= -305f && ux <= 145f && uz >= -725f && uz <= -455f);
        if (inCampus) return Color.Lerp(WoxsenPalette.CampusLawn, WoxsenPalette.FieldOlive, (micro - 0.5f) * 0.16f + 0.08f);

        float angle = 0.21f;
        float warpX = (WorldFbm(x, z, 0.0055f, 2, 131) - 0.5f) * 48f;
        float warpZ = (WorldFbm(x, z, 0.0055f, 2, 149) - 0.5f) * 48f;
        float rx = (x + warpX) * Mathf.Cos(angle) - (z + warpZ) * Mathf.Sin(angle);
        float rz = (x + warpX) * Mathf.Sin(angle) + (z + warpZ) * Mathf.Cos(angle);
        int cellX = Mathf.FloorToInt(rx / 105f);
        int cellZ = Mathf.FloorToInt(rz / 84f);
        int hash = Mathf.Abs(cellX * 73856093 ^ cellZ * 19349663) % 5;
        Color baseCol = hash switch
        {
            0 => WoxsenPalette.FieldOlive,
            1 => WoxsenPalette.FieldHarvest,
            2 => WoxsenPalette.FieldDry,
            3 => WoxsenPalette.DeccanEarth,
            _ => WoxsenPalette.FieldOlive,
        };
        // Organic +/-10% micro-tonal variation across farmland cells
        Color tintTarget = (micro > 0.5f) ? WoxsenPalette.FieldDry : WoxsenPalette.FieldOlive;
        baseCol = Color.Lerp(baseCol, tintTarget, Mathf.Abs(micro - 0.5f) * 0.28f);

        if (h > 14f)
        {
            Color slopeCol = Color.Lerp(WoxsenPalette.FieldOlive, WoxsenPalette.FoliageDark, 0.22f);
            float tSlope = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14f, 45f, h));
            baseCol = Color.Lerp(baseCol, slopeCol, tSlope);
        }
        if (h > 58f)
        {
            Color crestCol = Color.Lerp(WoxsenPalette.FieldOlive, WoxsenPalette.GraniteRock, 0.45f);
            float tCrest = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(58f, 105f, h));
            baseCol = Color.Lerp(baseCol, crestCol, tCrest);
        }
        // Steeper Deccan rock-face exposure on hillside facets
        if (h > 16f && normalY < 0.945f)
        {
            float rockT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.945f, 0.855f, normalY));
            baseCol = Color.Lerp(baseCol, WoxsenPalette.GraniteRock, rockT * 0.65f);
        }
        return baseCol;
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
        // Adaptive grid: fine 8m cells inside core campus (silky 20m hostel slope!), 34m outside for WebGL perf
        float[] xs = BuildAxisCoords(TerrainMinX, TerrainMaxX, -460f, 420f, 8f, TerrainStep);
        float[] zs = BuildAxisCoords(TerrainMinZ, TerrainMaxZ, -1120f, 440f, 8f, TerrainStep);
        int nx = xs.Length - 1;
        int nz = zs.Length - 1;

        var verts = new List<Vector3>(nx * nz * 6);
        var cols = new List<Color>(nx * nz * 6);
        var uvs = new List<Vector2>(nx * nz * 6);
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

        float CellAoFactor(int ix, int iz, float h)
        {
            int x0 = Mathf.Max(0, ix - 1), x1 = Mathf.Min(nx, ix + 1);
            int z0 = Mathf.Max(0, iz - 1), z1 = Mathf.Min(nz, iz + 1);
            float avg = 0.25f * (grid[x0, iz].y + grid[x1, iz].y + grid[ix, z0].y + grid[ix, z1].y);
            float diff = avg - h;
            if (diff <= 0.25f) return 0f;
            return Mathf.Clamp01((diff - 0.25f) / 3.5f) * 0.22f;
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
                {
                    float ny1 = Mathf.Abs(Vector3.Cross(v01 - v00, v11 - v00).normalized.y);
                    Color col1 = Color.Lerp(GetTerrainColor(c1.x, c1.z, c1.y, ny1), WoxsenPalette.ShadowAmbient, CellAoFactor(ix, iz, c1.y));
                    AddFlatTri(verts, cols, uvs, tris, v00, v01, v11, col1);
                }
                if (!InsideAmphitheaterCutout(c2.x, c2.z))
                {
                    float ny2 = Mathf.Abs(Vector3.Cross(v11 - v00, v10 - v00).normalized.y);
                    Color col2 = Color.Lerp(GetTerrainColor(c2.x, c2.z, c2.y, ny2), WoxsenPalette.ShadowAmbient, CellAoFactor(ix + 1, iz + 1, c2.y));
                    AddFlatTri(verts, cols, uvs, tris, v00, v11, v10, col2);
                }
            }
        }

        Mesh m = new Mesh { name = "Woxsen_GroundMesh", indexFormat = IndexFormat.UInt32 };
        m.SetVertices(verts);
        m.SetColors(cols);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateTangents();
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

    private static void AddFlatTri(List<Vector3> verts, List<Color> cols, List<Vector2> uvs, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        const float terrainUvScale = 0.04f;
        int i = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c);
        cols.Add(col); cols.Add(col); cols.Add(col);
        uvs.Add(new Vector2(a.x * terrainUvScale, a.z * terrainUvScale));
        uvs.Add(new Vector2(b.x * terrainUvScale, b.z * terrainUvScale));
        uvs.Add(new Vector2(c.x * terrainUvScale, c.z * terrainUvScale));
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
        const float yMedianGrass = 0.20f;
        const float yCurbTop = 0.21f;

        // NH-65 4-lane divided highway: two 15.0m carriageways + 3.2m continuous bush median (total 33.2m for multiplayer!)
        AddDividedBoulevard(hwyBuilder, curbBuilder, medianLawnBuilder, lineBuilder,
            Nh65Points, laneWidth: 15.0f, medianWidth: 3.2f, yRoad, yCurbTop, yMedianGrass, yLine,
            sampleStep: 18f, spacing: 10.5f, hasDoubleLaneDash: true, nh65Medians);

        // Main Entrance Parkway (Main Gate -> Roundabout #1): two 10.5m carriageways + 13.0m lush green median (total 34m!)
        AddDividedBoulevard(roadBuilder, curbBuilder, medianLawnBuilder, lineBuilder,
            EntranceAvenue, laneWidth: 10.5f, medianWidth: 13.0f, yRoad, yCurbTop, yMedianGrass, yLine,
            sampleStep: 10f, spacing: 12f, hasDoubleLaneDash: true, parkwayMedians);

        // Roundabout #1 (Main Gate Fountain — wider 19m drivable ring + bevelled kerb!)
        AddRing(roadBuilder, Roundabout1Pos, 17.5f, 36.5f, 36, yRoad);
        AddBevelRing(curbBuilder, Roundabout1Pos, 16.5f, 17.7f, 36, yRoad, yCurbTop);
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

        // Roundabout #2 (Road Fountain overlooking the -5m Hostel decline — wider 15.5m ring + bevelled kerb!)
        AddRing(roadBuilder, Roundabout2Pos, 13.5f, 29.0f, 32, yRoad);
        AddBevelRing(curbBuilder, Roundabout2Pos, 12.6f, 13.7f, 32, yRoad, yCurbTop);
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

        // Sloped bevelled concrete median edges (flush down to yRoad — car can never wedge underneath!)
        AddBevelCurbRibbon(curb, OffsetPolyline(pts, -(halfMed + 0.25f)), 0.55f, yRoad, yCurb, sampleStep);
        AddBevelCurbRibbon(curb, OffsetPolyline(pts, +(halfMed + 0.25f)), 0.55f, yRoad, yCurb, sampleStep);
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
        var groundCol = GameObject.Find("Woxsen_Ground")?.GetComponent<MeshCollider>();
        float SampleGroundY(float x, float z)
        {
            if (groundCol != null && groundCol.Raycast(new Ray(new Vector3(x, 80f, z), Vector3.down), out RaycastHit hit, 160f))
                return hit.point.y;
            return GetTerrainHeight(x, z);
        }

        var samples = SamplePolyline(OffroadShortcut, 1.5f);
        int n = samples.Count;
        var cumDist = new float[n];
        for (int i = 1; i < n; i++) cumDist[i] = cumDist[i - 1] + Vector2.Distance(samples[i - 1], samples[i]);
        float totalLen = cumDist[n - 1];
        float halfW = 5.4f;

        Vector2 PerpAt(int idx)
        {
            Vector2 dir = idx == 0 ? (samples[1] - samples[0]).normalized
                        : idx == n - 1 ? (samples[n - 1] - samples[n - 2]).normalized
                        : (samples[idx + 1] - samples[idx - 1]).normalized;
            return new Vector2(-dir.y, dir.x) * halfW;
        }

        float YOffAt(int idx)
        {
            float dEnd = Mathf.Min(cumDist[idx], totalLen - cumDist[idx]);
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 6f, dEnd));
            return Mathf.Lerp(0.15f, 0.28f, t);
        }

        for (int i = 0; i < n - 1; i++)
        {
            Vector2 a = samples[i], b = samples[i + 1];
            Vector2 pa = PerpAt(i), pb = PerpAt(i + 1);
            float ya = YOffAt(i), yb = YOffAt(i + 1);

            Vector3 aL = new Vector3(a.x - pa.x, SampleGroundY(a.x - pa.x, a.y - pa.y) + ya, a.y - pa.y);
            Vector3 aC = new Vector3(a.x,        SampleGroundY(a.x,        a.y)        + ya, a.y);
            Vector3 aR = new Vector3(a.x + pa.x, SampleGroundY(a.x + pa.x, a.y + pa.y) + ya, a.y + pa.y);

            Vector3 bL = new Vector3(b.x - pb.x, SampleGroundY(b.x - pb.x, b.y - pb.y) + yb, b.y - pb.y);
            Vector3 bC = new Vector3(b.x,        SampleGroundY(b.x,        b.y)        + yb, b.y);
            Vector3 bR = new Vector3(b.x + pb.x, SampleGroundY(b.x + pb.x, b.y + pb.y) + yb, b.y + pb.y);

            dirtTrack.AddQuad(aL, aC, bC, bL);
            dirtTrack.AddQuad(aC, aR, bR, bC);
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
        // Row of 7 international flagpoles lining the NW corner of the Mound Lawn (animated breeze flutter!)
        var flagGo = PlaceFbx("Woxsen_FlagpoleRow", "Arrival_Flagpoles", V(40f, 2f), -35f, academic, false);
        if (flagGo != null) flagGo.AddComponent<WoxsenFlagFlutter>();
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

        // Build all 14 reusable tall Hyderabad skyscraper & urban building prefabs and wire infinite procedural city!
        var hydPrefabs = BuildAndRemapHyderabadPrefabs();
        if (hydPrefabs.Count > 0)
        {
            var cityGo = new GameObject("Hyderabad_InfiniteCity");
            cityGo.transform.SetParent(highway, false);
            var gen = cityGo.AddComponent<F1India.Track.HyderabadCityGenerator>();
            gen.CityOrigin = new Vector3(2040f, 0f, -353.55f);
            gen.BlockSize = 140f;
            gen.RoadWidth = 24f;
            gen.FlyoverHeight = 7.4f;
            gen.ViewRadiusChunks = 4;
            gen.MaxSpawnsPerFrame = 8;
            gen.MinChunkX = 0;

            List<GameObject> PickList(params string[] names)
            {
                var list = new List<GameObject>();
                foreach (var n in names)
                    if (hydPrefabs.TryGetValue(n, out GameObject pf)) list.Add(pf);
                return list;
            }

            gen.SupertallPrefabs = PickList(
                "Hyd_Tower_IconicSpire", "Hyd_Tower_FinancialTwin", "Hyd_Tower_DiamondBlade",
                "Hyd_Tower_LuxuryHighRise", "Hyd_Tower_CyberGlass", "Hyd_Tower_CantileverCube"
            ).ToArray();
            gen.MidRisePrefabs = PickList(
                "Hyd_Tower_CyberGateway", "Hyd_Tower_TechParkLShape", "Hyd_Tower_EmeraldResidences",
                "Hyd_Tower_MidRiseOffice", "Hyd_Bldg_TechCampusBlock"
            ).ToArray();
            gen.CommercialInfillPrefabs = PickList(
                "Hyd_Bldg_MallPlaza", "Hyd_Bldg_CommercialComplex", "Hyd_Bldg_UrbanApartments"
            ).ToArray();

            var treeList = new List<GameObject>();
            foreach (var tn in new[] { "Woxsen_Tree_Palm", "Woxsen_Tree_Neem", "Woxsen_Tree_Cypress" })
            {
                var tp = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/{tn}.fbx");
                if (tp != null) treeList.Add(tp);
            }
            gen.StreetTreePrefabs = treeList.ToArray();
            gen.StreetLampPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Woxsen_StreetLamp.fbx");
            gen.BougainvilleaPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Woxsen_FloweringBush.fbx");
            if (hydPrefabs.TryGetValue("Hyd_Prop_BoostArch", out GameObject archPf)) gen.BoostArchPrefab = archPf;
            if (hydPrefabs.TryGetValue("Hyd_Prop_RoundaboutMonument", out GameObject monPf)) gen.RoundaboutMonumentPrefab = monPf;
            gen.BillboardPrefabs = PickList(
                "Hyd_Prop_Billboard_0", "Hyd_Prop_Billboard_1", "Hyd_Prop_Billboard_2", "Hyd_Prop_Billboard_3"
            ).ToArray();
            gen.NeonSignPrefabs = PickList(
                "Hyd_Prop_NeonSign_0", "Hyd_Prop_NeonSign_1", "Hyd_Prop_NeonSign_2", "Hyd_Prop_NeonSign_3"
            ).ToArray();
            if (hydPrefabs.TryGetValue("Hyd_Prop_PowerPole", out GameObject polePf)) gen.PowerPolePrefab = polePf;
            if (hydPrefabs.TryGetValue("Hyd_Prop_TrafficSignal", out GameObject sigPf)) gen.TrafficSignalPrefab = sigPf;
            if (hydPrefabs.TryGetValue("Hyd_Prop_ShopStall", out GameObject stallPf)) gen.ShopStallPrefab = stallPf;

            gen.AsphaltMat = _mats["Mat_HighwayAsphalt"];
            gen.RoadLineMat = _mats["Mat_RoadLine"];
            gen.SidewalkMat = _mats["Mat_RawConcrete"];
            gen.PlazaMat = _mats["Mat_PrecastFacade"];
            gen.KerbRedMat = _mats["Mat_WoxsenCoral"];
            gen.KerbWhiteMat = _mats["Mat_GoalWhite"];
            gen.WireMat = _mats["Mat_SteelCharcoal"];

            // Attach dense road-locked AI Indian city traffic (auto, sedan, TSRTC bus, lorry, scooter)!
            var traffic = cityGo.AddComponent<F1India.Hazards.HyderabadTrafficManager>();
            traffic.CityGen = gen;
            if (hydPrefabs.TryGetValue("Hyd_Traffic_Auto", out GameObject autoPf)) traffic.AutoPrefab = autoPf;
            if (hydPrefabs.TryGetValue("Hyd_Traffic_Sedan", out GameObject sedanPf)) traffic.SedanPrefab = sedanPf;
            traffic.VehiclePrefabs = PickList(
                "Hyd_Traffic_Auto", "Hyd_Traffic_Sedan", "Hyd_Traffic_Bus", "Hyd_Traffic_Truck", "Hyd_Traffic_Scooter"
            ).ToArray();
            traffic.TrafficCount = 52;

            var crowd = cityGo.AddComponent<F1India.Hazards.WoxsenCrowdManager>();
            crowd.CityGen = gen;
            crowd.CrowdCount = 80;

            cityGo.AddComponent<F1India.Hazards.WoxsenHeatManager>();
            cityGo.AddComponent<F1India.Track.WoxsenChallengeManager>();
        }
    }

    private static Dictionary<string, GameObject> BuildAndRemapHyderabadPrefabs()
    {
        const string hydModelsDir = "Assets/_Project/Art/Models/Hyderabad";
        const string hydPrefabDir = "Assets/_Project/Prefabs/Hyderabad";
        var result = new Dictionary<string, GameObject>();
        if (!Directory.Exists(Path.Combine(Directory.GetCurrentDirectory(), hydModelsDir))) return result;
        if (!AssetDatabase.IsValidFolder(hydPrefabDir))
        {
            if (!AssetDatabase.IsValidFolder("Assets/_Project/Prefabs"))
                AssetDatabase.CreateFolder("Assets/_Project", "Prefabs");
            AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Hyderabad");
        }

        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { hydModelsDir });
        foreach (string guid in guids)
        {
            string fbxPath = AssetDatabase.GUIDToAssetPath(guid);
            if (!fbxPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
            var imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (imp != null)
            {
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
                bool changed = false;
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
                {
                    if (obj is Material sub && _mats.TryGetValue(sub.name, out Material pm))
                    {
                        imp.AddRemap(new AssetImporter.SourceAssetIdentifier(sub), pm);
                        changed = true;
                    }
                }
                if (changed) imp.SaveAndReimport();
            }

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (modelAsset == null) continue;
            string name = Path.GetFileNameWithoutExtension(fbxPath);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            root.name = name;
            root.isStatic = !name.Contains("Traffic_");

            // Enforce remapped materials + fit clean BoxCollider for future city collisions
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = mr.sharedMaterials;
                bool dirty = false;
                for (int mi = 0; mi < mats.Length; mi++)
                {
                    if (mats[mi] != null && _mats.TryGetValue(mats[mi].name, out Material pm) && mats[mi] != pm)
                    {
                        mats[mi] = pm;
                        dirty = true;
                    }
                }
                if (dirty) mr.sharedMaterials = mats;
                if (!hasBounds) { bounds = mr.bounds; hasBounds = true; }
                else bounds.Encapsulate(mr.bounds);
            }
            if (hasBounds && !name.Contains("BoostArch") && !name.Contains("RoundaboutMonument")
                && !name.Contains("TrafficSignal") && !name.Contains("NeonSign") && !name.Contains("Billboard"))
            {
                var bc = root.GetComponent<BoxCollider>();
                if (bc == null) bc = root.AddComponent<BoxCollider>();
                bc.center = root.transform.InverseTransformPoint(bounds.center);
                bc.size = bounds.size;
            }

            string prefabPath = $"{hydPrefabDir}/{name}.prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            result[name] = saved;
        }
        AssetDatabase.SaveAssets();
        return result;
    }

    // -----------------------------------------------------------------------
    // 6. Populate Road Medians with Bushes, Flowering Shrubs, Palms & Lamps
    // -----------------------------------------------------------------------
    private static void PopulateRoadMedians(List<MedianSpot> nh65, List<MedianSpot> parkway, List<MedianSpot> campus, Transform props)
    {
        // NH-65 highway median (OUTSIDE Woxsen): continuous dense lush bushes + flowering bougainvillea, occasional lamps
        for (int i = 0; i < nh65.Count; i++)
        {
            var s = nh65[i];
            if (i % 6 == 0)
            {
                var lp = PlaceFbx("Woxsen_StreetLamp", $"HwyLamp_{i}", s.Pos, s.YawDeg + 90f, props, false);
                if (lp != null) _streetLampPositions.Add(lp.transform.position);
            }
            if (i % 2 == 0)
            {
                var h = PlaceFbx("Woxsen_BushHedge", $"HwyHedge_{i}", s.Pos, s.YawDeg + 90f, props, false, 1.0f);
                if (h != null) h.transform.localScale = new Vector3(1.18f, 1.0f, 0.70f);
            }
            else
                PlaceFbx("Woxsen_FloweringBush", $"HwyFlower_{i}", s.Pos, s.YawDeg, props, false, 0.62f);
        }

        // Main Entrance Parkway (INSIDE Woxsen, 13.0m median): double hedge border + palms/cypresses + street lights!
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
                PlaceFbx("Woxsen_Tree_Palm", $"PkwyPalm_{i}", s.Pos, (i * 47f) % 360f, props, false, 1.08f);
                var lp = PlaceFbx("Woxsen_StreetLamp", $"PkwyLamp_{i}", s.Pos + perp * 1.8f, s.YawDeg + 90f, props, false);
                if (lp != null) _streetLampPositions.Add(lp.transform.position);
            }
            else
            {
                PlaceFbx("Woxsen_Tree_Cypress", $"PkwyCypress_{i}", s.Pos, (i * 31f) % 360f, props, false, 0.95f);
                PlaceFbx("Woxsen_FloweringBush", $"PkwyFlower_{i}", s.Pos - perp * 1.6f, (i * 73f) % 360f, props, false, 0.85f);
                var lp = PlaceFbx("Woxsen_StreetLamp", $"PkwyLamp_{i}", s.Pos - perp * 1.8f, s.YawDeg + 90f, props, false);
                if (lp != null) _streetLampPositions.Add(lp.transform.position);
            }
        }

        // Primary 2-lane campus roads (INSIDE Woxsen, 3.0m median): trees + street lights + low accent bushes!
        for (int i = 0; i < campus.Count; i++)
        {
            var s = campus[i];
            if (i % 2 == 0)
            {
                var lp = PlaceFbx("Woxsen_StreetLamp", $"CampLamp_{i}", s.Pos, s.YawDeg + 90f, props, false, 0.92f);
                if (lp != null) _streetLampPositions.Add(lp.transform.position);
                if (i % 4 == 0)
                {
                    var h = PlaceFbx("Woxsen_BushHedge", $"CampHedge_{i}", s.Pos, s.YawDeg + 90f, props, false, 1.0f);
                    if (h != null) h.transform.localScale = new Vector3(0.85f, 0.82f, 0.58f);
                }
                else
                {
                    PlaceFbx("Woxsen_FloweringBush", $"CampFlower_{i}", s.Pos, (i * 61f) % 360f, props, false, 0.50f);
                }
            }
            else if (i % 4 == 1)
            {
                PlaceFbx("Woxsen_Tree_Palm", $"CampPalm_{i}", s.Pos, (i * 43f) % 360f, props, false, 0.88f);
            }
            else
            {
                PlaceFbx("Woxsen_Tree_Cypress", $"CampCypress_{i}", s.Pos, (i * 29f) % 360f, props, false, 0.76f);
            }
        }
    }

    private struct ForestTreeInstance
    {
        public int TreeType; // 0=Neem, 1=Banyan, 2=Cypress, 3=Palm
        public Vector3 Pos;
        public float YawDeg;
        public float Scale;
        public Vector2 LeanDeg;
    }

    private static int BakeForestChunks(List<ForestTreeInstance> instances, Transform parent)
    {
        // Delete any stale forest chunk mesh assets from earlier builds
        string fullMeshDir = Path.Combine(Directory.GetCurrentDirectory(), MeshDir);
        if (Directory.Exists(fullMeshDir))
        {
            foreach (string file in Directory.GetFiles(fullMeshDir, "Woxsen_ForestChunk_*.asset"))
            {
                string rel = $"{MeshDir}/{Path.GetFileName(file)}";
                AssetDatabase.DeleteAsset(rel);
            }
        }

        string[] slotMatNames = { "Mat_BarkBrown", "Mat_PalmBark", "Mat_Leaf_Broadleaf", "Mat_Leaf_Cypress", "Mat_Leaf_Palm" };
        string[] fbxNames = { "Woxsen_Tree_Neem", "Woxsen_Tree_Banyan", "Woxsen_Tree_Cypress", "Woxsen_Tree_Palm" };
        var matSlotMap = new Dictionary<string, int>();
        for (int s = 0; s < slotMatNames.Length; s++) matSlotMap[slotMatNames[s]] = s;

        var slotMats = new Material[slotMatNames.Length];
        for (int s = 0; s < slotMatNames.Length; s++) slotMats[s] = _mats[slotMatNames[s]];

        // Load lightweight *_LOD.fbx template mesh geometry once per tree species (fallback to full FBX)
        var tplVerts = new Vector3[fbxNames.Length][];
        var tplNorms = new Vector3[fbxNames.Length][];
        var tplUvs = new Vector2[fbxNames.Length][];
        var tplTrisBySlot = new List<int>[fbxNames.Length][];
        for (int t = 0; t < fbxNames.Length; t++)
        {
            tplTrisBySlot[t] = new List<int>[slotMatNames.Length];
            for (int s = 0; s < slotMatNames.Length; s++) tplTrisBySlot[t][s] = new List<int>();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/{fbxNames[t]}_LOD.fbx")
                      ?? AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/{fbxNames[t]}.fbx");
            if (prefab == null) { Debug.LogWarning($"[BuildWoxsenCampus] Missing tree FBX: {fbxNames[t]}"); continue; }
            var mf = prefab.GetComponentInChildren<MeshFilter>();
            var mr = prefab.GetComponentInChildren<MeshRenderer>();
            if (mf == null || mf.sharedMesh == null || mr == null) continue;

            Mesh mesh = mf.sharedMesh;
            var localVerts = mesh.vertices;
            var localNorms = mesh.normals;
            var localUvs = mesh.uv;
            var l2w = mf.transform.localToWorldMatrix;
            tplVerts[t] = new Vector3[localVerts.Length];
            tplNorms[t] = new Vector3[localVerts.Length];
            tplUvs[t] = new Vector2[localVerts.Length];
            for (int v = 0; v < localVerts.Length; v++)
            {
                Vector3 lv = l2w.MultiplyPoint3x4(localVerts[v]);
                Vector3 ln = (localNorms != null && v < localNorms.Length) ? l2w.MultiplyVector(localNorms[v]).normalized : Vector3.up;
                tplVerts[t][v] = lv;
                tplNorms[t][v] = ln;
                if (localUvs != null && v < localUvs.Length)
                    tplUvs[t][v] = localUvs[v];
                else
                {
                    float ax = Mathf.Abs(ln.x), ay = Mathf.Abs(ln.y), az = Mathf.Abs(ln.z);
                    tplUvs[t][v] = (ay >= ax && ay >= az) ? new Vector2(lv.x, lv.z) * 0.20f
                                 : (ax >= az) ? new Vector2(lv.z, lv.y) * 0.20f
                                              : new Vector2(lv.x, lv.y) * 0.20f;
                }
            }

            var sharedMats = mr.sharedMaterials;
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                int slot = 1; // default foliage dark
                if (sm < sharedMats.Length && sharedMats[sm] != null && matSlotMap.TryGetValue(sharedMats[sm].name, out int mapped))
                    slot = mapped;
                tplTrisBySlot[t][slot].AddRange(mesh.GetTriangles(sm));
            }
        }

        // Partition instances into a 5 x 4 spatial grid for clean frustum culling in WebGL
        const int gridX = 5, gridZ = 4;
        var buckets = new List<ForestTreeInstance>[gridX, gridZ];
        for (int cx = 0; cx < gridX; cx++)
            for (int cz = 0; cz < gridZ; cz++)
                buckets[cx, cz] = new List<ForestTreeInstance>();

        foreach (var inst in instances)
        {
            if (inst.TreeType < 0 || inst.TreeType >= fbxNames.Length || tplVerts[inst.TreeType] == null) continue;
            int cx = Mathf.Clamp(Mathf.FloorToInt(Mathf.InverseLerp(TerrainMinX, TerrainMaxX, inst.Pos.x) * gridX), 0, gridX - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt(Mathf.InverseLerp(TerrainMinZ, TerrainMaxZ, inst.Pos.z) * gridZ), 0, gridZ - 1);
            buckets[cx, cz].Add(inst);
        }

        Transform forestRoot = new GameObject("Forest_Chunks").transform;
        forestRoot.SetParent(parent, false);

        int bakedCount = 0;
        for (int cx = 0; cx < gridX; cx++)
        {
            for (int cz = 0; cz < gridZ; cz++)
            {
                var bucket = buckets[cx, cz];
                if (bucket.Count == 0) continue;

                var verts = new List<Vector3>(bucket.Count * 220);
                var norms = new List<Vector3>(bucket.Count * 220);
                var uvs = new List<Vector2>(bucket.Count * 220);
                var trisBySlot = new List<int>[slotMatNames.Length];
                for (int s = 0; s < slotMatNames.Length; s++) trisBySlot[s] = new List<int>(bucket.Count * 40);

                foreach (var inst in bucket)
                {
                    int t = inst.TreeType;
                    var tv = tplVerts[t];
                    var tn = tplNorms[t];
                    var tu = tplUvs[t];
                    int baseVert = verts.Count;
                    Quaternion q = Quaternion.Euler(inst.LeanDeg.x, inst.YawDeg, inst.LeanDeg.y);
                    float sc = inst.Scale;
                    Vector3 pos = inst.Pos;
                    for (int vi = 0; vi < tv.Length; vi++)
                    {
                        verts.Add(pos + q * (tv[vi] * sc));
                        norms.Add(q * tn[vi]);
                        uvs.Add(tu[vi]);
                    }
                    for (int s = 0; s < slotMatNames.Length; s++)
                    {
                        var src = tplTrisBySlot[t][s];
                        var dst = trisBySlot[s];
                        for (int ti = 0; ti < src.Count; ti++) dst.Add(baseVert + src[ti]);
                    }
                    bakedCount++;
                }

                // Keep only non-empty submeshes with matching materials
                var activeMats = new List<Material>();
                var activeTris = new List<List<int>>();
                for (int s = 0; s < slotMatNames.Length; s++)
                {
                    if (trisBySlot[s].Count == 0) continue;
                    activeMats.Add(slotMats[s]);
                    activeTris.Add(trisBySlot[s]);
                }

                Mesh chunkMesh = new Mesh { name = $"Woxsen_ForestChunk_{cx}_{cz}", indexFormat = IndexFormat.UInt32 };
                chunkMesh.SetVertices(verts);
                chunkMesh.SetNormals(norms);
                chunkMesh.SetUVs(0, uvs);
                chunkMesh.subMeshCount = activeTris.Count;
                for (int s = 0; s < activeTris.Count; s++) chunkMesh.SetTriangles(activeTris[s], s);
                chunkMesh.RecalculateTangents();
                chunkMesh.RecalculateBounds();
                SaveMeshAsset(chunkMesh, $"{MeshDir}/Woxsen_ForestChunk_{cx}_{cz}.asset");

                var go = new GameObject($"ForestChunk_{cx}_{cz}");
                go.transform.SetParent(forestRoot, false);
                go.AddComponent<MeshFilter>().sharedMesh = chunkMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = activeMats.ToArray();
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
        }

        // Attach spatial trunk collider manager covering ALL ~10,871 baked forest & mountain trees!
        float[] trunkRadii = { 0.38f, 0.72f, 0.26f, 0.32f }; // Neem, Banyan, Cypress, Palm
        var trunkList = new List<WoxsenForestColliderManager.TreeTrunk>(instances.Count);
        foreach (var inst in instances)
        {
            if (inst.TreeType < 0 || inst.TreeType >= trunkRadii.Length) continue;
            trunkList.Add(new WoxsenForestColliderManager.TreeTrunk
            {
                Position = inst.Pos,
                Radius = trunkRadii[inst.TreeType] * inst.Scale
            });
        }
        var colMgr = forestRoot.gameObject.AddComponent<WoxsenForestColliderManager>();
        colMgr.Trunks = trunkList.ToArray();
        colMgr.CellSize = 32f;
        colMgr.ActivationRadius = 45f;
        colMgr.PoolSize = 32;
        colMgr.TrunkHeight = 5.5f;

        return bakedCount;
    }

    // -----------------------------------------------------------------------
    // 7. High World Density Pass (Groves, Roadside Avenues, Compound Walls, Village, Pylons & Forest)
    // -----------------------------------------------------------------------
    private static int PlaceDensityFoliageAndContext(Transform props, Transform offroad, Transform highway, Transform village)
    {
        var rng = new System.Random(2026);
        var forestTrees = new List<ForestTreeInstance>(6000);

        void AddForestTree(int type, Vector2 p, float yaw, float scale)
        {
            if (p.x >= 1980f) return; // Keep infinite Hyderabad city grid clear of wild forest trees
            float h = GetTerrainHeight(p.x, p.y);
            float y = (h > 1f) ? h - 0.55f : h;
            Vector2 lean = new Vector2(
                Mathf.Lerp(-3.5f, 3.5f, (float)rng.NextDouble()),
                Mathf.Lerp(-3.5f, 3.5f, (float)rng.NextDouble()));
            forestTrees.Add(new ForestTreeInstance { TreeType = type, Pos = new Vector3(p.x, y, p.y), YawDeg = yaw, Scale = scale, LeanDeg = lean });
        }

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
        for (int i = 0; i < 58; i++)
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

        // Offroad Deccan boulders & flowering bushes (trees moved to dense Pass A4 forest chunk!)
        for (int i = 0; i < 55; i++)
        {
            float x = Mathf.Lerp(4f, 215f, (float)rng.NextDouble()) * S;
            float z = Mathf.Lerp(-322f, -172f, (float)rng.NextDouble()) * S;
            Vector2 p = new Vector2(x, z);
            if (DistToPolyline(p, OffroadShortcut) < 14f || IsOnAnyRoad(p, 18f)) continue;
            float s = 0.85f + (float)rng.NextDouble() * 1.1f;
            if (i < 22)
                PlaceFbx("Woxsen_Boulder", $"Offroad_Boulder_{i}", p, (float)rng.NextDouble() * 360f, offroad, true, s);
            else if (i >= 42)
                PlaceFbx("Woxsen_FloweringBush", $"Offroad_Shrub_{i}", p, (float)rng.NextDouble() * 360f, offroad, false, 1.0f);
        }

        // Kamkole Village & Market clusters east along NH-65 (38 stylized rural houses!)
        var villagePositions = new List<Vector2>();
        for (int i = 0; i < 38; i++)
        {
            float vx = Mathf.Lerp(560f, 940f, (float)rng.NextDouble()) * S;
            float side = (i % 3 == 0) ? 1f : -1f;
            float vz = (96f - (vx / S - 560f) * 0.22f + side * Mathf.Lerp(45f, 195f, (float)rng.NextDouble())) * S;
            Vector2 p = new Vector2(vx, vz);
            if (IsOnAnyRoad(p, 26f)) continue;
            float yaw = 102.7f + (rng.Next(2) == 0 ? 90f : -90f) + (float)(rng.NextDouble() * 14f - 7f);
            PlaceFbx("Woxsen_VillageHouse", $"KamkoleHouse_{i}", p, yaw, village, true, 0.9f + (float)rng.NextDouble() * 0.4f);
            villagePositions.Add(p);
        }

        int PickCampusTreeIdx(int r) => (r % 5 == 0) ? 1 : (r % 3 == 0) ? 3 : (r % 2 == 0) ? 0 : 2;
        string PickRoadsideTree(int r) => (r % 3 == 0) ? "Woxsen_Tree_Palm"
                                        : (r % 2 == 0) ? "Woxsen_Tree_Neem"
                                                       : "Woxsen_Tree_Cypress";
        bool NearVillage(Vector2 p, float minDist)
        {
            for (int vi = 0; vi < villagePositions.Count; vi++)
                if (Vector2.Distance(p, villagePositions[vi]) < minDist) return true;
            return false;
        }

        // PASS A1: Dense Academic perimeter & lawn woods (baked into chunks!)
        for (int i = 0; i < 270; i++)
        {
            Vector2 p = V(Mathf.Lerp(-22f, 290f, (float)rng.NextDouble()), Mathf.Lerp(-188f, 72f, (float)rng.NextDouble()));
            if (IsOnAnyRoad(p, 13f) || IsInsideAnyBuilding(p, 9f) || NearVillage(p, 18f)) continue;
            AddForestTree(PickCampusTreeIdx(rng.Next(100)), p, (float)rng.NextDouble() * 360f, 0.95f + (float)rng.NextDouble() * 0.50f);
        }
        // PASS A2: Dense Hostel basin & -5m slope woods
        for (int i = 0; i < 360; i++)
        {
            Vector2 p = V(Mathf.Lerp(-250f, 135f, (float)rng.NextDouble()), Mathf.Lerp(-468f, -285f, (float)rng.NextDouble()));
            if (IsOnAnyRoad(p, 13f) || IsInsideAnyBuilding(p, 9f) || DistToPolyline(p, OffroadShortcut) < 14f) continue;
            AddForestTree(PickCampusTreeIdx(rng.Next(100)), p, (float)rng.NextDouble() * 360f, 0.95f + (float)rng.NextDouble() * 0.55f);
        }
        // PASS A3: Dense Sports complex perimeter woods
        for (int i = 0; i < 380; i++)
        {
            Vector2 p = V(Mathf.Lerp(-325f, 170f, (float)rng.NextDouble()), Mathf.Lerp(-750f, -450f, (float)rng.NextDouble()));
            if (IsOnAnyRoad(p, 14f) || IsOnAnySportsCourt(p, 16f) || IsInsideAnyBuilding(p, 9f)) continue;
            AddForestTree(PickCampusTreeIdx(rng.Next(100)), p, (float)rng.NextDouble() * 360f, 0.95f + (float)rng.NextDouble() * 0.55f);
        }
        // PASS A4: Lush Offroad Deccan woods
        for (int i = 0; i < 380; i++)
        {
            Vector2 p = V(Mathf.Lerp(2f, 224f, (float)rng.NextDouble()), Mathf.Lerp(-330f, -168f, (float)rng.NextDouble()));
            if (DistToPolyline(p, OffroadShortcut) < 14f || IsOnAnyRoad(p, 16f)) continue;
            int pick = rng.Next(5);
            int type = pick == 0 ? 1 : (pick == 1 ? 2 : 0);
            AddForestTree(type, p, (float)rng.NextDouble() * 360f, 0.95f + (float)rng.NextDouble() * 0.60f);
        }

        // PASS B1: Tighter Roadside avenue trees along campus boulevards (±18.5m outside asphalt!)
        Vector2[][] avenuePolys = { MidCampusSpine, LowerCampusSpine, AcademicWestSpine, AcademicEastBranch, AcademicSouthBranch };
        int aveIdx = 0;
        foreach (var poly in avenuePolys)
        {
            for (int si = 0; si < poly.Length - 1; si++)
            {
                Vector2 a = poly[si], b = poly[si + 1];
                float len = Vector2.Distance(a, b);
                Vector2 dir = (b - a).normalized;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                for (float d = 16f; d < len - 16f; d += 19f)
                {
                    Vector2 c = a + dir * d;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 tp = c + perp * (side * 18.5f);
                        if (IsOnAnyRoad(tp, 6.5f) || IsOnAnySportsCourt(tp, 12f) || IsInsideAnyBuilding(tp, 8f)) continue;
                        if (DistToPolyline(tp, OffroadShortcut) < 13f) continue;
                        if (Vector2.Distance(tp, Roundabout1Pos) < 44f || Vector2.Distance(tp, Roundabout2Pos) < 36f) continue;
                        PlaceFbx(PickRoadsideTree(aveIdx++), $"CampAveTree_{aveIdx}", tp, (float)rng.NextDouble() * 360f, props, false, 0.88f + (float)rng.NextDouble() * 0.25f);
                    }
                }
            }
        }
        // PASS B2: Tighter NH-65 highway shoulder shade trees (±29m outside asphalt!)
        int hwyTreeIdx = 0;
        for (int si = 0; si < Nh65Points.Length - 1; si++)
        {
            Vector2 a = Nh65Points[si], b = Nh65Points[si + 1];
            float len = Vector2.Distance(a, b);
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            for (float d = 24f; d < len - 24f; d += 34f)
            {
                Vector2 c = a + dir * d;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 tp = c + perp * (side * 29.0f);
                    if (IsOnAnyRoad(tp, 10f) || IsInsideAnyBuilding(tp, 10f) || NearVillage(tp, 18f)) continue;
                    PlaceFbx(PickRoadsideTree(hwyTreeIdx++), $"HwySideTree_{hwyTreeIdx}", tp, (float)rng.NextDouble() * 360f, props, false, 0.92f + (float)rng.NextDouble() * 0.35f);
                }
            }
        }

        // PASS D1: Lush Valley & Farmland woodland clusters + hedgerow trees (h < 16m, tuned for WebGL)
        for (int c = 0; c < 185; c++)
        {
            float cx = Mathf.Lerp(-1750f, 2600f, (float)rng.NextDouble());
            float cz = Mathf.Lerp(-1980f, 1350f, (float)rng.NextDouble());
            Vector2 center = new Vector2(cx, cz);
            if (GetTerrainHeight(cx, cz) >= 16f) continue;
            if (IsOnAnyRoad(center, 22f) || IsInsideBlockedZone(center) || IsInsideAnyBuilding(center, 16f) || NearVillage(center, 24f)) continue;
            int count = 5 + rng.Next(5);
            for (int k = 0; k < count; k++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float rad = Mathf.Lerp(10f, 32f, (float)rng.NextDouble());
                Vector2 p = center + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
                if (GetTerrainHeight(p.x, p.y) >= 16f) continue;
                if (IsOnAnyRoad(p, 16f) || IsInsideBlockedZone(p) || IsInsideAnyBuilding(p, 14f) || NearVillage(p, 18f)) continue;
                int pick = rng.Next(6);
                int type = pick == 0 ? 1 : (pick == 1 ? 3 : (pick == 2 ? 2 : 0));
                AddForestTree(type, p, (float)rng.NextDouble() * 360f, 1.00f + (float)rng.NextDouble() * 0.72f);
            }
        }
        for (int i = 0; i < 480; i++)
        {
            float x = Mathf.Lerp(-1750f, 2600f, (float)rng.NextDouble());
            float z = Mathf.Lerp(-1980f, 1350f, (float)rng.NextDouble());
            Vector2 p = new Vector2(x, z);
            if (GetTerrainHeight(x, z) >= 16f) continue;
            if (IsOnAnyRoad(p, 16f) || IsInsideBlockedZone(p) || IsInsideAnyBuilding(p, 14f) || NearVillage(p, 18f)) continue;
            int pick = rng.Next(5);
            int type = pick == 0 ? 1 : (pick == 1 ? 3 : (pick == 2 ? 2 : 0));
            AddForestTree(type, p, (float)rng.NextDouble() * 360f, 1.00f + (float)rng.NextDouble() * 0.72f);
        }

        // PASS D2: VERY DENSE Mountain Slope & Ridge Forests (jittered grid, h >= 8m!)
        const float cellStep = 30f;
        for (float gx = -1800f; gx <= 2700f; gx += cellStep)
        {
            for (float gz = -2050f; gz <= 1400f; gz += cellStep)
            {
                float px = gx + Mathf.Lerp(-13f, 13f, (float)rng.NextDouble());
                float pz = gz + Mathf.Lerp(-13f, 13f, (float)rng.NextDouble());
                float h = GetTerrainHeight(px, pz);
                if (h < 8f) continue;

                float moistureNoise = WorldFbm(px, pz, 0.0022f, 3, 251);
                float biomeNoise = WorldFbm(px, pz, 0.0014f, 2, 277);
                if (h <= 80f)
                {
                    if (moistureNoise <= 0.12f || rng.NextDouble() > 0.92) continue;
                }
                else
                {
                    if (rng.NextDouble() > 0.68) continue;
                }

                Vector2 p = new Vector2(px, pz);
                if (IsOnAnyRoad(p, 18f) || IsInsideBlockedZone(p) || IsInsideAnyBuilding(p, 16f) || NearVillage(p, 20f)) continue;

                // Biome-noise species clumping: low -> Banyan groves, mid -> Neem woodlands, high -> Cypress ridges
                double sp = rng.NextDouble();
                int type;
                if (biomeNoise < 0.38f)
                    type = sp < 0.60 ? 1 : (sp < 0.90 ? 0 : 2);
                else if (biomeNoise < 0.68f)
                    type = sp < 0.60 ? 0 : (sp < 0.85 ? 1 : 2);
                else
                    type = sp < 0.50 ? 2 : (sp < 0.82 ? 0 : 1);
                float scale = Mathf.Lerp(1.20f, 2.05f, moistureNoise * 0.65f + (float)rng.NextDouble() * 0.35f);
                AddForestTree(type, p, (float)rng.NextDouble() * 360f, scale);
            }
        }

        int bakedForestCount = BakeForestChunks(forestTrees, props);

        // Highway power transmission pylons marching across the Deccan plain
        for (int i = 0; i < 8; i++)
        {
            float px = (-380f + i * 210f) * S;
            float pz = (375f - i * 47f) * S;
            PlaceFbx("Woxsen_PowerPylon", $"PowerPylon_{i}", new Vector2(px, pz), 102.7f, highway, false);
        }
        return bakedForestCount;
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

    private static bool IsInsideAnyBuilding(Vector2 p, float m)
    {
        bool RectHit(Vector2 c, float hx, float hz) => Mathf.Abs(p.x - c.x) < hx + m && Mathf.Abs(p.y - c.y) < hz + m;
        // Academic core
        if (RectHit(V(114f, -86f), 70f, 34f)) return true;      // AdminBlock
        if (RectHit(V(116f, -128f), 48f, 28f)) return true;     // VGC Library
        if (RectHit(V(176f, -138f), 25f, 18f)) return true;     // Ink & Water
        if (RectHit(V(244f, -94f), 28f, 36f)) return true;      // Kiran Bedi Hall
        if (Vector2.Distance(p, AmphitheaterPos) < 66f + m) return true;
        float ux = p.x / S, uz = p.y / S;
        if (ux >= 34f - m / S && ux <= 114f + m / S && uz >= -52f - m / S && uz <= 14f + m / S) return true; // Mound Lawn & Promenade
        // East 15F Hostel Towers
        if (RectHit(V(14f, -328f), 45f, 18f)) return true;
        if (RectHit(V(34f, -386f), 45f, 18f)) return true;
        if (RectHit(V(56f, -434f), 45f, 18f)) return true;
        if (RectHit(V(12f, -424f), 45f, 18f)) return true;
        if (RectHit(V(76f, -436f), 45f, 18f)) return true;
        // West Hostels & Blue Embers
        if (RectHit(V(-148f, -366f), 26f, 26f)) return true;
        if (RectHit(V(-200f, -330f), 34f, 15f)) return true;
        if (RectHit(V(-200f, -396f), 34f, 15f)) return true;
        if (RectHit(V(-144f, -422f), 34f, 15f)) return true;
        // The Oval & Gazebos
        if (Vector2.Distance(p, OvalCenter) < 45f + m) return true;
        if (Vector2.Distance(p, V(62f, -104f)) < 10f + m) return true;
        if (Vector2.Distance(p, V(-26f, -408f)) < 10f + m) return true;
        if (Vector2.Distance(p, V(-4f, -482f)) < 10f + m) return true;
        if (Vector2.Distance(p, V(-118f, -518f)) < 10f + m) return true;
        // Main Gate, NH-65 dhabas/petrol bunk & Hyderabad Gateway
        if (Vector2.Distance(p, MainGatePos) < 58f + m) return true;
        if (Vector2.Distance(p, V(14f, 250f)) < 28f + m) return true;
        if (Vector2.Distance(p, V(202f, 140f)) < 28f + m) return true;
        if (Vector2.Distance(p, V(448f, 158f)) < 28f + m) return true;
        if (Vector2.Distance(p, V(725f, 94f)) < 28f + m) return true;
        if (Vector2.Distance(p, new Vector2(1725f, -70f)) < 150f + m) return true;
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
        else if (fbxName.StartsWith("Woxsen_Tree_") && go.GetComponent<CapsuleCollider>() == null)
        {
            // Trunk-only CapsuleCollider on hero/roadside/median trees (never on leaf canopies!)
            float trunkR = fbxName.Contains("Banyan") ? 0.72f
                         : fbxName.Contains("Neem")   ? 0.38f
                         : fbxName.Contains("Palm")   ? 0.32f
                                                      : 0.26f;
            var cc = go.AddComponent<CapsuleCollider>();
            cc.direction = 1; // Y-axis
            cc.height = 5.5f;
            cc.center = new Vector3(0f, 2.65f, 0f);
            cc.radius = trunkR;
        }
        return go;
    }

    // -----------------------------------------------------------------------
    // 8. URP Lighting, Skybox, Fog, Global Volume & Camera
    // -----------------------------------------------------------------------
    private static void ConfigureUrpAsset()
    {
        void ConfigureShadows(string path, int shadowRes, string softQualityName, float shadowDist,
                              int cascades, Vector3 split4, float border, float depthBias, float normalBias)
        {
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (urp == null)
            {
                Debug.LogWarning($"[BuildWoxsenCampus] Missing URP asset: {path}");
                return;
            }
            var so = new SerializedObject(urp);
            var pHdr = so.FindProperty("m_SupportsHDR"); if (pHdr != null) pHdr.boolValue = true;
            var pDepth = so.FindProperty("m_RequireDepthTexture"); if (pDepth != null) pDepth.boolValue = true;
            var pCgMode = so.FindProperty("m_ColorGradingMode"); if (pCgMode != null) pCgMode.intValue = (int)ColorGradingMode.HighDynamicRange;
            var pCgLut = so.FindProperty("m_ColorGradingLutSize"); if (pCgLut != null) pCgLut.intValue = 32;
            var pRes = so.FindProperty("m_MainLightShadowmapResolution"); if (pRes != null) pRes.intValue = shadowRes;
            var pSoft = so.FindProperty("m_SoftShadowsSupported"); if (pSoft != null) pSoft.boolValue = true;
            var pQual = so.FindProperty("m_SoftShadowQuality");
            if (pQual != null && pQual.enumDisplayNames != null)
            {
                for (int i = 0; i < pQual.enumDisplayNames.Length; i++)
                    if (string.Equals(pQual.enumDisplayNames[i], softQualityName, StringComparison.OrdinalIgnoreCase))
                    { pQual.enumValueIndex = i; break; }
            }
            var pDist = so.FindProperty("m_ShadowDistance"); if (pDist != null) pDist.floatValue = shadowDist;
            var pCasc = so.FindProperty("m_ShadowCascadeCount"); if (pCasc != null) pCasc.intValue = cascades;
            var pSplit = so.FindProperty("m_Cascade4Split"); if (pSplit != null) pSplit.vector3Value = split4;
            var pBdr = so.FindProperty("m_CascadeBorder"); if (pBdr != null) pBdr.floatValue = border;
            var pDB = so.FindProperty("m_ShadowDepthBias"); if (pDB != null) pDB.floatValue = depthBias;
            var pNB = so.FindProperty("m_ShadowNormalBias"); if (pNB != null) pNB.floatValue = normalBias;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);
        }

        // High-precision 4-cascade PCF soft directional shadows on PC & WebGL/Mobile tiers!
        ConfigureShadows("Assets/Settings/PC_RPAsset.asset",
            shadowRes: 4096, softQualityName: "High", shadowDist: 420f,
            cascades: 4, split4: new Vector3(0.08f, 0.22f, 0.48f), border: 0.25f,
            depthBias: 0.25f, normalBias: 0.65f);
        ConfigureShadows("Assets/Settings/Mobile_RPAsset.asset",
            shadowRes: 2048, softQualityName: "Medium", shadowDist: 260f,
            cascades: 4, split4: new Vector3(0.09f, 0.24f, 0.50f), border: 0.25f,
            depthBias: 0.35f, normalBias: 0.75f);

        // Tune real-time Screen-Space Ambient Occlusion on PC & Mobile/WebGL renderers!
        ConfigureRendererSsao("Assets/Settings/PC_Renderer.asset",
            radius: 1.65f, intensity: 0.85f, directStrength: 0.35f, falloff: 320f,
            downsample: false, samplesEnumIndex: 1, blurEnumIndex: 0);
        ConfigureRendererSsao("Assets/Settings/Mobile_Renderer.asset",
            radius: 1.65f, intensity: 0.75f, directStrength: 0.30f, falloff: 250f,
            downsample: true, samplesEnumIndex: 2, blurEnumIndex: 1);

        // Configure native URP 17 FullScreenPassRendererFeature for raymarched volumetric fog
        _volFogPcMat = CreateOrUpdateVolumetricFogMaterial(
            $"{MatDir}/Mat_VolumetricFog_PC.mat", stepCount: 16f, maxDist: 400f);
        _volFogMobileMat = CreateOrUpdateVolumetricFogMaterial(
            $"{MatDir}/Mat_VolumetricFog_Mobile.mat", stepCount: 12f, maxDist: 260f);
        if (_volFogPcMat != null)
            ConfigureRendererVolumetricFog("Assets/Settings/PC_Renderer.asset", _volFogPcMat);
        if (_volFogMobileMat != null)
            ConfigureRendererVolumetricFog("Assets/Settings/Mobile_Renderer.asset", _volFogMobileMat);
    }

    private static Material CreateOrUpdateVolumetricFogMaterial(string assetPath, float stepCount, float maxDist)
    {
        Shader shader = Shader.Find("Woxsen/VolumetricFog");
        if (shader == null)
        {
            Debug.LogError("[BuildWoxsenCampus] Missing shader: Woxsen/VolumetricFog");
            return null;
        }
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        mat.SetColor("_FogAmbientColor", WoxsenPalette.VolFogAmbient);
        mat.SetColor("_FogScatterColor", WoxsenPalette.VolFogScatter);
        mat.SetFloat("_FogDensity", 0.0014f);
        mat.SetFloat("_HeightFalloff", 0.036f);
        mat.SetFloat("_BaseHeight", -6.0f);
        mat.SetFloat("_MaxDistance", maxDist);
        mat.SetFloat("_FarHazeDensity", 0.00052f);
        mat.SetFloat("_MaxFogOpacity", 0.62f);
        mat.SetFloat("_Anisotropy", 0.72f);
        mat.SetFloat("_ScatterIntensity", 0.58f);
        mat.SetFloat("_AmbientIntensity", 0.62f);
        mat.SetFloat("_NoiseScale", 0.014f);
        mat.SetFloat("_NoiseStrength", 0.50f);
        mat.SetFloat("_StepCount", stepCount);
        mat.SetFloat("_SkyScatterScale", 0.24f);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ConfigureRendererVolumetricFog(string rendererAssetPath, Material fogMat)
    {
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererAssetPath);
        if (rd == null)
        {
            Debug.LogWarning($"[BuildWoxsenCampus] Missing renderer asset: {rendererAssetPath}");
            return;
        }

        FullScreenPassRendererFeature feat = null;
        foreach (var f in rd.rendererFeatures)
        {
            if (f is FullScreenPassRendererFeature existing && existing.name == "WoxsenVolumetricFog")
            {
                feat = existing;
                break;
            }
        }

        if (feat == null)
        {
            feat = ScriptableObject.CreateInstance<FullScreenPassRendererFeature>();
            feat.name = "WoxsenVolumetricFog";
            AssetDatabase.AddObjectToAsset(feat, rd);
            var rdSo = new SerializedObject(rd);
            var list = rdSo.FindProperty("m_RendererFeatures");
            var map = rdSo.FindProperty("m_RendererFeatureMap");
            if (list != null)
            {
                int idx = list.arraySize;
                list.InsertArrayElementAtIndex(idx);
                list.GetArrayElementAtIndex(idx).objectReferenceValue = feat;
            }
            if (map != null)
            {
                int idx = map.arraySize;
                map.InsertArrayElementAtIndex(idx);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out string _, out long localId);
                map.GetArrayElementAtIndex(idx).longValue = localId;
            }
            rdSo.ApplyModifiedPropertiesWithoutUndo();
        }

        feat.SetActive(true);
        feat.injectionPoint = FullScreenPassRendererFeature.InjectionPoint.BeforeRenderingPostProcessing;
        feat.fetchColorBuffer = true;
        feat.requirements = ScriptableRenderPassInput.Depth;
        feat.passMaterial = fogMat;
        feat.passIndex = 0;
        feat.bindDepthStencilAttachment = false;

        EditorUtility.SetDirty(feat);
        rd.SetDirty();
        EditorUtility.SetDirty(rd);
    }

    private static void ConfigureRendererSsao(
        string rendererAssetPath, float radius, float intensity, float directStrength,
        float falloff, bool downsample, int samplesEnumIndex, int blurEnumIndex)
    {
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererAssetPath);
        if (rd == null)
        {
            Debug.LogWarning($"[BuildWoxsenCampus] Missing renderer asset: {rendererAssetPath}");
            return;
        }

        ScreenSpaceAmbientOcclusion ssao = null;
        foreach (var f in rd.rendererFeatures)
        {
            if (f is ScreenSpaceAmbientOcclusion existing)
            {
                ssao = existing;
                break;
            }
        }

        if (ssao == null)
        {
            ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            ssao.name = "ScreenSpaceAmbientOcclusion";
            AssetDatabase.AddObjectToAsset(ssao, rd);
            var rdSo = new SerializedObject(rd);
            var list = rdSo.FindProperty("m_RendererFeatures");
            var map = rdSo.FindProperty("m_RendererFeatureMap");
            if (list != null)
            {
                int idx = list.arraySize;
                list.InsertArrayElementAtIndex(idx);
                list.GetArrayElementAtIndex(idx).objectReferenceValue = ssao;
            }
            if (map != null)
            {
                int idx = map.arraySize;
                map.InsertArrayElementAtIndex(idx);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out string _, out long localId);
                map.GetArrayElementAtIndex(idx).longValue = localId;
            }
            rdSo.ApplyModifiedPropertiesWithoutUndo();
        }

        ssao.SetActive(true);
        var so = new SerializedObject(ssao);
        void SetFloat(string path, float val) { var p = so.FindProperty(path); if (p != null) p.floatValue = val; }
        void SetBool(string path, bool val)   { var p = so.FindProperty(path); if (p != null) p.boolValue = val; }
        void SetEnum(string path, int val)    { var p = so.FindProperty(path); if (p != null && p.enumNames != null && p.enumNames.Length > 0) p.enumValueIndex = Mathf.Clamp(val, 0, p.enumNames.Length - 1); }

        SetFloat("m_Settings.Radius", radius);
        SetFloat("m_Settings.Intensity", intensity);
        SetFloat("m_Settings.DirectLightingStrength", directStrength);
        SetFloat("m_Settings.Falloff", falloff);
        SetBool("m_Settings.Downsample", downsample);
        SetBool("m_Settings.AfterOpaque", false);
        SetEnum("m_Settings.Samples", samplesEnumIndex);
        SetEnum("m_Settings.BlurQuality", blurEnumIndex);
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(ssao);
        rd.SetDirty();
        EditorUtility.SetDirty(rd);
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
        RenderSettings.fogDensity = 0.00005f;

        var lightGO = new GameObject("Sun_KeyLight");
        lightGO.transform.SetParent(envParent, false);
        lightGO.transform.rotation = Quaternion.Euler(36f, 132f, 0f);
        var sun = lightGO.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = WoxsenPalette.SunKey;
        sun.intensity = 1.45f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.78f;
        sun.shadowBias = 0.04f;
        sun.shadowNormalBias = 0.45f;
        sun.shadowNearPlane = 0.2f;
        var uLight = lightGO.AddComponent<UniversalAdditionalLightData>();
        uLight.usePipelineSettings = true;
        uLight.softShadowQuality = SoftShadowQuality.High;
        // Seamless procedural cloud shadow cookie drifting across campus & hills
        Texture2D cloudCookie = BuildCloudShadowCookieTexture();
        if (cloudCookie != null)
        {
            sun.cookie = cloudCookie;
            uLight.lightCookieSize = new Vector2(480f, 480f);
        }
        // Subtle URP SRP sun lens flare (occluded cleanly behind Main Gate & towers!)
        var flareData = BuildSunFlareAsset();
        var sunFlare = lightGO.AddComponent<LensFlareComponentSRP>();
        sunFlare.lensFlareData = flareData;
        sunFlare.intensity = 0.32f;
        sunFlare.scale = 1.0f;
        sunFlare.useOcclusion = true;
        sunFlare.allowOffScreen = false;
        RenderSettings.sun = sun;

        // 4 local box-projected Reflection Probes (OnAwake, 256px HDR, WebGL2-safe)
        var probes = new List<ReflectionProbe>();
        var probeSpecs = new (string name, Vector2 posXZ, float y, Vector3 size)[]
        {
            ("Probe_MainGate",        V(82f, 162f),   6f,  new Vector3(140f, 50f, 140f)),
            ("Probe_AdminRoundabout", V(80f, -60f),   10f, new Vector3(260f, 70f, 220f)),
            ("Probe_HostelBasin",     V(-10f, -390f), 12f, new Vector3(280f, 90f, 240f)),
            ("Probe_SportsOval",      V(-45f, -550f), 10f, new Vector3(280f, 60f, 260f)),
        };
        var probeRoot = new GameObject("Reflection_Probes").transform;
        probeRoot.SetParent(envParent, false);
        foreach (var ps in probeSpecs)
        {
            var pgo = new GameObject(ps.name);
            pgo.transform.SetParent(probeRoot, false);
            pgo.transform.position = new Vector3(ps.posXZ.x, ps.y, ps.posXZ.y);
            var rp = pgo.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            rp.resolution = 256;
            rp.hdr = true;
            rp.boxProjection = true;
            rp.size = ps.size;
            rp.intensity = 1.0f;
            probes.Add(rp);
        }

        // Dynamic follow ReflectionProbe for NH-65 & streamed Infinite Hyderabad City
        var dynProbeGo = new GameObject("Probe_DynamicFollow");
        dynProbeGo.transform.SetParent(probeRoot, false);
        var dynProbe = dynProbeGo.AddComponent<ReflectionProbe>();
        dynProbe.mode = ReflectionProbeMode.Realtime;
        dynProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
        dynProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
        dynProbe.resolution = 128;
        dynProbe.hdr = true;
        dynProbe.boxProjection = false;
        dynProbe.size = new Vector3(260f, 140f, 260f);
        dynProbe.intensity = 1.0f;

        // Shared URP 17 planar reflection manager for Woxsen's water bodies
        var reflGO = new GameObject("Water_PlanarReflections");
        reflGO.transform.SetParent(envParent, false);
        var refl = reflGO.AddComponent<WoxsenPlanarReflection>();
        refl.TextureResolution = 512;
        refl.ClipPlaneOffset = 0.03f;
        refl.Anchors = new[]
        {
            new WoxsenPlanarReflection.WaterPlaneAnchor { Name = "Ink_And_Water",             Center = new Vector3(255.2f, 1.15f, -200.1f),  PlaneY = 1.15f,  ActivationRadius = 260f },
            new WoxsenPlanarReflection.WaterPlaneAnchor { Name = "BlueEmbers_Poolside",       Center = new Vector3(-214.6f, -3.98f, -530.7f), PlaneY = -3.98f, ActivationRadius = 260f },
            new WoxsenPlanarReflection.WaterPlaneAnchor { Name = "Fountain_1_MainRoundabout", Center = new Vector3(0.0f, 1.27f, 0.0f),        PlaneY = 1.27f,  ActivationRadius = 240f },
            new WoxsenPlanarReflection.WaterPlaneAnchor { Name = "Fountain_2_HostelRoad",     Center = new Vector3(-76.9f, 1.27f, -535.1f),   PlaneY = 1.27f,  ActivationRadius = 240f },
        };

        // Recreate clean VolumeProfile asset so all 4 overrides persist cleanly as sub-assets!
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath) != null)
            AssetDatabase.DeleteAsset(VolumePath);
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, VolumePath);

        var tm = profile.Add<Tonemapping>(true);
        tm.mode.Override(TonemappingMode.ACES);
        AssetDatabase.AddObjectToAsset(tm, profile);

        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.32f);
        bloom.threshold.Override(1.05f);
        bloom.scatter.Override(0.68f);
        AssetDatabase.AddObjectToAsset(bloom, profile);

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.20f);
        vig.smoothness.Override(0.35f);
        AssetDatabase.AddObjectToAsset(vig, profile);

        var ca = profile.Add<ColorAdjustments>(true);
        ca.postExposure.Override(0.04f);
        ca.contrast.Override(15f);
        ca.saturation.Override(8f);
        AssetDatabase.AddObjectToAsset(ca, profile);

        var st = profile.Add<SplitToning>(true);
        st.shadows.Override(WoxsenPalette.AcesShadowTint);
        st.highlights.Override(WoxsenPalette.AcesHighlightTint);
        st.balance.Override(10f);
        AssetDatabase.AddObjectToAsset(st, profile);

        // Speed-coupled Chromatic Aberration (driven by F1CameraRig; NO Motion Blur!)
        var chrom = profile.Add<ChromaticAberration>(true);
        chrom.intensity.Override(0f);
        AssetDatabase.AddObjectToAsset(chrom, profile);

        EditorUtility.SetDirty(profile);

        // Runtime Atmosphere & Time-of-Day controller ([T] to cycle Afternoon / Sunset / Night)
        var atmo = envParent.gameObject.AddComponent<WoxsenAtmosphereController>();
        atmo.ActivePreset = TimeOfDayPreset.Afternoon;
        atmo.SunLight = sun;
        atmo.SkyboxMaterial = skyMat;
        atmo.VolumetricFogPcMat = _volFogPcMat;
        atmo.VolumetricFogMobileMat = _volFogMobileMat;
        atmo.EmissiveLampMat = _mats.TryGetValue("Mat_EmissiveWarm", out Material emMat) ? emMat : null;
        atmo.SunFlare = sunFlare;
        atmo.ReflectionProbes = probes.ToArray();
        atmo.DynamicFollowProbe = dynProbe;
        var glowList = new List<Material>();
        foreach (string gm in new[] { "Mat_GlazingTeal", "Mat_HydGlassBlue", "Mat_HydGlassGold", "Mat_HydResidentialFacade" })
            if (_mats.TryGetValue(gm, out Material gmat) && gmat != null) glowList.Add(gmat);
        atmo.NightGlowGlassMats = glowList.ToArray();
        var neonList = new List<Material>();
        foreach (string nm in new[]
        {
            "Mat_HydBillboard_0", "Mat_HydBillboard_1", "Mat_HydBillboard_2", "Mat_HydBillboard_3",
            "Mat_HydNeon_0", "Mat_HydNeon_1", "Mat_HydNeon_2", "Mat_HydNeon_3"
        })
            if (_mats.TryGetValue(nm, out Material nmat) && nmat != null) neonList.Add(nmat);
        atmo.NeonAndBillboardMats = neonList.ToArray();
        atmo.StreetLampPositions = _streetLampPositions.ToArray();
        atmo.CloudCookieSize = new Vector2(480f, 480f);
        atmo.CloudCookieSpeed = new Vector2(6.5f, 3.8f);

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
        cam.farClipPlane = 4800f;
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

        public Mesh ToMesh(string name, float uvScale = 0.12f)
        {
            var m = new Mesh { name = name, indexFormat = Verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            var uvs = new Vector2[Verts.Count];
            for (int i = 0; i < Verts.Count; i++)
                uvs[i] = new Vector2(Verts[i].x * uvScale, Verts[i].z * uvScale);
            m.SetVertices(Verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(Tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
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

    private static void AddBevelCurbRibbon(MeshBuilder mb, Vector2[] pts, float width, float yBase, float yTop, float step)
    {
        var samples = SamplePolyline(pts, step);
        float hw = width * 0.5f;
        float skirt = 0.34f; // smooth sloped ramp skirt flush down to road surface
        for (int i = 0; i < samples.Count - 1; i++)
        {
            Vector2 a = samples[i], b = samples[i + 1];
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            Vector2 pT = perp * hw;
            Vector2 pB = perp * (hw + skirt);

            Vector3 aTL = new Vector3(a.x - pT.x, yTop,  a.y - pT.y);
            Vector3 aTR = new Vector3(a.x + pT.x, yTop,  a.y + pT.y);
            Vector3 bTL = new Vector3(b.x - pT.x, yTop,  b.y - pT.y);
            Vector3 bTR = new Vector3(b.x + pT.x, yTop,  b.y + pT.y);

            Vector3 aBL = new Vector3(a.x - pB.x, yBase, a.y - pB.y);
            Vector3 aBR = new Vector3(a.x + pB.x, yBase, a.y + pB.y);
            Vector3 bBL = new Vector3(b.x - pB.x, yBase, b.y - pB.y);
            Vector3 bBR = new Vector3(b.x + pB.x, yBase, b.y + pB.y);

            mb.AddQuad(aTL, bTL, bTR, aTR); // flat top
            mb.AddQuad(aBL, bBL, bTL, aTL); // left bevel ramp down to yRoad
            mb.AddQuad(aTR, bTR, bBR, aBR); // right bevel ramp down to yRoad
        }
    }

    private static void AddBevelRing(MeshBuilder mb, Vector2 center, float rInner, float rOuter, int segs, float yBase, float yTop)
    {
        float skirt = 0.34f;
        for (int i = 0; i < segs; i++)
        {
            float a0 = (i / (float)segs) * Mathf.PI * 2f;
            float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
            Vector2 d0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
            Vector2 d1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));

            Vector3 i0 = new Vector3(center.x + d0.x * rInner, yTop, center.y + d0.y * rInner);
            Vector3 i1 = new Vector3(center.x + d1.x * rInner, yTop, center.y + d1.y * rInner);
            Vector3 o0 = new Vector3(center.x + d0.x * rOuter, yTop, center.y + d0.y * rOuter);
            Vector3 o1 = new Vector3(center.x + d1.x * rOuter, yTop, center.y + d1.y * rOuter);
            Vector3 s0 = new Vector3(center.x + d0.x * (rOuter + skirt), yBase, center.y + d0.y * (rOuter + skirt));
            Vector3 s1 = new Vector3(center.x + d1.x * (rOuter + skirt), yBase, center.y + d1.y * (rOuter + skirt));

            mb.AddQuad(i0, i1, o1, o0); // flat top
            mb.AddQuad(o0, o1, s1, s0); // outer bevel ramp flush to road
        }
    }

    private static void EnsureDir(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
        {
            Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), path));
            AssetDatabase.Refresh();
        }
    }

    // -----------------------------------------------------------------------
    // Realism Upgrade Helpers: Cloud Cookie, Sun Flare, Indian Curbs, Decals,
    // Speed Breakers, Parked Cars, Grass Tufts & NH-65 Traffic
    // -----------------------------------------------------------------------
    private static Texture2D SaveAndLoadPng(string assetPath, Texture2D tex, TextureWrapMode wrap, bool alphaIsTransparency, bool srgb)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(assetPath));
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = srgb;
            imp.alphaIsTransparency = alphaIsTransparency;
            imp.wrapMode = wrap;
            imp.filterMode = FilterMode.Bilinear;
            imp.mipmapEnabled = true;
            if (alphaIsTransparency)
            {
                imp.mipMapsPreserveCoverage = true;
                imp.alphaTestReferenceValue = 0.25f;
            }
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Texture2D BuildCloudShadowCookieTexture()
    {
        const int sz = 256;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        for (int y = 0; y < sz; y++)
        {
            float v = y / (float)sz;
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float n = PeriodicFbm(u, v, 3, 4, 911, 0.52f);
                float lum = Mathf.Lerp(1.0f, 0.64f, Mathf.SmoothStep(0.42f, 0.74f, n));
                tex.SetPixel(x, y, new Color(lum, lum, lum, 1f));
            }
        }
        tex.Apply();
        return SaveAndLoadPng($"{TexDir}/Tex_CloudShadowCookie.png", tex, TextureWrapMode.Repeat, false, false);
    }

    private static Texture2D BuildIndianCurbTexture()
    {
        const int w = 256, h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color yel = WoxsenPalette.CurbYellow;
        Color blk = WoxsenPalette.SteelCharcoal;
        for (int y = 0; y < h; y++)
        {
            float v = y / (float)h;
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                bool isYellow = (Mathf.FloorToInt(u * 4f) % 2) == 0;
                float grime = 0.86f + 0.14f * PeriodicFbm(u, v, 6, 3, 211);
                Color c = (isYellow ? yel : blk) * grime;
                c.a = 1f;
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return SaveAndLoadPng($"{TexDir}/Tex_IndianCurb_Albedo.png", tex, TextureWrapMode.Repeat, false, true);
    }

    private static Texture2D BuildSpeedBreakerTexture()
    {
        const int w = 256, h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color yel = WoxsenPalette.CurbYellow;
        Color wht = WoxsenPalette.GoalWhite;
        Color blk = WoxsenPalette.SteelCharcoal;
        for (int y = 0; y < h; y++)
        {
            float v = y / (float)h;
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w;
                float band = Mathf.Repeat(u * 4f, 1f);
                Color c = band < 0.45f ? yel : (band < 0.65f ? blk : wht);
                float edge = (v < 0.12f || v > 0.88f) ? 0.82f : 1.0f;
                tex.SetPixel(x, y, new Color(c.r * edge, c.g * edge, c.b * edge, 1f));
            }
        }
        tex.Apply();
        return SaveAndLoadPng($"{TexDir}/Tex_SpeedBreaker.png", tex, TextureWrapMode.Repeat, false, true);
    }

    private static Texture2D BuildSkidMarkTexture()
    {
        const int w = 128, h = 256;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color c = WoxsenPalette.SkidMarkCharcoal;
        for (int y = 0; y < h; y++)
        {
            float v = y / (float)(h - 1);
            float endFade = Mathf.SmoothStep(0f, 0.18f, v) * Mathf.SmoothStep(0f, 0.18f, 1f - v);
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1);
                float tL = Mathf.Exp(-Mathf.Pow((u - 0.22f) / 0.09f, 2f));
                float tR = Mathf.Exp(-Mathf.Pow((u - 0.78f) / 0.09f, 2f));
                float streak = 0.75f + 0.25f * PeriodicFbm(u * 3f, v * 2f, 4, 2, 55);
                float a = Mathf.Clamp01((tL + tR) * endFade * streak * 0.62f);
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        return SaveAndLoadPng($"{TexDir}/Tex_SkidMark.png", tex, TextureWrapMode.Clamp, true, true);
    }

    private static Texture2D BuildPuddleTexture()
    {
        const int sz = 128;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color c = WoxsenPalette.WaterDeepTeal;
        for (int y = 0; y < sz; y++)
        {
            float v = y / (float)(sz - 1);
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)(sz - 1);
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                float n = PeriodicFbm(u, v, 4, 3, 307);
                float a = Mathf.Clamp01((0.92f - d + (n - 0.5f) * 0.45f) * 2.2f) * 0.58f;
                tex.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
            }
        }
        tex.Apply();
        return SaveAndLoadPng($"{TexDir}/Tex_RoadPuddle.png", tex, TextureWrapMode.Clamp, true, true);
    }

    private static Texture2D BuildGrassTuftTexture()
    {
        const int w = 128, h = 128;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color baseC = WoxsenPalette.FoliageDark;
        Color tipC = WoxsenPalette.FoliageMid;
        Color dryC = WoxsenPalette.FieldHarvest;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, y, new Color(baseC.r, baseC.g, baseC.b, 0f));

        var rng = new System.Random(404);
        // Dense lush leafy base tuft + 48 wider layered grass blades
        for (int by = 0; by < 22; by++)
        {
            float bt = by / 22f;
            for (int bx = 18; bx < w - 18; bx++)
            {
                float edge = 1f - Mathf.Abs((bx - w * 0.5f) / (w * 0.5f - 18f));
                if (edge > bt * 0.65f && rng.NextDouble() < 0.85)
                    tex.SetPixel(bx, by, Color.Lerp(baseC, tipC, bt * 0.35f));
            }
        }
        for (int b = 0; b < 48; b++)
        {
            float bx = 10f + (float)rng.NextDouble() * (w - 20f);
            float lean = ((float)rng.NextDouble() - 0.5f) * 40f;
            float bh = 54f + (float)rng.NextDouble() * 68f;
            float bw = 4.6f + (float)rng.NextDouble() * 4.2f;
            bool dry = rng.NextDouble() < 0.20;
            Color bladeTip = dry ? dryC : tipC;
            for (int iy = 0; iy < (int)bh && iy < h; iy++)
            {
                float t = iy / bh;
                float cx = bx + lean * t * t;
                float halfW = bw * (1f - t * 0.88f);
                Color col = Color.Lerp(baseC, bladeTip, t);
                col.a = 1f;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - halfW));
                int x1 = Mathf.Min(w - 1, Mathf.CeilToInt(cx + halfW));
                for (int ix = x0; ix <= x1; ix++)
                    tex.SetPixel(ix, iy, col);
            }
        }
        tex.Apply();
        return SaveAndLoadPng($"{TexDir}/Tex_GrassTuft_Albedo.png", tex, TextureWrapMode.Clamp, true, true);
    }

    private static Material BuildTransparentDecalMaterial(string name, Texture2D tex, float smoothness, float metallic)
    {
        string path = $"{MatDir}/{name}.mat";
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(sh) { name = name }; AssetDatabase.CreateAsset(mat, path); }
        else mat.shader = sh;
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", WoxsenPalette.GoalWhite);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 2980;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static LensFlareDataSRP BuildSunFlareAsset()
    {
        const string flarePath = "Assets/_Project/Settings/WoxsenSunFlare.asset";
        var existing = AssetDatabase.LoadAssetAtPath<LensFlareDataSRP>(flarePath);
        if (existing != null) AssetDatabase.DeleteAsset(flarePath);

        var data = ScriptableObject.CreateInstance<LensFlareDataSRP>();
        data.elements = new[]
        {
            new LensFlareDataElementSRP
            {
                visible = true,
                flareType = SRPLensFlareType.Circle,
                position = 0f,
                uniformScale = 0.55f,
                sizeXY = Vector2.one,
                tint = WoxsenPalette.SunKey,
                modulateByLightColor = true,
                fallOff = 2.4f,
                edgeOffset = 0.35f,
                localIntensity = 0.65f,
            },
            new LensFlareDataElementSRP
            {
                visible = true,
                flareType = SRPLensFlareType.Ring,
                position = 0.42f,
                uniformScale = 0.24f,
                sizeXY = Vector2.one,
                ringThickness = 0.12f,
                tint = WoxsenPalette.FresnelWarmRim,
                modulateByLightColor = true,
                fallOff = 1.6f,
                localIntensity = 0.22f,
            }
        };
        AssetDatabase.CreateAsset(data, flarePath);
        EditorUtility.SetDirty(data);
        return data;
    }

    private static Mesh BuildSpeedBreakerMesh()
    {
        string meshPath = $"{MeshDir}/Woxsen_SpeedBreaker.asset";
        var m = new Mesh { name = "Woxsen_SpeedBreaker" };
        const float halfW = 5.1f, halfL = 1.20f, peakH = 0.085f;
        const int segs = 8;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        for (int i = 0; i <= segs; i++)
        {
            float t = i / (float)segs;
            float z = Mathf.Lerp(-halfL, halfL, t);
            float y = Mathf.Sin(t * Mathf.PI) * peakH;
            verts.Add(new Vector3(-halfW, y, z));
            verts.Add(new Vector3( halfW, y, z));
            uvs.Add(new Vector2(0f, t));
            uvs.Add(new Vector2(1f, t));
            if (i < segs)
            {
                int k = i * 2;
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 1);
                tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 3);
            }
        }
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        SaveMeshAsset(m, meshPath);
        return m;
    }

    private static void BuildRoadWearSpeedBreakersAndProps(Transform terrainParent, Transform propsParent, Transform highwayParent)
    {
        var decalRoot = new GameObject("RoadWear_And_SpeedBreakers").transform;
        decalRoot.SetParent(terrainParent, false);

        // 1) Tire skid mark strips on roundabouts, Main Gate braking zone & Admin turns
        var skidSpecs = new (Vector2 pos, float yaw, float w, float l)[]
        {
            (Vector2.Lerp(MainGateJunction, V(52f, 102f), 0.16f) + new Vector2(10.5f, -3.5f), 206f, 2.6f, 14f),
            (V(0f, 26f),   0f,   2.8f, 12f),
            (V(26f, 0f),   90f,  2.8f, 12f),
            (V(-26f, 0f),  90f,  2.8f, 12f),
            (V(34f, -55f), 45f,  2.6f, 12f),
            (V(-53f, -346f), 15f, 2.6f, 12f),
            (V(-34f, -369f), 90f, 2.4f, 11f),
        };
        for (int i = 0; i < skidSpecs.Length; i++)
        {
            var sp = skidSpecs[i];
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = $"RoadSkid_{i}";
            UnityEngine.Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(decalRoot, false);
            q.transform.position = new Vector3(sp.pos.x, GetTerrainHeight(sp.pos.x, sp.pos.y) + 0.08f, sp.pos.y);
            q.transform.rotation = Quaternion.Euler(90f, sp.yaw, 0f);
            q.transform.localScale = new Vector3(sp.w, sp.l, 1f);
            var mr = q.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _mats["Mat_RoadSkid"];
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // 2) Reflective roadside monsoon puddles (12 soft decals)
        var puddleSpecs = new (Vector2 pos, float sz)[]
        {
            (V(72f, 142f), 5.8f), (V(42f, 82f), 6.2f), (V(86f, -52f), 5.0f), (V(172f, -50f), 6.4f),
            (V(212f, -110f), 5.4f), (V(132f, -158f), 5.8f), (V(-14f, -210f), 6.2f), (V(-44f, -310f), 5.2f),
            (V(-76f, -456f), 5.6f), (V(-100f, -560f), 6.4f), (V(245f, 155f), 7.2f), (V(540f, 92f), 7.5f),
        };
        for (int i = 0; i < puddleSpecs.Length; i++)
        {
            var pp = puddleSpecs[i];
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = $"RoadPuddle_{i}";
            UnityEngine.Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(decalRoot, false);
            q.transform.position = new Vector3(pp.pos.x, GetTerrainHeight(pp.pos.x, pp.pos.y) + 0.075f, pp.pos.y);
            q.transform.rotation = Quaternion.Euler(90f, i * 37f, 0f);
            q.transform.localScale = new Vector3(pp.sz, pp.sz * 0.72f, 1f);
            var mr = q.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _mats["Mat_RoadPuddle"];
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // 3) 5 Physical 3D Indian Speed Breakers + Diamond Yellow Warning Signs
        Mesh sbMesh = BuildSpeedBreakerMesh();
        var sbSpecs = new (Vector2 pos, float yaw, string label)[]
        {
            (Vector2.Lerp(MainGateJunction, V(52f, 102f), 0.42f), 206f, "EntranceParkway"),
            (V(105f, -52f), 90f, "AdminAvenue"),
            (V(-38f, -305f), 166f, "PreRoundabout2"),
            (V(2f, -369f), 90f, "HostelEastSpur"),
            (V(-84f, -482f), 165f, "LowerOval"),
        };
        foreach (var sb in sbSpecs)
        {
            float y = GetTerrainHeight(sb.pos.x, sb.pos.y);
            var go = new GameObject($"SpeedBreaker_{sb.label}");
            go.transform.SetParent(decalRoot, false);
            go.transform.position = new Vector3(sb.pos.x, y + 0.04f, sb.pos.y);
            go.transform.rotation = Quaternion.Euler(0f, sb.yaw, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = sbMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _mats["Mat_SpeedBreaker"];
            go.AddComponent<MeshCollider>().sharedMesh = sbMesh;

            // Diamond yellow warning sign on right curb
            Vector3 signOff = go.transform.right * 7.2f;
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = $"SpeedBreakerSign_{sb.label}";
            UnityEngine.Object.DestroyImmediate(pole.GetComponent<Collider>());
            pole.transform.SetParent(propsParent, false);
            pole.transform.position = new Vector3(sb.pos.x + signOff.x, y + 1.35f, sb.pos.y + signOff.z);
            pole.transform.localScale = new Vector3(0.11f, 1.35f, 0.11f);
            pole.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_SteelCharcoal"];

            var diamond = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(diamond.GetComponent<Collider>());
            diamond.transform.SetParent(pole.transform, false);
            diamond.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            diamond.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            diamond.transform.localScale = new Vector3(5.8f, 0.48f, 0.65f);
            diamond.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_AutoYellow"];
        }

        // 4) Green Woxsen Campus Directional Signboards
        var signSpecs = new (Vector2 pos, float yaw)[]
        {
            (V(24f, 12f), 140f),
            (V(52f, -44f), 90f),
            (V(-64f, -356f), 20f),
        };
        for (int i = 0; i < signSpecs.Length; i++)
        {
            var sg = signSpecs[i];
            float y = GetTerrainHeight(sg.pos.x, sg.pos.y);
            var root = new GameObject($"CampusSign_{i}");
            root.transform.SetParent(propsParent, false);
            root.transform.position = new Vector3(sg.pos.x, y, sg.pos.y);
            root.transform.rotation = Quaternion.Euler(0f, sg.yaw, 0f);
            var pL = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.DestroyImmediate(pL.GetComponent<Collider>());
            pL.transform.SetParent(root.transform, false);
            pL.transform.localPosition = new Vector3(-1.35f, 1.6f, 0f);
            pL.transform.localScale = new Vector3(0.12f, 1.6f, 0.12f);
            pL.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_SteelCharcoal"];
            var pR = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.DestroyImmediate(pR.GetComponent<Collider>());
            pR.transform.SetParent(root.transform, false);
            pR.transform.localPosition = new Vector3(1.35f, 1.6f, 0f);
            pR.transform.localScale = new Vector3(0.12f, 1.6f, 0.12f);
            pR.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_SteelCharcoal"];
            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.SetParent(root.transform, false);
            board.transform.localPosition = new Vector3(0f, 2.75f, 0f);
            board.transform.localScale = new Vector3(3.4f, 1.35f, 0.14f);
            board.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_SignGreen"];
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(stripe.GetComponent<Collider>());
            stripe.transform.SetParent(root.transform, false);
            stripe.transform.localPosition = new Vector3(0f, 2.75f, 0.08f);
            stripe.transform.localScale = new Vector3(2.8f, 0.16f, 0.04f);
            stripe.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_GoalWhite"];
        }

        // 5) NH-65 White/Yellow Kilometer Stones along the highway edge
        for (int i = 0; i < Nh65Points.Length - 1; i++)
        {
            Vector2 a = Nh65Points[i], b = Nh65Points[i + 1];
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            for (float f = 0.25f; f < 0.9f; f += 0.5f)
            {
                Vector2 p = Vector2.Lerp(a, b, f) + perp * 22.5f;
                var stone = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stone.name = $"NH65_KmStone_{i}_{f:F2}";
                UnityEngine.Object.DestroyImmediate(stone.GetComponent<Collider>());
                stone.transform.SetParent(highwayParent, false);
                stone.transform.position = new Vector3(p.x, 0.42f, p.y);
                stone.transform.localScale = new Vector3(0.75f, 0.85f, 0.42f);
                stone.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_GoalWhite"];
                var cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.DestroyImmediate(cap.GetComponent<Collider>());
                cap.transform.SetParent(stone.transform, false);
                cap.transform.localPosition = new Vector3(0f, 0.52f, 0f);
                cap.transform.localScale = new Vector3(1.02f, 0.34f, 1.02f);
                cap.GetComponent<MeshRenderer>().sharedMaterial = _mats["Mat_AutoYellow"];
            }
        }

        // 6) ~18 Parked Campus Cars tucked safely off-road near Admin & Hostels
        var parkedRoot = new GameObject("ParkedCampusCars").transform;
        parkedRoot.SetParent(propsParent, false);
        var rng = new System.Random(77);
        Material[] carCols = { _mats["Mat_GoalWhite"], _mats["Mat_TruckBlue"], _mats["Mat_WoxsenCoral"], _mats["Mat_BrushedMetal"], _mats["Mat_AutoYellow"] };
        int pIdx = 0;
        // Row beside Admin Block parking apron (off-road!)
        for (int i = 0; i < 10; i++)
            SpawnParkedCar(parkedRoot, $"ParkedAdmin_{pIdx++}", V(74f + i * 5.2f, -66f), 0f, carCols[rng.Next(carCols.Length)]);
        // Row beside Hostel East courtyard (off-road!)
        for (int i = 0; i < 8; i++)
            SpawnParkedCar(parkedRoot, $"ParkedHostel_{pIdx++}", V(-12f + i * 5.2f, -342f), 90f, carCols[rng.Next(carCols.Length)]);
    }

    private static void SpawnParkedCar(Transform parent, string name, Vector2 posXZ, float yaw, Material bodyMat)
    {
        float y = GetTerrainHeight(posXZ.x, posXZ.y);
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(posXZ.x, y, posXZ.y);
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        void Box(string n, Vector3 lp, Vector3 ls, Material m)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = n;
            UnityEngine.Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(root.transform, false);
            c.transform.localPosition = lp;
            c.transform.localScale = ls;
            c.GetComponent<MeshRenderer>().sharedMaterial = m;
        }
        Box("Body", new Vector3(0f, 0.56f, 0f), new Vector3(1.72f, 0.64f, 3.85f), bodyMat);
        Box("Cabin", new Vector3(0f, 1.12f, -0.22f), new Vector3(1.48f, 0.56f, 2.15f), bodyMat);
        Box("Glass", new Vector3(0f, 1.10f, 0.86f), new Vector3(1.34f, 0.38f, 0.08f), _mats["Mat_GlazingTeal"]);
        foreach (float z in new[] { 1.22f, -1.22f })
        {
            Box($"WL_{z}", new Vector3(-0.82f, 0.30f, z), new Vector3(0.24f, 0.60f, 0.60f), _mats["Mat_SteelCharcoal"]);
            Box($"WR_{z}", new Vector3( 0.82f, 0.30f, z), new Vector3(0.24f, 0.60f, 0.60f), _mats["Mat_SteelCharcoal"]);
        }

        var bc = root.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, 0.72f, 0f);
        bc.size = new Vector3(1.78f, 1.38f, 3.92f);

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 1150f;
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.linearDamping = 0.35f;
        rb.angularDamping = 0.65f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var cv = root.AddComponent<F1India.Hazards.CrashableVehicle>();
        cv.VehicleKind = "ParkedCar";
        cv.Mass = 1150f;
        cv.AutoRecycleDelay = 0f;
    }

    private static int BuildGrassTuftsChunk(Transform propsParent)
    {
        var rng = new System.Random(808);
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        int count = 0;

        bool IsClearOfRoadsAndCourts(Vector2 p)
        {
            if (Vector2.Distance(p, Roundabout1Pos) < 42f) return false;
            if (Vector2.Distance(p, Roundabout2Pos) < 34f) return false;
            foreach (var poly in _allRoadsForFlattening)
                if (DistToPolyline(p, poly) < 16f) return false;
            if (DistToPolyline(p, OffroadShortcut) < 6.5f) return false;
            if (Vector2.Distance(p, CricketCenter) < 110f) return false;
            if (Vector2.Distance(p, FootballCenter) < 92f) return false;
            if (Vector2.Distance(p, TurfsCenter) < 88f) return false;
            if (Vector2.Distance(p, OvalCenter) < 34f) return false;
            if (InsideAmphitheaterCutout(p.x, p.y)) return false;
            if (IsInsideAnyBuilding(p, 5f)) return false;
            return true;
        }

        void AddStarTuft(Vector3 center, float size, float yawRad)
        {
            float hw = size * 0.55f;
            float h = size * 0.78f;
            // 3-plane 60-degree star tuft reads full from every driving angle
            for (int k = 0; k < 3; k++)
            {
                float a = yawRad + k * (Mathf.PI / 3f);
                Vector3 side = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * hw;
                int i = verts.Count;
                verts.Add(center - side);
                verts.Add(center + side);
                verts.Add(center + side + Vector3.up * h);
                verts.Add(center - side + Vector3.up * h);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(0f, 1f));
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }
            count++;
        }

        // Scatter ~4,500 clustered 3-plane grass tufts along campus/offroad verges and hostel slopes
        int attempts = 0;
        while (count < 4500 && attempts < 14000)
        {
            attempts++;
            float rx = Mathf.Lerp(-360f, 380f, (float)rng.NextDouble());
            float rz = Mathf.Lerp(-820f, 340f, (float)rng.NextDouble());
            Vector2 p = new Vector2(rx, rz);
            if (!IsClearOfRoadsAndCourts(p)) continue;

            // Bias density closer to roads/offroad verges for natural edge framing!
            float near = 999f;
            foreach (var poly in _allRoadsForFlattening) near = Mathf.Min(near, DistToPolyline(p, poly));
            near = Mathf.Min(near, DistToPolyline(p, OffroadShortcut));
            if (near > 85f && rng.NextDouble() > 0.25) continue;

            int cluster = 2 + rng.Next(3);
            for (int c = 0; c < cluster && count < 4500; c++)
            {
                float ox = (c == 0) ? 0f : Mathf.Lerp(-2.6f, 2.6f, (float)rng.NextDouble());
                float oz = (c == 0) ? 0f : Mathf.Lerp(-2.6f, 2.6f, (float)rng.NextDouble());
                Vector2 cp = new Vector2(rx + ox, rz + oz);
                if (!IsClearOfRoadsAndCourts(cp)) continue;
                float y = GetTerrainHeight(cp.x, cp.y);
                if (y > 28f) continue;
                float sz = 1.15f + (float)rng.NextDouble() * 0.95f;
                AddStarTuft(new Vector3(cp.x, y - 0.06f, cp.y), sz, (float)rng.NextDouble() * Mathf.PI);
            }
        }

        var mesh = new Mesh { name = "Woxsen_GrassTufts", indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        SaveMeshAsset(mesh, $"{MeshDir}/Woxsen_GrassTufts.asset");

        var go = new GameObject("Woxsen_GrassTufts");
        go.transform.SetParent(propsParent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = _mats["Mat_GrassTuft"];
        mr.shadowCastingMode = ShadowCastingMode.Off;
        return count;
    }

    private static void SetupIndianTraffic(Transform highwayParent)
    {
        var mgr = highwayParent.gameObject.AddComponent<IndianTrafficManager>();
        mgr.HighwayWaypoints = Nh65Points;
        mgr.VehicleCount = 14;
        mgr.LaneOffset = 9.5f;
        mgr.MatAutoYellow = _mats["Mat_AutoYellow"];
        mgr.MatAutoGreen = _mats["Mat_AutoGreen"];
        mgr.MatTruckSaffron = _mats["Mat_TruckSaffron"];
        mgr.MatTruckBlue = _mats["Mat_TruckBlue"];
        mgr.MatGoalWhite = _mats["Mat_GoalWhite"];
        mgr.MatSteelCharcoal = _mats["Mat_SteelCharcoal"];
        mgr.MatGlazingTeal = _mats["Mat_GlazingTeal"];
        mgr.MatTireRubber = _mats.TryGetValue("Mat_TireRubber", out Material tr) ? tr : _mats["Mat_SteelCharcoal"];
        mgr.MatEmissiveWarm = _mats["Mat_EmissiveWarm"];
        mgr.MatBrakeGlow = _mats.TryGetValue("Mat_BrakeGlow", out Material bg) ? bg : _mats["Mat_WoxsenCoral"];
    }
}
