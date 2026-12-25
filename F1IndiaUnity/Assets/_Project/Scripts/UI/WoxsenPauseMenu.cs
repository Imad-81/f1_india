using System;
using F1India.Core;
using F1India.Hazards;
using F1India.Rendering;
using F1India.Vehicle;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace F1India.UI
{
    /// <summary>
    /// Glassmorphic [ESC] / [M] tactical pause & realism control deck.
    /// Live-toggles Weather/Time, 24h Clock, Graphics Quality (with FPS readout),
    /// Police Heat On/Off, Audio Mute, and Fast Travel across Hyderabad & Woxsen.
    /// Automatically ensures EventSystem uses InputSystemUIInputModule!
    /// </summary>
    public class WoxsenPauseMenu : MonoBehaviour
    {
        public bool IsOpen { get; private set; }

        private GameObject _overlay;
        private Text _fpsText;
        private Font _font;
        private Sprite _whiteSprite;
        private WoxsenAtmosphereController _atmo;
        private WoxsenQualityManager _qm;
        private WoxsenHeatManager _heat;
        private F1CarController _car;
        private bool _muted;

        private void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, WoxsenPalette.GoalWhite);
            tex.Apply();
            _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));

            EnsureInputSystemEventSystem();

            var canvas = GetComponentInChildren<Canvas>();
            if (canvas != null) BuildMenu(canvas.transform);
            SetOpen(false);
        }

        private void EnsureInputSystemEventSystem()
        {
            var es = FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                var go = new GameObject("EventSystem");
                es = go.AddComponent<EventSystem>();
            }
            if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                var oldMod = es.GetComponent<StandaloneInputModule>();
                if (oldMod != null) Destroy(oldMod);
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.mKey.wasPressedThisFrame))
                SetOpen(!IsOpen);

            if (IsOpen && _fpsText != null)
            {
                if (_qm == null) _qm = FindAnyObjectByType<WoxsenQualityManager>();
                _fpsText.text = _qm != null ? $"FPS: {_qm.CurrentFps:F0}  ·  {_qm.ActiveTier.ToString().ToUpperInvariant()}" : "FPS: --";
            }
        }

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (_overlay != null) _overlay.SetActive(open);
            Time.timeScale = open ? 0f : 1f;
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        private void BuildMenu(Transform canvasRoot)
        {
            _overlay = new GameObject("PauseMenu_Overlay");
            _overlay.transform.SetParent(canvasRoot, false);
            var ovRt = _overlay.AddComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero; ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero; ovRt.offsetMax = Vector2.zero;
            var ovImg = _overlay.AddComponent<Image>();
            ovImg.sprite = _whiteSprite;
            Color dim = WoxsenPalette.ContactShadowDark; dim.a = 0.72f;
            ovImg.color = dim;

            var card = MakePanel(_overlay.transform, "ControlDeck", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780f, 520f), WoxsenPalette.HudBg, 0.96f);
            MakePanel(card, "HeaderBar", new Vector2(0.5f, 1f), new Vector2(0f, -3f), new Vector2(780f, 6f), WoxsenPalette.WoxsenCoral, 1f);

            MakeLabel(card, "Title", "F1 HYDERABAD  ·  CONTROL DECK", 28, TextAnchor.MiddleLeft, new Vector2(-120f, 224f), new Vector2(500f, 40f), WoxsenPalette.GoalWhite);
            _fpsText = MakeLabel(card, "FpsLabel", "FPS: 60  ·  ULTRA", 15, TextAnchor.MiddleRight, new Vector2(250f, 224f), new Vector2(220f, 30f), WoxsenPalette.RpmAmber);

            // Row 1: Weather / Time
            MakeLabel(card, "HdrWeather", "WEATHER & TIME OF DAY", 13, TextAnchor.MiddleLeft, new Vector2(-240f, 168f), new Vector2(260f, 24f), WoxsenPalette.AlloyRim);
            MakeBtn(card, "DAY",        new Vector2(-295f, 128f), new Vector2(118f, 40f), () => { GetAtmo()?.ApplyPreset(TimeOfDayPreset.Afternoon, true); });
            MakeBtn(card, "SUNSET",     new Vector2(-170f, 128f), new Vector2(118f, 40f), () => { GetAtmo()?.ApplyPreset(TimeOfDayPreset.GoldenHour, true); });
            MakeBtn(card, "NIGHT",      new Vector2( -45f, 128f), new Vector2(118f, 40f), () => { GetAtmo()?.ApplyPreset(TimeOfDayPreset.Night, true); });
            MakeBtn(card, "MONSOON",    new Vector2(  80f, 128f), new Vector2(118f, 40f), () => { GetAtmo()?.ApplyPreset(TimeOfDayPreset.MonsoonStorm, true); });
            MakeBtn(card, "WET DUSK",   new Vector2( 205f, 128f), new Vector2(118f, 40f), () => { GetAtmo()?.ApplyPreset(TimeOfDayPreset.PostRainSunset, true); });
            MakeBtn(card, "CLOCK",      new Vector2( 318f, 128f), new Vector2( 92f, 40f), () => { var a = GetAtmo(); if (a != null) a.LiveClockEnabled = !a.LiveClockEnabled; });

            // Row 2: Graphics Quality
            MakeLabel(card, "HdrQual", "GRAPHICS QUALITY", 13, TextAnchor.MiddleLeft, new Vector2(-240f, 70f), new Vector2(260f, 24f), WoxsenPalette.AlloyRim);
            MakeBtn(card, "ULTRA",        new Vector2(-200f, 30f), new Vector2(180f, 40f), () => GetQM()?.ApplyQuality(QualityTier.Ultra));
            MakeBtn(card, "HIGH",         new Vector2(   0f, 30f), new Vector2(180f, 40f), () => GetQM()?.ApplyQuality(QualityTier.High));
            MakeBtn(card, "WEB-BALANCED", new Vector2( 200f, 30f), new Vector2(180f, 40f), () => GetQM()?.ApplyQuality(QualityTier.WebBalanced));

            // Row 3: Gameplay & Audio
            MakeLabel(card, "HdrGame", "GAMEPLAY & AUDIO", 13, TextAnchor.MiddleLeft, new Vector2(-240f, -26f), new Vector2(260f, 24f), WoxsenPalette.AlloyRim);
            MakeBtn(card, "TOGGLE POLICE", new Vector2(-200f, -66f), new Vector2(180f, 40f), () => { var h = GetHeat(); if (h != null) h.SetPoliceEnabled(!h.PoliceEnabled); });
            MakeBtn(card, "CLEAR HEAT",    new Vector2(   0f, -66f), new Vector2(180f, 40f), () => GetHeat()?.ClearHeat(false));
            MakeBtn(card, "MUTE / UNMUTE", new Vector2( 200f, -66f), new Vector2(180f, 40f), () => { _muted = !_muted; F1AudioSynth.MasterGain = _muted ? 0f : 0.72f; });

            // Row 4: Fast Travel (Hyderabad Primary!)
            MakeLabel(card, "HdrWarp", "FAST TRAVEL", 13, TextAnchor.MiddleLeft, new Vector2(-240f, -122f), new Vector2(260f, 24f), WoxsenPalette.AlloyRim);
            MakeBtn(card, "FINANCIAL",  new Vector2(-285f, -162f), new Vector2(138f, 38f), () => { GetCar()?.WarpTo(new Vector3(2085f, 0.85f, -143.55f), 90f, "FINANCIAL DISTRICT"); SetOpen(false); });
            MakeBtn(card, "ROUNDABOUT", new Vector2(-140f, -162f), new Vector2(138f, 38f), () => { GetCar()?.WarpTo(new Vector3(2390f, 0.85f, -143.55f), 90f, "GRAND ROUNDABOUT"); SetOpen(false); });
            MakeBtn(card, "HITEC CITY", new Vector2(   5f, -162f), new Vector2(138f, 38f), () => { GetCar()?.WarpTo(new Vector3(2530f, 0.85f, 136.45f), 0f, "HITEC CITY"); SetOpen(false); });
            MakeBtn(card, "NH-65 HWY",  new Vector2( 150f, -162f), new Vector2(138f, 38f), () => { GetCar()?.WarpTo(new Vector3(1120f, 0.85f, 65f), 103f, "NH-65 EXPRESSWAY"); SetOpen(false); });
            MakeBtn(card, "WOXSEN",     new Vector2( 295f, -162f), new Vector2(138f, 38f), () => { GetCar()?.WarpTo(new Vector3(118f, 0.90f, 226f), 206f, "WOXSEN CAMPUS"); SetOpen(false); });

            // Resume button
            var resume = MakeBtn(card, "RESUME DRIVING", new Vector2(0f, -220f), new Vector2(260f, 44f), () => SetOpen(false), WoxsenPalette.WoxsenCoral);
            resume.GetComponentInChildren<Text>().color = WoxsenPalette.GoalWhite;
        }

        private WoxsenAtmosphereController GetAtmo() => _atmo != null ? _atmo : (_atmo = FindAnyObjectByType<WoxsenAtmosphereController>());
        private WoxsenQualityManager GetQM() => _qm != null ? _qm : (_qm = FindAnyObjectByType<WoxsenQualityManager>());
        private WoxsenHeatManager GetHeat() => _heat != null ? _heat : (_heat = FindAnyObjectByType<WoxsenHeatManager>());
        private F1CarController GetCar() => _car != null ? _car : (_car = FindAnyObjectByType<F1CarController>());

        private RectTransform MakePanel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color col, float alpha)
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

        private Text MakeLabel(Transform parent, string name, string text, int size, TextAnchor align, Vector2 pos, Vector2 dim, Color col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = dim;
            var t = go.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = col;
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            return t;
        }

        private Button MakeBtn(Transform parent, string label, Vector2 pos, Vector2 dim, Action onClick, Color? bgOverride = null)
        {
            Color bg = bgOverride ?? WoxsenPalette.HudBorder;
            var rt = MakePanel(parent, $"Btn_{label}", new Vector2(0.5f, 0.5f), pos, dim, bg, 1f);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = rt.GetComponent<Image>();
            btn.onClick.AddListener(() => onClick?.Invoke());
            MakeLabel(rt, "Label", label, 13, TextAnchor.MiddleCenter, Vector2.zero, dim, WoxsenPalette.GoalWhite);
            return btn;
        }
    }
}
