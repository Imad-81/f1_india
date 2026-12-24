using F1India.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace F1India.Vehicle
{
    /// <summary>
    /// Procedural WebGL-friendly URP particles & lighting FX for Woxsen F1 car:
    /// soft radial-alpha smoke, Deccan offroad ochre dust plumes, floor titanium sparks
    /// (including speed-breaker compression spikes), cyan DRS exhaust trail,
    /// glowing carbon-ceramic brake discs, rear rain/brake light, and [L] LED headlights.
    /// </summary>
    [RequireComponent(typeof(F1CarController))]
    public class F1CarVFX : MonoBehaviour
    {
        private F1CarController _car;
        private ParticleSystem _smokeL, _smokeR;
        private ParticleSystem _dustL, _dustR;
        private ParticleSystem _sparks;
        private ParticleSystem _drsTrail;
        private Material _particleMat;

        private Light _headlightL;
        private Light _headlightR;
        private Light _rearRainLight;
        private Material _brakeDiscMat;
        private float _brakeHeat;
        private float _prevMaxComp;
        private float _sparkCooldown;
        private bool _headlightsOn;

        public bool HeadlightsOn => _headlightsOn;

        private void Awake()
        {
            _car = GetComponent<F1CarController>();
            _particleMat = CreateSoftParticleMaterial();

            _smokeL   = MakeSystem("VFX_SmokeL",   new Vector3(-0.92f, 0.16f, -1.65f), WoxsenPalette.SkidSmoke, 0.52f, 0.48f, 1.1f);
            _smokeR   = MakeSystem("VFX_SmokeR",   new Vector3( 0.92f, 0.16f, -1.65f), WoxsenPalette.SkidSmoke, 0.52f, 0.48f, 1.1f);
            _dustL    = MakeSystem("VFX_DustL",    new Vector3(-0.92f, 0.20f, -1.78f), WoxsenPalette.DustOchre, 0.72f, 0.72f, 1.6f);
            _dustR    = MakeSystem("VFX_DustR",    new Vector3( 0.92f, 0.20f, -1.78f), WoxsenPalette.DustOchre, 0.72f, 0.72f, 1.6f);
            _sparks   = MakeSystem("VFX_Sparks",   new Vector3( 0.00f, 0.16f, -1.95f), WoxsenPalette.SparkGold, 0.12f, 0.28f, 3.2f);
            _drsTrail = MakeSystem("VFX_DrsFlame", new Vector3( 0.00f, 0.40f, -2.22f), WoxsenPalette.DrsFlame,  0.22f, 0.16f, 0.8f);

            var body = transform.Find("VisualBody");
            if (body != null)
            {
                _headlightL = body.Find("F1_Headlight_L")?.GetComponent<Light>();
                _headlightR = body.Find("F1_Headlight_R")?.GetComponent<Light>();
                _rearRainLight = body.Find("F1_RearRainLight")?.GetComponent<Light>();
            }

            foreach (var r in GetComponentsInChildren<MeshRenderer>())
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m != null && m.name.StartsWith("Mat_BrakeDisc"))
                    {
                        _brakeDiscMat = m;
                        break;
                    }
                }
                if (_brakeDiscMat != null) break;
            }

            _car.OnImpact += EmitSparks;
        }

        private void OnDestroy()
        {
            if (_car != null) _car.OnImpact -= EmitSparks;
            if (_brakeDiscMat != null)
                _brakeDiscMat.SetColor("_EmissionColor", WoxsenPalette.ContactShadowDark * 0f);
        }

        public void SetHeadlights(bool on)
        {
            _headlightsOn = on;
            if (_headlightL != null) _headlightL.enabled = on;
            if (_headlightR != null) _headlightR.enabled = on;
        }

        private void Update()
        {
            if (_car == null) return;

            var kb = Keyboard.current;
            if (kb != null && kb.lKey.wasPressedThisFrame)
                SetHeadlights(!_headlightsOn);

            bool emitSmoke = _car.IsGrounded && _car.CurrentSurface == DriveSurface.Asphalt && _car.IsDrifting;
            bool emitDust = _car.IsGrounded && _car.CurrentSurface != DriveSurface.Asphalt && _car.SpeedKmh > 18f;

            SetEmission(_smokeL, emitSmoke ? 28f : 0f);
            SetEmission(_smokeR, emitSmoke ? 28f : 0f);
            SetEmission(_dustL, emitDust ? 44f : 0f);
            SetEmission(_dustR, emitDust ? 44f : 0f);
            SetEmission(_drsTrail, _car.IsDrsActive ? 32f : 0f);

            // Rear brake/rain light flare
            if (_rearRainLight != null)
            {
                float targetInt = _car.BrakeInput ? 8.5f : (_headlightsOn ? 3.2f : 1.2f);
                _rearRainLight.intensity = Mathf.Lerp(_rearRainLight.intensity, targetInt, Time.deltaTime * 16f);
            }

            // Dynamic glowing brake discs under hard braking > 70 km/h (cooling ~2s)
            if (_car.BrakeInput && _car.SpeedKmh > 70f)
                _brakeHeat = Mathf.MoveTowards(_brakeHeat, 1f, Time.deltaTime * 2.2f);
            else
                _brakeHeat = Mathf.MoveTowards(_brakeHeat, 0f, Time.deltaTime * 0.5f);

            if (_brakeDiscMat != null)
            {
                _brakeDiscMat.EnableKeyword("_EMISSION");
                _brakeDiscMat.SetColor("_EmissionColor", WoxsenPalette.BrakeGlow * (_brakeHeat * 4.2f));
            }

            // Extra titanium plank sparks on speed-breaker/compression spikes at speed
            if (_sparkCooldown > 0f) _sparkCooldown -= Time.deltaTime;
            float maxComp = 0f;
            if (_car.Wheels != null)
                for (int i = 0; i < _car.Wheels.Length; i++)
                    if (_car.Wheels[i].Compression > maxComp) maxComp = _car.Wheels[i].Compression;
            if (_car.IsGrounded && _car.SpeedKmh > 90f && _sparkCooldown <= 0f && (maxComp - _prevMaxComp) > 0.22f)
            {
                EmitSparks(Mathf.Clamp01(_car.SpeedKmh / 220f));
                _sparkCooldown = 0.28f;
            }
            _prevMaxComp = maxComp;
        }

        private void EmitSparks(float strength)
        {
            if (_sparks != null) _sparks.Emit(Mathf.RoundToInt(10 + strength * 20));
        }

        private static void SetEmission(ParticleSystem ps, float rate)
        {
            if (ps == null) return;
            var em = ps.emission;
            em.rateOverTime = rate;
        }

        private static Material CreateSoftParticleMaterial()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            Color white = WoxsenPalette.GoalWhite;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a; // smooth radial falloff
                    tex.SetPixel(x, y, new Color(white.r, white.g, white.b, a));
                }
            }
            tex.Apply();

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit");
            var mat = new Material(sh) { name = "F1_SoftParticle" };
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);     // Alpha
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            return mat;
        }

        private ParticleSystem MakeSystem(string name, Vector3 localPos, Color col, float size, float lifetime, float speed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startColor = col;
            main.startSize = size;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 140;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.14f;

            var colOver = ps.colorOverLifetime;
            colOver.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(col, 0f), new GradientColorKey(col, 1f) },
                new[] { new GradientAlphaKey(0.68f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colOver.color = grad;

            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 1.65f));

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = _particleMat;
            return ps;
        }
    }
}
