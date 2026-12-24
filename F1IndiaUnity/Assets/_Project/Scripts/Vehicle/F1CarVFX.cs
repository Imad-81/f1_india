using F1India.Core;
using UnityEngine;

namespace F1India.Vehicle
{
    /// <summary>
    /// Procedural WebGL-friendly URP particles for Woxsen F1 car:
    /// soft radial-alpha smoke, Deccan offroad ochre dust plumes, floor titanium sparks,
    /// and sleek cyan DRS exhaust trail. All colors come from WoxsenPalette.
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

        private void Awake()
        {
            _car = GetComponent<F1CarController>();
            _particleMat = CreateSoftParticleMaterial();

            _smokeL   = MakeSystem("VFX_SmokeL",   new Vector3(-0.92f, 0.16f, -1.65f), WoxsenPalette.SkidSmoke, 0.52f, 0.48f, 1.1f);
            _smokeR   = MakeSystem("VFX_SmokeR",   new Vector3( 0.92f, 0.16f, -1.65f), WoxsenPalette.SkidSmoke, 0.52f, 0.48f, 1.1f);
            _dustL    = MakeSystem("VFX_DustL",    new Vector3(-0.92f, 0.20f, -1.78f), WoxsenPalette.DustOchre, 0.62f, 0.62f, 1.4f);
            _dustR    = MakeSystem("VFX_DustR",    new Vector3( 0.92f, 0.20f, -1.78f), WoxsenPalette.DustOchre, 0.62f, 0.62f, 1.4f);
            _sparks   = MakeSystem("VFX_Sparks",   new Vector3( 0.00f, 0.16f, -1.95f), WoxsenPalette.SparkGold, 0.12f, 0.28f, 3.2f);
            _drsTrail = MakeSystem("VFX_DrsFlame", new Vector3( 0.00f, 0.40f, -2.22f), WoxsenPalette.DrsFlame,  0.22f, 0.16f, 0.8f);

            _car.OnImpact += EmitSparks;
        }

        private void OnDestroy()
        {
            if (_car != null) _car.OnImpact -= EmitSparks;
        }

        private void Update()
        {
            if (_car == null) return;
            bool emitSmoke = _car.IsGrounded && _car.CurrentSurface == DriveSurface.Asphalt && _car.IsDrifting;
            bool emitDust = _car.IsGrounded && _car.CurrentSurface != DriveSurface.Asphalt && _car.SpeedKmh > 22f;

            SetEmission(_smokeL, emitSmoke ? 28f : 0f);
            SetEmission(_smokeR, emitSmoke ? 28f : 0f);
            SetEmission(_dustL, emitDust ? 34f : 0f);
            SetEmission(_dustR, emitDust ? 34f : 0f);
            SetEmission(_drsTrail, _car.IsDrsActive ? 32f : 0f);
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
