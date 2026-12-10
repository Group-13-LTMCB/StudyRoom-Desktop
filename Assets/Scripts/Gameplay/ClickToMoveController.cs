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
        private bool _inputLocked;
        private System.Action _onSeatedCallback;
        private Vector3 _standingVisualBaseLocalPos;
        private float _bobTimer;

        private static readonly int HashIsSeated = Animator.StringToHash("IsSeated");
        private static readonly int HashIsStudying = Animator.StringToHash("IsStudying");
        private static readonly int HashIsMoving = Animator.StringToHash("IsMoving");
        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>(8);
        private UIDocument _cachedChatDocument;
        private float _nextChatDocSearchTime;

        public bool IsSeated => _isSeated;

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
            ApplySeatedState(true);
        }

        private void Update()
        {
            HandlePointerInput();
            UpdateLocomotionAndAnimation();
        }

        private void HandlePointerInput()
        {
            if (_inputLocked) return;
            if (!TryGetPrimaryClickDown(out Vector2 screenPos)) return;
            if (screenPos.x < 0f || screenPos.x > Screen.width || screenPos.y < 0f || screenPos.y > Screen.height) return;
            if (IsPointerOverUI(screenPos)) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            Ray ray = cam.ScreenPointToRay(screenPos);
            if (!Physics.Raycast(ray, out RaycastHit hit, 120f, raycastMask, QueryTriggerInteraction.Ignore))
                return;

            // Clicking the study desk or chair returns to seat (or ignores click if already seated)
            bool clickedSeatArea = (deskTarget != null && (hit.transform == deskTarget || hit.transform.IsChildOf(deskTarget)))
                || (emptyChairVisual != null && (hit.transform == emptyChairVisual.transform || hit.transform.IsChildOf(emptyChairVisual.transform)));
            if (clickedSeatArea)
            {
                if (!_isSeated)
                    WalkBackAndSit();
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
            _hasActiveDestination = true;
            _agent.isStopped = false;
            _agent.SetDestination(destination);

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
            ApplySeatedState(false);

            Vector3 spawnPos = standUpPosition;
            if (NavMesh.SamplePosition(standUpPosition, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                spawnPos = hit.position;

            _agent.Warp(spawnPos);
            _agent.ResetPath();
            transform.rotation = Quaternion.Euler(0f, seatedFacingYaw, 0f);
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

            _returningToSit = true;
            _hasActiveDestination = true;
            _agent.isStopped = false;
            _agent.SetDestination(seatAccess);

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
            _inputLocked = locked;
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

        private void UpdateLocomotionAndAnimation()
        {
            if (_isSeated || !_agent.enabled) return;

            Vector3 vel = _agent.velocity;
            vel.y = 0f;
            float speed = vel.magnitude;
            bool hasPendingOrMoving = _agent.pathPending || (_agent.hasPath && _agent.remainingDistance > arrivalThreshold);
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

            if (_hasActiveDestination && !_agent.pathPending && _agent.remainingDistance <= arrivalThreshold)
            {
                _hasActiveDestination = false;
                if (clickMarker != null)
                    clickMarker.Hide();

                if (_returningToSit)
                    ApplySeatedState(true);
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
            if (IsPointerOverChatPanel(screenPos))
                return true;

            if (EventSystem.current == null) return false;
            var eventData = new PointerEventData(EventSystem.current) { position = screenPos };
            _uiRaycastResults.Clear();
            EventSystem.current.RaycastAll(eventData, _uiRaycastResults);
            return _uiRaycastResults.Count > 0;
        }

        private bool IsPointerOverChatPanel(Vector2 screenPos)
        {
            if (!TryResolveChatElements(
                    out UIDocument chatDoc,
                    out VisualElement chatPanel,
                    out VisualElement toggleBtn,
                    out VisualElement chatBody))
                return false;

            if (!chatDoc.gameObject.activeInHierarchy || !chatDoc.enabled)
                return false;

            VisualElement root = chatDoc.rootVisualElement;
            if (root == null || root.panel == null)
                return false;

            if (root.resolvedStyle.display == DisplayStyle.None
                || root.resolvedStyle.visibility != Visibility.Visible)
                return false;

            if (chatPanel.resolvedStyle.display == DisplayStyle.None
                || chatPanel.resolvedStyle.visibility != Visibility.Visible)
                return false;

            Vector2 topOriginScreenPos = new Vector2(screenPos.x, Screen.height - screenPos.y);
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, topOriginScreenPos);
            VisualElement picked = root.panel.Pick(panelPos);

            // Khi đóng: chỉ chặn click trên #chat-toggle-btn.
            // Khi mở: chặn click trên cả #chat-toggle-btn và #chat-body.
            if (IsPointerOverInteractiveElement(toggleBtn, panelPos, picked))
                return true;

            if (IsPointerOverInteractiveElement(chatBody, panelPos, picked))
                return true;

            return false;
        }

        private bool TryResolveChatElements(
            out UIDocument chatDoc,
            out VisualElement chatPanel,
            out VisualElement toggleBtn,
            out VisualElement chatBody)
        {
            if (_cachedChatDocument != null)
            {
                VisualElement cachedRoot = _cachedChatDocument.rootVisualElement;
                chatPanel = cachedRoot?.Q<VisualElement>("chat-panel");
                if (chatPanel != null)
                {
                    chatDoc = _cachedChatDocument;
                    toggleBtn = cachedRoot.Q<VisualElement>("chat-toggle-btn");
                    chatBody = cachedRoot.Q<VisualElement>("chat-body");
                    return true;
                }
            }

            if (Time.unscaledTime >= _nextChatDocSearchTime)
            {
                _nextChatDocSearchTime = Time.unscaledTime + 0.5f;
                UIDocument[] docs = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude);

                for (int i = 0; i < docs.Length; i++)
                {
                    UIDocument doc = docs[i];
                    if (doc == null || !doc.enabled || doc.rootVisualElement == null)
                        continue;

                    VisualElement panel = doc.rootVisualElement.Q<VisualElement>("chat-panel");
                    if (panel != null)
                    {
                        _cachedChatDocument = doc;
                        chatDoc = doc;
                        chatPanel = panel;
                        toggleBtn = doc.rootVisualElement.Q<VisualElement>("chat-toggle-btn");
                        chatBody = doc.rootVisualElement.Q<VisualElement>("chat-body");
                        return true;
                    }
                }
            }

            chatDoc = null;
            chatPanel = null;
            toggleBtn = null;
            chatBody = null;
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
