#nullable enable
using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Hiển thị avatar ngồi sẵn của sinh viên khác tại một ghế Thư viện (pooled, không Instantiate/Destroy liên tục).
    /// Tái sử dụng <see cref="SeatedPoseController"/> (alwaysSeated = true) và bảng tên World-Space hướng về camera.
    /// </summary>
    public sealed class RemoteSeatOccupant : MonoBehaviour
    {
        [SerializeField] private Transform? avatarRoot;
        [SerializeField] private TextMesh? nameplateText;
        [SerializeField] private Transform? nameplatePivot;
        [SerializeField] private float appearDuration = 0.25f;

        public string CurrentUserId { get; private set; } = string.Empty;
        public string CurrentStudentName { get; private set; } = string.Empty;
        public bool IsShowing { get; private set; }

        private Vector3 _baseScale = Vector3.one;
        private float _animTimer;
        private bool _animatingIn;
        private Camera? _cachedMainCamera;
        private Vector3 _lastCameraPos = new Vector3(float.NaN, float.NaN, float.NaN);

        private void Awake()
        {
            if (avatarRoot != null)
                _baseScale = avatarRoot.localScale;
        }

        public void ConfigureRuntimeParts(Transform avatar, Transform nameplateHolder, TextMesh label)
        {
            avatarRoot = avatar;
            nameplatePivot = nameplateHolder;
            nameplateText = label;
            _baseScale = avatar != null ? avatar.localScale : Vector3.one;
        }

        public void Show(Vector3 sitPosition, float facingYaw, string userId, string studentName)
        {
            transform.position = sitPosition;
            transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);

            CurrentUserId = userId ?? string.Empty;
            CurrentStudentName = string.IsNullOrWhiteSpace(studentName) ? "Sinh viên" : studentName.Trim();

            if (nameplateText != null)
                nameplateText.text = CurrentStudentName;

            if (!IsShowing)
            {
                IsShowing = true;
                gameObject.SetActive(true);
                _animTimer = 0f;
                _animatingIn = true;
                _lastCameraPos = new Vector3(float.NaN, float.NaN, float.NaN);
                if (avatarRoot != null)
                    avatarRoot.localScale = _baseScale * 0.88f;
            }
        }

        public void Hide()
        {
            IsShowing = false;
            _animatingIn = false;
            CurrentUserId = string.Empty;
            CurrentStudentName = string.Empty;
            gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (!IsShowing) return;

            if (_animatingIn && avatarRoot != null)
            {
                _animTimer += Time.deltaTime;
                float t = appearDuration > 0.001f ? Mathf.Clamp01(_animTimer / appearDuration) : 1f;
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                avatarRoot.localScale = Vector3.Lerp(_baseScale * 0.88f, _baseScale, eased);
                if (t >= 1f) _animatingIn = false;
            }

            if (nameplatePivot != null)
            {
                if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
                    _cachedMainCamera = Camera.main;

                if (_cachedMainCamera != null)
                {
                    Vector3 camPos = _cachedMainCamera.transform.position;
                    if (float.IsNaN(_lastCameraPos.x) || (camPos - _lastCameraPos).sqrMagnitude > 0.0004f)
                    {
                        _lastCameraPos = camPos;
                        Vector3 toCam = nameplatePivot.position - camPos;
                        toCam.y = 0f;
                        if (toCam.sqrMagnitude > 0.0001f)
                            nameplatePivot.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                    }
                }
            }
        }
    }
}
