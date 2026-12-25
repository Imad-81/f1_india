using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace F1India.Vehicle
{
    public enum DriveSurface
    {
        Asphalt,
        Offroad,
        Grass
    }

    /// <summary>
    /// 4-wheel raycast-suspension arcade-sim F1 car controller built on Unity 6 Physics
    /// and the New Input System (WebGL-ready). Includes aero downforce, pacejka-inspired
    /// lateral grip, handbrake drift, DRS boost, 8-speed sequential gearbox, surface detection,
    /// Indian airhorn hook, and quick-warp presets across Woxsen University & NH-65.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class F1CarController : MonoBehaviour
    {
        [Serializable]
        public struct WheelRig
        {
            public string Name;
            public Transform Mount;
            public Transform Visual;
            public Transform Wishbone;
            public bool IsFront;
            public bool IsLeft;
            public float Radius;
            [HideInInspector] public bool Grounded;
            [HideInInspector] public float Compression;
            [HideInInspector] public float LastHitDist;
            [HideInInspector] public float SpinAngle;
            [HideInInspector] public DriveSurface Surface;
        }

        [Header("Wheel Setup")]
        public WheelRig[] Wheels;
        public Transform VisualBody;
        public Transform DrsFlap;
        public Transform SteeringWheel;

        [Header("Suspension")]
        public float RestLength = 0.48f;
        public float SpringStiffness = 34000f;
        public float DamperStrength = 4800f;
        public float MaxSuspensionForce = 26000f;
        public float AntiRollStiffness = 6500f;

        [Header("Drivetrain & Speed")]
        public float EngineForce = 13200f;
        public float BrakeForce = 22000f;
        public float ReverseForce = 9500f;
        public float TopSpeedKmh = 185f;
        public float DrsTopSpeedKmh = 225f;
        public float DrsForceMultiplier = 1.28f;
        public float DownforceCoeff = 2.8f;

        [Header("Steering & Grip")]
        public float MaxSteerAngleLow = 34f;
        public float MaxSteerAngleHigh = 12f;
        public float SteerResponse = 10.5f;
        public float FrontLateralGrip = 11.8f;
        public float RearLateralGrip = 12.2f;
        public float DriftRearGripFactor = 0.40f;
        public float OffroadGripFactor = 0.72f;
        public float GrassGripFactor = 0.64f;

        [Header("Juice & Effects")]
        public float MaxBodyRollDeg = 2.6f;
        public float MaxBodyPitchDeg = 2.0f;
        public float DrsOpenAngleDeg = -32f;
        public CinemachineImpulseSource ImpulseSource;

        // Live telemetry (read by Camera, Audio, VFX, HUD)
        public float SpeedMs { get; private set; }
        public float SpeedKmh => Mathf.Abs(SpeedMs) * 3.6f;
        public float ForwardSpeedMs { get; private set; }
        public float Rpm { get; private set; } = 4500f;
        public float NormalizedRpm { get; private set; }
        public int CurrentGear { get; private set; } = 1; // -1 = R, 0 = N, 1..8
        public bool IsDrsActive { get; private set; }
        public bool IsDrifting { get; private set; }
        public bool IsGrounded { get; private set; }
        public int GroundedWheelCount { get; private set; }
        public DriveSurface CurrentSurface { get; private set; } = DriveSurface.Asphalt;
        public float LateralSlipRatio { get; private set; }
        public float ThrottleInput { get; private set; }
        public float SteerInput { get; private set; }
        public bool BrakeInput { get; private set; }
        public bool HandbrakeInput { get; private set; }
        public bool DrsInput { get; private set; }
        public float DriftCharge { get; private set; }
        public int DriftDirection { get; private set; }
        public float DriftBoostTimer { get; private set; }
        public float SlipstreamFactor { get; private set; }
        public float CurrentWetness { get; private set; }
        public string CurrentZone { get; private set; } = "FINANCIAL DISTRICT";

        public event Action OnHornPressed;
        public event Action<float> OnImpact;
        public event Action<float, Vector3> OnVehicleCrash;
        public event Action<int> OnGearShifted;
        public event Action<int> OnDriftBoost;
        public event Action<string, string> OnToastEvent;

        private Rigidbody _rb;
        private float _currentSteerAngle;
        private float _bodyPitch;
        private float _bodyRoll;
        private float _drsAngle;
        private float _prevCompressionAvg;
        private bool _wasGrounded = true;
        private float _hornCooldown;
        private float _overspeedToastCooldown;
        private float _treeToastCooldown;
        private float _vehicleCrashToastCooldown;
        private float _slipstreamToastCooldown;
        private F1India.Rendering.WoxsenAtmosphereController _atmo;
        private Vector3 _prevVelocity;
        private float _crashWobbleTimer;
        private float _crashWobbleDir;
        private bool _ampToastShown;
        private bool _hwyToastShown;
        private bool _chassisTouching;
        private float _stuckTimer;
        private bool _arcadeDriftActive;

        // Synthetic input override (for automated Play-Mode verification)
        private bool _useSynthetic;
        private float _synThrottle;
        private float _synSteer;
        private bool _synBrake;
        private bool _synHandbrake;
        private bool _synDrs;

        private static readonly float[] GearMaxKmh = { 0f, 40f, 68f, 96f, 124f, 152f, 178f, 204f, 232f };

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = 798f;
            _rb.linearDamping = 0.04f;
            _rb.angularDamping = 1.6f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.centerOfMass = new Vector3(0f, -0.34f, 0.06f);
            if (ImpulseSource == null)
                ImpulseSource = GetComponent<CinemachineImpulseSource>();
        }

        public void SetSyntheticInput(bool enabled, float throttle, float steer, bool brake, bool handbrake, bool drs)
        {
            _useSynthetic = enabled;
            _synThrottle = Mathf.Clamp(throttle, -1f, 1f);
            _synSteer = Mathf.Clamp(steer, -1f, 1f);
            _synBrake = brake;
            _synHandbrake = handbrake;
            _synDrs = drs;
        }

        public void TriggerHorn()
        {
            if (_hornCooldown > 0f) return;
            _hornCooldown = 0.9f;
            OnHornPressed?.Invoke();
            OnToastEvent?.Invoke("HORN OK PLEASE", "AIRHORN");
        }

        public void TriggerToast(string message, string tag = "INFO")
        {
            OnToastEvent?.Invoke(message, tag);
        }

        public void ApplyBoost(float deltaSpeedMs, string toastTitle = "DRS BOOST!")
        {
            float maxBoostMs = (DrsTopSpeedKmh + 40f) / 3.6f;
            float curFwd = Mathf.Max(0f, Vector3.Dot(_rb.linearVelocity, transform.forward));
            float targetFwd = Mathf.Min(maxBoostMs, curFwd + deltaSpeedMs);
            _rb.linearVelocity += transform.forward * (targetFwd - curFwd);
            ImpulseSource?.GenerateImpulse(transform.forward * -0.45f);
            OnToastEvent?.Invoke(toastTitle, "BOOST");
        }

        public void WarpTo(Vector3 pos, float yawDeg, string zoneToast = null)
        {
            var hyd = FindAnyObjectByType<F1India.Track.HyderabadCityGenerator>();
            if (hyd != null && pos.x > hyd.CityOrigin.x - 200f)
            {
                hyd.ForceSyncAround(pos, 2);
                float roadY = hyd.SampleRoadHeight(pos);
                if (pos.y < roadY + 0.7f) pos.y = roadY + 0.7f;
            }

            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            _rb.position = pos;
            _rb.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            if (!string.IsNullOrEmpty(zoneToast))
                OnToastEvent?.Invoke(zoneToast, "WARP");
        }

        private void Update()
        {
            if (_hornCooldown > 0f) _hornCooldown -= Time.deltaTime;
            if (_overspeedToastCooldown > 0f) _overspeedToastCooldown -= Time.deltaTime;
            if (_treeToastCooldown > 0f) _treeToastCooldown -= Time.deltaTime;
            if (_vehicleCrashToastCooldown > 0f) _vehicleCrashToastCooldown -= Time.deltaTime;
            if (_slipstreamToastCooldown > 0f) _slipstreamToastCooldown -= Time.deltaTime;
            if (_crashWobbleTimer > 0f) _crashWobbleTimer -= Time.deltaTime;
            if (DriftBoostTimer > 0f) DriftBoostTimer -= Time.deltaTime;

            ReadInput();
            UpdateGearAndRpm();
            UpdateZoneAndMemes();
            UpdateVisuals(Time.deltaTime);
        }

        private void ReadInput()
        {
            if (_useSynthetic)
            {
                ThrottleInput = _synThrottle;
                SteerInput = _synSteer;
                BrakeInput = _synBrake;
                HandbrakeInput = _synHandbrake;
                DrsInput = _synDrs;
                return;
            }

            var kb = Keyboard.current;
            if (kb == null)
            {
                ThrottleInput = 0f;
                SteerInput = 0f;
                BrakeInput = false;
                HandbrakeInput = false;
                DrsInput = false;
                return;
            }

            float fwd = (kb.wKey.isPressed || kb.upArrowKey.isPressed) ? 1f : 0f;
            float rev = (kb.sKey.isPressed || kb.downArrowKey.isPressed) ? 1f : 0f;
            ThrottleInput = fwd - rev;

            float left = (kb.aKey.isPressed || kb.leftArrowKey.isPressed) ? 1f : 0f;
            float right = (kb.dKey.isPressed || kb.rightArrowKey.isPressed) ? 1f : 0f;
            SteerInput = right - left;

            BrakeInput = rev > 0.5f && ForwardSpeedMs > 2.0f;
            HandbrakeInput = kb.spaceKey.isPressed;
            DrsInput = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

            if (kb.hKey.wasPressedThisFrame)
                TriggerHorn();

            if (kb.rKey.wasPressedThisFrame)
            {
                Vector3 upPos = transform.position + Vector3.up * 1.4f;
                float yaw = transform.eulerAngles.y;
                WarpTo(upPos, yaw, "BACK ON TRACK");
            }

            // Quick warp points — Hyderabad City is primary, NH-65 & Woxsen University connected West!
            if (kb.digit1Key.wasPressedThisFrame)
                WarpTo(new Vector3(2085f, 0.85f, -143.55f), 90f, "HYDERABAD · FINANCIAL DISTRICT");
            else if (kb.digit2Key.wasPressedThisFrame)
                WarpTo(new Vector3(2390f, 0.85f, -143.55f), 90f, "HYDERABAD · GRAND ROUNDABOUT");
            else if (kb.digit3Key.wasPressedThisFrame)
                WarpTo(new Vector3(2530f, 0.85f, 136.45f), 0f, "HYDERABAD · HITEC CITY");
            else if (kb.digit4Key.wasPressedThisFrame)
                WarpTo(new Vector3(1120f, 0.85f, 65f), 103f, "NH-65 EXPRESSWAY");
            else if (kb.digit5Key.wasPressedThisFrame)
                WarpTo(new Vector3(118f, 0.90f, 226f), 206f, "WOXSEN UNIVERSITY CAMPUS");
        }

        private void FixedUpdate()
        {
            if (Wheels == null || Wheels.Length == 0) return;

            float dt = Time.fixedDeltaTime;
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;
            Vector3 up = transform.up;

            ForwardSpeedMs = Vector3.Dot(_rb.linearVelocity, fwd);
            SpeedMs = _rb.linearVelocity.magnitude;

            float speedFactor = Mathf.Clamp01(SpeedKmh / 195f);
            // Non-linear steering curve: calm straight-line center, nimble lock in tight corners
            float steerCurved = Mathf.Sign(SteerInput) * Mathf.Pow(Mathf.Abs(SteerInput), 1.35f);
            float targetSteer = steerCurved * Mathf.Lerp(MaxSteerAngleLow, MaxSteerAngleHigh, speedFactor);
            _currentSteerAngle = Mathf.Lerp(_currentSteerAngle, targetSteer, dt * SteerResponse);
            if (_crashWobbleTimer > 0f)
                _currentSteerAngle += Mathf.Sin(_crashWobbleTimer * 34f) * (_crashWobbleTimer / 0.35f) * 6.5f * _crashWobbleDir;

            if (_atmo == null) _atmo = FindAnyObjectByType<F1India.Rendering.WoxsenAtmosphereController>();
            CurrentWetness = _atmo != null ? _atmo.CurrentWetness : 0f;

            // Aerodynamic slipstream / drafting tow behind moving trucks, buses & sedans
            bool drafting = false;
            if (IsGrounded && SpeedKmh > 70f)
            {
                if (Physics.SphereCast(transform.position + up * 0.9f, 1.6f, fwd, out RaycastHit draftHit, 32f, ~0, QueryTriggerInteraction.Ignore))
                {
                    var leadVeh = draftHit.collider != null ? draftHit.collider.GetComponentInParent<F1India.Hazards.CrashableVehicle>() : null;
                    if (leadVeh != null && !leadVeh.IsCrashed && Vector3.Dot(fwd, leadVeh.transform.forward) > 0.55f)
                        drafting = true;
                }
            }
            SlipstreamFactor = Mathf.MoveTowards(SlipstreamFactor, drafting ? 1f : 0f, dt * (drafting ? 1.8f : 1.4f));
            if (drafting && SlipstreamFactor > 0.35f && _slipstreamToastCooldown <= 0f)
            {
                _slipstreamToastCooldown = 5.5f;
                OnToastEvent?.Invoke("SLIPSTREAM TOW!", "DRAFT");
            }

            float maxSpeedMs = (((IsDrsActive || DriftBoostTimer > 0f) ? DrsTopSpeedKmh : TopSpeedKmh) + 22f * SlipstreamFactor) / 3.6f;
            float surfaceGrip = CurrentSurface switch
            {
                DriveSurface.Offroad => OffroadGripFactor,
                DriveSurface.Grass => GrassGripFactor,
                _ => Mathf.Lerp(1.0f, 0.80f, CurrentWetness)
            };
            // Dynamic longitudinal weight transfer (braking loads front bite, throttle plants rear!)
            float loadShift = Mathf.Clamp(ThrottleInput * 0.08f - (BrakeInput ? 0.14f : 0f), -0.14f, 0.10f);

            int groundedCount = 0;
            float compSum = 0f;
            float maxSlip = 0f;
            int asphaltHits = 0, offroadHits = 0, grassHits = 0;

            float sphereRadius = 0.16f;
            float castLift = 0.12f;
            float rayLen = RestLength + 0.40f;

            for (int i = 0; i < Wheels.Length; i++)
            {
                ref WheelRig w = ref Wheels[i];
                if (w.Mount == null) continue;

                float radius = w.Radius > 0.05f ? w.Radius : 0.36f;
                Vector3 origin = w.Mount.position;
                Vector3 wheelFwd = w.IsFront ? (Quaternion.AngleAxis(_currentSteerAngle, up) * fwd) : fwd;
                Vector3 wheelRight = Vector3.Cross(up, wheelFwd).normalized;

                // Tire-width SphereCast (ignoring self colliders!) glides smoothly over bumps & speed breakers
                var hits = Physics.SphereCastAll(
                    origin + up * castLift, sphereRadius, -up,
                    RestLength + radius + castLift, ~0, QueryTriggerInteraction.Ignore);

                bool foundHit = false;
                RaycastHit hit = default;
                float bestDist = float.MaxValue;
                for (int hi = 0; hi < hits.Length; hi++)
                {
                    if (hits[hi].collider.transform.IsChildOf(transform)) continue;
                    if (hits[hi].distance > 0.0001f && hits[hi].distance < bestDist)
                    {
                        bestDist = hits[hi].distance;
                        hit = hits[hi];
                        foundHit = true;
                    }
                }

                if (foundHit)
                {
                    float effDist = Mathf.Max(0.02f, hit.distance - castLift + sphereRadius * 0.18f);
                    w.Grounded = true;
                    w.LastHitDist = effDist;
                    groundedCount++;

                    w.Surface = DetectSurface(hit.collider.gameObject.name, hit.point);
                    if (w.Surface == DriveSurface.Asphalt) asphaltHits++;
                    else if (w.Surface == DriveSurface.Offroad) offroadHits++;
                    else grassHits++;

                    float currentLen = Mathf.Max(0.02f, effDist - radius);
                    float compression = Mathf.Clamp01((RestLength - currentLen) / RestLength);
                    w.Compression = compression;
                    compSum += compression;

                    // Spring + damper along car up
                    Vector3 pointVel = _rb.GetPointVelocity(origin);
                    float springVel = Vector3.Dot(pointVel, up);
                    float springForce = compression * SpringStiffness - springVel * DamperStrength;
                    springForce = Mathf.Clamp(springForce, -6000f, MaxSuspensionForce);
                    _rb.AddForceAtPosition(up * springForce, origin);

                    // Saturating Pacejka-style lateral grip applied higher on chassis to prevent sideways tipping!
                    float latVel = Vector3.Dot(pointVel, wheelRight);
                    float slipRatio = Mathf.Clamp01(Mathf.Abs(latVel) / Mathf.Max(3.5f, SpeedMs + 1f));
                    if (slipRatio > maxSlip) maxSlip = slipRatio;

                    float grip = w.IsFront ? FrontLateralGrip * (1f - loadShift) : RearLateralGrip * (1f + loadShift);
                    if (!w.IsFront && (HandbrakeInput || _arcadeDriftActive)) grip *= DriftRearGripFactor;
                    grip *= surfaceGrip;

                    float satLat = (float)Math.Tanh(latVel / 4.2f) * 4.2f;
                    float latAccel = -Mathf.Lerp(latVel, satLat, 0.55f) * grip;
                    Vector3 latForce = wheelRight * (latAccel * (_rb.mass / Wheels.Length));
                    Vector3 latApplyPos = Vector3.Lerp(hit.point, origin, 0.55f);
                    _rb.AddForceAtPosition(latForce, latApplyPos);

                    // Drive / Brake / Reverse longitudinal force with progressive launch & ABS modulation
                    float driveShare = w.IsFront ? 0.16f : 0.34f;
                    float force = 0f;

                    if (HandbrakeInput && !w.IsFront && !_arcadeDriftActive)
                    {
                        force = -Mathf.Sign(ForwardSpeedMs) * BrakeForce * 0.25f * Mathf.Clamp01(Mathf.Abs(ForwardSpeedMs) / 2f);
                    }
                    else if (ThrottleInput > 0.05f || _arcadeDriftActive)
                    {
                        float thr = _arcadeDriftActive ? Mathf.Max(ThrottleInput, 0.85f) : ThrottleInput;
                        if (ForwardSpeedMs < maxSpeedMs)
                        {
                            float falloff = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Max(0f, ForwardSpeedMs) / maxSpeedMs, 2.0f));
                            float mult = ((IsDrsActive || DriftBoostTimer > 0f) ? DrsForceMultiplier : 1f) * (1f + 0.18f * SlipstreamFactor);
                            float lowRamp = 0.65f + 0.35f * Mathf.Clamp01(SpeedKmh / 24f);
                            force = thr * EngineForce * driveShare * mult * lowRamp * (0.38f + 0.62f * falloff);
                        }
                    }
                    else if (ThrottleInput < -0.05f)
                    {
                        if (ForwardSpeedMs > 1.5f)
                        {
                            float absMod = Mathf.Lerp(1.0f, 0.86f, slipRatio);
                            force = -BrakeForce * driveShare * absMod;
                        }
                        else if (ForwardSpeedMs > -18f)
                            force = ThrottleInput * ReverseForce * driveShare;
                    }
                    else
                    {
                        force = -ForwardSpeedMs * (CurrentSurface == DriveSurface.Asphalt ? 60f : 130f);
                    }

                    _rb.AddForceAtPosition(wheelFwd * force, Vector3.Lerp(hit.point, origin, 0.35f));
                }
                else
                {
                    w.Grounded = false;
                    w.Compression = 0f;
                    w.LastHitDist = rayLen;
                }
            }

            // Left-right Anti-Roll Bars keep chassis flat & poised over bumps and kerbs
            if (Wheels.Length >= 4)
            {
                ApplyAntiRollPair(ref Wheels[0], ref Wheels[1], up);
                ApplyAntiRollPair(ref Wheels[2], ref Wheels[3], up);
            }

            GroundedWheelCount = groundedCount;
            IsGrounded = groundedCount > 0;
            LateralSlipRatio = maxSlip;

            // --- EXTREMELY FUN ARCADE DRIFT STATE MACHINE (Self-Stabilizing + Mini-Turbo Boost!) ---
            if (IsGrounded && SpeedKmh > 42f && HandbrakeInput)
            {
                if (!_arcadeDriftActive && Mathf.Abs(SteerInput) > 0.18f)
                {
                    _arcadeDriftActive = true;
                    DriftDirection = SteerInput > 0f ? 1 : -1;
                }
            }
            else if (_arcadeDriftActive && (!HandbrakeInput || SpeedKmh < 24f || !IsGrounded))
            {
                // Release mini-turbo drift boost!
                if (DriftCharge >= 0.45f)
                {
                    int tier = DriftCharge >= 0.85f ? 2 : 1;
                    DriftBoostTimer = tier == 2 ? 1.4f : 0.9f;
                    float boostMs = tier == 2 ? 8.0f : 5.2f;
                    ApplyBoost(boostMs, tier == 2 ? "TOKYO DRIFT BOOST!!" : "DRIFT BOOST!");
                    OnDriftBoost?.Invoke(tier);
                }
                _arcadeDriftActive = false;
                DriftDirection = 0;
                DriftCharge = 0f;
            }

            if (_arcadeDriftActive)
            {
                // Charge mini-turbo over ~2.2s while holding a clean drift
                DriftCharge = Mathf.Clamp01(DriftCharge + dt * (0.42f + 0.18f * Mathf.Clamp01(SpeedKmh / 140f)));

                // Steer-into-turn tightens arc (38 deg), counter-steer widens arc (16 deg) — NEVER spins out!
                float steerAlign = SteerInput * DriftDirection; // +1 into drift, -1 counter-steer
                float targetSlipDeg = Mathf.Lerp(26f, 38f, Mathf.Clamp01(steerAlign));
                if (steerAlign < 0f) targetSlipDeg = Mathf.Lerp(26f, 16f, Mathf.Clamp01(-steerAlign));

                Vector3 flatVel = _rb.linearVelocity; flatVel.y = 0f;
                Vector3 flatFwd = fwd; flatFwd.y = 0f;
                if (flatVel.sqrMagnitude > 9f && flatFwd.sqrMagnitude > 0.01f)
                {
                    float curSlip = Vector3.SignedAngle(flatVel.normalized, flatFwd.normalized, Vector3.up);
                    float desiredSlip = DriftDirection * targetSlipDeg;
                    float slipErr = desiredSlip - curSlip;

                    // Proportional yaw-rate magnet keeps the car effortlessly sideways in a sweeping arc
                    float arcYaw = DriftDirection * Mathf.Lerp(0.75f, 1.85f, (steerAlign + 1f) * 0.5f);
                    float targetYawRate = Mathf.Clamp(arcYaw + slipErr * 0.085f, -2.5f, 2.5f);
                    Vector3 angVel = _rb.angularVelocity;
                    angVel.y = Mathf.Lerp(angVel.y, targetYawRate, dt * 8.5f);
                    _rb.angularVelocity = angVel;

                    // Preserve ~93% momentum around corners so huge roundabout drifts feel effortless!
                    float curSpd = flatVel.magnitude;
                    float minKeep = Mathf.Min(curSpd, (TopSpeedKmh * 0.72f) / 3.6f);
                    if (curSpd < minKeep * 0.99f && ThrottleInput >= -0.05f)
                        _rb.AddForce(flatVel.normalized * (EngineForce * 0.25f));
                }
            }
            else if (DriftCharge > 0f)
            {
                DriftCharge = Mathf.MoveTowards(DriftCharge, 0f, dt * 2.5f);
            }

            IsDrifting = IsGrounded && (_arcadeDriftActive || (HandbrakeInput && SpeedKmh > 25f) || (maxSlip > 0.30f && SpeedKmh > 38f));
            IsDrsActive = DrsInput && ThrottleInput > 0.2f && ForwardSpeedMs > 12f && !BrakeInput;

            if (groundedCount > 0)
            {
                CurrentSurface = (offroadHits >= asphaltHits && offroadHits >= grassHits && offroadHits > 0) ? DriveSurface.Offroad
                               : (grassHits > asphaltHits ? DriveSurface.Grass : DriveSurface.Asphalt);

                // Speed-coupled aero downforce (keeps car planted on NH-65 & fast campus sweepers!)
                float downforce = DownforceCoeff * ForwardSpeedMs * ForwardSpeedMs;
                _rb.AddForce(-up * Mathf.Min(downforce, 18000f));

                float compAvg = compSum / groundedCount;
                if (!_wasGrounded && compAvg - _prevCompressionAvg > 0.35f)
                {
                    OnImpact?.Invoke(Mathf.Clamp01(compAvg));
                    ImpulseSource?.GenerateImpulse(Vector3.down * 0.38f);
                }
                _prevCompressionAvg = compAvg;
            }
            else
            {
                // Strong airborne upright stabilizer prevents upside-down tumbles
                Vector3 torque = Vector3.Cross(transform.up, Vector3.up) * 4200f;
                _rb.AddTorque(torque);
            }

            // Automatic anti-beach recovery: never stay stuck on bumps, curbs, or sideways!
            if (_chassisTouching && groundedCount < 2 && Mathf.Abs(ThrottleInput) > 0.1f)
            {
                _stuckTimer += dt;
                if (_stuckTimer > 0.35f)
                {
                    _rb.AddForce(Vector3.up * 3200f + fwd * (Mathf.Sign(ThrottleInput) * 2400f), ForceMode.Force);
                    _rb.AddTorque(Vector3.Cross(transform.up, Vector3.up) * 5500f);
                }
            }
            else
            {
                _stuckTimer = 0f;
            }

            _wasGrounded = IsGrounded;
            _prevVelocity = _rb.linearVelocity;
        }

        private void ApplyAntiRollPair(ref WheelRig left, ref WheelRig right, Vector3 up)
        {
            if (left.Mount == null || right.Mount == null) return;
            float diff = (left.Grounded ? left.Compression : 0f) - (right.Grounded ? right.Compression : 0f);
            float force = diff * AntiRollStiffness;
            if (left.Grounded) _rb.AddForceAtPosition(-up * force, left.Mount.position);
            if (right.Grounded) _rb.AddForceAtPosition(up * force, right.Mount.position);
        }

        private DriveSurface DetectSurface(string objName, Vector3 hitPos)
        {
            if (objName.Contains("Highway") || objName.Contains("CampusRoads") ||
                objName.Contains("Promenade") || objName.Contains("Curb") ||
                objName.Contains("Turfs_BasePad") || objName.Contains("Amphitheater") ||
                objName.Contains("Hyderabad_CityRoad") || objName.Contains("Hyderabad_Flyover"))
                return DriveSurface.Asphalt;

            if (objName.Contains("Offroad_DirtShortcut") || objName.Contains("Cricket_OuterRing") ||
                objName.Contains("Cricket_Pitch"))
                return DriveSurface.Offroad;

            if (objName.Contains("Woxsen_Ground"))
            {
                // Offroad Deccan zone bounds (1.45x scale)
                float ux = hitPos.x / 1.45f;
                float uz = hitPos.z / 1.45f;
                if (ux >= -12f && ux <= 230f && uz >= -335f && uz <= -165f)
                    return DriveSurface.Offroad;
            }

            return DriveSurface.Grass;
        }

        private void UpdateGearAndRpm()
        {
            int targetGear;
            if (ForwardSpeedMs < -1.0f)
            {
                targetGear = -1;
                NormalizedRpm = Mathf.Clamp01(Mathf.Abs(ForwardSpeedMs) / 22f);
            }
            else if (SpeedKmh < 3f && Mathf.Abs(ThrottleInput) < 0.05f)
            {
                targetGear = 1;
                NormalizedRpm = 0.14f;
            }
            else
            {
                targetGear = 1;
                for (int g = 1; g <= 8; g++)
                {
                    if (SpeedKmh > GearMaxKmh[g] * 0.96f && g < 8)
                        targetGear = g + 1;
                    else
                        break;
                }
                float gMin = targetGear == 1 ? 0f : GearMaxKmh[targetGear - 1] * 0.62f;
                float gMax = GearMaxKmh[targetGear];
                NormalizedRpm = Mathf.Clamp01((SpeedKmh - gMin) / Mathf.Max(20f, gMax - gMin));
            }

            if (targetGear != CurrentGear)
            {
                CurrentGear = targetGear;
                OnGearShifted?.Invoke(CurrentGear);
            }
            Rpm = Mathf.Lerp(4500f, 14800f, NormalizedRpm);
        }

        private void UpdateVisuals(float dt)
        {
            // Animate each wheel mount position, spin, and front steering angle
            if (Wheels != null)
            {
                for (int i = 0; i < Wheels.Length; i++)
                {
                    ref WheelRig w = ref Wheels[i];
                    if (w.Visual == null || w.Mount == null) continue;
                    float radius = w.Radius > 0.05f ? w.Radius : 0.36f;
                    float drop = w.Grounded ? Mathf.Clamp(w.LastHitDist - radius, 0f, RestLength) : RestLength;
                    Vector3 targetLocalPos = w.Mount.localPosition + Vector3.down * drop;
                    w.Visual.localPosition = Vector3.Lerp(w.Visual.localPosition, targetLocalPos, dt * 24f);

                    w.SpinAngle += (ForwardSpeedMs / radius) * Mathf.Rad2Deg * dt;
                    float steerYaw = w.IsFront ? _currentSteerAngle : 0f;
                    w.Visual.localRotation = Quaternion.Euler(w.SpinAngle, steerYaw, 0f);

                    // Orient articulated carbon suspension wishbone toward live wheel hub height
                    if (w.Wishbone != null)
                    {
                        float innerX = w.IsLeft ? -0.32f : 0.32f;
                        Vector3 innerPt = new Vector3(innerX, 0.42f, w.Mount.localPosition.z);
                        Vector3 outerPt = w.Visual.localPosition;
                        Vector3 mid = (innerPt + outerPt) * 0.5f;
                        Vector3 span = outerPt - innerPt;
                        w.Wishbone.localPosition = mid;
                        float len = Mathf.Max(0.2f, span.magnitude);
                        w.Wishbone.localScale = new Vector3(len, 0.045f, 0.075f);
                        w.Wishbone.localRotation = Quaternion.FromToRotation(Vector3.right, w.IsLeft ? -span.normalized : span.normalized);
                    }
                }
            }

            if (SteeringWheel != null)
                SteeringWheel.localRotation = Quaternion.Euler(22f, 0f, -_currentSteerAngle * 2.8f);

            // Subtle dynamic chassis pitch (squat/dive) & cornering roll
            if (VisualBody != null)
            {
                float targetPitch = -ThrottleInput * (BrakeInput ? -MaxBodyPitchDeg : MaxBodyPitchDeg * 0.6f);
                float targetRoll = -SteerInput * Mathf.Clamp01(SpeedKmh / 120f) * MaxBodyRollDeg;
                _bodyPitch = Mathf.Lerp(_bodyPitch, targetPitch, dt * 7.5f);
                _bodyRoll = Mathf.Lerp(_bodyRoll, targetRoll, dt * 7.5f);
                VisualBody.localRotation = Quaternion.Euler(_bodyPitch, 0f, _bodyRoll);
            }

            // Hinged rear wing DRS flap
            if (DrsFlap != null)
            {
                float targetDrs = IsDrsActive ? DrsOpenAngleDeg : 0f;
                _drsAngle = Mathf.Lerp(_drsAngle, targetDrs, dt * 14f);
                DrsFlap.localRotation = Quaternion.Euler(_drsAngle, 0f, 0f);
            }
        }

        private void UpdateZoneAndMemes()
        {
            float ux = transform.position.x / 1.45f;
            float uz = transform.position.z / 1.45f;
            string z;

            if (transform.position.x > 2020f)
            {
                var hyd = FindAnyObjectByType<F1India.Track.HyderabadCityGenerator>();
                z = hyd != null ? hyd.GetDistrictName(transform.position) : "HYDERABAD CITY";
            }
            else if (ux > 1060f) z = "HYDERABAD GATEWAY";
            else if (uz > 195f) z = "NH-65 -> HYDERABAD";
            else if (uz > 130f && ux > 35f && ux < 160f) z = "WOXSEN MAIN GATE";
            else if (uz > 25f && ux > -10f && ux < 115f) z = "ENTRANCE PARKWAY";
            else if (Vector2.Distance(new Vector2(ux, uz), Vector2.zero) < 42f) z = "ROUNDABOUT FOUNTAIN";
            else if (ux >= 35f && ux <= 245f && uz >= -110f && uz <= 25f) z = "ADMIN & AMPHITHEATER";
            else if (ux >= 55f && ux <= 215f && uz >= -165f && uz < -110f) z = "VGC LIBRARY & INK";
            else if (ux >= -12f && ux <= 230f && uz >= -335f && uz < -165f) z = "DECCAN OFFROAD ZONE";
            else if (ux >= -230f && ux <= 105f && uz >= -465f && uz < -310f) z = "15F HOSTEL TOWERS";
            else if (uz >= -520f && uz < -455f && ux > -100f && ux < 0f) z = "THE OVAL CAFE";
            else if (uz < -500f && ux >= -280f && ux <= 130f) z = "THE LEAGUE SPORTS";
            else z = "WOXSEN CAMPUS";

            if (z != CurrentZone)
            {
                CurrentZone = z;
                if (z == "NH-65 -> HYDERABAD" && !_hwyToastShown && SpeedKmh > 60f)
                {
                    _hwyToastShown = true;
                    OnToastEvent?.Invoke("EXITING WOXSEN -> HYDERABAD NH-65", "HIGHWAY");
                }
            }

            if (transform.position.y < -1.8f && !_ampToastShown && z == "ADMIN & AMPHITHEATER")
            {
                _ampToastShown = true;
                OnToastEvent?.Invoke("ATTENDANCE SPEEDRUN UNLOCKED", "AMPHITHEATER");
            }

            if (SpeedKmh > 175f && uz < 160f && _overspeedToastCooldown <= 0f)
            {
                _overspeedToastCooldown = 14f;
                OnToastEvent?.Invoke("CAMPUS SPEED LIMIT? NEVER HEARD OF IT", "175+ KM/H");
            }
        }

        private void OnCollisionStay(Collision collision)
        {
            _chassisTouching = true;
        }

        private void OnCollisionExit(Collision collision)
        {
            _chassisTouching = false;
        }

        private void OnCollisionEnter(Collision collision)
        {
            _chassisTouching = true;

            var crashable = collision.collider != null
                ? collision.collider.GetComponentInParent<F1India.Hazards.CrashableVehicle>()
                : null;
            if (crashable != null)
            {
                Vector3 v1 = _prevVelocity.sqrMagnitude > 0.5f ? _prevVelocity : _rb.linearVelocity;
                Vector3 v2 = crashable.GetPreImpactVelocity();
                Vector3 relVel = v1 - v2;
                float impactSpeed = Mathf.Max(relVel.magnitude, collision.relativeVelocity.magnitude);
                Vector3 hitPt = collision.contactCount > 0 ? collision.GetContact(0).point : crashable.transform.position;
                Vector3 contactN = collision.contactCount > 0 ? collision.GetContact(0).normal : (transform.position - crashable.transform.position).normalized;

                Vector3 toTarget = crashable.transform.position - transform.position;
                toTarget.y = 0f;
                Vector3 negN = -contactN;
                negN.y = 0f;
                Vector3 impactDir = (toTarget.sqrMagnitude > 0.01f ? toTarget.normalized * 0.6f : transform.forward * 0.6f)
                                  + (negN.sqrMagnitude > 0.01f ? negN.normalized * 0.4f : Vector3.zero);
                if (impactDir.sqrMagnitude < 0.001f) impactDir = transform.forward;
                impactDir.Normalize();

                if (impactSpeed > 2.8f)
                {
                    float m1 = Mathf.Max(100f, _rb.mass);
                    float m2 = Mathf.Max(100f, crashable.Mass);
                    const float e = 0.28f;
                    float vn = Mathf.Max(Vector3.Dot(relVel, impactDir), impactSpeed * 0.48f);
                    float j = (1f + e) * vn / (1f / m1 + 1f / m2);

                    // Transfer true mass-ratio momentum to the OTHER vehicle
                    Vector3 dvOther = impactDir * (j / m2) + relVel * 0.16f;
                    crashable.TriggerCrash(hitPt, impactDir, dvOther, impactSpeed, isPlayerHit: true);

                    // Override PhysX's harsh infinite-mass wall rebound with true mass-ratio reaction + light-vehicle plow feel!
                    float massRatio = Mathf.Clamp(m2 / (m1 + m2), 0.15f, 0.90f);
                    float plowScale = crashable.VehicleKind switch
                    {
                        "Scooter" => 0.32f,
                        "Auto" => 0.45f,
                        "ParkedCar" => 0.72f,
                        "Sedan" => 0.78f,
                        "Hatchback" => 0.78f,
                        _ => 1.0f
                    };
                    Vector3 dvPlayer = -impactDir * ((j / m1) * plowScale);
                    Vector3 newPlayerVel = v1 + dvPlayer;
                    float scrapeDrag = Mathf.Lerp(0.96f, 0.88f, massRatio * plowScale);
                    newPlayerVel.x *= scrapeDrag;
                    newPlayerVel.z *= scrapeDrag;
                    newPlayerVel.y = Mathf.Clamp(newPlayerVel.y, -2.5f, 2.5f);
                    _rb.linearVelocity = newPlayerVel;
                    _prevVelocity = newPlayerVel;

                    float sideSign = Mathf.Sign(Vector3.Dot(transform.right, hitPt - transform.position));
                    if (Mathf.Abs(sideSign) < 0.01f) sideSign = 1f;
                    _rb.angularVelocity = new Vector3(
                        _rb.angularVelocity.x * 0.35f,
                        -sideSign * impactSpeed * 0.065f * massRatio,
                        _rb.angularVelocity.z * 0.35f);

                    _crashWobbleTimer = 0.22f + 0.20f * massRatio;
                    _crashWobbleDir = sideSign;

                    float strength = Mathf.Clamp01((impactSpeed - 3f) / 24f);
                    OnImpact?.Invoke(strength);
                    OnVehicleCrash?.Invoke(strength, hitPt);
                    ImpulseSource?.GenerateImpulse((-impactDir + Vector3.down * 0.25f).normalized * (0.40f + strength * 0.95f * (0.5f + massRatio)));

                    if (impactSpeed > 7.5f && _vehicleCrashToastCooldown <= 0f)
                    {
                        _vehicleCrashToastCooldown = 2.4f;
                        (string msg, string tag) = crashable.VehicleKind switch
                        {
                            "Scooter" => ("SCOOTER SENT FLYING!", "CRASH"),
                            "Auto" => ("AUTO-RICKSHAW FLIPPED!", "TAKEDOWN"),
                            "ParkedCar" => ("PARKING LOT BOWLING!", "WRECK"),
                            "Bus" => ("TSRTC BUS ALWAYS WINS!", "HEAVY HIT"),
                            "Truck" => ("HORN OK PLEASE? TOO LATE!", "LORRY CRASH"),
                            _ => ("TRAFFIC TAKEDOWN!", "CRASH")
                        };
                        OnToastEvent?.Invoke(msg, tag);
                    }
                }
                return;
            }

            float mag = collision.relativeVelocity.magnitude;
            Vector3 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : Vector3.up;
            bool isHorizontal = Mathf.Abs(normal.y) < 0.55f;

            if (mag > 5.5f && isHorizontal)
            {
                float strength = Mathf.Clamp01((mag - 5.5f) / 22f);
                OnImpact?.Invoke(strength);
                ImpulseSource?.GenerateImpulse(collision.relativeVelocity.normalized * (0.35f + strength * 0.85f));

                string hitName = collision.collider != null ? collision.collider.gameObject.name : "";
                bool isTree = hitName.Contains("Tree") || hitName.Contains("Trunk") || hitName.Contains("Palm")
                           || hitName.Contains("Cypress") || hitName.Contains("Neem") || hitName.Contains("Banyan");
                if (isTree && mag > 12f && _treeToastCooldown <= 0f)
                {
                    _treeToastCooldown = 3.0f;
                    OnToastEvent?.Invoke("TREE HUGGER!", "BONK");
                }
            }
        }
    }
}
