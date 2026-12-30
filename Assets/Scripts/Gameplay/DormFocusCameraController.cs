using System;
using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Smoothly blends the Main Camera between Free-Roam Follow mode and an intimate
    /// Focus Camera framing the study desk, chibi student, and window.
    /// Automatically zooms in when the player sits at the desk and zooms back out on stand-up.
    /// </summary>
    public class DormFocusCameraController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private CameraFollow cameraFollow;
        [SerializeField] private ClickToMoveController playerController;

        [Header("Focus Framing (Study Desk + Window)")]
        [SerializeField] private Vector3 focusPosition = new Vector3(-1.35f, 2.25f, -0.35f);
        [SerializeField] private Vector3 focusLookTarget = new Vector3(0.68f, 1.02f, 2.35f);
        [SerializeField] private float focusFov = 34f;
        [SerializeField] private float roamFov = 32f;

        [Header("Transition")]
        [SerializeField, Min(0.1f)] private float blendSpeed = 4.5f;
        [SerializeField] private bool autoFocusOnSit = true;

        public bool IsFocusMode { get; private set; }
        public event Action<bool> OnFocusModeChanged;

        private bool _returningToRoam;
        private bool _lastSeatedState;
        private Vector3 _savedRoamPos;
        private Quaternion _savedRoamRot;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (cameraFollow == null && targetCamera != null)
                cameraFollow = targetCamera.GetComponent<CameraFollow>();
            if (playerController == null)
                playerController = FindFirstObjectByType<ClickToMoveController>();
        }

        private void OnEnable()
        {
            if (playerController != null)
            {
                playerController.OnSeatClicked += HandleSeatClicked;
                _lastSeatedState = playerController.IsSeated;
            }
        }

        private void OnDisable()
        {
            if (playerController != null)
                playerController.OnSeatClicked -= HandleSeatClicked;

            IsFocusMode = false;
            _returningToRoam = false;
            if (cameraFollow != null)
                cameraFollow.SetFollowEnabled(true);
        }

        private void LateUpdate()
        {
            if (targetCamera == null) return;

            if (autoFocusOnSit && playerController != null)
            {
                bool seated = playerController.IsSeated;
                if (seated != _lastSeatedState)
                {
                    _lastSeatedState = seated;
                    if (seated && !IsFocusMode)
                        SetFocusMode(true);
                    else if (!seated && IsFocusMode)
                        SetFocusMode(false);
                }
            }

            float t = 1f - Mathf.Exp(-blendSpeed * Time.deltaTime);

            if (IsFocusMode)
            {
                Quaternion targetRot = Quaternion.LookRotation((focusLookTarget - focusPosition).normalized, Vector3.up);
                targetCamera.transform.position = Vector3.Lerp(targetCamera.transform.position, focusPosition, t);
                targetCamera.transform.rotation = Quaternion.Slerp(targetCamera.transform.rotation, targetRot, t);
                targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, focusFov, t);
            }
            else if (_returningToRoam)
            {
                targetCamera.transform.position = Vector3.Lerp(targetCamera.transform.position, _savedRoamPos, t);
                targetCamera.transform.rotation = Quaternion.Slerp(targetCamera.transform.rotation, _savedRoamRot, t);
                targetCamera.fieldOfView = Mathf.Lerp(targetCamera.fieldOfView, roamFov, t);

                bool closePos = Vector3.SqrMagnitude(targetCamera.transform.position - _savedRoamPos) < 0.0025f;
                bool closeRot = Quaternion.Angle(targetCamera.transform.rotation, _savedRoamRot) < 0.6f;
                if (closePos && closeRot)
                {
                    targetCamera.fieldOfView = roamFov;
                    _returningToRoam = false;
                    if (cameraFollow != null)
                        cameraFollow.SetFollowEnabled(true);
                }
            }
        }

        private void HandleSeatClicked()
        {
            if (autoFocusOnSit)
                SetFocusMode(true);
        }

        public void ToggleFocusMode()
        {
            SetFocusMode(!IsFocusMode);
        }

        public void SetFocusMode(bool active)
        {
            if (IsFocusMode == active) return;

            if (active)
            {
                if (targetCamera != null)
                {
                    _savedRoamPos = targetCamera.transform.position;
                    _savedRoamRot = targetCamera.transform.rotation;
                }
                _returningToRoam = false;
                if (cameraFollow != null)
                    cameraFollow.SetFollowEnabled(false);
            }
            else
            {
                if (targetCamera != null)
                {
                    _returningToRoam = true;
                }
                else
                {
                    _returningToRoam = false;
                    if (cameraFollow != null)
                        cameraFollow.SetFollowEnabled(true);
                }
            }

            IsFocusMode = active;
            OnFocusModeChanged?.Invoke(IsFocusMode);
        }
    }
}
