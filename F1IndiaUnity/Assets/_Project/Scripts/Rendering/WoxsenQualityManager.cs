using F1India.Track;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace F1India.Rendering
{
    public enum QualityTier
    {
        Ultra = 0,
        High = 1,
        WebBalanced = 2
    }

    /// <summary>
    /// Live quality scaler & rolling 60-frame FPS monitor for WebGL2 and PC performance parity.
    /// Adjusts sector cull radius, Hyderabad streaming view radius, volumetric fog steps,
    /// render scale, and shadow distance on demand.
    /// </summary>
    public class WoxsenQualityManager : MonoBehaviour
    {
        public QualityTier ActiveTier = QualityTier.Ultra;
        public float CurrentFps { get; private set; } = 60f;

        private readonly float[] _frameSamples = new float[60];
        private int _sampleIdx;
        private int _sampleCount;
        private float _sampleSum;

        private void Start()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ActiveTier = QualityTier.High;
#else
            ActiveTier = QualityTier.Ultra;
#endif
            ApplyQuality(ActiveTier);
        }

        private void Update()
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.0005f, 0.25f);
            if (_sampleCount < _frameSamples.Length)
            {
                _frameSamples[_sampleIdx] = dt;
                _sampleSum += dt;
                _sampleCount++;
            }
            else
            {
                _sampleSum -= _frameSamples[_sampleIdx];
                _frameSamples[_sampleIdx] = dt;
                _sampleSum += dt;
            }
            _sampleIdx = (_sampleIdx + 1) % _frameSamples.Length;
            if (_sampleSum > 0.0001f)
                CurrentFps = _sampleCount / _sampleSum;
        }

        public void ApplyQuality(QualityTier tier)
        {
            ActiveTier = tier;

            var streamer = FindAnyObjectByType<WoxsenSectorStreamer>();
            var hyd = FindAnyObjectByType<HyderabadCityGenerator>();
            var atmo = FindAnyObjectByType<WoxsenAtmosphereController>();
            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

            switch (tier)
            {
                case QualityTier.Ultra:
                    if (streamer != null) { streamer.ForestCullRadius = 780f; streamer.ForceRefresh(); }
                    if (hyd != null) hyd.ViewRadiusChunks = 4;
                    if (atmo != null && atmo.VolumetricFogPcMat != null)
                        atmo.VolumetricFogPcMat.SetFloat("_StepCount", 16f);
                    if (rp != null) { rp.renderScale = 1.0f; rp.shadowDistance = 420f; }
                    break;

                case QualityTier.High:
                    if (streamer != null) { streamer.ForestCullRadius = 640f; streamer.ForceRefresh(); }
                    if (hyd != null) hyd.ViewRadiusChunks = 3;
                    if (atmo != null && atmo.VolumetricFogPcMat != null)
                        atmo.VolumetricFogPcMat.SetFloat("_StepCount", 12f);
                    if (rp != null) { rp.renderScale = 0.92f; rp.shadowDistance = 300f; }
                    break;

                case QualityTier.WebBalanced:
                    if (streamer != null) { streamer.ForestCullRadius = 440f; streamer.ForceRefresh(); }
                    if (hyd != null) hyd.ViewRadiusChunks = 2;
                    if (atmo != null && atmo.VolumetricFogPcMat != null)
                        atmo.VolumetricFogPcMat.SetFloat("_StepCount", 10f);
                    if (rp != null) { rp.renderScale = 0.80f; rp.shadowDistance = 200f; }
                    break;
            }
        }
    }
}
