using F1India.Vehicle;
using UnityEngine;

/// <summary>
/// Helper entry points for automated Play-Mode physics, camera, audio & surface verification.
/// </summary>
public static class VerifyF1Drive
{
    public static string CheckState()
    {
        var car = Object.FindFirstObjectByType<F1CarController>();
        if (car == null) return "ERROR: No F1CarController in scene.";
        var audio = car.GetComponent<F1AudioSynth>();
        var rig = Object.FindFirstObjectByType<F1CameraRig>();
        var cam = Camera.main;
        float camDist = (cam != null && car != null) ? Vector3.Distance(cam.transform.position, car.transform.position) : -1f;
        return $"Pos=({car.transform.position.x:F1},{car.transform.position.y:F2},{car.transform.position.z:F1}) " +
               $"UpY={car.transform.up.y:F2} Grounded={car.GroundedWheelCount}/4 " +
               $"Speed={car.SpeedKmh:F1}km/h Gear={car.CurrentGear} RPM={car.Rpm:F0} " +
               $"DRS={car.IsDrsActive} Surface={car.CurrentSurface} Zone='{car.CurrentZone}' " +
               $"EngineAudio={(audio != null && audio.EngineIsPlaying)} Cam={(rig != null ? rig.ActiveModeName : "none")} CamDist={camDist:F2}m";
    }

    public static string Drive(float throttle, float steer, bool brake, bool handbrake, bool drs)
    {
        var car = Object.FindFirstObjectByType<F1CarController>();
        if (car == null) return "ERROR: No F1CarController.";
        car.SetSyntheticInput(true, throttle, steer, brake, handbrake, drs);
        return $"Synthetic input set: T={throttle} S={steer} B={brake} HB={handbrake} DRS={drs}";
    }

    public static string StopSynthetic()
    {
        var car = Object.FindFirstObjectByType<F1CarController>();
        if (car == null) return "ERROR";
        car.SetSyntheticInput(false, 0f, 0f, false, false, false);
        return "Synthetic input cleared.";
    }

    public static string SetCamMode(int mode)
    {
        var rig = Object.FindFirstObjectByType<F1CameraRig>();
        if (rig == null) return "ERROR: No F1CameraRig.";
        rig.ApplyMode(mode);
        return $"Camera mode -> {rig.ActiveModeName}";
    }

    public static string Warp(float x, float y, float z, float yaw, string toast)
    {
        var car = Object.FindFirstObjectByType<F1CarController>();
        if (car == null) return "ERROR";
        car.WarpTo(new Vector3(x, y, z), yaw, toast);
        return $"Warped to ({x},{y},{z}) yaw={yaw}";
    }

    public static string StaticCloseupCamera()
    {
        var car = Object.FindFirstObjectByType<F1CarController>();
        var cam = Camera.main;
        if (car == null || cam == null) return "ERROR";
        Vector3 frontRight = car.transform.position + car.transform.forward * 4.8f + car.transform.right * 3.8f + Vector3.up * 1.9f;
        cam.transform.position = frontRight;
        cam.transform.LookAt(car.transform.position + Vector3.up * 0.55f);
        cam.fieldOfView = 45f;
        return "Closeup positioned.";
    }
}
