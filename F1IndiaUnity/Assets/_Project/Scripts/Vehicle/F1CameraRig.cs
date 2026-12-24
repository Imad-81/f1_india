using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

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
            ApplyMode(0);
        }

        private void LateUpdate()
        {
            if (Car == null) return;

            var kb = Keyboard.current;
            if (kb != null && kb.cKey.wasPressedThisFrame)
                CycleCamera();

            // Smooth yaw-damped follow proxy so slides/drifts look cinematic and never whip abruptly
            if (ChaseProxy != null)
            {
                ChaseProxy.position = Car.transform.position;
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

            // Speed & DRS coupled FOV punch
            if (ChaseCam != null)
            {
                float speedT = Mathf.Clamp01(Car.SpeedKmh / 320f);
                float drsBonus = Car.IsDrsActive ? 3.5f : 0f;
                float targetFov = Mathf.Lerp(BaseChaseFov, MaxChaseFov, speedT) + drsBonus;
                var lens = ChaseCam.Lens;
                lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, targetFov, Time.deltaTime * 6f);
                ChaseCam.Lens = lens;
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
