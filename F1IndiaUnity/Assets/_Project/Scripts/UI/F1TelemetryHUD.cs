using F1India.Core;
using F1India.Rendering;
using F1India.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace F1India.UI
{
    /// <summary>
    /// Stylized F1 Broadcast Telemetry HUD built cleanly with uGUI on ScreenSpaceOverlay.
    /// Single-source WoxsenPalette colors, runtime 1x1 white Sprite so Image.Type.Filled animates reliably.
    /// </summary>
    public class F1TelemetryHUD : MonoBehaviour
    {
        public F1CarController Car;
        public F1CameraRig CameraRig;

        private Text _speedText;
        private Text _gearText;
        private Text _zoneText;
        private Text _surfaceText;
        private Text _camText;
        private WoxsenAtmosphereController _atmo;
        private Image _rpmFill;
        private Image _drsBadge;
        private Text _drsText;

        private RectTransform _toastRect;
        private CanvasGroup _toastGroup;
        private Text _toastTitle;
        private Text _toastTag;
        private float _toastTimer;

        private Font _font;
        private Sprite _whiteSprite;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, WoxsenPalette.GoalWhite);
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));

            BuildHudCanvas();

            if (Car != null)
                Car.OnToastEvent += ShowToast;
        }

        private void OnDestroy()
        {
            if (Car != null)
                Car.OnToastEvent -= ShowToast;
        }

        public void ShowToast(string message, string tag)
        {
            if (_toastTitle == null) return;
            _toastTitle.text = message;
            _toastTag.text = tag;
            _toastTimer = 2.6f;
        }

        private void Update()
        {
            if (Car == null) return;

            int kmh = Mathf.RoundToInt(Car.SpeedKmh);
            _speedText.text = kmh.ToString();
            _gearText.text = Car.CurrentGear < 0 ? "R" : (Car.CurrentGear == 0 ? "N" : Car.CurrentGear.ToString());
            _zoneText.text = Car.CurrentZone;

            string surf = Car.CurrentSurface.ToString().ToUpperInvariant();
            _surfaceText.text = surf;
            _surfaceText.color = Car.CurrentSurface switch
            {
                DriveSurface.Offroad => WoxsenPalette.DustOchre,
                DriveSurface.Grass => WoxsenPalette.RpmGreen,
                _ => WoxsenPalette.GoalWhite
            };

            if (CameraRig != null && _camText != null)
            {
                if (_atmo == null) _atmo = FindFirstObjectByType<WoxsenAtmosphereController>();
                string tod = _atmo != null ? $"  ·  {_atmo.ActivePresetName}" : "";
                _camText.text = $"CAM: {CameraRig.ActiveModeName}{tod}";
            }

            // Smoothly animated RPM fill bar
            float targetFill = Mathf.Clamp01(Car.NormalizedRpm);
            _rpmFill.fillAmount = Mathf.Lerp(_rpmFill.fillAmount, targetFill, Time.unscaledDeltaTime * 14f);
            _rpmFill.color = targetFill > 0.82f ? WoxsenPalette.RpmRed
                           : (targetFill > 0.55f ? WoxsenPalette.RpmAmber : WoxsenPalette.RpmGreen);

            // DRS indicator pill
            _drsBadge.color = Car.IsDrsActive ? WoxsenPalette.DrsFlame : WoxsenPalette.HudBorder;
            _drsText.color = Car.IsDrsActive ? WoxsenPalette.HudBg : WoxsenPalette.GoalWhite;

            // Animated meme toast pop-in/out (unscaled time)
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
                float a = _toastTimer > 2.3f ? Mathf.InverseLerp(2.6f, 2.3f, _toastTimer)
                        : (_toastTimer < 0.35f ? Mathf.InverseLerp(0f, 0.35f, _toastTimer) : 1f);
                _toastGroup.alpha = a;
                float scale = 0.92f + 0.08f * a;
                _toastRect.localScale = new Vector3(scale, scale, 1f);
            }
            else if (_toastGroup.alpha > 0f)
            {
                _toastGroup.alpha = 0f;
            }
        }

        private void BuildHudCanvas()
        {
            var cgo = new GameObject("F1_Canvas");
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            cgo.AddComponent<GraphicRaycaster>();

            // --- TOP-LEFT: Zone Banner & Controls Strip ---
            var topLeft = MakePanel(cgo.transform, "ZonePod", new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(36, -34), new Vector2(460, 86), WoxsenPalette.HudBg, 0.86f);
            MakeStrip(topLeft, new Vector2(0, 0), new Vector2(6, 86), WoxsenPalette.WoxsenCoral);
            _zoneText = MakeText(topLeft, "ZoneText", "ENTRANCE PARKWAY", 26, TextAnchor.MiddleLeft,
                new Vector2(22, 16), new Vector2(420, 38), WoxsenPalette.GoalWhite, FontStyle.Bold,
                null, new Vector2(0, 0.5f), new Vector2(0, 0.5f));
            _camText = MakeText(topLeft, "CamText", "CAM: CHASE  ·  DAY", 15, TextAnchor.MiddleLeft,
                new Vector2(22, -20), new Vector2(360, 26), WoxsenPalette.RpmAmber, FontStyle.Bold,
                null, new Vector2(0, 0.5f), new Vector2(0, 0.5f));
            MakeText(topLeft, "ControlsHint", "WASD · SPACE Drift · SHIFT DRS · H Horn · C Cam · T Time · L Lights · R Reset · 1-5 Warp",
                14, TextAnchor.MiddleLeft, new Vector2(36, -134), new Vector2(780, 26),
                WoxsenPalette.GoalWhite, FontStyle.Normal, cgo.transform, new Vector2(0, 1), new Vector2(0, 1));

            // --- BOTTOM-RIGHT: F1 Broadcast Telemetry Pod ---
            var pod = MakePanel(cgo.transform, "TelemetryPod", new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-36, 36), new Vector2(360, 148), WoxsenPalette.HudBg, 0.88f);
            MakeStrip(pod, new Vector2(0, 144), new Vector2(360, 4), WoxsenPalette.WoxsenCoral);

            // RPM Fill Bar
            var rpmBg = MakePanel(pod, "RpmBg", new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -18), new Vector2(328, 12), WoxsenPalette.HudBorder, 1f);
            var rpmFillGo = new GameObject("RpmFill");
            rpmFillGo.transform.SetParent(rpmBg, false);
            var rpmRt = rpmFillGo.AddComponent<RectTransform>();
            rpmRt.anchorMin = Vector2.zero; rpmRt.anchorMax = Vector2.one;
            rpmRt.offsetMin = Vector2.zero; rpmRt.offsetMax = Vector2.zero;
            _rpmFill = rpmFillGo.AddComponent<Image>();
            _rpmFill.sprite = _whiteSprite;
            _rpmFill.type = Image.Type.Filled;
            _rpmFill.fillMethod = Image.FillMethod.Horizontal;
            _rpmFill.fillAmount = 0.14f;
            _rpmFill.color = WoxsenPalette.RpmGreen;

            // Speed Counter
            _speedText = MakeText(pod, "SpeedValue", "0", 62, TextAnchor.MiddleRight,
                new Vector2(-20, -2), new Vector2(180, 74), WoxsenPalette.GoalWhite, FontStyle.Bold,
                null, new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            MakeText(pod, "SpeedUnit", "KM/H", 14, TextAnchor.MiddleRight,
                new Vector2(-20, -48), new Vector2(64, 22), WoxsenPalette.AlloyRim, FontStyle.Bold,
                null, new Vector2(1, 0.5f), new Vector2(1, 0.5f));

            // Gear Box
            var gearBox = MakePanel(pod, "GearBox", new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(18, -8), new Vector2(84, 84), WoxsenPalette.HudBorder, 1f);
            _gearText = MakeText(gearBox, "GearValue", "1", 50, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(84, 72), WoxsenPalette.GoalWhite, FontStyle.Bold);

            // DRS Pill & Surface Tag
            var drsGo = MakePanel(pod, "DrsBadge", new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(118, 16), new Vector2(68, 26), WoxsenPalette.HudBorder, 1f);
            _drsBadge = drsGo.GetComponent<Image>();
            _drsText = MakeText(drsGo, "DrsText", "DRS", 14, TextAnchor.MiddleCenter,
                Vector2.zero, new Vector2(68, 26), WoxsenPalette.GoalWhite, FontStyle.Bold);

            _surfaceText = MakeText(pod, "SurfaceText", "ASPHALT", 14, TextAnchor.MiddleRight,
                new Vector2(-78, -48), new Vector2(104, 22), WoxsenPalette.GoalWhite, FontStyle.Bold,
                null, new Vector2(1, 0.5f), new Vector2(1, 0.5f));

            // --- TOP-CENTER: Meme Toast ---
            var toast = MakePanel(cgo.transform, "MemeToast", new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -40), new Vector2(540, 68), WoxsenPalette.HudBg, 0.92f);
            _toastRect = toast.GetComponent<RectTransform>();
            _toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            MakeStrip(toast, new Vector2(0, 0), new Vector2(8, 68), WoxsenPalette.RpmAmber);
            _toastTag = MakeText(toast, "ToastTag", "MEME", 14, TextAnchor.MiddleLeft,
                new Vector2(24, 15), new Vector2(490, 20), WoxsenPalette.RpmAmber, FontStyle.Bold,
                null, new Vector2(0, 0.5f), new Vector2(0, 0.5f));
            _toastTitle = MakeText(toast, "ToastMsg", "HORN OK PLEASE", 24, TextAnchor.MiddleLeft,
                new Vector2(24, -10), new Vector2(490, 34), WoxsenPalette.GoalWhite, FontStyle.Bold,
                null, new Vector2(0, 0.5f), new Vector2(0, 0.5f));
        }

        private RectTransform MakePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 anchoredPos, Vector2 size, Color col, float alpha)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
            rt.pivot = anchorMin;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = _whiteSprite;
            col.a = alpha;
            img.color = col;
            return rt;
        }

        private void MakeStrip(RectTransform parent, Vector2 offset, Vector2 size, Color col)
        {
            var go = new GameObject("AccentStrip");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 0);
            rt.pivot = new Vector2(0, 0);
            rt.anchoredPosition = offset;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = col;
        }

        private Text MakeText(Transform parent, string name, string content, int fontSize, TextAnchor align,
            Vector2 pos, Vector2 size, Color col, FontStyle style,
            Transform overrideParent = null, Vector2? aMin = null, Vector2? aMax = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(overrideParent ?? parent, false);
            var rt = go.AddComponent<RectTransform>();
            Vector2 anc = aMin ?? new Vector2(0.5f, 0.5f);
            rt.anchorMin = anc;
            rt.anchorMax = aMax ?? anc;
            rt.pivot = anc;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var txt = go.AddComponent<Text>();
            txt.font = _font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = col;
            txt.fontStyle = style;
            txt.raycastTarget = false;
            return txt;
        }
    }
}
