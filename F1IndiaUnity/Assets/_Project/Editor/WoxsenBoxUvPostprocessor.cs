using System;
using UnityEditor;
using UnityEngine;

namespace F1India.Editor
{
    /// <summary>
    /// Automatically assigns world-meter box-projected UVs and tangents to all
    /// Woxsen campus and F1 car FBX models (exported from Blender without UVs),
    /// enabling seamless procedural Albedo + Normal + Roughness + AO maps.
    /// </summary>
    public sealed class WoxsenBoxUvPostprocessor : AssetPostprocessor
    {
        private const string CampusModelsPrefix = "Assets/_Project/Art/Models/Campus/";
        private const string CarModelsPrefix = "Assets/_Project/Art/Models/Cars/";
        private const string HyderabadModelsPrefix = "Assets/_Project/Art/Models/Hyderabad/";

        private void OnPostprocessModel(GameObject g)
        {
            if (g == null) return;

            float uvScale;
            if (assetPath.StartsWith(CampusModelsPrefix, StringComparison.OrdinalIgnoreCase))
                uvScale = 0.20f; // 1 tile = 5m x 5m
            else if (assetPath.StartsWith(CarModelsPrefix, StringComparison.OrdinalIgnoreCase))
                uvScale = 1.60f; // 1 tile = 0.625m x 0.625m (carbon weave, tire tread, brushed rims)
            else if (assetPath.StartsWith(HyderabadModelsPrefix, StringComparison.OrdinalIgnoreCase))
                uvScale = 0.0694f; // fallback: 1 tile = ~14.4m (4 stories)
            else
                return;

            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;

                Vector3[] verts = mesh.vertices;
                bool hasAuthoredUvs = mesh.uv != null && mesh.uv.Length == verts.Length;

                if (hasAuthoredUvs)
                {
                    if (mesh.tangents == null || mesh.tangents.Length != verts.Length)
                        mesh.RecalculateTangents();
                    continue;
                }

                Vector3[] norms = mesh.normals;
                if (norms == null || norms.Length != verts.Length)
                {
                    mesh.RecalculateNormals();
                    norms = mesh.normals;
                }

                var uvs = new Vector2[verts.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 v = verts[i];
                    Vector3 n = norms[i];
                    float ax = Mathf.Abs(n.x);
                    float ay = Mathf.Abs(n.y);
                    float az = Mathf.Abs(n.z);

                    if (ay >= ax && ay >= az)
                        uvs[i] = new Vector2(v.x, v.z) * uvScale;
                    else if (ax >= az)
                        uvs[i] = new Vector2(v.z, v.y) * uvScale;
                    else
                        uvs[i] = new Vector2(v.x, v.y) * uvScale;
                }

                mesh.uv = uvs;
                mesh.RecalculateTangents();
            }
        }
    }
}
