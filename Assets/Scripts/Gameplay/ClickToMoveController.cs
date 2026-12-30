using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Controls click-to-move navigation around the camp area using NavMeshAgent and Unity's New Input System.
    /// Automatically transitions between seated study pose at the desk and walking around the camp.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [DefaultExecutionOrder(-50)]
    public class ClickToMoveController : MonoBehaviour
    {
        [Header("Character States")]
        [SerializeField] private GameObject seatedVisual;
        [SerializeField] private GameObject emptyChairVisual;
        [SerializeField] private GameObject standingVisual;
        [SerializeField] private Transform deskTarget;
        [SerializeField] private Vector3 seatedPosition = new Vector3(-0.05f, 0f, -2.38f);
        [SerializeField] private Vector3 standUpPosition = new Vector3(-0.80f, 0f, -2.38f);
        [SerializeField] private float seatedFacingYaw = 0f;
        [SerializeField] private bool startSeated = true;

        [Header("Locomotion & Feel")]
        [SerializeField] private float moveSpeed = 2.4f;
        [SerializeField] private float turnSpeed = 12f;
        [SerializeField] private float arrivalThreshold = 0.14f;
        [SerializeField] private float navSampleRadius = 1.4f;
        [SerializeField] private float hopBobHeight = 0.035f;
        [SerializeField] private float hopBobFrequency = 10f;
        [SerializeField] private float swayTiltAngle = 3.5f;

        [Header("Study & Visual Hooks")]
        [SerializeField] private Renderer headRenderer;
        [SerializeField] private Material casualFaceMaterial;
        [SerializeField] private Material studyFaceMaterial;
        [SerializeField] private GameObject handPencilVisual;
        [SerializeField] private GameObject deskNotebookVisual;

        [Header("Feedback & Events")]
        [SerializeField] private ClickMarkerEffect clickMarker;
        [SerializeField] private LayerMask raycastMask = ~0;
        [SerializeField] private UnityEvent<bool> onSeatedStateChanged;
        [SerializeField] private UnityEvent<bool> onStandingStateChanged;

        private NavMeshAgent _agent;
        private Animator _animator;
        private bool _isSeated = true;
        private bool _returningToSit;
        private bool _hasActiveDestination;
        private bool _isStudying;
        private readonly HashSet<object> _inputLockOwners = new HashSet<object>();
        private static readonly object DefaultLockOwner = new object();
        private int _suppressedClickFrame = -1;
        private int? _pendingSeatId;
        private System.Action _onSeatedCallback;
        private Vector3 _standingVisualBaseLocalPos;
        private float _bobTimer;

        private static readonly int HashIsSeated = Animator.StringToHash("IsSeated");
        private static readonly int HashIsStudying = Animator.StringToHash("IsStudying");
        private static readonly int HashIsMoving = Animator.StringToHash("IsMoving");
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>(8);
        private UIDocument[] _cachedUiDocuments = System.Array.Empty<UIDocument>();
        private float _nextUiDocsRefreshTime;

        public bool IsSeated => _isSeated;
        public int? CurrentSeatId { get; private set; }
        public bool IsInputLocked
        {
            get
            {
                if (_inputLockOwners.Count > 0)
                    _inputLockOwners.RemoveWhere(o => o is Object uo && uo == null);
                return _inputLockOwners.Count > 0;
            }
        }

        /// <summary>Phát khi người chơi click vào ghế/bàn học (sau khi đã ngồi xuống).</summary>
        public event System.Action OnSeatClicked;

        /// <summary>Phát kèm seatId khi người chơi ngồi xuống một SeatHotspot cụ thể (dùng cho Task 4.1 Presence).</summary>
        public event System.Action<int> OnSeatIdClicked;

        /// <summary>Phát kèm seatId khi người chơi click ghế đã bị người khác chiếm (bị chặn bởi SeatCanClaimGuard).</summary>
        public event System.Action<int> OnSeatRejected;

        /// <summary>Hàm kiểm tra ghế có được phép ngồi không (gắn bởi LibraryPresencePlayerBridge).</summary>
        public System.Func<int, bool> SeatCanClaimGuard { get; set; }

        /// <summary>Phát khi người chơi rời khỏi ghế đang ngồi.</summary>
        public event System.Action OnSeatVacated;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _agent.speed = moveSpeed;
            _agent.angularSpeed = 0f;
            _agent.acceleration = 16f;
            _agent.stoppingDistance = arrivalThreshold * 0.5f;
            _agent.autoBraking = true;

            if (standingVisual != null)
            {
                _standingVisualBaseLocalPos = standingVisual.transform.localPosition;
                _animator = standingVisual.GetComponentInChildren<Animator>();
            }
        }

        private void Start()
        {
            if (SpawnPoint.HasPendingSpawn)
            {
                string pendingId = SpawnPoint.ConsumePendingSpawn();
                SpawnPoint spawn = SpawnPoint.FindBestMatch(pendingId);
                if (spawn != null)
                {
                    WarpToSpawn(spawn.transform.position, spawn.transform.eulerAngles.y);
                    return;
                }
            }

            ApplySeatedState(startSeated);
        }

        /// <summary>
        /// Places the character in standing state at a room SpawnPoint after scene transition.
        /// </summary>
        public void WarpToSpawn(Vector3 worldPos, float yaw)
        {
            _isSeated = false;
            _returningToSit = false;
            _onSeatedCallback = null;
            _hasActiveDestination = false;
            _pendingSeatId = null;
            CurrentSeatId = null;

            if (seatedVisual != null) seatedVisual.SetActive(false);
            if (emptyChairVisual != null) emptyChairVisual.SetActive(true);
            if (standingVisual != null) standingVisual.SetActive(true);

            Vector3 resolved = worldPos;
            if (NavMesh.SamplePosition(worldPos, out NavMeshHit hit, navSampleRadius, NavMesh.AllAreas))
                resolved = hit.position;

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.Warp(resolved);
                _agent.ResetPath();
            }
            else
            {
                transform.position = resolved;
            }

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            onSeatedStateChanged?.Invoke(false);
            onStandingStateChanged?.Invoke(true);
        }

        private void OnDisable()
        {
            CancelPendingNavigation();
        }

        private void Update()
        {
            HandlePointerInput();
            UpdateLocomotionAndAnimation();
        }

        private void HandlePointerInput()
        {
            if (IsInputLocked) return;
            if (_suppressedClickFrame == Time.frameCount) return;
            if (!TryGetPrimaryClickDown(out Vector2 screenPos)) return;
            if (screenPos.x < 0f || screenPos.x > Screen.width || screenPos.y < 0f || screenPos.y > Screen.height) return;
            if (IsPointerOverUI(screenPos)) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            Ray ray = cam.ScreenPointToRay(screenPos);
            if (!Physics.Raycast(ray, out RaycastHit hit, 120f, raycastMask, QueryTriggerInteraction.Ignore))
                return;

            // 0. Check CampusMapDoorHotspot (clicking the room door opens the Campus Map modal)
            CampusMapDoorHotspot doorHotspot = hit.collider != null ? hit.collider.GetComponentInParent<CampusMapDoorHotspot>() : null;
            if (doorHotspot != null)
            {
                doorHotspot.TriggerOpenMap();
                return;
            }

            // 1. Check dedicated SeatHotspot (2.5D / Library 20-seat layout)
            SeatHotspot seatHotspot = hit.collider != null ? hit.collider.GetComponentInParent<SeatHotspot>() : null;
            if (seatHotspot != null)
            {
                if (SeatCanClaimGuard != null && !SeatCanClaimGuard.Invoke(seatHotspot.SeatId))
                {
                    OnSeatRejected?.Invoke(seatHotspot.SeatId);
                    return;
                }

                int clickedId = seatHotspot.SeatId;
                if (_isSeated && CurrentSeatId == clickedId)
                {
                    OnSeatClicked?.Invoke();
                    return;
                }

                if (_isSeated && CurrentSeatId != clickedId)
                    StandUp();

                _pendingSeatId = clickedId;
                seatedPosition = seatHotspot.SitPosition;
                standUpPosition = seatHotspot.StandPosition;
                seatedFacingYaw = seatHotspot.SitFacingYaw;

                WalkBackAndSitThen(() =>
                {
                    OnSeatClicked?.Invoke();
                    OnSeatIdClicked?.Invoke(clickedId);
                });
                return;
            }

            // 2. Legacy single study desk or chair fallback
            bool clickedSeatArea = (deskTarget != null && (hit.transform == deskTarget || hit.transform.IsChildOf(deskTarget)))
                || (emptyChairVisual != null && (hit.transform == emptyChairVisual.transform || hit.transform.IsChildOf(emptyChairVisual.transform)));
            if (clickedSeatArea)
            {
                _pendingSeatId = null;
                WalkBackAndSitThen(() => OnSeatClicked?.Invoke());
                return;
            }

            if (NavMesh.SamplePosition(hit.point, out NavMeshHit navHit, navSampleRadius, NavMesh.AllAreas))
            {
                MoveToPoint(navHit.position);
            }
        }

        /// <summary>
        /// Commands the character to stand up if seated and walk to a world position on the NavMesh.
        /// </summary>
        public void MoveToPoint(Vector3 destination)
        {
            if (_isSeated)
                StandUp();

            _returningToSit = false;
            _onSeatedCallback = null;
            _pendingSeatId = null;

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _hasActiveDestination = true;
                _agent.isStopped = false;
                _agent.SetDestination(destination);
            }
            else
            {
                _hasActiveDestination = false;
            }

            if (clickMarker != null)
                clickMarker.ShowAt(destination);
        }

        /// <summary>
        /// UI button hook: stands up when seated, or walks back to sit at the desk when standing.
        /// </summary>
        public void ToggleSitOrStand()
        {
            if (_isSeated)
                StandUp();
            else
                WalkBackAndSit();
        }

        public void StandUp()
        {
            if (!_isSeated) return;
            bool hadSeat = CurrentSeatId.HasValue;
            CurrentSeatId = null;
            _pendingSeatId = null;

            Vector3 spawnPos = standUpPosition;
            if (NavMesh.SamplePosition(standUpPosition, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                spawnPos = hit.position;

            transform.position = spawnPos;
            transform.rotation = Quaternion.Euler(0f, seatedFacingYaw, 0f);
            ApplySeatedState(false);

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.Warp(spawnPos);
                _agent.ResetPath();
            }
            transform.rotation = Quaternion.Euler(0f, seatedFacingYaw, 0f);

            if (hadSeat)
                OnSeatVacated?.Invoke();
        }

        public void WalkBackAndSit()
        {
            if (_isSeated)
            {
                var cb = _onSeatedCallback;
                _onSeatedCallback = null;
                cb?.Invoke();
                return;
            }

            Vector3 seatAccess = standUpPosition;
            if (NavMesh.SamplePosition(standUpPosition, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                seatAccess = hit.position;

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _returningToSit = true;
                _hasActiveDestination = true;
                _agent.isStopped = false;
                _agent.SetDestination(seatAccess);
            }
            else
            {
                _returningToSit = false;
                _hasActiveDestination = false;
                _onSeatedCallback = null;
                _pendingSeatId = null;
            }

            if (clickMarker != null)
                clickMarker.Hide();
        }

        public void WalkBackAndSitThen(System.Action onSeated)
        {
            if (_isSeated)
            {
                onSeated?.Invoke();
                return;
            }
            _onSeatedCallback = onSeated;
            WalkBackAndSit();
        }

        public void SetInputLocked(bool locked)
        {
            SetInputLocked(DefaultLockOwner, locked);
        }

        public void SetInputLocked(object owner, bool locked)
        {
            object key = owner ?? DefaultLockOwner;
            if (locked)
                _inputLockOwners.Add(key);
            else
                _inputLockOwners.Remove(key);
        }

        public void SuppressPointerClickThisFrame()
        {
            _suppressedClickFrame = Time.frameCount;
        }

        public void SetFocusStudyMode(bool active)
        {
            _isStudying = active;
            if (_animator != null && _animator.runtimeAnimatorController != null)
                _animator.SetBool(HashIsStudying, active);

            if (headRenderer != null)
            {
                if (active && studyFaceMaterial != null) headRenderer.sharedMaterial = studyFaceMaterial;
                else if (!active && casualFaceMaterial != null) headRenderer.sharedMaterial = casualFaceMaterial;
            }

            if (handPencilVisual != null) handPencilVisual.SetActive(_isSeated && !active);
            if (deskNotebookVisual != null) deskNotebookVisual.SetActive(!active);
        }

        private void ApplySeatedState(bool seated)
        {
            _isSeated = seated;
            _returningToSit = false;
            _hasActiveDestination = false;

            if (seated && _pendingSeatId.HasValue)
            {
                CurrentSeatId = _pendingSeatId.Value;
                _pendingSeatId = null;
            }

            if (seatedVisual != null)
            {
                seatedVisual.SetActive(seated);
                if (emptyChairVisual != null) emptyChairVisual.SetActive(!seated);
                if (standingVisual != null) standingVisual.SetActive(!seated);
            }
            else
            {
                // Unified character mode: keep the same rigged model & chair visible and drive Sit/Idle via Animator
                if (emptyChairVisual != null) emptyChairVisual.SetActive(true);
                if (standingVisual != null) standingVisual.SetActive(true);
            }

            if (_agent != null)
                _agent.enabled = !seated;

            if (seated && seatedVisual == null)
            {
                transform.position = seatedPosition;
                transform.rotation = Quaternion.Euler(0f, seatedFacingYaw, 0f);
                if (standingVisual != null)
                {
                    standingVisual.transform.localPosition = _standingVisualBaseLocalPos;
                    standingVisual.transform.localRotation = Quaternion.identity;
                }
            }

            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                _animator.SetBool(HashIsSeated, seated);
                _animator.SetBool(HashIsStudying, _isStudying && seated);
                if (seated)
                {
                    _animator.SetBool(HashIsMoving, false);
                    _animator.SetFloat(HashSpeed, 0f);
                }
            }

            if (handPencilVisual != null) handPencilVisual.SetActive(seated && !_isStudying);
            if (deskNotebookVisual != null) deskNotebookVisual.SetActive(!(_isStudying && seated));

            onSeatedStateChanged?.Invoke(seated);
            onStandingStateChanged?.Invoke(!seated);

            if (seated)
            {
                var cb = _onSeatedCallback;
                _onSeatedCallback = null;
                cb?.Invoke();
            }
        }

        private void CancelPendingNavigation()
        {
            _hasActiveDestination = false;
            _returningToSit = false;
            _onSeatedCallback = null;
            _pendingSeatId = null;
            if (clickMarker != null)
                clickMarker.Hide();
        }

        private void UpdateLocomotionAndAnimation()
        {
            if (_isSeated || _agent == null || !_agent.enabled) return;

            Vector3 vel = _agent.velocity;
            vel.y = 0f;
            float speed = vel.magnitude;
            bool hasPendingOrMoving = _agent.isOnNavMesh
                && (_agent.pathPending || (_agent.hasPath && _agent.remainingDistance > arrivalThreshold));
            bool isMoving = speed > 0.06f && hasPendingOrMoving;

            if (vel.sqrMagnitude > 0.004f)
            {
                Quaternion targetRot = Quaternion.LookRotation(vel.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);
            }

            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                _animator.SetBool(HashIsMoving, isMoving);
                _animator.SetFloat(HashSpeed, speed);
            }
            else if (standingVisual != null)
            {
                if (isMoving)
                {
                    _bobTimer += Time.deltaTime * hopBobFrequency;
                    float bobY = Mathf.Abs(Mathf.Sin(_bobTimer)) * hopBobHeight;
                    float tiltZ = Mathf.Sin(_bobTimer) * swayTiltAngle;
                    standingVisual.transform.localPosition = _standingVisualBaseLocalPos + new Vector3(0f, bobY, 0f);
                    standingVisual.transform.localRotation = Quaternion.Euler(0f, 0f, tiltZ);
                }
                else
                {
                    _bobTimer = 0f;
                    standingVisual.transform.localPosition = Vector3.Lerp(standingVisual.transform.localPosition, _standingVisualBaseLocalPos, Time.deltaTime * 12f);
                    standingVisual.transform.localRotation = Quaternion.Slerp(standingVisual.transform.localRotation, Quaternion.identity, Time.deltaTime * 12f);
                }
            }

            if (_hasActiveDestination && _agent.isOnNavMesh && !_agent.pathPending)
            {
                if (!_agent.hasPath || _agent.pathStatus == NavMeshPathStatus.PathInvalid)
                {
                    CancelPendingNavigation();
                }
                else if (_agent.remainingDistance <= arrivalThreshold)
                {
                    if (_agent.pathStatus == NavMeshPathStatus.PathComplete)
                    {
                        _hasActiveDestination = false;
                        if (clickMarker != null)
                            clickMarker.Hide();

                        if (_returningToSit)
                            ApplySeatedState(true);
                    }
                    else
                    {
                        CancelPendingNavigation();
                    }
                }
            }
        }

        private bool TryGetPrimaryClickDown(out Vector2 screenPos)
        {
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                screenPos = Mouse.current.position.ReadValue();
                return true;
            }
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            {
                screenPos = Touchscreen.current.primaryTouch.position.ReadValue();
                return true;
            }
            screenPos = default;
            return false;
        }

        private bool IsPointerOverUI(Vector2 screenPos)
        {
            if (IsPointerOverAnyUiToolkitDocument(screenPos))
                return true;

            if (EventSystem.current == null) return false;
            var eventData = new PointerEventData(EventSystem.current) { position = screenPos };
            _uiRaycastResults.Clear();
            EventSystem.current.RaycastAll(eventData, _uiRaycastResults);
            return _uiRaycastResults.Count > 0;
        }

        private bool IsPointerOverAnyUiToolkitDocument(Vector2 screenPos)
        {
            if (Time.unscaledTime >= _nextUiDocsRefreshTime || _cachedUiDocuments == null || _cachedUiDocuments.Length == 0)
            {
                _nextUiDocsRefreshTime = Time.unscaledTime + 0.5f;
                _cachedUiDocuments = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude);
            }

            if (_cachedUiDocuments == null) return false;

            for (int i = 0; i < _cachedUiDocuments.Length; i++)
            {
                UIDocument doc = _cachedUiDocuments[i];
                VisualElement root = doc != null ? doc.rootVisualElement : null;
                if (root == null) continue;

                if (!TryBeginPanelPointerCheck(doc, root, screenPos, out _, out VisualElement picked))
                    continue;

                if (picked != null && picked != root && IsBlockingUiElement(picked, root))
                    return true;
            }

            return false;
        }

        private static bool IsBlockingUiElement(VisualElement picked, VisualElement documentRoot)
        {
            VisualElement current = picked;
            while (current != null && current != documentRoot)
            {
                if (current.resolvedStyle.display == DisplayStyle.None
                    || current.resolvedStyle.visibility != Visibility.Visible)
                    return false;

                if (current is Button || current is TextField || current is SliderInt || current is Slider || current is Scroller)
                    return true;

                string n = current.name;
                if (!string.IsNullOrEmpty(n) && (
                    n == "chat-header" || n == "chat-body" || n == "TimerWidget" || n == "dorm-control-bar"
                    || n == "TabRosterBackdrop" || n == "TabRosterCard"
                    || n == "SessionSetupModal" || n == "CancelSessionModal" || n == "CompletionModal" || n == "ErrorBanner"
                    || n == "CampusMapBackdrop" || n == "ExitMenuBackdrop"))
                {
                    return true;
                }

                current = current.parent;
            }

            return false;
        }

        private static bool TryBeginPanelPointerCheck(
            UIDocument doc,
            VisualElement root,
            Vector2 screenPos,
            out Vector2 panelPos,
            out VisualElement picked)
        {
            panelPos = default;
            picked = null;

            if (doc == null || !doc.gameObject.activeInHierarchy || !doc.enabled)
                return false;

            if (root == null || root.panel == null)
                return false;

            if (root.resolvedStyle.display == DisplayStyle.None
                || root.resolvedStyle.visibility != Visibility.Visible)
                return false;

            Vector2 topOriginScreenPos = new Vector2(screenPos.x, Screen.height - screenPos.y);
            panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, topOriginScreenPos);
            picked = root.panel.Pick(panelPos);
            return true;
        }

        private static bool IsPickedElementWithinVisibleButton(VisualElement picked, Vector2 panelPos)
        {
            VisualElement current = picked;
            while (current != null)
            {
                if (current is Button button)
                    return IsPointerOverInteractiveElement(button, panelPos, picked);
                current = current.parent;
            }

            return false;
        }

        private static bool IsPointerOverInteractiveElement(
            VisualElement element,
            Vector2 panelPos,
            VisualElement picked)
        {
            if (element == null)
                return false;

            if (element.pickingMode == PickingMode.Ignore)
                return false;

            if (element.resolvedStyle.display == DisplayStyle.None
                || element.resolvedStyle.visibility != Visibility.Visible)
                return false;

            Rect bounds = element.worldBound;
            if (bounds.width > 0f && bounds.height > 0f && bounds.Contains(panelPos))
                return true;

            return picked != null && IsVisualElementDescendant(picked, element);
        }

        private static bool IsVisualElementDescendant(VisualElement element, VisualElement ancestor)
        {
            VisualElement current = element;
            while (current != null)
            {
                if (current == ancestor)
                    return true;
                current = current.parent;
            }
            return false;
        }
    }
}
