using System.Collections.Generic;
using F1India.Core;
using F1India.Vehicle;
using UnityEngine;

namespace F1India.Hazards
{
    /// <summary>
    /// Unified, WebGL2-safe physics crash component for every non-player vehicle
    /// (Hyderabad City traffic, NH-65 highway traffic, and parked campus cars).
    /// Cruises cheaply as a kinematic Rigidbody, switches to full dynamic physics on
    /// impact with mass-based momentum transfer, visual crumple, volumetric hood smoke,
    /// sparks, chain-reaction pileups, and clean auto-recovery for moving traffic.
    /// </summary>
    public class CrashableVehicle : MonoBehaviour
    {
        public string VehicleKind = "Sedan";
        public float Mass = 1150f;
        public float AutoRecycleDelay = 6.5f;

        public bool IsCrashed { get; private set; }
        public float CrashedTimer { get; private set; }
        public bool ReadyToRecycle => IsCrashed && AutoRecycleDelay > 0f && CrashedTimer >= AutoRecycleDelay;
        public Rigidbody Rb { get; private set; }
        public Vector3 CurrentCruiseVelocity { get; private set; }

        private struct VisualSnapshot
        {
            public Transform T;
            public Vector3 BaseScale;
            public Vector3 BaseLocalPos;
            public Quaternion BaseLocalRot;
        }

        private readonly List<VisualSnapshot> _visualChildren = new();
        private BoxCollider _boxCol;
        private Vector3 _lastFixedPos;
        private float _lastHitTime = -10f;
        private bool _crumpled;
        private Vector3 _spawnPos;
        private Quaternion _spawnRot;

        private ParticleSystem _smokePs;
        private ParticleSystem _sparkPs;

        private static PhysicsMaterial _sharedPhysMat;
        private static Material _sharedCrashSmokeMat;
        private static Material _sharedSparkMat;
        private static F1CarController _cachedPlayer;
        private static float _lastChainToastTime = -10f;

        public static float DefaultMassForKind(string kind) => kind switch
        {
            "Scooter" => 190f,
            "Auto" => 420f,
            "Truck" => 4800f,
            "Bus" => 6800f,
            "Hatchback" => 1150f,
            "Sedan" => 1150f,
            "ParkedCar" => 1150f,
            _ => 1150f
        };

        private static void EnsureSharedResources()
        {
            if (_sharedPhysMat == null)
            {
                _sharedPhysMat = new PhysicsMaterial("WoxsenCrashVehicle")
                {
                    dynamicFriction = 0.38f,
                    staticFriction = 0.42f,
                    bounciness = 0.16f,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Average
                };
            }

            if (_sharedCrashSmokeMat == null)
            {
                Shader sh = Shader.Find("Woxsen/VolumetricSmoke");
                if (sh == null)
                    sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
                _sharedCrashSmokeMat = new Material(sh) { name = "Mat_CrashVolSmoke_Shared" };
                if (_sharedCrashSmokeMat.HasProperty("_BaseColor"))
                    _sharedCrashSmokeMat.SetColor("_BaseColor", WoxsenPalette.SteelCharcoal);
                if (_sharedCrashSmokeMat.HasProperty("_ShadowColor"))
                    _sharedCrashSmokeMat.SetColor("_ShadowColor", WoxsenPalette.ContactShadowDark);
                if (_sharedCrashSmokeMat.HasProperty("_NoiseScale"))
                    _sharedCrashSmokeMat.SetFloat("_NoiseScale", 3.4f);
                if (_sharedCrashSmokeMat.HasProperty("_Softness"))
                    _sharedCrashSmokeMat.SetFloat("_Softness", 0.85f);
                if (_sharedCrashSmokeMat.HasProperty("_InvFade"))
                    _sharedCrashSmokeMat.SetFloat("_InvFade", 1.2f);
                if (_sharedCrashSmokeMat.HasProperty("_Backscatter"))
                    _sharedCrashSmokeMat.SetFloat("_Backscatter", 0.22f);
                _sharedCrashSmokeMat.renderQueue = 3006;
            }

            if (_sharedSparkMat == null)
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
                _sharedSparkMat = new Material(sh) { name = "Mat_CrashSpark_Shared" };
                _sharedSparkMat.mainTexture = tex;
                if (_sharedSparkMat.HasProperty("_BaseMap")) _sharedSparkMat.SetTexture("_BaseMap", tex);
                if (_sharedSparkMat.HasProperty("_Surface")) _sharedSparkMat.SetFloat("_Surface", 1f);
                if (_sharedSparkMat.HasProperty("_Blend")) _sharedSparkMat.SetFloat("_Blend", 0f);
                if (_sharedSparkMat.HasProperty("_SrcBlend"))
                    _sharedSparkMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (_sharedSparkMat.HasProperty("_DstBlend"))
                    _sharedSparkMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (_sharedSparkMat.HasProperty("_ZWrite")) _sharedSparkMat.SetInt("_ZWrite", 0);
                _sharedSparkMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _sharedSparkMat.renderQueue = 3010;
            }
        }

        private void Awake()
        {
            EnsureSharedResources();
            SnapshotVisualChildren();

            if (Mass <= 1f) Mass = DefaultMassForKind(VehicleKind);
            gameObject.isStatic = false;

            _boxCol = GetComponent<BoxCollider>();
            if (_boxCol != null) _boxCol.sharedMaterial = _sharedPhysMat;

            Rb = GetComponent<Rigidbody>();
            if (Rb == null) Rb = gameObject.AddComponent<Rigidbody>();

            ApplyKinematicDefaults();
            if (_boxCol != null)
                Rb.centerOfMass = new Vector3(0f, _boxCol.size.y * 0.32f, 0f);

            _lastFixedPos = transform.position;
            _spawnPos = transform.position;
            _spawnRot = transform.rotation;
        }

        private void SnapshotVisualChildren()
        {
            _visualChildren.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform c = transform.GetChild(i);
                if (c.name.StartsWith("VFX_")) continue;
                _visualChildren.Add(new VisualSnapshot
                {
                    T = c,
                    BaseScale = c.localScale,
                    BaseLocalPos = c.localPosition,
                    BaseLocalRot = c.localRotation
                });
            }
        }

        private void ApplyKinematicDefaults()
        {
            if (Rb == null) return;
            Rb.mass = Mass;
            Rb.linearDamping = 0.35f;
            Rb.angularDamping = 0.65f;
            Rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (!Rb.isKinematic)
            {
                Rb.linearVelocity = Vector3.zero;
                Rb.angularVelocity = Vector3.zero;
            }
            Rb.useGravity = false;
            Rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            Rb.isKinematic = true;
        }

        public void Configure(string kind, float autoRecycleDelay, Vector3 colliderCenter, Vector3 colliderSize, bool forceColliderBounds = false)
        {
            EnsureSharedResources();
            VehicleKind = kind;
            Mass = DefaultMassForKind(kind);
            AutoRecycleDelay = autoRecycleDelay;
            gameObject.isStatic = false;

            _boxCol = GetComponent<BoxCollider>();
            bool addedCol = false;
            if (_boxCol == null)
            {
                _boxCol = gameObject.AddComponent<BoxCollider>();
                addedCol = true;
            }
            if (forceColliderBounds || addedCol)
            {
                _boxCol.center = colliderCenter;
                _boxCol.size = colliderSize;
            }
            _boxCol.sharedMaterial = _sharedPhysMat;

            Rb = GetComponent<Rigidbody>();
            if (Rb == null) Rb = gameObject.AddComponent<Rigidbody>();
            ApplyKinematicDefaults();
            Rb.centerOfMass = new Vector3(0f, _boxCol.size.y * 0.32f, 0f);

            if (_visualChildren.Count == 0)
                SnapshotVisualChildren();

            _lastFixedPos = transform.position;
            _spawnPos = transform.position;
            _spawnRot = transform.rotation;
        }

        public void RecordKinematicMove(Vector3 prevPos, Vector3 newPos, float dt)
        {
            if (IsCrashed || dt <= 0.0001f) return;
            Vector3 v = (newPos - prevPos) / dt;
            if (v.sqrMagnitude > 45f * 45f) v = v.normalized * 45f;
            CurrentCruiseVelocity = v;
            _lastFixedPos = newPos;
        }

        public Vector3 GetPreImpactVelocity()
        {
            if (IsCrashed && Rb != null) return Rb.linearVelocity;
            return CurrentCruiseVelocity;
        }

        private void FixedUpdate()
        {
            if (!IsCrashed)
            {
                float dt = Mathf.Max(0.001f, Time.fixedDeltaTime);
                Vector3 delta = transform.position - _lastFixedPos;
                Vector3 v = delta / dt;
                // Ignore teleports / respawn snaps
                if (delta.sqrMagnitude > 16f) v = Vector3.zero;
                else if (v.sqrMagnitude > 45f * 45f) v = v.normalized * 45f;
                CurrentCruiseVelocity = v;
                _lastFixedPos = transform.position;
                return;
            }

            CrashedTimer += Time.fixedDeltaTime;

            if (Rb != null && !Rb.isKinematic)
            {
                // Skid dramatically first, then settle cleanly on the road
                if (CrashedTimer > 1.6f)
                    Rb.linearDamping = Mathf.Lerp(Rb.linearDamping, 1.15f, Time.fixedDeltaTime * 2.5f);

                // Safety guard so nothing ever falls endlessly beneath terrain
                if (transform.position.y < -15f)
                {
                    Rb.linearVelocity = Vector3.zero;
                    Rb.angularVelocity = Vector3.zero;
                    if (AutoRecycleDelay > 0f)
                    {
                        CrashedTimer = Mathf.Max(CrashedTimer, AutoRecycleDelay);
                    }
                    else
                    {
                        transform.SetPositionAndRotation(_spawnPos + Vector3.up * 0.4f, _spawnRot);
                        Rb.position = transform.position;
                        Rb.rotation = transform.rotation;
                    }
                }
            }
        }

        public void TriggerCrash(Vector3 impactPoint, Vector3 impulseDir, Vector3 deltaVelocity, float impactSpeed, bool isPlayerHit, bool isChainReaction = false)
        {
            if (Rb == null) return;
            if (Time.time - _lastHitTime < 0.14f) return;
            _lastHitTime = Time.time;

            EnsureSharedResources();

            Vector3 preVel = IsCrashed ? Rb.linearVelocity : CurrentCruiseVelocity;

            IsCrashed = true;
            CrashedTimer = 0f;
            Rb.isKinematic = false;
            Rb.useGravity = true;
            Rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Rb.linearDamping = 0.35f;
            Rb.angularDamping = 0.65f;

            float lightness = Mathf.Clamp(798f / Mathf.Max(150f, Mass), 0.12f, 2.2f);
            float upPop = VehicleKind switch
            {
                "Scooter" => Mathf.Clamp(impactSpeed * 0.18f, 1.8f, 6.8f),
                "Auto" => Mathf.Clamp(impactSpeed * 0.15f, 1.4f, 5.6f),
                "Truck" => Mathf.Clamp(impactSpeed * 0.025f, 0.15f, 1.1f),
                "Bus" => Mathf.Clamp(impactSpeed * 0.02f, 0.12f, 0.9f),
                _ => Mathf.Clamp(impactSpeed * 0.085f, 0.8f, 3.6f)
            };

            Vector3 newVel = preVel + deltaVelocity + Vector3.up * upPop;
            Vector2 horiz = new Vector2(newVel.x, newVel.z);
            if (horiz.magnitude > 48f)
            {
                horiz = horiz.normalized * 48f;
                newVel.x = horiz.x;
                newVel.z = horiz.y;
            }
            newVel.y = Mathf.Clamp(newVel.y, -8f, 9.5f);
            Rb.linearVelocity = newVel;

            // Physical spin torque + guaranteed yaw/roll kick scaled by vehicle lightness
            Vector3 dirNorm = impulseDir.sqrMagnitude > 0.001f ? impulseDir.normalized : Vector3.forward;
            Vector3 r = impactPoint - Rb.worldCenterOfMass;
            Vector3 torqueSpin = Vector3.Cross(r, dirNorm) * (0.35f * impactSpeed * lightness);
            float sideSign = Mathf.Sign(Vector3.Dot(transform.right, impactPoint - transform.position));
            if (Mathf.Abs(sideSign) < 0.01f) sideSign = 1f;
            float yawKick = sideSign * Mathf.Clamp(impactSpeed * 0.14f * lightness, 0.4f, 6.5f);
            float rollKick = (VehicleKind == "Scooter" || VehicleKind == "Auto")
                ? -sideSign * Mathf.Clamp(impactSpeed * 0.11f * lightness, 0.5f, 5.5f)
                : -sideSign * Mathf.Clamp(impactSpeed * 0.03f * lightness, 0.05f, 1.8f);

            Vector3 newAng = Rb.angularVelocity + torqueSpin + transform.up * yawKick + transform.forward * rollKick;
            float maxAng = (VehicleKind == "Scooter" || VehicleKind == "Auto") ? 12f
                         : (VehicleKind == "Truck" || VehicleKind == "Bus") ? 1.8f
                         : 4.5f;
            if (newAng.magnitude > maxAng) newAng = newAng.normalized * maxAng;
            Rb.angularVelocity = newAng;

            ApplyCrumple(impactPoint, impactSpeed);
            EmitCrashVfx(impactPoint, impactSpeed);

            if (isChainReaction && Time.time - _lastChainToastTime > 3.0f)
            {
                _lastChainToastTime = Time.time;
                if (_cachedPlayer == null) _cachedPlayer = FindAnyObjectByType<F1CarController>();
                _cachedPlayer?.TriggerToast("CHAIN REACTION PILEUP!", "CHAOS");
            }
        }

        private void ApplyCrumple(Vector3 impactPoint, float impactSpeed)
        {
            if (_crumpled || _visualChildren.Count == 0) return;
            _crumpled = true;

            float amt = Mathf.Clamp(0.06f + (impactSpeed / 40f) * 0.07f, 0.06f, 0.13f);
            Vector3 localDir = transform.InverseTransformDirection((transform.position - impactPoint).normalized);
            bool mostlyZ = Mathf.Abs(localDir.z) >= Mathf.Abs(localDir.x);

            Vector3 squash = mostlyZ
                ? new Vector3(1f + amt * 0.25f, 1f + amt * 0.15f, 1f - amt)
                : new Vector3(1f - amt, 1f + amt * 0.15f, 1f + amt * 0.25f);
            float tiltDeg = Mathf.Clamp(3f + (impactSpeed / 35f) * 3f, 3f, 6f);
            float tiltSign = Mathf.Sign(localDir.x != 0f ? localDir.x : 1f);
            Quaternion tilt = Quaternion.Euler(mostlyZ ? tiltDeg * 0.6f : 0f, 0f, tiltSign * tiltDeg);

            for (int i = 0; i < _visualChildren.Count; i++)
            {
                var snap = _visualChildren[i];
                if (snap.T == null) continue;
                snap.T.localScale = Vector3.Scale(snap.BaseScale, squash);
                snap.T.localRotation = snap.BaseLocalRot * tilt;
            }
        }

        private void EmitCrashVfx(Vector3 impactPoint, float impactSpeed)
        {
            if (_smokePs == null) _smokePs = CreateSmokeSystem();
            if (_sparkPs == null) _sparkPs = CreateSparkSystem();

            if (_smokePs != null)
            {
                var em = _smokePs.emission;
                em.rateOverTime = 24f;
                if (!_smokePs.isPlaying) _smokePs.Play();
            }

            if (_sparkPs != null)
            {
                _sparkPs.transform.position = impactPoint;
                _sparkPs.Emit(Mathf.RoundToInt(14 + impactSpeed * 0.8f));
            }
        }

        private ParticleSystem CreateSmokeSystem()
        {
            var go = new GameObject("VFX_CrashSmoke");
            go.transform.SetParent(transform, false);
            float hoodZ = _boxCol != null ? _boxCol.size.z * 0.30f : 0.9f;
            float hoodY = _boxCol != null ? _boxCol.size.y * 0.72f : 0.85f;
            go.transform.localPosition = new Vector3(0f, hoodY, hoodZ);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startColor = new Color(WoxsenPalette.SteelCharcoal.r, WoxsenPalette.SteelCharcoal.g, WoxsenPalette.SteelCharcoal.b, 0.82f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.25f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.0f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 48;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.28f;

            // Keep velocityOverLifetime strictly in Constant float mode to avoid Unity mode-mismatch errors
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = 0f;
            vel.y = 1.65f;
            vel.z = 0f;

            var colOver = ps.colorOverLifetime;
            colOver.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(WoxsenPalette.GoalWhite, 0f), new GradientColorKey(WoxsenPalette.SteelCharcoal, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.82f, 0.16f), new GradientAlphaKey(0.48f, 0.60f), new GradientAlphaKey(0f, 1f) }
            );
            colOver.color = grad;

            var sizeOver = ps.sizeOverLifetime;
            sizeOver.enabled = true;
            sizeOver.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.55f, 1f, 2.35f));

            var rotOver = ps.rotationOverLifetime;
            rotOver.enabled = true;
            rotOver.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = _sharedCrashSmokeMat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        private ParticleSystem CreateSparkSystem()
        {
            var go = new GameObject("VFX_CrashSparks");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.7f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startColor = WoxsenPalette.SparkGold;
            main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.5f);
            main.gravityModifier = 1.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            var em = ps.emission;
            em.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.22f;

            var colOver = ps.colorOverLifetime;
            colOver.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(WoxsenPalette.SparkGold, 0f), new GradientColorKey(WoxsenPalette.BrakeGlow, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) }
            );
            colOver.color = grad;

            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = _sharedSparkMat;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsCrashed || collision.collider == null) return;
            var other = collision.collider.GetComponentInParent<CrashableVehicle>();
            if (other == null || other == this) return;

            float relSpd = collision.relativeVelocity.magnitude;
            if (relSpd <= 4.2f) return;
            if (other.IsCrashed && relSpd <= 7.5f) return;

            Vector3 hitPt = collision.contactCount > 0 ? collision.GetContact(0).point : other.transform.position;
            Vector3 dir = other.transform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = Rb != null ? Rb.linearVelocity : transform.forward;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
            dir.Normalize();

            Vector3 v1 = Rb != null ? Rb.linearVelocity : CurrentCruiseVelocity;
            Vector3 v2 = other.GetPreImpactVelocity();
            Vector3 relVel = v1 - v2;
            float vn = Mathf.Max(Vector3.Dot(relVel, dir), relSpd * 0.5f);
            float m1 = Mathf.Max(100f, Mass);
            float m2 = Mathf.Max(100f, other.Mass);
            const float e = 0.25f;
            float j = (1f + e) * vn / (1f / m1 + 1f / m2);

            Vector3 dvOther = dir * (j / m2) + relVel * 0.14f;
            other.TriggerCrash(hitPt, dir, dvOther, relSpd, isPlayerHit: false, isChainReaction: true);

            if (Rb != null && !Rb.isKinematic)
                Rb.linearVelocity = v1 - dir * (j / m1);
        }

        public void ResetFromCrash()
        {
            IsCrashed = false;
            CrashedTimer = 0f;
            _crumpled = false;

            if (Rb != null)
            {
                if (!Rb.isKinematic)
                {
                    Rb.linearVelocity = Vector3.zero;
                    Rb.angularVelocity = Vector3.zero;
                }
                Rb.useGravity = false;
                Rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                Rb.isKinematic = true;
                Rb.linearDamping = 0.35f;
                Rb.angularDamping = 0.65f;
            }

            for (int i = 0; i < _visualChildren.Count; i++)
            {
                var snap = _visualChildren[i];
                if (snap.T == null) continue;
                snap.T.localScale = snap.BaseScale;
                snap.T.localPosition = snap.BaseLocalPos;
                snap.T.localRotation = snap.BaseLocalRot;
            }

            if (_smokePs != null)
            {
                var em = _smokePs.emission;
                em.rateOverTime = 0f;
                _smokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (_sparkPs != null)
                _sparkPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            _lastFixedPos = transform.position;
            CurrentCruiseVelocity = Vector3.zero;
        }
    }
}
