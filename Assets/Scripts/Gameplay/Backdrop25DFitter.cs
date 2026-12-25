using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Keeps a 2.5D pre-rendered 16:9 room backdrop completely uncropped on narrower aspect ratios
    /// (such as 16:10 or 4:3) while preserving 100% mathematical raycast/projection alignment
    /// between the 3D world-space background quad, NavMesh floor, DepthMasks, and 3D characters.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public class Backdrop25DFitter : MonoBehaviour
    {
        [SerializeField, Range(5f, 80f)] private float baseVerticalFov16x9 = 20f;
        [SerializeField] private float referenceAspect = 16f / 9f;

        private Camera _cam;
        private float _lastAspect = -1f;

        public float BaseVerticalFov16x9 => baseVerticalFov16x9;

        private void OnEnable()
        {
            _cam = GetComponent<Camera>();
            _lastAspect = -1f;
            ApplyAspectFit();
        }

        private void LateUpdate()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null) return;

            if (Mathf.Abs(_cam.aspect - _lastAspect) > 0.0005f)
            {
                ApplyAspectFit();
            }
        }

        private void ApplyAspectFit()
        {
            if (_cam == null || _cam.aspect <= 0.01f)
                return;

            _lastAspect = _cam.aspect;
            _cam.fieldOfView = ComputeFittedVerticalFov(baseVerticalFov16x9, referenceAspect, _cam.aspect);
        }

        /// <summary>
        /// Pure FOV calculation: at 16:9 or wider, returns baseFov; on narrower screens (e.g. 16:10),
        /// expands vertical FOV so horizontal FOV always covers the full 16:9 room plate.
        /// </summary>
        public static float ComputeFittedVerticalFov(float baseFovDeg, float refAspect, float currentAspect)
        {
            if (currentAspect <= 0.01f || currentAspect >= refAspect)
                return baseFovDeg;

            float halfRad = baseFovDeg * 0.5f * Mathf.Deg2Rad;
            float fittedHalfRad = Mathf.Atan(Mathf.Tan(halfRad) * (refAspect / currentAspect));
            return Mathf.Clamp(fittedHalfRad * 2f * Mathf.Rad2Deg, 5f, 110f);
        }
    }
}
