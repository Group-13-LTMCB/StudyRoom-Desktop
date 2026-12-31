#nullable enable
using System.Collections.Generic;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Điều khiển bảng kính mờ [TAB] Danh sách phòng Thư viện (X/20 trong phòng),
    /// tooltip khi rê chuột vào ghế có người, và thông báo toast ngắn khi tranh chấp ghế.
    /// Đồng thời đồng bộ số lượng lên <see cref="CampusMapHudController"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class LibraryOccupancyHudController : MonoBehaviour
    {
        public static LibraryOccupancyHudController? Instance { get; private set; }

        [SerializeField] private float toastDurationSeconds = 2.8f;
        [SerializeField] private LayerMask seatHoverMask = ~0;

        private UIDocument? _uiDocument;
        private VisualElement? _rosterBackdrop;
        private VisualElement? _occupancyPill;
        private VisualElement? _liveDot;
        private Label? _occupancyLabel;
        private ScrollView? _memberList;
        private Label? _footerHint;
        private VisualElement? _tooltip;
        private Label? _tooltipLabel;
        private VisualElement? _toast;
        private Label? _toastLabel;

        private LibraryPresenceManager? _presenceManager;
        private CampusMapHudController? _campusMapHud;
        private ClickToMoveController? _playerController;

        private bool _isHeldByTab;
        private bool _isPinnedByClick;
        private bool _isRosterOpen;
        private float _toastHideAt;
        private bool _toastVisible;
        private float _nextHoverCheckTime;
        private bool _handledRoomFull;
        private bool _lockedPlayerInput;
        private UIDocument[] _cachedUiDocuments = System.Array.Empty<UIDocument>();
        private float _nextUiDocsRefreshTime;
        private Camera? _cachedMainCamera;
        private Vector2 _lastHoverMousePos = new Vector2(float.NaN, float.NaN);
        private bool _wasTooltipShowing;

        public bool IsRosterOpen => _isRosterOpen;

        private void Awake()
        {
            Instance = this;
        }

        private void OnEnable()
        {
            Instance = this;
            BindUi();
            TryBindManagers();
            RefreshOccupancy();
        }

        private void Start()
        {
            TryBindManagers();
            RefreshOccupancy();
        }

        private void OnDisable()
        {
            SetRosterVisible(false, pinned: false);
            SystemMenuController.RemoveEscapeHandler(this);
            UnbindBackdropClick();
            _handledRoomFull = false;

            if (_presenceManager != null)
            {
                _presenceManager.OnPresenceUpdated -= RefreshOccupancy;
                _presenceManager.OnToastMessage -= ShowToast;
                _presenceManager.OnRoomFull -= HandleRoomFull;
                _presenceManager = null;
            }

            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (_presenceManager == null)
                TryBindManagers();

            HandleTabKeyInput();

            if (_isRosterOpen && _liveDot != null)
            {
                float alpha = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f));
                _liveDot.style.opacity = alpha;
            }

            if (_toastVisible && Time.unscaledTime >= _toastHideAt)
            {
                _toastVisible = false;
                _toast?.AddToClassList("hidden");
            }

            if (!_isRosterOpen && Time.unscaledTime >= _nextHoverCheckTime)
            {
                _nextHoverCheckTime = Time.unscaledTime + 0.06f;
                UpdateSeatHoverTooltip();
            }
        }

        /// <summary>Mở/đóng bảng danh sách phòng khi người chơi click nút [TAB] Phòng học trên thanh Chat.</summary>
        public void TogglePinnedRoster()
        {
            AudioManager.Instance?.PlayClickSfx();
            if (_isRosterOpen)
            {
                _isHeldByTab = false;
                SetRosterVisible(false, pinned: false);
            }
            else
            {
                _isHeldByTab = false;
                SetRosterVisible(true, pinned: true);
            }
        }

        private void HandleTabKeyInput()
        {
            Keyboard? kb = Keyboard.current;
            if (kb == null) return;

            if (SystemMenuController.Instance != null && SystemMenuController.Instance.IsMenuOpen)
            {
                if (_isHeldByTab)
                {
                    _isHeldByTab = false;
                    if (!_isPinnedByClick)
                        SetRosterVisible(false, pinned: false);
                }
                return;
            }

            if (_presenceManager != null && _presenceManager.IsRoomFullBlocked)
            {
                if (_isRosterOpen)
                {
                    _isHeldByTab = false;
                    SetRosterVisible(false, pinned: false);
                }
                return;
            }

            if (!kb.tabKey.wasPressedThisFrame && !kb.tabKey.isPressed && !kb.escapeKey.wasPressedThisFrame && !_isHeldByTab)
                return;

            if (IsAnyTextInputFocused())
            {
                if (_isHeldByTab)
                {
                    _isHeldByTab = false;
                    if (!_isPinnedByClick)
                        SetRosterVisible(false, pinned: false);
                }
                return;
            }

            if (_isPinnedByClick)
            {
                if (kb.tabKey.wasPressedThisFrame)
                {
                    SetRosterVisible(false, pinned: false);
                }
                else if (kb.escapeKey.wasPressedThisFrame && SystemMenuController.Instance == null)
                {
                    SystemMenuController.ConsumeEscapeThisFrame();
                    SetRosterVisible(false, pinned: false);
                }
                return;
            }

            bool holdingTab = kb.tabKey.isPressed;
            if (holdingTab && !_isHeldByTab)
            {
                _isHeldByTab = true;
                SetRosterVisible(true, pinned: false);
            }
            else if (!holdingTab && _isHeldByTab)
            {
                _isHeldByTab = false;
                SetRosterVisible(false, pinned: false);
            }
        }

        private UIDocument[] GetCachedUiDocuments()
        {
            if (Time.unscaledTime >= _nextUiDocsRefreshTime || _cachedUiDocuments == null || _cachedUiDocuments.Length == 0)
            {
                _nextUiDocsRefreshTime = Time.unscaledTime + 0.5f;
                _cachedUiDocuments = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude);
            }

            return _cachedUiDocuments ?? System.Array.Empty<UIDocument>();
        }

        private bool IsAnyTextInputFocused()
        {
            UIDocument[] docs = GetCachedUiDocuments();
            for (int i = 0; i < docs.Length; i++)
            {
                VisualElement? r = docs[i] != null ? docs[i].rootVisualElement : null;
                Focusable? focused = r?.focusController?.focusedElement;
                if (focused is TextField)
                    return true;
                if (focused is VisualElement ve && ve.GetFirstAncestorOfType<TextField>() != null)
                    return true;
            }
            return false;
        }

        private bool IsPointerOverBlockingUi(Vector2 screenPos)
        {
            UIDocument[] docs = GetCachedUiDocuments();
            Vector2 topOriginScreenPos = new Vector2(screenPos.x, Screen.height - screenPos.y);

            for (int i = 0; i < docs.Length; i++)
            {
                UIDocument doc = docs[i];
                if (doc == null || !doc.gameObject.activeInHierarchy || !doc.enabled)
                    continue;

                VisualElement? root = doc.rootVisualElement;
                if (root == null || root.panel == null)
                    continue;

                if (root.resolvedStyle.display == DisplayStyle.None
                    || root.resolvedStyle.visibility != Visibility.Visible)
                    continue;

                Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(root.panel, topOriginScreenPos);
                VisualElement? picked = root.panel.Pick(panelPos);
                if (picked != null && picked != root && ClickToMoveController.IsBlockingUiElement(picked, root))
                    return true;
            }

            return false;
        }

        private void SetRosterVisible(bool visible, bool pinned)
        {
            _isPinnedByClick = visible && pinned;
            _isRosterOpen = visible;

            if (_rosterBackdrop != null)
            {
                _rosterBackdrop.EnableInClassList("hidden", !visible);
                _rosterBackdrop.pickingMode = visible ? PickingMode.Position : PickingMode.Ignore;
            }

            if (_footerHint != null)
            {
                _footerHint.text = pinned
                    ? "Nhấn [TAB] hoặc bấm ra ngoài để đóng"
                    : "Thả phím [TAB] để đóng";
            }

            if (visible)
            {
                _tooltip?.AddToClassList("hidden");
                RefreshRosterRows();
                AcquirePlayerInputLock();
                if (pinned)
                    SystemMenuController.PushEscapeHandler(this, HandleEscapeKey);
                else
                    SystemMenuController.RemoveEscapeHandler(this);
            }
            else
            {
                ReleasePlayerInputLock();
                SystemMenuController.RemoveEscapeHandler(this);
            }
        }

        private void AcquirePlayerInputLock()
        {
            if (_lockedPlayerInput) return;
            if (_playerController == null)
                _playerController = FindFirstObjectByType<ClickToMoveController>();
            if (_playerController != null)
            {
                _playerController.SetInputLocked(this, true);
                _lockedPlayerInput = true;
            }
        }

        private void ReleasePlayerInputLock()
        {
            if (!_lockedPlayerInput) return;
            _lockedPlayerInput = false;
            if (_playerController != null)
                _playerController.SetInputLocked(this, false);
        }

        private bool HandleEscapeKey()
        {
            if (_isRosterOpen && _isPinnedByClick)
            {
                SetRosterVisible(false, pinned: false);
                return true;
            }
            return false;
        }

        private void BindUi()
        {
            _uiDocument = GetComponent<UIDocument>();
            VisualElement? root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
            if (root == null) return;

            root.pickingMode = PickingMode.Ignore;
            _rosterBackdrop = root.Q<VisualElement>("TabRosterBackdrop");
            _occupancyPill = root.Q<VisualElement>("OccupancyPill");
            _liveDot = root.Q<VisualElement>("LiveDot");
            _occupancyLabel = root.Q<Label>("OccupancyLabel");
            _memberList = root.Q<ScrollView>("RosterMemberList");
            _footerHint = root.Q<Label>("RosterFooterHint");
            _tooltip = root.Q<VisualElement>("SeatHoverTooltip");
            _tooltipLabel = root.Q<Label>("SeatTooltipLabel");
            _toast = root.Q<VisualElement>("PresenceToast");
            _toastLabel = root.Q<Label>("PresenceToastLabel");

            UnbindBackdropClick();
            if (_rosterBackdrop != null)
                _rosterBackdrop.RegisterCallback<PointerDownEvent>(OnBackdropPointerDown);
        }

        private void UnbindBackdropClick()
        {
            if (_rosterBackdrop != null)
                _rosterBackdrop.UnregisterCallback<PointerDownEvent>(OnBackdropPointerDown);
        }

        private void OnBackdropPointerDown(PointerDownEvent evt)
        {
            if (_isRosterOpen && evt.target == _rosterBackdrop)
            {
                evt.StopPropagation();
                if (_playerController == null)
                    _playerController = FindFirstObjectByType<ClickToMoveController>();
                _playerController?.SuppressPointerClickThisFrame();
                _isHeldByTab = false;
                SetRosterVisible(false, pinned: false);
            }
        }

        private void TryBindManagers()
        {
            if (_campusMapHud == null)
                _campusMapHud = FindFirstObjectByType<CampusMapHudController>();

            if (_playerController == null)
                _playerController = FindFirstObjectByType<ClickToMoveController>();

            if (_presenceManager != null) return;
            _presenceManager = LibraryPresenceManager.Instance ?? FindFirstObjectByType<LibraryPresenceManager>();
            if (_presenceManager != null)
            {
                _presenceManager.OnPresenceUpdated += RefreshOccupancy;
                _presenceManager.OnToastMessage += ShowToast;
                _presenceManager.OnRoomFull += HandleRoomFull;

                if (_presenceManager.IsRoomFullBlocked)
                    HandleRoomFull();
            }
        }

        private void HandleRoomFull()
        {
            if (_handledRoomFull) return;
            _handledRoomFull = true;

            if (_isRosterOpen)
            {
                _isHeldByTab = false;
                SetRosterVisible(false, pinned: false);
            }

            int max = _presenceManager?.Registry != null ? _presenceManager.Registry.MaxCapacity : SeatRegistry.DefaultMaxCapacity;
            RefreshOccupancy();

            string notice = $"Thư viện đã đủ {max}/{max} người đang học. Vui lòng quay lại Phòng KTX hoặc thử lại sau.";
            ShowToast(notice, 6f);
            _campusMapHud?.ShowNotice(notice, openModalIfClosed: true, forceReturnOnly: true);
        }

        private void RefreshOccupancy()
        {
            int max = _presenceManager?.Registry != null ? _presenceManager.Registry.MaxCapacity : SeatRegistry.DefaultMaxCapacity;
            bool blockedFull = _presenceManager != null && _presenceManager.IsRoomFullBlocked;
            int count = _presenceManager?.Registry != null ? _presenceManager.Registry.TotalOnlineUsers : 0;
            if (blockedFull && count < max)
                count = max;
            bool isFull = blockedFull || count >= max;

            if (_occupancyLabel != null)
            {
                _occupancyLabel.text = isFull
                    ? $"Đã đủ {max} / {max} người"
                    : $"{count} / {max} trong phòng";
            }

            _occupancyPill?.EnableInClassList("occupancy-pill--full", isFull);
            _campusMapHud?.SetLibraryOccupancy(count, max);
            _lastHoverMousePos = new Vector2(float.NaN, float.NaN);

            if (_isRosterOpen)
                RefreshRosterRows();
        }

        private void RefreshRosterRows()
        {
            if (_memberList == null) return;
            _memberList.Clear();

            IReadOnlyList<RoomMemberEntry>? members = _presenceManager?.Registry?.Members;
            if (members == null || members.Count == 0)
            {
                var empty = new Label("Đang đồng bộ danh sách phòng học...");
                empty.AddToClassList("roster-empty-label");
                _memberList.Add(empty);
                return;
            }

            for (int i = 0; i < members.Count; i++)
            {
                RoomMemberEntry m = members[i];

                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("roster-member-row");
                if (m.IsLocal)
                    row.AddToClassList("roster-member-row--local");

                var left = new VisualElement { pickingMode = PickingMode.Ignore };
                left.AddToClassList("roster-member-left");

                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("roster-status-dot");
                dot.AddToClassList(m.IsSeated ? "roster-status-dot--studying" : "roster-status-dot--idle");

                string displayName = m.IsLocal ? $"{m.StudentName} (Bạn)" : m.StudentName;
                var nameLabel = new Label(displayName) { pickingMode = PickingMode.Ignore };
                nameLabel.AddToClassList("roster-member-name");
                if (m.IsLocal)
                    nameLabel.AddToClassList("roster-member-name--local");

                left.Add(dot);
                left.Add(nameLabel);
                row.Add(left);

                var right = new VisualElement { pickingMode = PickingMode.Ignore };
                right.AddToClassList("roster-member-right");

                if (m.IsSeated && m.SeatId.HasValue)
                {
                    var chip = new VisualElement { pickingMode = PickingMode.Ignore };
                    chip.AddToClassList("roster-seat-chip");

                    var chipLabel = new Label($"Ghế #{m.SeatId.Value:00}") { pickingMode = PickingMode.Ignore };
                    chipLabel.AddToClassList("roster-seat-chip-label");
                    chip.Add(chipLabel);

                    var stateLabel = new Label("Đang tập trung") { pickingMode = PickingMode.Ignore };
                    stateLabel.AddToClassList("roster-state-studying");

                    right.Add(chip);
                    right.Add(stateLabel);
                }
                else
                {
                    var idleLabel = new Label("Đang tìm chỗ ngồi") { pickingMode = PickingMode.Ignore };
                    idleLabel.AddToClassList("roster-state-idle");
                    right.Add(idleLabel);
                }

                row.Add(right);
                _memberList.Add(row);
            }
        }

        public void ShowToast(string message) => ShowToast(message, null);

        private void ShowToast(string message, float? durationOverride)
        {
            if (string.IsNullOrWhiteSpace(message) || _toast == null || _toastLabel == null)
                return;

            float duration = durationOverride ?? Mathf.Max(1f, toastDurationSeconds);
            _toastLabel.text = message;
            _toast.RemoveFromClassList("hidden");
            _toastVisible = true;
            _toastHideAt = Time.unscaledTime + duration;
        }

        private void UpdateSeatHoverTooltip()
        {
            if (_tooltip == null || _tooltipLabel == null) return;

            if ((SystemMenuController.Instance != null && SystemMenuController.Instance.IsMenuOpen)
                || (_playerController != null && _playerController.IsInputLocked))
            {
                HideSeatTooltip();
                return;
            }

            if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
                _cachedMainCamera = Camera.main;

            Mouse? mouse = Mouse.current;
            if (_cachedMainCamera == null || mouse == null)
            {
                HideSeatTooltip();
                return;
            }

            Vector2 screenPos = mouse.position.ReadValue();
            if (screenPos.x < 0f || screenPos.x > Screen.width || screenPos.y < 0f || screenPos.y > Screen.height)
            {
                HideSeatTooltip();
                return;
            }

            if (IsPointerOverBlockingUi(screenPos))
            {
                HideSeatTooltip();
                return;
            }

            if (!float.IsNaN(_lastHoverMousePos.x)
                && (screenPos - _lastHoverMousePos).sqrMagnitude < 1.0f
                && !_wasTooltipShowing)
            {
                return;
            }

            _lastHoverMousePos = screenPos;

            Ray ray = _cachedMainCamera.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out RaycastHit hit, 100f, seatHoverMask, QueryTriggerInteraction.Ignore))
            {
                LibrarySeat? seat = hit.collider != null ? hit.collider.GetComponentInParent<LibrarySeat>() : null;
                if (seat != null && seat.IsOccupiedByOther && !string.IsNullOrWhiteSpace(seat.OccupantName))
                {
                    _tooltipLabel.text = $"{seat.OccupantName} đang học";
                    _tooltip.RemoveFromClassList("hidden");
                    _wasTooltipShowing = true;

                    Vector2 panelPos = _tooltip.panel != null
                        ? RuntimePanelUtils.ScreenToPanel(_tooltip.panel, new Vector2(screenPos.x, Screen.height - screenPos.y))
                        : new Vector2(screenPos.x, Screen.height - screenPos.y);

                    float panelWidth = _uiDocument != null && _uiDocument.rootVisualElement != null
                        ? _uiDocument.rootVisualElement.layout.width
                        : 0f;
                    float panelHeight = _uiDocument != null && _uiDocument.rootVisualElement != null
                        ? _uiDocument.rootVisualElement.layout.height
                        : 0f;

                    if (float.IsNaN(panelWidth) || panelWidth <= 0f)
                        panelWidth = Screen.width;
                    if (float.IsNaN(panelHeight) || panelHeight <= 0f)
                        panelHeight = Screen.height;

                    float tooltipWidth = _tooltip.layout.width;
                    float tooltipHeight = _tooltip.layout.height;
                    if (float.IsNaN(tooltipWidth) || tooltipWidth <= 0f) tooltipWidth = 180f;
                    if (float.IsNaN(tooltipHeight) || tooltipHeight <= 0f) tooltipHeight = 36f;

                    float uiX = Mathf.Clamp(panelPos.x + 14f, 12f, Mathf.Max(12f, panelWidth - tooltipWidth - 12f));
                    float uiY = Mathf.Clamp(panelPos.y - 34f, 12f, Mathf.Max(12f, panelHeight - tooltipHeight - 12f));
                    _tooltip.style.left = uiX;
                    _tooltip.style.top = uiY;
                    return;
                }
            }

            HideSeatTooltip();
        }

        private void HideSeatTooltip()
        {
            _wasTooltipShowing = false;
            _tooltip?.AddToClassList("hidden");
        }
    }
}
