using System.Collections.Generic;
using F1India.Core;
using F1India.UI;
using F1India.Vehicle;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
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

        // Compute exact asphalt lane center on Entrance Parkway just south of Main Gate!
        // EntranceAvenue goes from (146.45, 287.1) -> (17.4, 33.35); median half=6.5m, lane half=5.25m => offset 11.75m
        Vector2 startP = new Vector2(101f * 1.45f, 198f * 1.45f);
        Vector2 endP = new Vector2(12f * 1.45f, 23f * 1.45f);
        Vector2 dir = (endP - startP).normalized;
        Vector2 perp = new Vector2(-dir.y, dir.x); // left side of SSW direction (east carriageway)
        Vector2 spawnXZ = Vector2.Lerp(startP, endP, 0.25f) + perp * 11.75f;
        float spawnYaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

        // Instantiate prefab into scene
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var carInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        carInstance.name = "WoxsenF1Car";
        carInstance.transform.position = new Vector3(spawnXZ.x, 0.65f, spawnXZ.y);
        carInstance.transform.rotation = Quaternion.Euler(0f, spawnYaw, 0f);
        var carCtrl = carInstance.GetComponent<F1CarController>();

        // Ensure Main Camera has CinemachineBrain + PostProcessing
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
        var brain = mainCam.GetComponent<CinemachineBrain>() ?? mainCam.gameObject.AddComponent<CinemachineBrain>();
        brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.35f);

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
        cmTCamGo.AddComponent<CinemachineSameAsFollowTarget>();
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
        cmNoseGo.AddComponent<CinemachineSameAsFollowTarget>();
        cmNoseGo.AddComponent<CinemachineImpulseListener>();
        rig.NoseCam = cmNose;

        // Wire HUD
        var hudGo = new GameObject("F1_TelemetryHUD");
        var hud = hudGo.AddComponent<F1TelemetryHUD>();
        hud.Car = carCtrl;
        hud.CameraRig = rig;

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();

        string msg = $"F1 car prefab saved & wired into WoxsenCampus.unity at ({spawnXZ.x:F1}, 0.65, {spawnXZ.y:F1}) yaw={spawnYaw:F1}°. Zero Default-Material.";
        Debug.Log("[SetupF1Car] " + msg);
        return msg;
    }

    private static Dictionary<string, Material> EnsureCarMaterials()
    {
        const string texDir = "Assets/_Project/Art/GeneratedTextures";
        var dict = new Dictionary<string, Material>();
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");

        void ApplyPbrSet(Material m, string baseName, float bumpScale, float aoStrength, float tile)
        {
            var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/{baseName}_Albedo.png");
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/{baseName}_Normal.png");
            var rgh = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/{baseName}_Roughness.png");
            var ao  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texDir}/{baseName}_AO.png");
            Vector2 sc = Vector2.one * tile;

            if (alb != null) { m.SetTexture("_BaseMap", alb); m.SetTextureScale("_BaseMap", sc); }
            if (nrm != null) { m.EnableKeyword("_NORMALMAP"); m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", bumpScale); m.SetTextureScale("_BumpMap", sc); }
            if (rgh != null)
            {
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_MetallicGlossMap", rgh);
                m.SetTextureScale("_MetallicGlossMap", sc);
                if (m.HasProperty("_SmoothnessTextureChannel")) m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetFloat("_Smoothness", 1.0f);
            }
            if (ao != null) { m.EnableKeyword("_OCCLUSIONMAP"); m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", aoStrength); m.SetTextureScale("_OcclusionMap", sc); }
        }

        void Ensure(string name, Color col, float smooth, float metal, Color? em = null,
                    string pbrBase = null, float bumpScale = 0.45f, float aoStrength = 0.8f, float tile = 1.5f)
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
                ApplyPbrSet(m, pbrBase, bumpScale, aoStrength, tile);

            if (em.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", em.Value * 3.0f);
            }
            else m.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            dict[name] = m;
        }

        Ensure("Mat_WoxsenCoral",   WoxsenPalette.WoxsenCoral,   0.66f, 0.22f);
        Ensure("Mat_GoalWhite",     WoxsenPalette.GoalWhite,     0.64f, 0.10f);
        Ensure("Mat_CarbonFiber",   WoxsenPalette.CarbonFiber,   0.46f, 0.25f, null, "Tex_CarbonWeave",  0.55f, 0.85f, 2.0f);
        Ensure("Mat_TireRubber",    WoxsenPalette.TireRubber,    0.10f, 0.0f,  null, "Tex_TireTread",    0.60f, 0.85f, 1.5f);
        Ensure("Mat_AlloyRim",      WoxsenPalette.AlloyRim,      0.72f, 0.80f, null, "Tex_BrushedMetal", 0.35f, 0.75f, 1.5f);
        Ensure("Mat_SteelCharcoal", WoxsenPalette.SteelCharcoal, 0.50f, 0.72f, null, "Tex_BrushedMetal", 0.35f, 0.75f, 1.5f);
        Ensure("Mat_GlazingTeal",   WoxsenPalette.GlazingTeal,   0.88f, 0.30f);
        Ensure("Mat_BrakeGlow",     WoxsenPalette.BrakeGlow,     0.60f, 0f, WoxsenPalette.BrakeGlow);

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

        // Raised chassis collider so raycast wheels carry the car cleanly over bumps/curbs
        var box = root.AddComponent<BoxCollider>();
        box.size = new Vector3(1.78f, 0.72f, 4.95f);
        box.center = new Vector3(0f, 0.54f, 0.04f);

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

        // 4 wheel mounts & visual meshes (Blender -Y -> Unity +Z nose forward!)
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

            wheels[i] = new F1CarController.WheelRig
            {
                Name = sp.name,
                Mount = mount,
                Visual = vis.transform,
                IsFront = sp.front,
                IsLeft = sp.left,
                Radius = sp.front ? 0.36f : 0.38f,
            };
        }

        var ctrl = root.AddComponent<F1CarController>();
        ctrl.Wheels = wheels;
        ctrl.VisualBody = body;
        ctrl.DrsFlap = drs.transform;
        ctrl.ImpulseSource = root.AddComponent<CinemachineImpulseSource>();

        root.AddComponent<F1AudioSynth>();
        root.AddComponent<F1CarVFX>();

        return root;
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
