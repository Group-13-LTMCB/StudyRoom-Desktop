using System;
using CozyFocus.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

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

        /// <summary>Raised when a player hits a locked door (passes the user-facing message).</summary>
        public static event Action<string> OnDoorBlocked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            OnDoorBlocked = null;
        }

        private float _sceneLoadedTime;
        private bool _isTransitioning;
        private float _lastBlockedToastTime = -10f;
        private ClickToMoveController _lockedPlayer;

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

        private void OnDisable()
        {
            _isTransitioning = false;
            if (_lockedPlayer != null)
            {
                _lockedPlayer.SetInputLocked(this, false);
                _lockedPlayer = null;
            }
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
                }
                return;
            }

            if (result != DoorTraverseResult.Allowed)
                return;

            string sceneName = targetSceneName.Trim();
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning($"[DoorTeleporter] Target scene '{sceneName}' cannot be loaded.");
                return;
            }

            _isTransitioning = true;
            if (player != null)
            {
                _lockedPlayer = player;
                player.SetInputLocked(this, true);
            }

            SpawnPoint.SetPendingSpawn(targetSpawnId);
            Debug.Log($"[DoorTeleporter] Loading scene '{sceneName}' (spawnId='{targetSpawnId}').");
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName);
            if (loadOp == null)
            {
                _isTransitioning = false;
                if (_lockedPlayer != null)
                {
                    _lockedPlayer.SetInputLocked(this, false);
                    _lockedPlayer = null;
                }
                SpawnPoint.ClearPendingSpawn();
            }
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
    }
}
