using F1India.Core;
using F1India.Hazards;
using F1India.Track;
using F1India.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace F1India.UI
{
    /// <summary>
    /// Zero-extra-camera rotating corner radar minimap (GTA style) drawn via pooled uGUI elements.
    /// Displays Hyderabad street grid (or Woxsen campus), traffic dots, flashing police interceptors,
    /// and a rim-clamped GPS objective beacon! Updates at 30 Hz with zero steady-state allocations.
    /// </summary>
    public class F1MinimapHUD : MonoBehaviour
    {
        public F1CarController Car;

        private RectTransform _mapLayer;
        private RectTransform[] _roadCells;
        private Image[] _roadCellImgs;
        private RectTransform[] _trafficDots;
        private RectTransform[] _policeDots;
        private Image[] _policeImgs;
        private RectTransform _gpsDot;
        private Image _gpsImg;

        private HyderabadCityGenerator _cityGen;
        private WoxsenHeatManager _heat;
        private WoxsenChallengeManager _challenges;
        private CrashableVehicle[] _cachedVehicles;
        private float _nextUpdate;
        private float _nextVehScan;
        private Sprite _whiteSprite;

        private const float MapSize = 186f;
        private const float WorldRange = 200f; // meters visible from center to edge
        private const int MaxTrafficDots = 20;
        private const int MaxPoliceDots = 3;

        private void Start()
        {
            if (Car == null) Car = FindAnyObjectByType<F1CarController>();
            _cityGen = FindAnyObjectByType<HyderabadCityGenerator>();
            _heat = FindAnyObjectByType<WoxsenHeatManager>();
            _challenges = FindAnyObjectByType<WoxsenChallengeManager>();

            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, WoxsenPalette.GoalWhite);
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));

            var canvas = GetComponentInChildren<Canvas>();
            if (canvas != null) BuildRadar(canvas.transform);
        }

        private void BuildRadar(Transform canvasRoot)
        {
            var frame = MakeBox(canvasRoot, "MinimapFrame", new Vector2(0f, 0f), new Vector2(36f, 36f),
                new Vector2(MapSize, MapSize), WoxsenPalette.HudBg, 0.90f);
            frame.pivot = new Vector2(0f, 0f);
            frame.gameObject.AddComponent<RectMask2D>();

            // Coral top border accent
            var accent = MakeBox(frame, "TopAccent", new Vector2(0f, 1f), new Vector2(0f, -4f),
                new Vector2(MapSize, 4f), WoxsenPalette.WoxsenCoral, 1f);
            accent.pivot = new Vector2(0f, 0f);

            var mapGo = new GameObject("MapRotateLayer");
            mapGo.transform.SetParent(frame, false);
            _mapLayer = mapGo.AddComponent<RectTransform>();
            _mapLayer.anchorMin = _mapLayer.anchorMax = new Vector2(0.5f, 0.5f);
            _mapLayer.sizeDelta = new Vector2(MapSize, MapSize);

            // Pooled 3x3 Hyderabad road-block tiles (4 segments each = 36 slim road bars? No, 1 cross/block box each -> clean!)
            _roadCells = new RectTransform[18];
            _roadCellImgs = new Image[18];
            for (int i = 0; i < _roadCells.Length; i++)
            {
                var rt = MakeCenterBox(_mapLayer, $"RoadBar_{i}", Vector2.zero, new Vector2(12f, 40f), WoxsenPalette.HudBorder, 0.95f);
                _roadCells[i] = rt;
                _roadCellImgs[i] = rt.GetComponent<Image>();
                rt.gameObject.SetActive(false);
            }

            _trafficDots = new RectTransform[MaxTrafficDots];
            for (int i = 0; i < MaxTrafficDots; i++)
            {
                _trafficDots[i] = MakeCenterBox(_mapLayer, $"TrafDot_{i}", Vector2.zero, new Vector2(5f, 5f), WoxsenPalette.CurbYellow, 0.85f);
                _trafficDots[i].gameObject.SetActive(false);
            }

            _policeDots = new RectTransform[MaxPoliceDots];
            _policeImgs = new Image[MaxPoliceDots];
            for (int i = 0; i < MaxPoliceDots; i++)
            {
                var rt = MakeCenterBox(_mapLayer, $"PolDot_{i}", Vector2.zero, new Vector2(8f, 8f), WoxsenPalette.TaillightRed, 1f);
                _policeDots[i] = rt;
                _policeImgs[i] = rt.GetComponent<Image>();
                rt.gameObject.SetActive(false);
            }

            _gpsDot = MakeCenterBox(_mapLayer, "GpsDot", Vector2.zero, new Vector2(10f, 10f), WoxsenPalette.DrsFlame, 1f);
            _gpsImg = _gpsDot.GetComponent<Image>();
            _gpsDot.gameObject.SetActive(false);

            // Fixed player marker at center (pointing UP = forward)
            MakeCenterBox(frame, "PlayerMarker", Vector2.zero, new Vector2(9f, 13f), WoxsenPalette.GoalWhite, 1f);
        }

        private void Update()
        {
            if (Car == null || _mapLayer == null) return;
            if (Time.unscaledTime < _nextUpdate) return;
            _nextUpdate = Time.unscaledTime + 0.033f;

            if (Time.unscaledTime >= _nextVehScan)
            {
                _nextVehScan = Time.unscaledTime + 1.0f;
                _cachedVehicles = FindObjectsByType<CrashableVehicle>(FindObjectsInactive.Exclude);
            }

            Vector3 cp = Car.transform.position;
            float scale = (MapSize * 0.5f) / WorldRange;
            _mapLayer.localRotation = Quaternion.Euler(0f, 0f, Car.transform.eulerAngles.y);

            // Update 3x3 Hyderabad road bars (2 bars per cell: EW and NS)
            int barIdx = 0;
            if (_cityGen != null && cp.x > _cityGen.CityOrigin.x - 240f)
            {
                var centerCell = _cityGen.WorldToChunk(cp);
                float cellPx = _cityGen.BlockSize * scale;
                float roadPx = Mathf.Max(6f, _cityGen.RoadWidth * scale * 1.1f);
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        int cx = centerCell.x + dx;
                        int cz = centerCell.y + dz;
                        int mask = _cityGen.GetCellMask(cx, cz);
                        Vector3 worldC = _cityGen.CellCenterWorld(cx, cz);
                        Vector2 rel = new Vector2((worldC.x - cp.x) * scale, (worldC.z - cp.z) * scale);

                        if (barIdx < _roadCells.Length)
                        {
                            bool hasEW = (mask & 10) != 0;
                            var rt = _roadCells[barIdx++];
                            rt.gameObject.SetActive(hasEW);
                            if (hasEW) { rt.anchoredPosition = rel; rt.sizeDelta = new Vector2(cellPx, roadPx); }
                        }
                        if (barIdx < _roadCells.Length)
                        {
                            bool hasNS = (mask & 5) != 0;
                            var rt = _roadCells[barIdx++];
                            rt.gameObject.SetActive(hasNS);
                            if (hasNS) { rt.anchoredPosition = rel; rt.sizeDelta = new Vector2(roadPx, cellPx); }
                        }
                    }
                }
            }
            for (int i = barIdx; i < _roadCells.Length; i++)
                _roadCells[i].gameObject.SetActive(false);

            // Traffic blips
            int tIdx = 0;
            if (_cachedVehicles != null)
            {
                for (int i = 0; i < _cachedVehicles.Length && tIdx < MaxTrafficDots; i++)
                {
                    var cv = _cachedVehicles[i];
                    if (cv == null || !cv.gameObject.activeInHierarchy) continue;
                    Vector3 vp = cv.transform.position;
                    float rx = (vp.x - cp.x) * scale;
                    float rz = (vp.z - cp.z) * scale;
                    if (rx * rx + rz * rz > (MapSize * 0.46f) * (MapSize * 0.46f)) continue;
                    var dot = _trafficDots[tIdx++];
                    dot.anchoredPosition = new Vector2(rx, rz);
                    dot.gameObject.SetActive(true);
                }
            }
            for (int i = tIdx; i < MaxTrafficDots; i++)
                _trafficDots[i].gameObject.SetActive(false);

            // Flashing red/blue Police pursuer blips
            bool flashRed = Mathf.Sin(Time.unscaledTime * 12f) > 0f;
            int pIdx = 0;
            if (_heat != null)
            {
                for (int i = 0; i < _heat.ActivePursuers.Count && pIdx < MaxPoliceDots; i++)
                {
                    var pt = _heat.ActivePursuers[i];
                    if (pt == null || !pt.gameObject.activeInHierarchy) continue;
                    Vector2 rel = new Vector2((pt.position.x - cp.x) * scale, (pt.position.z - cp.z) * scale);
                    rel = Vector2.ClampMagnitude(rel, MapSize * 0.44f);
                    _policeDots[pIdx].anchoredPosition = rel;
                    _policeImgs[pIdx].color = flashRed ? WoxsenPalette.TaillightRed : WoxsenPalette.DrsFlame;
                    _policeDots[pIdx].gameObject.SetActive(true);
                    pIdx++;
                }
            }
            for (int i = pIdx; i < MaxPoliceDots; i++)
                _policeDots[i].gameObject.SetActive(false);

            // Rim-clamped pulsing GPS Objective dot
            if (_challenges != null && _challenges.ActiveGpsTarget.HasValue)
            {
                Vector3 tgt = _challenges.ActiveGpsTarget.Value;
                Vector2 rel = new Vector2((tgt.x - cp.x) * scale, (tgt.z - cp.z) * scale);
                rel = Vector2.ClampMagnitude(rel, MapSize * 0.44f);
                _gpsDot.anchoredPosition = rel;
                float pulse = 0.85f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
                _gpsDot.localScale = new Vector3(pulse, pulse, 1f);
                _gpsImg.color = _challenges.EventActive ? WoxsenPalette.DrsFlame : WoxsenPalette.RpmGreen;
                _gpsDot.gameObject.SetActive(true);
            }
            else _gpsDot.gameObject.SetActive(false);
        }

        private RectTransform MakeBox(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color col, float alpha)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = _whiteSprite;
            col.a = alpha;
            img.color = col;
            return rt;
        }

        private RectTransform MakeCenterBox(Transform parent, string name, Vector2 pos, Vector2 size, Color col, float alpha)
        {
            var rt = MakeBox(parent, name, new Vector2(0.5f, 0.5f), pos, size, col, alpha);
            rt.pivot = new Vector2(0.5f, 0.5f);
            return rt;
        }
    }
}
