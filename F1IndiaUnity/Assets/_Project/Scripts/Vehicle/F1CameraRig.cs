using F1India.Rendering;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace F1India.Vehicle
{
    /// <summary>
    /// Cinemachine 3 multi-angle camera rig for Woxsen F1 car:
    /// Chase (yaw-damped follow proxy), F1 Broadcast T-Cam, and Low Nose Cam.
    /// Cycles cleanly with [C] and scales FOV with speed + DRS.
    /// </summary>
    public class F1CameraRig : MonoBehaviour
    {
        public F1CarController Car;
        public Transform ChaseProxy;
        public CinemachineCamera ChaseCam;
        public CinemachineCamera TCam;
        public CinemachineCamera NoseCam;

        public float BaseChaseFov = 56f;
        public float MaxChaseFov = 72f;
        public float YawDamping = 6.5f;

        public int ActiveModeIndex { get; private set; } // 0=Chase, 1=TCam, 2=Nose
        public string ActiveModeName => ActiveModeIndex switch
        {
            1 => "T-CAM",
            2 => "NOSE",
            _ => "CHASE"
        };

        private float _proxyYaw;
        private ChromaticAberration _chromatic;
        private CinemachineFollow _chaseFollow;
        private CinemachineRotationComposer _chaseAim;
        private float _vibPhase;

        private void Start()
        {
            if (Car != null)
            {
                _proxyYaw = Car.transform.eulerAngles.y;
                if (ChaseProxy != null)
                {
                    ChaseProxy.position = Car.transform.position;
                    ChaseProxy.rotation = Quaternion.Euler(0f, _proxyYaw, 0f);
                }
            }
            if (ChaseCam != null)
            {
                _chaseFollow = ChaseCam.GetComponent<CinemachineFollow>();
                _chaseAim = ChaseCam.GetComponent<CinemachineRotationComposer>();
            }
            var vol = FindAnyObjectByType<Volume>();
            if (vol != null && vol.sharedProfile != null)
                vol.sharedProfile.TryGet(out _chromatic);
            ApplyMode(0);
        }

        private void LateUpdate()
        {
            if (Car == null) return;

            var kb = Keyboard.current;
            if (kb != null && kb.cKey.wasPressedThisFrame)
                CycleCamera();

            // Smooth yaw-damped follow proxy + speed/surface micro-vibration (NO motion blur)
            if (ChaseProxy != null)
            {
                Vector3 proxyPos = Car.transform.position;
                if (Car.IsGrounded)
                {
                    float vibSpeedT = Mathf.Clamp01(Car.SpeedKmh / 225f);
                    float vibAmp = 0f;
                    if (Car.CurrentSurface != DriveSurface.Asphalt && Car.SpeedKmh > 18f)
                        vibAmp = 0.045f * Mathf.Clamp01(Car.SpeedKmh / 90f);
                    else if (Car.SpeedKmh > 110f)
                        vibAmp = 0.015f * Mathf.InverseLerp(110f, 225f, Car.SpeedKmh);
                    if (vibAmp > 0.0005f)
                    {
                        _vibPhase += Time.deltaTime * (38f + vibSpeedT * 26f);
                        proxyPos.y += Mathf.Sin(_vibPhase * 1.3f) * vibAmp;
                        proxyPos.x += Mathf.Cos(_vibPhase * 2.1f) * vibAmp * 0.45f;
                    }
                }
                ChaseProxy.position = proxyPos;
                float targetYaw = Car.transform.eulerAngles.y;
                if (Car.ForwardSpeedMs > 8f)
                {
                    Vector3 flatVel = Car.GetComponent<Rigidbody>().linearVelocity;
                    flatVel.y = 0f;
                    if (flatVel.sqrMagnitude > 4f)
                    {
                        float velYaw = Mathf.Atan2(flatVel.x, flatVel.z) * Mathf.Rad2Deg;
                        targetYaw = Mathf.LerpAngle(targetYaw, velYaw, 0.35f);
                    }
                }
                _proxyYaw = Mathf.LerpAngle(_proxyYaw, targetYaw, Time.deltaTime * YawDamping);
                ChaseProxy.rotation = Quaternion.Euler(0f, _proxyYaw, 0f);
            }

            // Speed, DRS & Drift-Boost coupled FOV + dynamic cornering camera feel (NO motion blur)
            float speedT = Mathf.Clamp01(Car.SpeedKmh / 225f);
            if (ChaseCam != null)
            {
                float drsBonus = Car.IsDrsActive ? 3.5f : 0f;
                float boostBonus = Car.DriftBoostTimer > 0f ? 4.5f : 0f;
                float targetFov = Mathf.Lerp(BaseChaseFov, MaxChaseFov, speedT) + drsBonus + boostBonus;
                var lens = ChaseCam.Lens;
                lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, targetFov, Time.deltaTime * 6f);
                float targetDutch = -Car.SteerInput * 1.6f * Mathf.Clamp01(Car.SpeedKmh / 100f);
                lens.Dutch = Mathf.Lerp(lens.Dutch, targetDutch, Time.deltaTime * 6f);
                ChaseCam.Lens = lens;
            }

            if (_chaseFollow != null)
            {
                float targetZ = Car.BrakeInput ? -6.15f : (Car.ThrottleInput > 0.1f ? -7.1f : -6.5f);
                if (Car.DriftBoostTimer > 0f) targetZ -= 0.35f;
                Vector3 off = _chaseFollow.FollowOffset;
                off.z = Mathf.Lerp(off.z, targetZ, Time.deltaTime * 5f);
                _chaseFollow.FollowOffset = off;
            }

            if (_chaseAim != null)
            {
                float lookX = (Car.IsDrifting ? Car.DriftDirection : Car.SteerInput) * 0.95f * Mathf.Clamp01(Car.SpeedKmh / 80f);
                Vector3 toff = _chaseAim.TargetOffset;
                toff.x = Mathf.Lerp(toff.x, lookX, Time.deltaTime * 5f);
                _chaseAim.TargetOffset = toff;
            }

            // Speed-coupled subtle chromatic aberration punch (never motion blur!)
            if (_chromatic != null)
            {
                float drsBonus = (Car.IsDrsActive || Car.DriftBoostTimer > 0f) ? 0.03f : 0f;
                float targetCa = Mathf.Clamp(speedT * 0.11f + drsBonus, 0f, 0.14f);
                _chromatic.intensity.Override(Mathf.Lerp(_chromatic.intensity.value, targetCa, Time.deltaTime * 8f));
            }
        }

        public void CycleCamera()
        {
            ApplyMode((ActiveModeIndex + 1) % 3);
        }

        public void ApplyMode(int modeIndex)
        {
            ActiveModeIndex = Mathf.Clamp(modeIndex, 0, 2);
            if (ChaseCam != null) ChaseCam.Priority = ActiveModeIndex == 0 ? 20 : 10;
            if (TCam != null) TCam.Priority = ActiveModeIndex == 1 ? 20 : 10;
            if (NoseCam != null) NoseCam.Priority = ActiveModeIndex == 2 ? 20 : 10;
        }
    }
}
