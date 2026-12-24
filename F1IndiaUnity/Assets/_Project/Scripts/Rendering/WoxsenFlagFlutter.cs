using UnityEngine;

namespace F1India.Rendering
{
    /// <summary>
    /// Animates the upper flag banner vertices on Woxsen_FlagpoleRow with a gentle
    /// sinusoidal breeze wave while keeping steel poles completely rigid.
    /// </summary>
    public class WoxsenFlagFlutter : MonoBehaviour
    {
        public float MinFlagLocalY = 11.4f;
        public float WaveAmplitude = 0.24f;
        public float WaveSpeed = 4.6f;
        public float WaveFrequency = 1.65f;

        private MeshFilter _mf;
        private Mesh _meshInstance;
        private Vector3[] _baseVerts;
        private Vector3[] _workVerts;
        private float[] _weight;

        private void Start()
        {
            _mf = GetComponentInChildren<MeshFilter>();
            if (_mf == null || _mf.sharedMesh == null) return;

            if (!_mf.sharedMesh.isReadable)
            {
                Debug.LogWarning("[WoxsenFlagFlutter] Mesh is not readable; skipping vertex flutter.");
                enabled = false;
                return;
            }

            _meshInstance = Instantiate(_mf.sharedMesh);
            _meshInstance.name = _mf.sharedMesh.name + "_Flutter";
            _mf.sharedMesh = _meshInstance;

            _baseVerts = _meshInstance.vertices;
            _workVerts = new Vector3[_baseVerts.Length];
            _weight = new float[_baseVerts.Length];

            // Detect banner vertices (above pole top band)
            for (int i = 0; i < _baseVerts.Length; i++)
            {
                Vector3 v = _baseVerts[i];
                if (v.y >= MinFlagLocalY)
                {
                    // Pole pitch is 4.4m; weight ramps cleanly from pole attachment outward
                    float localPoleOffset = Mathf.Abs(((v.x + 15.4f) % 4.4f) - 2.2f);
                    float w = Mathf.Clamp01((v.y - MinFlagLocalY) * 0.45f) * Mathf.Clamp01(localPoleOffset * 0.65f);
                    _weight[i] = w;
                }
            }
        }

        private void Update()
        {
            if (_meshInstance == null || _baseVerts == null) return;
            float t = Time.time * WaveSpeed;
            for (int i = 0; i < _baseVerts.Length; i++)
            {
                Vector3 v = _baseVerts[i];
                float w = _weight[i];
                if (w > 0.001f)
                {
                    float wave = Mathf.Sin(t + v.x * WaveFrequency + v.y * 0.4f)
                               + 0.35f * Mathf.Sin(t * 1.9f + v.x * 3.1f);
                    v.z += wave * WaveAmplitude * w;
                    v.y += Mathf.Cos(t * 0.85f + v.x * 1.3f) * WaveAmplitude * 0.14f * w;
                }
                _workVerts[i] = v;
            }
            _meshInstance.vertices = _workVerts;
        }
    }
}
