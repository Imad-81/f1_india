using F1India.Vehicle;
using UnityEngine;

namespace F1India.Hazards
{
    /// <summary>
    /// Lightweight destructible roadside prop (traffic cones, bollards, chai crates).
    /// Cruises cheaply as a kinematic Rigidbody; launches spinning dynamically when clipped
    /// by the F1 car or crashed traffic, then cleanly resets once >8s elapsed or far away.
    /// </summary>
    public class DestructibleProp : MonoBehaviour
    {
        public string PropKind = "TrafficCone";
        public float ResetDelay = 8.0f;
        public float ResetDistance = 150f;
        public bool IsKnocked { get; private set; }

        private Rigidbody _rb;
        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot;
        private float _knockedTimer;
        private F1CarController _car;
        private bool _captured;

        private void Awake()
        {
            CaptureBase();
        }

        public void CaptureBase()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb == null) _rb = gameObject.AddComponent<Rigidbody>();
            _rb.mass = PropKind == "ChaiCrate" ? 18f : 6f;
            _rb.linearDamping = 0.45f;
            _rb.angularDamping = 0.85f;
            _rb.useGravity = false;
            _rb.isKinematic = true;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            _baseLocalPos = transform.localPosition;
            _baseLocalRot = transform.localRotation;
            _captured = true;
        }

        public void RebaseHere()
        {
            _baseLocalPos = transform.localPosition;
            _baseLocalRot = transform.localRotation;
            ResetProp();
        }

        private void FixedUpdate()
        {
            if (!IsKnocked) return;
            _knockedTimer += Time.fixedDeltaTime;
            if (_car == null) _car = FindAnyObjectByType<F1CarController>();
            bool tooFar = _car != null && (transform.position - _car.transform.position).sqrMagnitude > ResetDistance * ResetDistance;
            if (_knockedTimer >= ResetDelay || tooFar || transform.position.y < -15f)
                ResetProp();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (IsKnocked || collision.collider == null) return;
            var f1 = collision.collider.GetComponentInParent<F1CarController>();
            var cv = collision.collider.GetComponentInParent<CrashableVehicle>();
            if (f1 == null && (cv == null || !cv.IsCrashed)) return;

            Vector3 hitVel = f1 != null ? f1.GetComponent<Rigidbody>().linearVelocity
                           : (cv != null && cv.Rb != null ? cv.Rb.linearVelocity : collision.relativeVelocity);
            float spd = Mathf.Max(hitVel.magnitude, collision.relativeVelocity.magnitude);
            if (spd < 2.2f) return;

            Launch(hitVel, spd);
        }

        public void Launch(Vector3 hitVelocity, float speed)
        {
            if (!_captured) CaptureBase();
            IsKnocked = true;
            _knockedTimer = 0f;
            if (_rb == null) return;

            _rb.isKinematic = false;
            _rb.useGravity = true;
            _rb.collisionDetectionMode = CollisionDetectionMode.Discrete;

            Vector3 horiz = new Vector3(hitVelocity.x, 0f, hitVelocity.z);
            if (horiz.sqrMagnitude < 1f) horiz = transform.forward;
            horiz.Normalize();
            Vector3 sideJitter = new Vector3(-horiz.z, 0f, horiz.x) * Random.Range(-0.45f, 0.45f);
            float launchSpd = Mathf.Clamp(speed * 1.15f, 6f, 34f);
            _rb.linearVelocity = (horiz + sideJitter).normalized * launchSpd + Vector3.up * Mathf.Clamp(speed * 0.24f, 2.2f, 8.5f);
            _rb.angularVelocity = new Vector3(Random.Range(-11f, 11f), Random.Range(-9f, 9f), Random.Range(-11f, 11f));
        }

        public void ResetProp()
        {
            IsKnocked = false;
            _knockedTimer = 0f;
            if (_rb != null)
            {
                if (!_rb.isKinematic)
                {
                    _rb.linearVelocity = Vector3.zero;
                    _rb.angularVelocity = Vector3.zero;
                }
                _rb.useGravity = false;
                _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                _rb.isKinematic = true;
            }
            if (_captured)
            {
                transform.localPosition = _baseLocalPos;
                transform.localRotation = _baseLocalRot;
            }
        }
    }
}
