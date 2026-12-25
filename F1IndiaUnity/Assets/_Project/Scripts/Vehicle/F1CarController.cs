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

        [Header("Suspension")]
        public float RestLength = 0.42f;
        public float SpringStiffness = 38000f;
        public float DamperStrength = 4400f;
        public float MaxSuspensionForce = 26000f;

        [Header("Drivetrain & Speed")]
        public float EngineForce = 18500f;
        public float BrakeForce = 26000f;
        public float ReverseForce = 10500f;
        public float TopSpeedKmh = 278f;
        public float DrsTopSpeedKmh = 338f;
        public float DrsForceMultiplier = 1.28f;
        public float DownforceCoeff = 3.2f;

        [Header("Steering & Grip")]
        public float MaxSteerAngleLow = 31f;
        public float MaxSteerAngleHigh = 9f;
        public float SteerResponse = 9.5f;
        public float FrontLateralGrip = 11.5f;
        public float RearLateralGrip = 12.2f;
        public float DriftRearGripFactor = 0.36f;
        public float OffroadGripFactor = 0.72f;
        public float GrassGripFactor = 0.62f;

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
        public string CurrentZone { get; private set; } = "ENTRANCE PARKWAY";

        public event Action OnHornPressed;
        public event Action<float> OnImpact;
        public event Action<int> OnGearShifted;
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
        private bool _ampToastShown;
        private bool _hwyToastShown;

        // Synthetic input override (for automated Play-Mode verification)
        private bool _useSynthetic;
        private float _synThrottle;
        private float _synSteer;
        private bool _synBrake;
        private bool _synHandbrake;
        private bool _synDrs;

        private static readonly float[] GearMaxKmh = { 0f, 62f, 102f, 144f, 186f, 224f, 260f, 298f, 342f };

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

            // Quick warp points across Woxsen University & NH-65
            if (kb.digit1Key.wasPressedThisFrame)
                WarpTo(new Vector3(118f, 0.9f, 226f), 206f, "MAIN GATE PARKWAY");
            else if (kb.digit2Key.wasPressedThisFrame)
                WarpTo(new Vector3(95f, 0.9f, -72f), 90f, "ADMIN & SUNKEN AMPHITHEATER");
            else if (kb.digit3Key.wasPressedThisFrame)
                WarpTo(new Vector3(-52f, 0.9f, -535f), 90f, "HOSTEL DECLINE & 15F TOWERS");
            else if (kb.digit4Key.wasPressedThisFrame)
                WarpTo(new Vector3(235f, 0.9f, 250f), 103f, "NH-65 -> HYDERABAD");
            else if (kb.digit5Key.wasPressedThisFrame)
                WarpTo(new Vector3(2060f, 0.85f, -143.55f), 90f, "HYDERABAD STREET CIRCUIT");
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

            float speedFactor = Mathf.Clamp01(SpeedKmh / 280f);
            float targetSteer = SteerInput * Mathf.Lerp(MaxSteerAngleLow, MaxSteerAngleHigh, speedFactor);
            _currentSteerAngle = Mathf.Lerp(_currentSteerAngle, targetSteer, dt * SteerResponse);

            float maxSpeedMs = (IsDrsActive ? DrsTopSpeedKmh : TopSpeedKmh) / 3.6f;
            float surfaceGrip = CurrentSurface switch
            {
                DriveSurface.Offroad => OffroadGripFactor,
                DriveSurface.Grass => GrassGripFactor,
                _ => 1f
            };

            int groundedCount = 0;
            float compSum = 0f;
            float maxSlip = 0f;
            int asphaltHits = 0, offroadHits = 0, grassHits = 0;

            float rayLen = RestLength + 0.40f;

            for (int i = 0; i < Wheels.Length; i++)
            {
                ref WheelRig w = ref Wheels[i];
                if (w.Mount == null) continue;

                float radius = w.Radius > 0.05f ? w.Radius : 0.36f;
                Vector3 origin = w.Mount.position;
                Vector3 wheelFwd = w.IsFront ? (Quaternion.AngleAxis(_currentSteerAngle, up) * fwd) : fwd;
                Vector3 wheelRight = Vector3.Cross(up, wheelFwd).normalized;

                if (Physics.Raycast(origin, -up, out RaycastHit hit, RestLength + radius, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.transform.IsChildOf(transform))
                    {
                        w.Grounded = false;
                        w.Compression = 0f;
                        continue;
                    }

                    w.Grounded = true;
                    w.LastHitDist = hit.distance;
                    groundedCount++;

                    w.Surface = DetectSurface(hit.collider.gameObject.name, hit.point);
                    if (w.Surface == DriveSurface.Asphalt) asphaltHits++;
                    else if (w.Surface == DriveSurface.Offroad) offroadHits++;
                    else grassHits++;

                    float currentLen = Mathf.Max(0.02f, hit.distance - radius);
                    float compression = Mathf.Clamp01((RestLength - currentLen) / RestLength);
                    w.Compression = compression;
                    compSum += compression;

                    // Spring + damper along hit normal / car up
                    Vector3 pointVel = _rb.GetPointVelocity(origin);
                    float springVel = Vector3.Dot(pointVel, up);
                    float springForce = compression * SpringStiffness - springVel * DamperStrength;
                    springForce = Mathf.Clamp(springForce, -6000f, MaxSuspensionForce);
                    _rb.AddForceAtPosition(up * springForce, origin);

                    // Lateral friction (Pacejka-inspired clamped tire grip)
                    float latVel = Vector3.Dot(pointVel, wheelRight);
                    float slipRatio = Mathf.Clamp01(Mathf.Abs(latVel) / Mathf.Max(3.5f, SpeedMs + 1f));
                    if (slipRatio > maxSlip) maxSlip = slipRatio;

                    float grip = w.IsFront ? FrontLateralGrip : RearLateralGrip;
                    if (!w.IsFront && HandbrakeInput) grip *= DriftRearGripFactor;
                    grip *= surfaceGrip;

                    float latAccel = -latVel * grip;
                    Vector3 latForce = wheelRight * (latAccel * (_rb.mass / Wheels.Length));
                    _rb.AddForceAtPosition(latForce, hit.point);

                    // Drive / Brake / Reverse longitudinal force (rear-biased 70/30 for crisp F1 launch)
                    float driveShare = w.IsFront ? 0.16f : 0.34f;
                    float force = 0f;

                    if (HandbrakeInput && !w.IsFront)
                    {
                        force = -Mathf.Sign(ForwardSpeedMs) * BrakeForce * 0.42f * Mathf.Clamp01(Mathf.Abs(ForwardSpeedMs) / 2f);
                    }
                    else if (ThrottleInput > 0.05f)
                    {
                        if (ForwardSpeedMs < maxSpeedMs)
                        {
                            float falloff = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Max(0f, ForwardSpeedMs) / maxSpeedMs, 2.2f));
                            float mult = IsDrsActive ? DrsForceMultiplier : 1f;
                            force = ThrottleInput * EngineForce * driveShare * mult * (0.35f + 0.65f * falloff);
                        }
                    }
                    else if (ThrottleInput < -0.05f)
                    {
                        if (ForwardSpeedMs > 1.5f)
                            force = -BrakeForce * driveShare;
                        else if (ForwardSpeedMs > -22f)
                            force = ThrottleInput * ReverseForce * driveShare;
                    }
                    else
                    {
                        // Natural engine braking & rolling resistance
                        force = -ForwardSpeedMs * (CurrentSurface == DriveSurface.Asphalt ? 65f : 140f);
                    }

                    _rb.AddForceAtPosition(wheelFwd * force, hit.point);
                }
                else
                {
                    w.Grounded = false;
                    w.Compression = 0f;
                    w.LastHitDist = rayLen;
                }
            }

            GroundedWheelCount = groundedCount;
            IsGrounded = groundedCount > 0;
            LateralSlipRatio = maxSlip;
            IsDrifting = IsGrounded && ((HandbrakeInput && SpeedKmh > 25f) || (maxSlip > 0.34f && SpeedKmh > 40f));
            IsDrsActive = DrsInput && ThrottleInput > 0.2f && ForwardSpeedMs > 12f && !BrakeInput;

            if (groundedCount > 0)
            {
                CurrentSurface = (offroadHits >= asphaltHits && offroadHits >= grassHits && offroadHits > 0) ? DriveSurface.Offroad
                               : (grassHits > asphaltHits ? DriveSurface.Grass : DriveSurface.Asphalt);

                // Speed-coupled aero downforce (keeps car planted on NH-65 & fast campus sweepers!)
                float downforce = DownforceCoeff * ForwardSpeedMs * ForwardSpeedMs;
                _rb.AddForce(-up * Mathf.Min(downforce, 22000f));

                // Gentle anti-roll torque when upright so rapid turns stay crisp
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
                // Airborne upright stabilizer (prevents awkward upside-down tumbles off offroad bumps!)
                Vector3 torque = Vector3.Cross(transform.up, Vector3.up) * 2800f;
                _rb.AddTorque(torque);
            }
            _wasGrounded = IsGrounded;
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
                }
            }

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

            if (SpeedKmh > 250f && uz < 160f && _overspeedToastCooldown <= 0f)
            {
                _overspeedToastCooldown = 14f;
                OnToastEvent?.Invoke("CAMPUS SPEED LIMIT? NEVER HEARD OF IT", "250+ KM/H");
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            float mag = collision.relativeVelocity.magnitude;
            if (mag > 6f)
            {
                float strength = Mathf.Clamp01((mag - 6f) / 28f);
                OnImpact?.Invoke(strength);
                ImpulseSource?.GenerateImpulse(collision.relativeVelocity.normalized * (0.35f + strength * 0.9f));
            }
        }
    }
}
