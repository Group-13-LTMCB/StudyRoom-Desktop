using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Animal Crossing style top-down camera with fixed pitch (~50°) and smooth damping follow.
    /// Supports optional XZ room bounds clamping and pausing follow during focus/cutscene modes.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10)]
    public class CameraFollow : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private Transform target;
        [SerializeField] private bool autoFindPlayer = true;

        [Header("Angle & Offset (Animal Crossing Top-Down)")]
        [SerializeField, Range(35f, 70f)] private float pitchAngle = 50f;
        [SerializeField] private float yawAngle = 0f;
        [SerializeField] private Vector3 offset = new Vector3(0f, 11.5f, -9.5f);

        [Header("Smoothing")]
        [SerializeField, Min(0.01f)] private float smoothTime = 0.22f;
        [SerializeField] private float maxFollowSpeed = 30f;

        [Header("Room Bounds (Optional)")]
        [SerializeField] private bool useBounds = false;
        [SerializeField] private Vector2 boundsMinXZ = new Vector2(-12f, -12f);
        [SerializeField] private Vector2 boundsMaxXZ = new Vector2(12f, 12f);

        private Vector3 _velocity;
        private bool _followEnabled = true;
        private Quaternion _cachedFixedRotation;
        private float _cachedPitch = float.NaN;
        private float _cachedYaw = float.NaN;

        public Transform Target => target;
        public bool FollowEnabled => _followEnabled;
        public float PitchAngle => pitchAngle;

        private void Start()
        {
            if (target == null && autoFindPlayer)
            {
                TryResolvePlayerTarget();
            }

            ApplyFixedRotation();
            SnapToTarget();
        }

        private void LateUpdate()
        {
            if (!_followEnabled)
                return;

            if (target == null)
            {
                if (autoFindPlayer)
                    TryResolvePlayerTarget();
                if (target == null)
                    return;
            }

            Vector3 desired = ComputeDesiredPosition(
                target.position, offset, useBounds, boundsMinXZ, boundsMaxXZ);

            transform.position = Vector3.SmoothDamp(
                transform.position,
                desired,
                ref _velocity,
                smoothTime,
                maxFollowSpeed,
                Time.deltaTime);

            ApplyFixedRotation();
        }

        /// <summary>
        /// Enables or pauses smooth follow (e.g. while a study camera transition controls the camera).
        /// </summary>
        public void SetFollowEnabled(bool enabled)
        {
            _followEnabled = enabled;
            if (enabled)
                _velocity = Vector3.zero;
        }

        /// <summary>
        /// Assigns a new follow target and optionally snaps immediately without damping.
        /// </summary>
        public void SetTarget(Transform newTarget, bool snapImmediately = false)
        {
            target = newTarget;
            _velocity = Vector3.zero;
            if (snapImmediately)
                SnapToTarget();
        }

        /// <summary>
        /// Immediately teleports the camera to its desired offset position and fixed angle.
        /// </summary>
        public void SnapToTarget()
        {
            ApplyFixedRotation();
            if (target == null)
                return;

            _velocity = Vector3.zero;
            transform.position = ComputeDesiredPosition(
                target.position, offset, useBounds, boundsMinXZ, boundsMaxXZ);
        }

        /// <summary>
        /// Pure calculation of the desired camera position with optional XZ room clamping.
        /// </summary>
        public static Vector3 ComputeDesiredPosition(
            Vector3 targetPosition,
            Vector3 offset,
            bool useBounds,
            Vector2 boundsMinXZ,
            Vector2 boundsMaxXZ)
        {
            Vector3 desired = targetPosition + offset;
            if (!useBounds)
                return desired;

            float minX = Mathf.Min(boundsMinXZ.x, boundsMaxXZ.x);
            float maxX = Mathf.Max(boundsMinXZ.x, boundsMaxXZ.x);
            float minZ = Mathf.Min(boundsMinXZ.y, boundsMaxXZ.y);
            float maxZ = Mathf.Max(boundsMinXZ.y, boundsMaxXZ.y);

            desired.x = Mathf.Clamp(desired.x, minX, maxX);
            desired.z = Mathf.Clamp(desired.z, minZ, maxZ);
            return desired;
        }

        /// <summary>
        /// Pure calculation of the fixed top-down orientation (no roll).
        /// </summary>
        public static Quaternion ComputeFixedRotation(float pitchDegrees, float yawDegrees)
        {
            return Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
        }

        private void ApplyFixedRotation()
        {
            if (pitchAngle != _cachedPitch || yawAngle != _cachedYaw)
            {
                _cachedPitch = pitchAngle;
                _cachedYaw = yawAngle;
                _cachedFixedRotation = ComputeFixedRotation(pitchAngle, yawAngle);
            }

            transform.rotation = _cachedFixedRotation;
        }

        private void TryResolvePlayerTarget()
        {
            var controller = FindFirstObjectByType<ClickToMoveController>();
            if (controller != null)
            {
                target = controller.transform;
                return;
            }

            GameObject tagged = GameObject.FindWithTag("Player");
            if (tagged != null)
                target = tagged.transform;
        }
    }
}
