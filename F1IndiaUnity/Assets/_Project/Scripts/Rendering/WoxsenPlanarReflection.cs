using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace F1India.Rendering
{
    /// <summary>
    /// Lightweight URP 17.7.0 / Render Graph native planar reflection manager for
    /// Woxsen University's water bodies (Ink & Water, Blue Embers Pool, Roundabout Fountains).
    /// Uses a single shared 512x512 RenderTexture and RenderPipeline.SubmitRenderRequest.
    /// </summary>
    [ExecuteAlways]
    public sealed class WoxsenPlanarReflection : MonoBehaviour
    {
        [Serializable]
        public struct WaterPlaneAnchor
        {
            public string Name;
            public Vector3 Center;
            public float PlaneY;
            public float ActivationRadius;
        }

        private static readonly int ReflTexId = Shader.PropertyToID("_WoxsenPlanarReflectionTex");
        private static readonly int ReflReadyId = Shader.PropertyToID("_WoxsenPlanarReflectionReady");

        [Header("Reflection Quality (WebGL-friendly)")]
        [Range(128, 1024)] public int TextureResolution = 512;
        public float ClipPlaneOffset = 0.03f;

        [Header("Woxsen Water Bodies")]
        public WaterPlaneAnchor[] Anchors =
        {
            new WaterPlaneAnchor { Name = "Ink_And_Water",             Center = new Vector3(255.2f, 1.15f, -200.1f), PlaneY = 1.15f,  ActivationRadius = 260f },
            new WaterPlaneAnchor { Name = "BlueEmbers_Poolside",       Center = new Vector3(-214.6f, -3.98f, -530.7f), PlaneY = -3.98f, ActivationRadius = 260f },
            new WaterPlaneAnchor { Name = "Fountain_1_MainRoundabout", Center = new Vector3(0.0f, 1.27f, 0.0f),       PlaneY = 1.27f,  ActivationRadius = 240f },
            new WaterPlaneAnchor { Name = "Fountain_2_HostelRoad",     Center = new Vector3(-76.9f, 1.27f, -535.1f),  PlaneY = 1.27f,  ActivationRadius = 240f },
        };

        private Camera _reflCam;
        private RenderTexture _rt;
        private bool _isRendering;
        private Vector3 _lastEditorCamPos;
        private Quaternion _lastEditorCamRot;
        private float _lastEditorTime;

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
#if UNITY_EDITOR
            EditorApplication.update += OnEditorUpdate;
#endif
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
#if UNITY_EDITOR
            EditorApplication.update -= OnEditorUpdate;
#endif
            Cleanup();
        }

        private void OnDestroy()
        {
            Cleanup();
        }

        private void Cleanup()
        {
            Shader.SetGlobalFloat(ReflReadyId, 0f);
            if (_reflCam != null)
            {
                if (Application.isPlaying) Destroy(_reflCam.gameObject);
                else DestroyImmediate(_reflCam.gameObject);
                _reflCam = null;
            }
            if (_rt != null)
            {
                _rt.Release();
                if (Application.isPlaying) Destroy(_rt);
                else DestroyImmediate(_rt);
                _rt = null;
            }
        }

        private void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _reflCam) GL.invertCulling = true;
        }

        private void OnEndCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _reflCam) GL.invertCulling = false;
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying) return;
            Camera mainCam = Camera.main;
            if (mainCam != null) RenderReflectionForCamera(mainCam);
        }

#if UNITY_EDITOR
        private void OnEditorUpdate()
        {
            if (Application.isPlaying) return;
            Camera mainCam = Camera.main;
            if (mainCam == null) return;
            float now = (float)EditorApplication.timeSinceStartup;
            if (now - _lastEditorTime < 0.12f) return;
            Vector3 p = mainCam.transform.position;
            Quaternion r = mainCam.transform.rotation;
            if ((p - _lastEditorCamPos).sqrMagnitude > 0.01f || Quaternion.Angle(r, _lastEditorCamRot) > 0.25f)
            {
                _lastEditorCamPos = p;
                _lastEditorCamRot = r;
                _lastEditorTime = now;
                RenderReflectionForCamera(mainCam);
            }
        }
#endif

        public bool RenderReflectionForCamera(Camera sourceCam)
        {
            if (_isRendering || sourceCam == null || Anchors == null || Anchors.Length == 0)
                return false;

            int bestIdx = FindNearestActiveAnchor(sourceCam.transform.position);
            if (bestIdx < 0)
            {
                Shader.SetGlobalFloat(ReflReadyId, 0f);
                return false;
            }

            float planeY = Anchors[bestIdx].PlaneY;
            if (sourceCam.transform.position.y <= planeY + 0.08f)
            {
                Shader.SetGlobalFloat(ReflReadyId, 0f);
                return false;
            }

            EnsureResources();
            if (_reflCam == null || _rt == null) return false;

            _isRendering = true;
            try
            {
                // Copy core camera properties (skip heavy post-processing & shadows for WebGL speed)
                _reflCam.fieldOfView = sourceCam.fieldOfView;
                _reflCam.aspect = sourceCam.aspect;
                _reflCam.nearClipPlane = sourceCam.nearClipPlane;
                _reflCam.farClipPlane = sourceCam.farClipPlane;
                _reflCam.clearFlags = sourceCam.clearFlags == CameraClearFlags.Skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                _reflCam.backgroundColor = sourceCam.backgroundColor;
                _reflCam.cullingMask = sourceCam.cullingMask;

                // Mirror transform for frustum culling, fog & skybox
                Vector3 pos = sourceCam.transform.position;
                pos.y = 2f * planeY - pos.y;
                Vector3 fwd = sourceCam.transform.forward;
                fwd.y = -fwd.y;
                Vector3 up = sourceCam.transform.up;
                up.y = -up.y;
                _reflCam.transform.position = pos;
                _reflCam.transform.rotation = Quaternion.LookRotation(fwd.normalized, up.normalized);

                // Exact planar reflection matrix across y = planeY
                Matrix4x4 reflMat = BuildReflectionMatrix(new Vector4(0f, 1f, 0f, -planeY));
                _reflCam.worldToCameraMatrix = sourceCam.worldToCameraMatrix * reflMat;

                // Oblique near-clip plane at the water surface so underwater geometry never leaks in
                Vector4 clipPlane = CameraSpacePlane(_reflCam, new Vector3(0f, planeY, 0f), Vector3.up, 1f);
                _reflCam.projectionMatrix = sourceCam.CalculateObliqueMatrix(clipPlane);

                var req = new UniversalRenderPipeline.SingleCameraRequest { destination = _rt };
                if (RenderPipeline.SupportsRenderRequest(_reflCam, req))
                {
                    RenderPipeline.SubmitRenderRequest(_reflCam, req);
                    Shader.SetGlobalTexture(ReflTexId, _rt);
                    Shader.SetGlobalFloat(ReflReadyId, 1f);
                    return true;
                }
                Shader.SetGlobalFloat(ReflReadyId, 0f);
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WoxsenPlanarReflection] Render skipped: {ex.Message}");
                Shader.SetGlobalFloat(ReflReadyId, 0f);
                return false;
            }
            finally
            {
                GL.invertCulling = false;
                _reflCam.ResetWorldToCameraMatrix();
                _reflCam.ResetProjectionMatrix();
                _isRendering = false;
            }
        }

        private int FindNearestActiveAnchor(Vector3 camPos)
        {
            int best = -1;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < Anchors.Length; i++)
            {
                float d2 = (camPos - Anchors[i].Center).sqrMagnitude;
                float r2 = Anchors[i].ActivationRadius * Anchors[i].ActivationRadius;
                if (d2 <= r2 && d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    best = i;
                }
            }
            return best;
        }

        private void EnsureResources()
        {
            int res = Mathf.Clamp(TextureResolution, 128, 1024);
            if (_rt == null || _rt.width != res || _rt.height != res)
            {
                if (_rt != null)
                {
                    _rt.Release();
                    if (Application.isPlaying) Destroy(_rt);
                    else DestroyImmediate(_rt);
                }
                _rt = new RenderTexture(res, res, 16, RenderTextureFormat.DefaultHDR)
                {
                    name = "Woxsen_PlanarReflection_RT",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false
                };
                _rt.Create();
            }

            if (_reflCam == null)
            {
                var go = new GameObject("__Woxsen_PlanarReflectionCam")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                _reflCam = go.AddComponent<Camera>();
                _reflCam.cameraType = CameraType.Reflection;
                _reflCam.enabled = false;
                _reflCam.allowHDR = true;
                _reflCam.allowMSAA = false;
                var urpData = go.AddComponent<UniversalAdditionalCameraData>();
                urpData.renderPostProcessing = false;
                urpData.renderShadows = false;
                urpData.requiresDepthOption = CameraOverrideOption.Off;
                urpData.requiresColorOption = CameraOverrideOption.Off;
            }
        }

        private static Matrix4x4 BuildReflectionMatrix(Vector4 plane)
        {
            Matrix4x4 m = Matrix4x4.identity;
            m.m00 = 1f - 2f * plane[0] * plane[0];
            m.m01 = -2f * plane[0] * plane[1];
            m.m02 = -2f * plane[0] * plane[2];
            m.m03 = -2f * plane[3] * plane[0];

            m.m10 = -2f * plane[1] * plane[0];
            m.m11 = 1f - 2f * plane[1] * plane[1];
            m.m12 = -2f * plane[1] * plane[2];
            m.m13 = -2f * plane[3] * plane[1];

            m.m20 = -2f * plane[2] * plane[0];
            m.m21 = -2f * plane[2] * plane[1];
            m.m22 = 1f - 2f * plane[2] * plane[2];
            m.m23 = -2f * plane[3] * plane[2];

            m.m30 = 0f;
            m.m31 = 0f;
            m.m32 = 0f;
            m.m33 = 1f;
            return m;
        }

        private Vector4 CameraSpacePlane(Camera cam, Vector3 pos, Vector3 normal, float sideSign)
        {
            Vector3 offsetPos = pos + normal * ClipPlaneOffset;
            Matrix4x4 m = cam.worldToCameraMatrix;
            Vector3 cPos = m.MultiplyPoint(offsetPos);
            Vector3 cNrm = m.MultiplyVector(normal).normalized * sideSign;
            return new Vector4(cNrm.x, cNrm.y, cNrm.z, -Vector3.Dot(cPos, cNrm));
        }
    }
}
