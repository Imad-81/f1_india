using System;
using UnityEditor;
using UnityEngine;

namespace F1India.Editor
{
    /// <summary>
    /// Automatically assigns world-meter box-projected UVs and tangents to all
    /// Woxsen campus FBX models (which are exported from Blender without UVs),
    /// enabling seamless procedural albedo + normal maps without stretching.
    /// </summary>
    public sealed class WoxsenBoxUvPostprocessor : AssetPostprocessor
    {
        private const string CampusModelsPrefix = "Assets/_Project/Art/Models/Campus/";
        private const float UvScale = 0.20f; // 1 UV tile = 5m x 5m

        private void OnPostprocessModel(GameObject g)
        {
            if (g == null || !assetPath.StartsWith(CampusModelsPrefix, StringComparison.OrdinalIgnoreCase))
                return;

            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;

                Vector3[] verts = mesh.vertices;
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
                        uvs[i] = new Vector2(v.x, v.z) * UvScale;
                    else if (ax >= az)
                        uvs[i] = new Vector2(v.z, v.y) * UvScale;
                    else
                        uvs[i] = new Vector2(v.x, v.y) * UvScale;
                }

                mesh.uv = uvs;
                mesh.RecalculateTangents();
            }
        }
    }
}
