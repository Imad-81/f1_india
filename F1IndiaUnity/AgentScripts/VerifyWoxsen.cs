using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class VerifyWoxsen
{
    public static string CheckAll()
    {
        var issues = new List<string>();
        var renderers = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        int defaultMatHits = 0;
        int nullMatHits = 0;
        foreach (var r in renderers)
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { nullMatHits++; issues.Add($"NULL mat on {r.gameObject.name}"); }
                else if (m.name.Contains("Default-Material")) { defaultMatHits++; issues.Add($"Default-Material on {r.gameObject.name}"); }
            }
        }

        string skyName = RenderSettings.skybox != null ? RenderSettings.skybox.name : "NULL";
        bool skyOk = skyName == "Woxsen_Skybox";

        var cam = Camera.main;
        bool ppOk = false;
        if (cam != null)
        {
            var data = cam.GetComponent<UniversalAdditionalCameraData>();
            ppOk = data != null && data.renderPostProcessing;
        }

        var vol = Object.FindFirstObjectByType<Volume>();
        var overrides = new List<string>();
        if (vol != null && vol.sharedProfile != null)
        {
            foreach (var c in vol.sharedProfile.components)
                if (c != null && c.active) overrides.Add(c.GetType().Name);
        }

        // Check landmark ground contact & size sanity
        string[] checkNames = { "MainGate_Entrance", "AdminBlock", "Woxsen_Amphitheater", "VithalGandhiCentre_Library", "KiranBediHall", "Hostel_East_Tower_1", "Hostel_West_North", "TheOval_Cafe", "SportX_IndoorStadium", "Hyderabad_City_Gateway" };
        var boundsLines = new List<string>();
        foreach (var n in checkNames)
        {
            var go = GameObject.Find(n);
            if (go == null) { issues.Add($"Missing landmark: {n}"); continue; }
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            boundsLines.Add($"  {n}: center=({b.center.x:F0},{b.center.y:F1},{b.center.z:F0}) size=({b.size.x:F0},{b.size.y:F0},{b.size.z:F0}) minY={b.min.y:F2} maxY={b.max.y:F2}");
        }

        // Check URP HDR & shadow distance
        bool hdr = false;
        float shadowDist = 0f;
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            hdr = urp.supportsHDR;
            shadowDist = urp.shadowDistance;
        }

        var report =
            $"Renderers: {renderers.Length} | Default-Material hits: {defaultMatHits} | Null mats: {nullMatHits}\n" +
            $"Skybox: {skyName} (ok={skyOk})\n" +
            $"Camera.main PP: {ppOk} | HDR: {hdr} | ShadowDist: {shadowDist}m\n" +
            $"Volume overrides ({overrides.Count}): {string.Join(", ", overrides)}\n" +
            "Landmark bounds:\n" + string.Join("\n", boundsLines) +
            (issues.Count > 0 ? "\nISSUES:\n  " + string.Join("\n  ", issues.Take(10)) : "\nISSUES: none");
        return report;
    }

    public static string SetCamera(float px, float py, float pz, float tx, float ty, float tz, float fov)
    {
        var cam = Camera.main;
        if (cam == null) return "No Main Camera";
        var brain = cam.GetComponent<Unity.Cinemachine.CinemachineBrain>();
        if (brain != null) brain.enabled = false;
        cam.transform.position = new Vector3(px, py, pz);
        cam.transform.LookAt(new Vector3(tx, ty, tz));
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.5f;
        cam.farClipPlane = 3800f;
        return $"cam -> pos({px},{py},{pz}) look({tx},{ty},{tz}) fov={fov}";
    }

    public static string EnableBrain(bool enabled)
    {
        var cam = Camera.main;
        if (cam == null) return "No Main Camera";
        var brain = cam.GetComponent<Unity.Cinemachine.CinemachineBrain>();
        if (brain != null) brain.enabled = enabled;
        return $"Brain enabled={enabled}";
    }
}
