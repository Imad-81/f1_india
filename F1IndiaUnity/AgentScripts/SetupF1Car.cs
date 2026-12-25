using System.Collections.Generic;
using System.IO;
using F1India.Core;
using F1India.Rendering;
using F1India.UI;
using F1India.Vehicle;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Assembles WoxsenF1Car prefab from Blender FBX parts, remaps palette materials,
/// wires Cinemachine 3 camera rigs (Chase, T-Cam, Nose) + F1TelemetryHUD into WoxsenCampus.unity.
/// </summary>
public static class SetupF1Car
{
    private const string MatDir = "Assets/_Project/Art/Materials";
    private const string CarModelsDir = "Assets/_Project/Art/Models/Cars";
    private const string PrefabPath = "Assets/_Project/Prefabs/WoxsenF1Car.prefab";
    private const string ScenePath = "Assets/_Project/Scenes/WoxsenCampus.unity";

    public static string Run()
    {
        var mats = EnsureCarMaterials();
        RemapCarFbxs(mats);

        // Build clean WoxsenF1Car prefab
        GameObject carRoot = BuildCarHierarchy(mats);
        PrefabUtility.SaveAsPrefabAsset(carRoot, PrefabPath);
        Object.DestroyImmediate(carRoot);

        // Open WoxsenCampus.unity and cleanly replace any old car/rig/HUD
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (string oldName in new[] { "WoxsenF1Car", "F1_CameraRig", "F1_TelemetryHUD" })
        {
            var existing = GameObject.Find(oldName);
            if (existing != null) Object.DestroyImmediate(existing);
        }

        // Default spawn: Hyderabad Financial District Boulevard facing DRS Boost Arch, Flyover & Skyline!
        Vector2 spawnXZ = new Vector2(2085f, -143.55f);
        float spawnYaw = 90f;

        // Instantiate prefab into scene
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var carInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        carInstance.name = "WoxsenF1Car";
        carInstance.transform.position = new Vector3(spawnXZ.x, 0.75f, spawnXZ.y);
        carInstance.transform.rotation = Quaternion.Euler(0f, spawnYaw, 0f);
        var carCtrl = carInstance.GetComponent<F1CarController>();

        // Ensure Main Camera has CinemachineBrain, SMAA High Anti-Aliasing & PostProcessing (NO Motion Blur!)
        var mainCam = Camera.main;
        if (mainCam == null)
        {
            var cgo = new GameObject("Main Camera");
            cgo.tag = "MainCamera";
            mainCam = cgo.AddComponent<Camera>();
            cgo.AddComponent<AudioListener>();
        }
        mainCam.nearClipPlane = 0.35f;
        mainCam.farClipPlane = 4800f;
        var uacd = mainCam.GetComponent<UniversalAdditionalCameraData>() ?? mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        uacd.renderPostProcessing = true;
        uacd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        uacd.antialiasingQuality = AntialiasingQuality.High;
        var brain = mainCam.GetComponent<CinemachineBrain>() ?? mainCam.gameObject.AddComponent<CinemachineBrain>();
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.35f);

        // Enable 2x MSAA on PC_RPAsset for crisp wires, wings & skyscraper silhouettes
        var pcRp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        if (pcRp != null)
        {
            pcRp.msaaSampleCount = 2;
            EditorUtility.SetDirty(pcRp);
        }

        // Build Cinemachine 3 Multi-Angle Rig
        var rigRoot = new GameObject("F1_CameraRig");
        var rig = rigRoot.AddComponent<F1CameraRig>();
        rig.Car = carCtrl;

        var chaseProxy = new GameObject("ChaseProxy").transform;
        chaseProxy.SetParent(rigRoot.transform, false);
        chaseProxy.position = carInstance.transform.position;
        chaseProxy.rotation = carInstance.transform.rotation;
        rig.ChaseProxy = chaseProxy;

        // 1) Chase Cam (yaw-damped follow proxy + slight look-ahead + impulse listener)
        var cmChaseGo = new GameObject("CM_Chase");
        cmChaseGo.transform.SetParent(rigRoot.transform, false);
        var cmChase = cmChaseGo.AddComponent<CinemachineCamera>();
        cmChase.Target.TrackingTarget = chaseProxy;
        cmChase.Lens.FieldOfView = 56f;
        cmChase.Lens.NearClipPlane = 0.35f;
        cmChase.Lens.FarClipPlane = 4800f;
        cmChase.Priority = 20;
        var chaseFollow = cmChaseGo.AddComponent<CinemachineFollow>();
        chaseFollow.FollowOffset = new Vector3(0f, 2.35f, -6.5f);
        chaseFollow.TrackerSettings.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.LockToTargetWithWorldUp;
        chaseFollow.TrackerSettings.PositionDamping = new Vector3(0.35f, 0.25f, 0.35f);
        var chaseAim = cmChaseGo.AddComponent<CinemachineRotationComposer>();
        chaseAim.TargetOffset = new Vector3(0f, 1.05f, 3.2f);
        chaseAim.Damping = new Vector2(0.45f, 0.45f);
        cmChaseGo.AddComponent<CinemachineImpulseListener>();
        rig.ChaseCam = cmChase;

        // 2) F1 Broadcast T-Cam (above roll-hoop airbox looking down the nose & Halo!)
        var tCamAnchor = new GameObject("TCam_Anchor").transform;
        tCamAnchor.SetParent(carInstance.transform, false);
        tCamAnchor.localPosition = new Vector3(0f, 1.62f, -0.78f);
        tCamAnchor.localRotation = Quaternion.Euler(10f, 0f, 0f);
        var cmTCamGo = new GameObject("CM_TCam");
        cmTCamGo.transform.SetParent(rigRoot.transform, false);
        var cmTCam = cmTCamGo.AddComponent<CinemachineCamera>();
        cmTCam.Target.TrackingTarget = tCamAnchor;
        cmTCam.Lens.FieldOfView = 64f;
        cmTCam.Lens.NearClipPlane = 0.25f;
        cmTCam.Lens.FarClipPlane = 4800f;
        cmTCam.Priority = 10;
        var tFollow = cmTCamGo.AddComponent<CinemachineHardLockToTarget>();
        cmTCamGo.AddComponent<CinemachineRotateWithFollowTarget>();
        cmTCamGo.AddComponent<CinemachineImpulseListener>();
        rig.TCam = cmTCam;

        // 3) Low Nose Cam
        var noseAnchor = new GameObject("Nose_Anchor").transform;
        noseAnchor.SetParent(carInstance.transform, false);
        noseAnchor.localPosition = new Vector3(0f, 0.72f, 2.38f);
        noseAnchor.localRotation = Quaternion.Euler(2f, 0f, 0f);
        var cmNoseGo = new GameObject("CM_Nose");
        cmNoseGo.transform.SetParent(rigRoot.transform, false);
        var cmNose = cmNoseGo.AddComponent<CinemachineCamera>();
        cmNose.Target.TrackingTarget = noseAnchor;
        cmNose.Lens.FieldOfView = 68f;
        cmNose.Lens.NearClipPlane = 0.25f;
        cmNose.Lens.FarClipPlane = 4800f;
        cmNose.Priority = 10;
        cmNoseGo.AddComponent<CinemachineHardLockToTarget>();
        cmNoseGo.AddComponent<CinemachineRotateWithFollowTarget>();
        cmNoseGo.AddComponent<CinemachineImpulseListener>();
        rig.NoseCam = cmNose;

        // Wire HUD + Rotating Radar Minimap + [ESC] Realism Control Deck Pause Menu
        var hudGo = new GameObject("F1_TelemetryHUD");
        var hud = hudGo.AddComponent<F1TelemetryHUD>();
        hud.Car = carCtrl;
        hud.CameraRig = rig;
        var radar = hudGo.AddComponent<F1MinimapHUD>();
        radar.Car = carCtrl;
        hudGo.AddComponent<WoxsenPauseMenu>();

        // Wire car headlights into WoxsenAtmosphereController if present in scene
        var atmo = Object.FindAnyObjectByType<WoxsenAtmosphereController>();
        if (atmo != null)
        {
            var hlL = carInstance.transform.Find("VisualBody/F1_Headlight_L")?.GetComponent<Light>();
            var hlR = carInstance.transform.Find("VisualBody/F1_Headlight_R")?.GetComponent<Light>();
            if (hlL != null && hlR != null)
                atmo.Headlights = new[] { hlL, hlR };
            EditorUtility.SetDirty(atmo);
        }

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();

        string msg = $"F1 car prefab saved & wired into WoxsenCampus.unity at ({spawnXZ.x:F1}, 0.65, {spawnXZ.y:F1}) yaw={spawnYaw:F1}°. Zero Default-Material.";
        Debug.Log("[SetupF1Car] " + msg);
        return msg;
    }

    private static Dictionary<string, Material> EnsureCarMaterials()
    {
        const string texDir = "Assets/_Project/Art/GeneratedTextures";
        const string realDir = "Assets/_Project/Art/Textures/Realistic";
        var dict = new Dictionary<string, Material>();
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");

        void ConfigTex(string path, TextureImporterType type, bool srgb, TextureWrapMode wrap, int maxSize = 1024)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = type;
            if (type == TextureImporterType.Default) imp.sRGBTexture = srgb;
            imp.alphaSource = path.EndsWith("MetallicGloss.png") || path.EndsWith("Roughness.png")
                ? TextureImporterAlphaSource.FromInput
                : TextureImporterAlphaSource.None;
            imp.alphaIsTransparency = false;
            imp.wrapMode = wrap;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 4;
            imp.maxTextureSize = maxSize;
            imp.mipmapEnabled = true;
            imp.crunchedCompression = true;
            imp.compressionQuality = 75;
            imp.SaveAndReimport();
        }

        void ApplyPbrSet(Material m, string dir, string baseName, string rghSuffix, float bumpScale, float aoStrength, float tile, TextureWrapMode wrap = TextureWrapMode.Repeat)
        {
            string albPath = $"{dir}/{baseName}_Albedo.png";
            string nrmPath = $"{dir}/{baseName}_Normal.png";
            string rghPath = $"{dir}/{baseName}_{rghSuffix}.png";
            string aoPath  = $"{dir}/{baseName}_AO.png";
            ConfigTex(albPath, TextureImporterType.Default,   true,  wrap, 1024);
            ConfigTex(nrmPath, TextureImporterType.NormalMap, false, wrap, 1024);
            ConfigTex(rghPath, TextureImporterType.Default,   false, wrap, 512);
            ConfigTex(aoPath,  TextureImporterType.Default,   false, wrap, 512);

            var alb = AssetDatabase.LoadAssetAtPath<Texture2D>(albPath);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(nrmPath);
            var rgh = AssetDatabase.LoadAssetAtPath<Texture2D>(rghPath);
            var ao  = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);
            Vector2 sc = Vector2.one * tile;

            if (alb != null) { m.SetTexture("_BaseMap", alb); m.SetTextureScale("_BaseMap", sc); }
            else m.SetTexture("_BaseMap", null);

            if (nrm != null) { m.EnableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", bumpScale); m.SetTextureScale("_BumpMap", sc); }
            else { m.DisableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", null); }

            if (rgh != null)
            {
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_MetallicGlossMap", rgh);
                m.SetTextureScale("_MetallicGlossMap", sc);
                if (m.HasProperty("_SmoothnessTextureChannel")) m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetFloat("_Smoothness", 1.0f);
            }
            else { m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_MetallicGlossMap", null); }

            if (ao != null) { m.EnableKeyword("_OCCLUSIONMAP"); m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", aoStrength); m.SetTextureScale("_OcclusionMap", sc); }
            else { m.DisableKeyword("_OCCLUSIONMAP"); m.SetTexture("_OcclusionMap", null); }
        }

        void Ensure(string name, Color col, float smooth, float metal, Color? em = null,
                    string pbrDir = null, string pbrBase = null, string rghSuffix = "Roughness",
                    float bumpScale = 0.45f, float aoStrength = 0.8f, float tile = 1.5f,
                    TextureWrapMode wrap = TextureWrapMode.Repeat, bool clearCoat = false)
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
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            m.enableInstancing = true;

            if (!string.IsNullOrEmpty(pbrBase))
                ApplyPbrSet(m, pbrDir, pbrBase, rghSuffix, bumpScale, aoStrength, tile, wrap);
            else
            {
                m.SetTexture("_BaseMap", null);
                m.DisableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", null);
                m.DisableKeyword("_METALLICSPECGLOSSMAP"); m.SetTexture("_MetallicGlossMap", null);
                m.DisableKeyword("_OCCLUSIONMAP"); m.SetTexture("_OcclusionMap", null);
            }

            if (clearCoat)
            {
                m.EnableKeyword("_CLEARCOAT");
                m.SetFloat("_ClearCoat", 1f);
                m.SetFloat("_ClearCoatMask", 0.92f);
                m.SetFloat("_ClearCoatSmoothness", 0.96f);
            }
            else
            {
                m.DisableKeyword("_CLEARCOAT");
                m.SetFloat("_ClearCoat", 0f);
                m.SetFloat("_ClearCoatMask", 0f);
            }

            if (em.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", em.Value * 3.2f);
            }
            else m.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            dict[name] = m;
        }

        // Automotive clear-coat racing livery finishes
        Ensure("Mat_WoxsenCoral",   new Color(0.86f, 0.16f, 0.22f), 0.78f, 0.38f, null, null, null, "Roughness", 0f, 0f, 1f, TextureWrapMode.Repeat, clearCoat: true);
        Ensure("Mat_GoalWhite",     new Color(0.95f, 0.94f, 0.92f), 0.76f, 0.14f, null, null, null, "Roughness", 0f, 0f, 1f, TextureWrapMode.Repeat, clearCoat: true);

        // Realistic F1 twill carbon fiber, tires, forged rims & cross-drilled brake discs
        Ensure("Mat_CarbonFiber",   new Color(0.55f, 0.56f, 0.58f), 0.36f, 0.18f, null, realDir, "Tex_F1_Carbon", "MetallicGloss", 0.65f, 0.85f, 3.2f, TextureWrapMode.Repeat, clearCoat: false);
        // Clamp carbon smoothness so undertray floor never washes out bright pink in sunlight
        if (dict.TryGetValue("Mat_CarbonFiber", out Material cfMat))
        {
            cfMat.SetFloat("_Smoothness", 0.52f);
            EditorUtility.SetDirty(cfMat);
        }
        Ensure("Mat_TireRubber",    new Color(0.11f, 0.115f, 0.125f), 0.14f, 0.0f, null, texDir, "Tex_TireTread", "Roughness", 0.55f, 0.85f, 1.8f, TextureWrapMode.Repeat, clearCoat: false);
        Ensure("Mat_TireSidewall",  Color.white, 0.18f, 0.0f,  null, realDir, "Tex_F1_TireSidewall", "MetallicGloss", 0.52f, 0.85f, 1.0f, TextureWrapMode.Clamp,  clearCoat: false);
        Ensure("Mat_BrakeDisc",     WoxsenPalette.GoalWhite, 0.68f, 0.86f, null, realDir, "Tex_F1_BrakeDisc",    "MetallicGloss", 0.70f, 0.85f, 1.0f, TextureWrapMode.Clamp,  clearCoat: false);
        if (dict.TryGetValue("Mat_BrakeDisc", out Material bdMat))
        {
            bdMat.EnableKeyword("_EMISSION");
            bdMat.SetColor("_EmissionColor", WoxsenPalette.ContactShadowDark * 0f);
            EditorUtility.SetDirty(bdMat);
        }
        Ensure("Mat_AlloyRim",      new Color(0.76f, 0.79f, 0.82f), 0.82f, 0.88f, null, texDir, "Tex_BrushedMetal", "Roughness", 0.35f, 0.75f, 1.6f, TextureWrapMode.Repeat, clearCoat: false);
        Ensure("Mat_SteelCharcoal", new Color(0.20f, 0.22f, 0.25f), 0.56f, 0.78f, null, texDir, "Tex_BrushedMetal", "Roughness", 0.35f, 0.75f, 1.6f, TextureWrapMode.Repeat, clearCoat: false);
        // Preserve architectural curtain-wall glazing texture on Mat_GlazingTeal if already built by BuildWoxsenCampus
        string glazingPath = $"{MatDir}/Mat_GlazingTeal.mat";
        Material existingGlazing = AssetDatabase.LoadAssetAtPath<Material>(glazingPath);
        if (existingGlazing != null && existingGlazing.GetTexture("_BaseMap") != null)
            dict["Mat_GlazingTeal"] = existingGlazing;
        else
            Ensure("Mat_GlazingTeal",   new Color(0.16f, 0.38f, 0.48f), 0.96f, 0.88f, null, null, null, "Roughness", 0f, 0f, 1f, TextureWrapMode.Repeat, clearCoat: true);
        Ensure("Mat_BrakeGlow",     WoxsenPalette.BrakeGlow, 0.60f, 0f, WoxsenPalette.BrakeGlow);

        // Apply crisp aerodynamic Fresnel rim lighting across WoxsenF1Car livery, carbon, rims & visor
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

            EnableFresnel("Mat_WoxsenCoral",   WoxsenPalette.FresnelWarmRim, 3.0f, 0.62f);
            EnableFresnel("Mat_CarbonFiber",   WoxsenPalette.FresnelSkyRim,  3.4f, 0.45f);
            EnableFresnel("Mat_AlloyRim",      WoxsenPalette.FresnelSkyRim,  3.2f, 0.55f);
            EnableFresnel("Mat_SteelCharcoal", WoxsenPalette.FresnelSkyRim,  3.5f, 0.45f);
            EnableFresnel("Mat_GoalWhite",     WoxsenPalette.FresnelSkyRim,  3.4f, 0.42f);
            EnableFresnel("Mat_GlazingTeal",   WoxsenPalette.FresnelSkyRim,  2.6f, 0.80f);
        }

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static void RemapCarFbxs(Dictionary<string, Material> mats)
    {
        foreach (string fname in new[] { "F1Car_Chassis.fbx", "F1Car_Wheel.fbx", "F1Car_DRSFlap.fbx" })
        {
            string path = $"{CarModelsDir}/{fname}";
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) continue;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
            bool changed = false;
            bool needsUvs = false;
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (obj is Material sub && mats.TryGetValue(sub.name, out Material pm))
                {
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(sub), pm);
                    changed = true;
                }
                else if (obj is Mesh mesh && (mesh.uv == null || mesh.uv.Length == 0 || mesh.tangents == null || mesh.tangents.Length == 0))
                {
                    needsUvs = true;
                }
            }
            if (changed || needsUvs) imp.SaveAndReimport();
        }
    }

    private static GameObject BuildCarHierarchy(Dictionary<string, Material> mats)
    {
        var root = new GameObject("WoxsenF1Car");
        root.AddComponent<Rigidbody>();

        // Zero-friction boat-hull PhysicsMaterial so chassis glances cleanly off curbs/bumps/trees
        PhysicsMaterial hullPhys = EnsureCarHullPhysicsMaterial();

        // Raised main central BoxCollider (bottom Y = 0.30m clears speed breakers & bevelled kerbs!)
        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(1.50f, 0.56f, 4.40f);
        box.center = new Vector3(0f, 0.58f, 0.04f);
        box.sharedMaterial = hullPhys;

        // Smooth rounded nose/center & side-pod CapsuleColliders glance cleanly from sideways impacts
        var noseCap = root.AddComponent<CapsuleCollider>();
        noseCap.direction = 2; // Z-axis
        noseCap.radius = 0.42f;
        noseCap.height = 4.95f;
        noseCap.center = new Vector3(0f, 0.56f, 0.06f);
        noseCap.sharedMaterial = hullPhys;

        foreach (float sx in new[] { -0.62f, 0.62f })
        {
            var pod = root.AddComponent<CapsuleCollider>();
            pod.direction = 2; // Z-axis
            pod.radius = 0.30f;
            pod.height = 3.40f;
            pod.center = new Vector3(sx, 0.56f, -0.15f);
            pod.sharedMaterial = hullPhys;
        }

        var body = new GameObject("VisualBody").transform;
        body.SetParent(root.transform, false);

        var chassisPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{CarModelsDir}/F1Car_Chassis.fbx");
        var chassis = (GameObject)PrefabUtility.InstantiatePrefab(chassisPrefab, body);
        chassis.name = "ChassisMesh";
        EnforcePaletteMats(chassis, mats);

        // Hinged rear wing DRS flap
        var drsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{CarModelsDir}/F1Car_DRSFlap.fbx");
        var drs = (GameObject)PrefabUtility.InstantiatePrefab(drsPrefab, body);
        drs.name = "DRSFlap";
        drs.transform.localPosition = new Vector3(0f, 0.96f, -2.38f);
        EnforcePaletteMats(drs, mats);

        // Soft procedural underbody Contact Shadow quad
        Material shadowMat = EnsureContactShadowMaterial();
        var shQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        shQuad.name = "F1_ContactShadow";
        Object.DestroyImmediate(shQuad.GetComponent<Collider>());
        shQuad.transform.SetParent(body, false);
        shQuad.transform.localPosition = new Vector3(0f, 0.045f, 0.05f);
        shQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        shQuad.transform.localScale = new Vector3(2.35f, 5.45f, 1f);
        var shMr = shQuad.GetComponent<MeshRenderer>();
        shMr.sharedMaterial = shadowMat;
        shMr.shadowCastingMode = ShadowCastingMode.Off;
        shMr.receiveShadows = false;

        // Bright nose-mounted LED headlights + fill light + glowing lenses + volumetric beam cones
        Material lensMat = EnsureHeadlightLensMaterial();
        Material beamMat = EnsureHeadlightBeamMaterial();
        Mesh coneMesh = BuildHeadlightConeMesh();
        foreach (var side in new[] { ("F1_Headlight_L", "F1_Lens_L", "F1_HeadlightCone_L", -0.34f), ("F1_Headlight_R", "F1_Lens_R", "F1_HeadlightCone_R", 0.34f) })
        {
            var hlGo = new GameObject(side.Item1);
            hlGo.transform.SetParent(body, false);
            hlGo.transform.localPosition = new Vector3(side.Item4, 0.44f, 2.42f);
            hlGo.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
            var sp = hlGo.AddComponent<Light>();
            sp.type = LightType.Spot;
            sp.spotAngle = 74f;
            sp.innerSpotAngle = 42f;
            sp.range = 140f;
            sp.intensity = 220f;
            sp.color = WoxsenPalette.HeadlightWhite;
            sp.shadows = LightShadows.None;
            sp.enabled = false;

            var lens = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lens.name = side.Item2;
            Object.DestroyImmediate(lens.GetComponent<Collider>());
            lens.transform.SetParent(body, false);
            lens.transform.localPosition = new Vector3(side.Item4, 0.44f, 2.46f);
            lens.transform.localScale = new Vector3(0.22f, 0.09f, 0.06f);
            var lmr = lens.GetComponent<MeshRenderer>();
            lmr.sharedMaterial = lensMat;
            lmr.shadowCastingMode = ShadowCastingMode.Off;
            lens.SetActive(false);

            var cone = new GameObject(side.Item3);
            cone.transform.SetParent(body, false);
            cone.transform.localPosition = new Vector3(side.Item4, 0.44f, 2.48f);
            cone.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
            cone.AddComponent<MeshFilter>().sharedMesh = coneMesh;
            var cmr = cone.AddComponent<MeshRenderer>();
            cmr.sharedMaterial = beamMat;
            cmr.shadowCastingMode = ShadowCastingMode.Off;
            cmr.receiveShadows = false;
            cone.SetActive(false);
        }

        // Front nose fill light for ultra-readable near-field illumination at night
        var fillGo = new GameObject("F1_HeadlightFill");
        fillGo.transform.SetParent(body, false);
        fillGo.transform.localPosition = new Vector3(0f, 0.55f, 3.2f);
        var fillPt = fillGo.AddComponent<Light>();
        fillPt.type = LightType.Point;
        fillPt.range = 20f;
        fillPt.intensity = 22f;
        fillPt.color = WoxsenPalette.HeadlightWhite;
        fillPt.shadows = LightShadows.None;
        fillPt.enabled = false;

        // Rear rain/brake LED glow light
        var tailGo = new GameObject("F1_RearRainLight");
        tailGo.transform.SetParent(body, false);
        tailGo.transform.localPosition = new Vector3(0f, 0.34f, -2.58f);
        var tailPt = tailGo.AddComponent<Light>();
        tailPt.type = LightType.Point;
        tailPt.range = 4.5f;
        tailPt.intensity = 2.5f;
        tailPt.color = WoxsenPalette.TaillightRed;
        tailPt.shadows = LightShadows.None;

        // Cockpit F1 Steering Wheel with shift-light LED pips (visible in Nose/T-Cam!)
        var steerWheel = new GameObject("SteeringWheel").transform;
        steerWheel.SetParent(body, false);
        steerWheel.localPosition = new Vector3(0f, 0.72f, 0.42f);
        steerWheel.localRotation = Quaternion.Euler(22f, 0f, 0f);
        void WheelBox(string wn, Vector3 wp, Vector3 ws, Material wm)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = wn;
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(steerWheel, false);
            c.transform.localPosition = wp;
            c.transform.localScale = ws;
            var mr = c.GetComponent<MeshRenderer>();
            mr.sharedMaterial = wm;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }
        Material matCarbon = mats.TryGetValue("Mat_CarbonFiber", out Material mc) ? mc : mats["Mat_SteelCharcoal"];
        Material matLedR = mats.TryGetValue("Mat_BrakeGlow", out Material mb) ? mb : mats["Mat_WoxsenCoral"];
        Material matLedW = mats["Mat_GoalWhite"];
        WheelBox("WheelPlate", Vector3.zero, new Vector3(0.30f, 0.14f, 0.03f), matCarbon);
        WheelBox("GripL", new Vector3(-0.15f, 0f, 0f), new Vector3(0.05f, 0.18f, 0.04f), matCarbon);
        WheelBox("GripR", new Vector3( 0.15f, 0f, 0f), new Vector3(0.05f, 0.18f, 0.04f), matCarbon);
        WheelBox("LED_L", new Vector3(-0.07f, 0.055f, -0.02f), new Vector3(0.04f, 0.02f, 0.015f), matLedW);
        WheelBox("LED_C", new Vector3( 0.00f, 0.055f, -0.02f), new Vector3(0.04f, 0.02f, 0.015f), matLedW);
        WheelBox("LED_R", new Vector3( 0.07f, 0.055f, -0.02f), new Vector3(0.04f, 0.02f, 0.015f), matLedR);

        // 4 wheel mounts, visual meshes & articulated carbon suspension wishbones (Blender -Y -> Unity +Z nose forward!)
        var wheelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{CarModelsDir}/F1Car_Wheel.fbx");
        var specs = new (string name, Vector3 pos, bool front, bool left, Vector3 scale)[]
        {
            ("FL", new Vector3(-0.88f, 0.72f,  1.78f), true,  true,  new Vector3(1.00f, 1.00f, 1.00f)),
            ("FR", new Vector3( 0.88f, 0.72f,  1.78f), true,  false, new Vector3(1.00f, 1.00f, 1.00f)),
            ("RL", new Vector3(-0.92f, 0.74f, -1.55f), false, true,  new Vector3(1.24f, 1.05f, 1.05f)),
            ("RR", new Vector3( 0.92f, 0.74f, -1.55f), false, false, new Vector3(1.24f, 1.05f, 1.05f)),
        };

        var wheels = new F1CarController.WheelRig[4];
        for (int i = 0; i < specs.Length; i++)
        {
            var sp = specs[i];
            var mount = new GameObject($"Mount_{sp.name}").transform;
            mount.SetParent(root.transform, false);
            mount.localPosition = sp.pos;

            var vis = (GameObject)PrefabUtility.InstantiatePrefab(wheelPrefab, root.transform);
            vis.name = $"Wheel_{sp.name}";
            vis.transform.localPosition = sp.pos + Vector3.down * 0.36f;
            vis.transform.localScale = sp.scale;
            EnforcePaletteMats(vis, mats);

            // Articulated carbon wishbone strut connecting chassis inner anchor to wheel hub
            var wish = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wish.name = $"Wishbone_{sp.name}";
            Object.DestroyImmediate(wish.GetComponent<Collider>());
            wish.transform.SetParent(root.transform, false);
            float innerX = sp.left ? -0.32f : 0.32f;
            wish.transform.localPosition = new Vector3((innerX + sp.pos.x) * 0.5f, 0.42f, sp.pos.z);
            wish.transform.localScale = new Vector3(Mathf.Abs(sp.pos.x - innerX), 0.045f, 0.075f);
            var wmr = wish.GetComponent<MeshRenderer>();
            wmr.sharedMaterial = matCarbon;
            wmr.shadowCastingMode = ShadowCastingMode.Off;

            wheels[i] = new F1CarController.WheelRig
            {
                Name = sp.name,
                Mount = mount,
                Visual = vis.transform,
                Wishbone = wish.transform,
                IsFront = sp.front,
                IsLeft = sp.left,
                Radius = sp.front ? 0.36f : 0.38f,
            };
        }

        var ctrl = root.AddComponent<F1CarController>();
        ctrl.Wheels = wheels;
        ctrl.VisualBody = body;
        ctrl.DrsFlap = drs.transform;
        ctrl.SteeringWheel = steerWheel;
        ctrl.ImpulseSource = root.AddComponent<CinemachineImpulseSource>();

        root.AddComponent<F1AudioSynth>();
        root.AddComponent<WoxsenWorldAudio>();
        root.AddComponent<F1CarVFX>();

        return root;
    }

    private static PhysicsMaterial EnsureCarHullPhysicsMaterial()
    {
        const string path = "Assets/_Project/Settings/WoxsenCarHull.physicMaterial";
        var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
        if (pm == null)
        {
            pm = new PhysicsMaterial("WoxsenCarHull");
            AssetDatabase.CreateAsset(pm, path);
        }
        pm.dynamicFriction = 0f;
        pm.staticFriction = 0f;
        pm.bounciness = 0.08f;
        pm.frictionCombine = PhysicsMaterialCombine.Minimum;
        pm.bounceCombine = PhysicsMaterialCombine.Minimum;
        EditorUtility.SetDirty(pm);
        return pm;
    }

    private static Material EnsureHeadlightLensMaterial()
    {
        const string path = "Assets/_Project/Art/Materials/Mat_HeadlightLens.mat";
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(sh) { name = "Mat_HeadlightLens" }; AssetDatabase.CreateAsset(mat, path); }
        else mat.shader = sh;
        mat.SetColor("_BaseColor", WoxsenPalette.HeadlightWhite);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", WoxsenPalette.HeadlightWhite * 3.2f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material EnsureHeadlightBeamMaterial()
    {
        const string path = "Assets/_Project/Art/Materials/Mat_HeadlightBeam.mat";
        Shader sh = Shader.Find("Woxsen/HeadlightBeam") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(sh) { name = "Mat_HeadlightBeam" }; AssetDatabase.CreateAsset(mat, path); }
        else mat.shader = sh;
        if (mat.HasProperty("_BeamColor")) mat.SetColor("_BeamColor", WoxsenPalette.HeadlightWhite);
        if (mat.HasProperty("_Intensity")) mat.SetFloat("_Intensity", 0.26f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Mesh BuildHeadlightConeMesh()
    {
        const string path = "Assets/_Project/Art/GeneratedMeshes/F1_HeadlightCone.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) AssetDatabase.DeleteAsset(path);

        const int segs = 18;
        const float rStart = 0.14f, rEnd = 2.8f, len = 22f;
        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        for (int i = 0; i <= segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            float cx = Mathf.Cos(a), sy = Mathf.Sin(a);
            verts.Add(new Vector3(cx * rStart, sy * rStart, 0f));
            uvs.Add(new Vector2(i / (float)segs, 0f));
            verts.Add(new Vector3(cx * rEnd, sy * rEnd, len));
            uvs.Add(new Vector2(i / (float)segs, 1f));
        }
        for (int i = 0; i < segs; i++)
        {
            int k = i * 2;
            tris.Add(k); tris.Add(k + 2); tris.Add(k + 1);
            tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 3);
        }
        var m = new Mesh { name = "F1_HeadlightCone" };
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Material EnsureContactShadowMaterial()
    {
        const string texPath = "Assets/_Project/Art/GeneratedTextures/Tex_F1_ContactShadow.png";
        const string matPath = "Assets/_Project/Art/Materials/Mat_F1ContactShadow.mat";
        const int w = 128, h = 256;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color dark = WoxsenPalette.ContactShadowDark;
        for (int y = 0; y < h; y++)
        {
            float ny = (y / (float)(h - 1)) * 2f - 1f;
            for (int x = 0; x < w; x++)
            {
                float nx = (x / (float)(w - 1)) * 2f - 1f;
                // Rounded-box soft ambient occlusion contact shadow under F1 floor & wheels
                float dx = Mathf.Max(0f, Mathf.Abs(nx) - 0.34f) / 0.66f;
                float dy = Mathf.Max(0f, Mathf.Abs(ny) - 0.48f) / 0.52f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * 0.72f;
                tex.SetPixel(x, y, new Color(dark.r, dark.g, dark.b, a));
            }
        }
        tex.Apply();
        Directory.CreateDirectory(Path.GetDirectoryName(texPath));
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);

        var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (imp != null)
        {
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
        }
        var loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(sh) { name = "Mat_F1ContactShadow" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else mat.shader = sh;

        mat.SetTexture("_BaseMap", loaded);
        mat.SetColor("_BaseColor", WoxsenPalette.GoalWhite);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = 2990;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void EnforcePaletteMats(GameObject go, Dictionary<string, Material> mats)
    {
        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>())
        {
            var shared = mr.sharedMaterials;
            bool dirty = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] != null && mats.TryGetValue(shared[i].name, out Material pm))
                {
                    if (shared[i] != pm) { shared[i] = pm; dirty = true; }
                }
                else if (shared[i] == null || shared[i].name.Contains("Default-Material"))
                {
                    shared[i] = mats["Mat_CarbonFiber"];
                    dirty = true;
                }
            }
            if (dirty) mr.sharedMaterials = shared;
        }
    }
}
