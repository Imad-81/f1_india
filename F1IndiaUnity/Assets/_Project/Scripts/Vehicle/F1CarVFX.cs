using F1India.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace F1India.Vehicle
{
    /// <summary>
    /// Volumetric 3D-lit smoke & dust plumes, live rear tire rubber skid trails,
    /// titanium speed-breaker sparks, cyan DRS exhaust trail, glowing carbon brake discs,
    /// drift-boost burst, and bright [L] LED headlights + volumetric light cones.
    /// </summary>
    [RequireComponent(typeof(F1CarController))]
    public class F1CarVFX : MonoBehaviour
    {
        private F1CarController _car;
        private ParticleSystem _smokeL, _smokeR;
        private ParticleSystem _dustL, _dustR;
        private ParticleSystem _sprayL, _sprayR;
        private ParticleSystem _sparks;
        private ParticleSystem _drsTrail;
        private ParticleSystem _crashSteam;
        private TrailRenderer _skidL, _skidR;
        private Material _volSmokeMat;
        private Material _volDustMat;
        private Material _volSprayMat;
        private Material _softParticleMat;
        private Material _skidTrailMat;
        private F1India.Rendering.WoxsenAtmosphereController _atmo;

        private Light _headlightL;
        private Light _headlightR;
        private Light _headlightFill;
        private Light _rearRainLight;
        private GameObject _coneL, _coneR;
        private GameObject _lensL, _lensR;
        private Material _brakeDiscMat;
        private float _brakeHeat;
        private float _prevMaxComp;
        private float _sparkCooldown;
        private bool _headlightsOn;

        public bool HeadlightsOn => _headlightsOn;
        public int ActiveSmokeParticles => (_smokeL != null ? _smokeL.particleCount : 0) + (_smokeR != null ? _smokeR.particleCount : 0);

        private void Awake()
        {
            _car = GetComponent<F1CarController>();
            _softParticleMat = CreateSoftParticleMaterial();
            _volSmokeMat = CreateVolumetricSmokeMaterial("Mat_VolSmoke_Runtime", WoxsenPalette.SkidSmoke, WoxsenPalette.ShadowAmbient, 0.55f);
            _volDustMat = CreateVolumetricSmokeMaterial("Mat_VolDust_Runtime", WoxsenPalette.DustOchre, WoxsenPalette.GroundBounce, 0.42f);
            _volSprayMat = CreateVolumetricSmokeMaterial("Mat_VolSpray_Runtime", WoxsenPalette.FresnelSkyRim, WoxsenPalette.ShadowAmbient, 0.65f);
            _skidTrailMat = CreateSkidTrailMaterial();

            // Thick, billowy 3D-lit volumetric tire smoke plumes
            _smokeL = MakeVolumetricSystem("VFX_SmokeL", new Vector3(-0.92f, 0.24f, -1.65f), WoxsenPalette.SkidSmoke, 0.95f, 1.55f, 1.15f, 1.65f, 1.9f, _volSmokeMat, 240);
            _smokeR = MakeVolumetricSystem("VFX_SmokeR", new Vector3( 0.92f, 0.24f, -1.65f), WoxsenPalette.SkidSmoke, 0.95f, 1.55f, 1.15f, 1.65f, 1.9f, _volSmokeMat, 240);

            // Sunlit volumetric Deccan offroad ochre dust clouds
            _dustL = MakeVolumetricSystem("VFX_DustL", new Vector3(-0.92f, 0.26f, -1.78f), WoxsenPalette.DustOchre, 0.85f, 1.40f, 1.0f, 1.5f, 1.8f, _volDustMat, 180);
            _dustR = MakeVolumetricSystem("VFX_DustR", new Vector3( 0.92f, 0.26f, -1.78f), WoxsenPalette.DustOchre, 0.85f, 1.40f, 1.0f, 1.5f, 1.8f, _volDustMat, 180);

            // Wet-asphalt roostertail water spray plumes (active during Monsoon & Wet Dusk!)
            _sprayL = MakeVolumetricSystem("VFX_SprayL", new Vector3(-0.92f, 0.28f, -1.85f), WoxsenPalette.FresnelSkyRim, 0.72f, 1.28f, 0.55f, 0.95f, 2.4f, _volSprayMat, 180);
            _sprayR = MakeVolumetricSystem("VFX_SprayR", new Vector3( 0.92f, 0.28f, -1.85f), WoxsenPalette.FresnelSkyRim, 0.72f, 1.28f, 0.55f, 0.95f, 2.4f, _volSprayMat, 180);

            _sparks     = MakeSoftSystem("VFX_Sparks",   new Vector3(0.00f, 0.16f, -1.95f), WoxsenPalette.SparkGold, 0.13f, 0.30f, 3.8f);
            _drsTrail   = MakeSoftSystem("VFX_DrsFlame", new Vector3(0.00f, 0.40f, -2.22f), WoxsenPalette.DrsFlame,  0.26f, 0.18f, 1.2f);
            _crashSteam = MakeVolumetricSystem("VFX_CrashSteam", new Vector3(0.00f, 0.45f, 1.75f), WoxsenPalette.SkidSmoke, 0.65f, 1.15f, 0.9f, 1.5f, 1.3f, _volSmokeMat, 64);

            // Live rear tire rubber skid trails on asphalt
            _skidL = MakeSkidTrail("SkidTrail_RL", new Vector3(-0.90f, 0.08f, -1.55f));
            _skidR = MakeSkidTrail("SkidTrail_RR", new Vector3( 0.90f, 0.08f, -1.55f));

            var body = transform.Find("VisualBody");
            if (body != null)
            {
                _headlightL = body.Find("F1_Headlight_L")?.GetComponent<Light>();
                _headlightR = body.Find("F1_Headlight_R")?.GetComponent<Light>();
                _headlightFill = body.Find("F1_HeadlightFill")?.GetComponent<Light>();
                _rearRainLight = body.Find("F1_RearRainLight")?.GetComponent<Light>();
                _coneL = body.Find("F1_HeadlightCone_L")?.gameObject;
                _coneR = body.Find("F1_HeadlightCone_R")?.gameObject;
                _lensL = body.Find("F1_Lens_L")?.gameObject;
                _lensR = body.Find("F1_Lens_R")?.gameObject;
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
            _car.OnVehicleCrash += OnVehicleCrash;
            _car.OnDriftBoost += OnDriftBoost;
        }

        private void OnDestroy()
        {
            if (_car != null)
            {
                _car.OnImpact -= EmitSparks;
                _car.OnVehicleCrash -= OnVehicleCrash;
                _car.OnDriftBoost -= OnDriftBoost;
            }
            if (_brakeDiscMat != null)
                _brakeDiscMat.SetColor("_EmissionColor", WoxsenPalette.ContactShadowDark * 0f);
        }

        public void SetHeadlights(bool on)
        {
            _headlightsOn = on;
            if (_headlightL != null) _headlightL.enabled = on;
            if (_headlightR != null) _headlightR.enabled = on;
            if (_headlightFill != null) _headlightFill.enabled = on;
            if (_coneL != null) _coneL.SetActive(on);
            if (_coneR != null) _coneR.SetActive(on);
            if (_lensL != null) _lensL.SetActive(on);
            if (_lensR != null) _lensR.SetActive(on);
        }

        private void Update()
        {
            if (_car == null) return;

            var kb = Keyboard.current;
            if (kb != null && kb.lKey.wasPressedThisFrame)
                SetHeadlights(!_headlightsOn);

            bool onAsphalt = _car.IsGrounded && _car.CurrentSurface == DriveSurface.Asphalt;
            bool emitSmoke = onAsphalt && (_car.IsDrifting || (_car.BrakeInput && _car.SpeedKmh > 60f));
            bool emitDust = _car.IsGrounded && _car.CurrentSurface != DriveSurface.Asphalt && _car.SpeedKmh > 16f;

            float smokeRate = emitSmoke ? Mathf.Lerp(55f, 88f, Mathf.Clamp01(_car.DriftCharge + _car.LateralSlipRatio)) : 0f;
            SetEmission(_smokeL, smokeRate);
            SetEmission(_smokeR, smokeRate);

            // Subtle charge tint on smoke when drift mini-turbo is primed!
            if (_smokeL != null && emitSmoke)
            {
                Color tint = _car.DriftCharge >= 0.85f ? Color.Lerp(WoxsenPalette.SkidSmoke, WoxsenPalette.DrsFlame, 0.30f)
                           : (_car.DriftCharge >= 0.45f ? Color.Lerp(WoxsenPalette.SkidSmoke, WoxsenPalette.SparkGold, 0.25f)
                           : WoxsenPalette.SkidSmoke);
                var ml = _smokeL.main; ml.startColor = new Color(tint.r, tint.g, tint.b, 0.72f);
                var mr = _smokeR.main; mr.startColor = new Color(tint.r, tint.g, tint.b, 0.72f);
            }

            SetEmission(_dustL, emitDust ? 52f : 0f);
            SetEmission(_dustR, emitDust ? 52f : 0f);

            // Roostertail wet water spray plumes on damp/monsoon asphalt
            if (_atmo == null) _atmo = FindAnyObjectByType<F1India.Rendering.WoxsenAtmosphereController>();
            float wet = _atmo != null ? _atmo.CurrentWetness : 0f;
            float sprayRate = (onAsphalt && wet > 0.25f && _car.SpeedKmh > 35f)
                ? Mathf.Lerp(18f, 72f, Mathf.Clamp01(_car.SpeedKmh / 160f) * wet)
                : 0f;
            SetEmission(_sprayL, sprayRate);
            SetEmission(_sprayR, sprayRate);

            SetEmission(_drsTrail, (_car.IsDrsActive || _car.DriftBoostTimer > 0f) ? 48f : 0f);

            // Live rubber skid ribbons on asphalt during drifts & heavy braking
            bool emitSkid = onAsphalt && (_car.IsDrifting || (_car.BrakeInput && _car.SpeedKmh > 65f));
            if (_skidL != null) _skidL.emitting = emitSkid;
            if (_skidR != null) _skidR.emitting = emitSkid;

            // Rear brake/rain light flare
            if (_rearRainLight != null)
            {
                float targetInt = _car.BrakeInput ? 10.0f : (_headlightsOn ? 4.2f : 1.4f);
                _rearRainLight.intensity = Mathf.Lerp(_rearRainLight.intensity, targetInt, Time.deltaTime * 16f);
            }

            // Dynamic glowing brake discs under hard braking > 60 km/h
            if (_car.BrakeInput && _car.SpeedKmh > 60f)
                _brakeHeat = Mathf.MoveTowards(_brakeHeat, 1f, Time.deltaTime * 2.4f);
            else
                _brakeHeat = Mathf.MoveTowards(_brakeHeat, 0f, Time.deltaTime * 0.5f);

            if (_brakeDiscMat != null)
            {
                _brakeDiscMat.EnableKeyword("_EMISSION");
                _brakeDiscMat.SetColor("_EmissionColor", WoxsenPalette.BrakeGlow * (_brakeHeat * 4.5f));
            }

            // Extra titanium plank sparks on speed-breaker/compression spikes at speed
            if (_sparkCooldown > 0f) _sparkCooldown -= Time.deltaTime;
            float maxComp = 0f;
            if (_car.Wheels != null)
                for (int i = 0; i < _car.Wheels.Length; i++)
                    if (_car.Wheels[i].Compression > maxComp) maxComp = _car.Wheels[i].Compression;
            if (_car.IsGrounded && _car.SpeedKmh > 75f && _sparkCooldown <= 0f && (maxComp - _prevMaxComp) > 0.20f)
            {
                EmitSparks(Mathf.Clamp01(_car.SpeedKmh / 185f));
                _sparkCooldown = 0.25f;
            }
            _prevMaxComp = maxComp;
        }

        private void OnDriftBoost(int tier)
        {
            if (_drsTrail != null) _drsTrail.Emit(tier == 2 ? 32 : 18);
            EmitSparks(tier == 2 ? 1.0f : 0.65f);
        }

        private void EmitSparks(float strength)
        {
            if (_sparks != null) _sparks.Emit(Mathf.RoundToInt(10 + strength * 22));
        }

        private void OnVehicleCrash(float strength, Vector3 hitPoint)
        {
            if (_sparks != null)
            {
                Vector3 prevPos = _sparks.transform.localPosition;
                _sparks.transform.position = hitPoint;
                _sparks.Emit(Mathf.RoundToInt(22 + strength * 35));
                _sparks.transform.localPosition = prevPos;
            }
            if (_crashSteam != null && strength > 0.35f)
                _crashSteam.Emit(Mathf.RoundToInt(10 + strength * 16));
        }

        private static void SetEmission(ParticleSystem ps, float rate)
        {
            if (ps == null) return;
            var em = ps.emission;
            em.rateOverTime = rate;
        }

        private static Material CreateVolumetricSmokeMaterial(string name, Color lit, Color shadow, float backscatter)
        {
            Shader sh = Shader.Find("Woxsen/VolumetricSmoke");
            if (sh == null)
                sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            var mat = new Material(sh) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", lit);
            if (mat.HasProperty("_ShadowColor")) mat.SetColor("_ShadowColor", shadow);
            if (mat.HasProperty("_NoiseScale")) mat.SetFloat("_NoiseScale", 3.2f);
            if (mat.HasProperty("_Softness")) mat.SetFloat("_Softness", 0.85f);
            if (mat.HasProperty("_InvFade")) mat.SetFloat("_InvFade", 1.2f);
            if (mat.HasProperty("_Backscatter")) mat.SetFloat("_Backscatter", backscatter);
            mat.renderQueue = 3005;
            return mat;
        }

        private static Material CreateSkidTrailMaterial()
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var mat = new Material(sh) { name = "Mat_LiveSkidTrail" };
            Color c = WoxsenPalette.SkidMarkCharcoal; c.a = 0.65f;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 2985;
            return mat;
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
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    tex.SetPixel(x, y, new Color(white.r, white.g, white.b, a * a));
                }
            }
            tex.Apply();

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            var mat = new Material(sh) { name = "F1_SoftParticle" };
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            return mat;
        }

        private TrailRenderer MakeSkidTrail(string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 6.0f;
            tr.minVertexDistance = 0.25f;
            tr.startWidth = 0.34f;
            tr.endWidth = 0.30f;
            tr.sharedMaterial = _skidTrailMat;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.alignment = LineAlignment.TransformZ;
            tr.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var grad = new Gradient();
            Color sc = WoxsenPalette.SkidMarkCharcoal;
            grad.SetKeys(
                new[] { new GradientColorKey(sc, 0f), new GradientColorKey(sc, 1f) },
                new[] { new GradientAlphaKey(0.68f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            tr.colorGradient = grad;
            tr.emitting = false;
            return tr;
        }

        private ParticleSystem MakeVolumetricSystem(
            string name, Vector3 localPos, Color col, float sizeMin, float sizeMax,
            float lifeMin, float lifeMax, float speed, Material mat, int maxParticles)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startColor = new Color(col.r, col.g, col.b, 0.72f);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed * 1.15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.24f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = 0f;
            vel.y = 0.85f;
            vel.z = 0f;

            var colOver = ps.colorOverLifetime;
            colOver.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(WoxsenPalette.GoalWhite, 0f), new GradientColorKey(WoxsenPalette.GoalWhite, 1f) },
                new[] { new GradientAlphaKey(0.0f, 0f), new GradientAlphaKey(0.85f, 0.14f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) }
            );
            colOver.color = grad;

            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 2.45f));

            var rotOver = ps.rotationOverLifetime;
            rotOver.enabled = true;
            rotOver.z = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        private ParticleSystem MakeSoftSystem(string name, Vector3 localPos, Color col, float size, float lifetime, float speed)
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
                new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colOver.color = grad;

            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 1.55f));

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = _softParticleMat;
            return ps;
        }
    }
}
