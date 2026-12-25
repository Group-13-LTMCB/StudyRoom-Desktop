using System;
using CozyFocus.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CozyFocus.Gameplay
{
    public enum DoorTraverseResult
    {
        Allowed,
        BlockedNoSession,
        BlockedCooldown,
        BlockedTransitioning,
        BlockedInvalidTarget
    }

    /// <summary>
    /// Trigger doorway that transitions the player between DormRoom and LibraryRoom.
    /// Enforces PRD §3.2: entering LibraryRoom requires an active focus session.
    /// Active FocusSessionManager state persists automatically via DontDestroyOnLoad.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DoorTeleporter : MonoBehaviour
    {
        [Header("Destination")]
        [SerializeField] private string targetSceneName = "LibraryRoom";
        [SerializeField] private string targetSpawnId = "from_dorm";

        [Header("Access Rule (PRD §3.2)")]
        [SerializeField] private bool requireActiveFocusSession = true;
        [SerializeField] private string lockedMessage = "Hãy bắt đầu một phiên học trước khi vào Thư viện!";

        [Header("Safety")]
        [SerializeField, Min(0f)] private float retriggerCooldown = 1.2f;
        [SerializeField, Min(0.5f)] private float toastDurationSeconds = 3.0f;

        /// <summary>Raised when a player hits a locked door (passes the user-facing message).</summary>
        public static event Action<string> OnDoorBlocked;

        private float _sceneLoadedTime;
        private bool _isTransitioning;
        private float _lastBlockedToastTime = -10f;

        // Lightweight runtime toast (UI Toolkit) so locked-door feedback works out of the box
        private GameObject _toastHost;
        private Label _toastLabel;
        private float _toastHideAt;

        public string TargetSceneName => targetSceneName;
        public string TargetSpawnId => targetSpawnId;
        public bool RequireActiveFocusSession => requireActiveFocusSession;

        private void Awake()
        {
            var col = GetComponent<Collider>();
            if (col != null)
                col.isTrigger = true;
        }

        private void OnEnable()
        {
            _sceneLoadedTime = Time.unscaledTime;
            _isTransitioning = false;
        }

        private void Update()
        {
            if (_toastHost != null && _toastHost.activeSelf && Time.unscaledTime >= _toastHideAt)
            {
                _toastHost.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (_toastHost != null)
                Destroy(_toastHost);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null)
                return;

            var player = other.GetComponentInParent<ClickToMoveController>();
            if (player == null && !other.CompareTag("Player"))
                return;

            bool hasActiveSession = FocusSessionManager.Instance != null
                                    && FocusSessionManager.Instance.IsSessionActive;
            float elapsed = Time.unscaledTime - _sceneLoadedTime;

            DoorTraverseResult result = CanTraverse(
                targetSceneName,
                requireActiveFocusSession,
                hasActiveSession,
                _isTransitioning,
                elapsed,
                retriggerCooldown);

            if (result == DoorTraverseResult.BlockedNoSession)
            {
                if (Time.unscaledTime - _lastBlockedToastTime >= 1.0f)
                {
                    _lastBlockedToastTime = Time.unscaledTime;
                    Debug.Log($"[DoorTeleporter] Blocked: {lockedMessage}");
                    OnDoorBlocked?.Invoke(lockedMessage);
                    ShowLockedToast(lockedMessage);
                }
                return;
            }

            if (result != DoorTraverseResult.Allowed)
                return;

            _isTransitioning = true;
            if (player != null)
                player.SetInputLocked(true);

            SpawnPoint.SetPendingSpawn(targetSpawnId);
            Debug.Log($"[DoorTeleporter] Loading scene '{targetSceneName}' (spawnId='{targetSpawnId}').");
            SceneManager.LoadSceneAsync(targetSceneName.Trim());
        }

        /// <summary>
        /// Pure rule evaluation for whether a door transition is allowed.
        /// </summary>
        public static DoorTraverseResult CanTraverse(
            string targetScene,
            bool requireActiveSession,
            bool isSessionActive,
            bool isTransitioning,
            float timeSinceSceneLoad,
            float cooldown)
        {
            if (isTransitioning)
                return DoorTraverseResult.BlockedTransitioning;

            if (string.IsNullOrWhiteSpace(targetScene))
                return DoorTraverseResult.BlockedInvalidTarget;

            if (timeSinceSceneLoad < cooldown)
                return DoorTraverseResult.BlockedCooldown;

            if (requireActiveSession && !isSessionActive)
                return DoorTraverseResult.BlockedNoSession;

            return DoorTraverseResult.Allowed;
        }

        private void ShowLockedToast(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            EnsureToastUi();
            if (_toastLabel != null)
                _toastLabel.text = message;

            if (_toastHost != null)
                _toastHost.SetActive(true);

            _toastHideAt = Time.unscaledTime + toastDurationSeconds;
        }

        private void EnsureToastUi()
        {
            if (_toastHost != null)
                return;

            var existingDoc = FindFirstObjectByType<UIDocument>();
            if (existingDoc == null || existingDoc.panelSettings == null)
                return;

            _toastHost = new GameObject("DoorLockedToast_UI");
            var doc = _toastHost.AddComponent<UIDocument>();
            doc.panelSettings = existingDoc.panelSettings;
            doc.sortingOrder = 450;

            VisualElement root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.right = 0;
            root.style.top = 28;
            root.style.alignItems = Align.Center;

            var pill = new VisualElement();
            pill.pickingMode = PickingMode.Ignore;
            pill.style.backgroundColor = new Color(0.24f, 0.16f, 0.12f, 0.94f);
            pill.style.paddingLeft = 20;
            pill.style.paddingRight = 20;
            pill.style.paddingTop = 10;
            pill.style.paddingBottom = 10;
            pill.style.borderTopLeftRadius = 16;
            pill.style.borderTopRightRadius = 16;
            pill.style.borderBottomLeftRadius = 16;
            pill.style.borderBottomRightRadius = 16;
            pill.style.borderBottomWidth = 2;
            pill.style.borderBottomColor = new Color(0.95f, 0.72f, 0.36f, 1f);

            _toastLabel = new Label();
            _toastLabel.pickingMode = PickingMode.Ignore;
            _toastLabel.style.color = new Color(1f, 0.97f, 0.90f, 1f);
            _toastLabel.style.fontSize = 15;
            _toastLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _toastLabel.style.unityTextAlign = TextAnchor.MiddleCenter;

            pill.Add(_toastLabel);
            root.Add(pill);
            _toastHost.SetActive(false);
        }
    }
}
