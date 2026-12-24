using F1India.Vehicle;
using UnityEngine;

namespace F1India.Track
{
    /// <summary>
    /// Trigger zone mounted beneath Hyd_Prop_BoostArch gantries inside Hyderabad City.
    /// Grants an instant F1 DRS/ERS speed surge and toast when driven through.
    /// </summary>
    public class HyderabadBoostGate : MonoBehaviour
    {
        public float BoostDeltaMs = 20f;
        public float CooldownSec = 2.5f;
        public string ToastMessage = "HYDERABAD DRS BOOST!";

        private float _lastTriggerTime = -99f;

        private void OnTriggerEnter(Collider other)
        {
            if (Time.time - _lastTriggerTime < CooldownSec) return;
            var car = other.GetComponentInParent<F1CarController>();
            if (car == null) return;
            _lastTriggerTime = Time.time;
            car.ApplyBoost(BoostDeltaMs, ToastMessage);
        }
    }
}
