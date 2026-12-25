#nullable enable
using CozyFocus.Core;
using CozyFocus.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Điều khiển HUD sức chứa Thư viện (X/20 đang học), tooltip khi rê chuột vào ghế có người,
    /// và thông báo toast ngắn khi tranh chấp ghế hoặc phòng đầy.
    /// Đồng thời đồng bộ số lượng lên <see cref="CampusMapHudController"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class LibraryOccupancyHudController : MonoBehaviour
    {
        [SerializeField] private float toastDurationSeconds = 2.8f;
        [SerializeField] private LayerMask seatHoverMask = ~0;

        private UIDocument? _uiDocument;
        private VisualElement? _occupancyPill;
        private VisualElement? _liveDot;
        private Label? _occupancyLabel;
        private VisualElement? _tooltip;
        private Label? _tooltipLabel;
        private VisualElement? _toast;
        private Label? _toastLabel;

        private LibraryPresenceManager? _presenceManager;
        private CampusMapHudController? _campusMapHud;
        private float _toastHideAt;
        private bool _toastVisible;
        private float _nextHoverCheckTime;

        private void OnEnable()
        {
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
            if (_presenceManager != null)
            {
                _presenceManager.OnPresenceUpdated -= RefreshOccupancy;
                _presenceManager.OnToastMessage -= ShowToast;
                _presenceManager = null;
            }
        }

        private void Update()
        {
            if (_presenceManager == null)
                TryBindManagers();

            if (_liveDot != null)
            {
                float alpha = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f));
                _liveDot.style.opacity = alpha;
            }

            if (_toastVisible && Time.unscaledTime >= _toastHideAt)
            {
                _toastVisible = false;
                _toast?.AddToClassList("hidden");
            }

            if (Time.unscaledTime >= _nextHoverCheckTime)
            {
                _nextHoverCheckTime = Time.unscaledTime + 0.06f;
                UpdateSeatHoverTooltip();
            }
        }

        private void BindUi()
        {
            _uiDocument = GetComponent<UIDocument>();
            VisualElement? root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
            if (root == null) return;

            root.pickingMode = PickingMode.Ignore;
            _occupancyPill = root.Q<VisualElement>("OccupancyPill");
            _liveDot = root.Q<VisualElement>("LiveDot");
            _occupancyLabel = root.Q<Label>("OccupancyLabel");
            _tooltip = root.Q<VisualElement>("SeatHoverTooltip");
            _tooltipLabel = root.Q<Label>("SeatTooltipLabel");
            _toast = root.Q<VisualElement>("PresenceToast");
            _toastLabel = root.Q<Label>("PresenceToastLabel");
        }

        private void TryBindManagers()
        {
            if (_campusMapHud == null)
                _campusMapHud = FindFirstObjectByType<CampusMapHudController>();

            if (_presenceManager != null) return;
            _presenceManager = LibraryPresenceManager.Instance ?? FindFirstObjectByType<LibraryPresenceManager>();
            if (_presenceManager != null)
            {
                _presenceManager.OnPresenceUpdated += RefreshOccupancy;
                _presenceManager.OnToastMessage += ShowToast;
            }
        }

        private void RefreshOccupancy()
        {
            int count = _presenceManager?.Registry != null ? _presenceManager.Registry.TotalOnlineUsers : 0;
            int max = _presenceManager?.Registry != null ? _presenceManager.Registry.MaxCapacity : SeatRegistry.DefaultMaxCapacity;
            bool isFull = count >= max;

            if (_occupancyLabel != null)
            {
                _occupancyLabel.text = isFull
                    ? $"Thư viện đã đủ {max} người"
                    : $"{count}/{max} đang học";
            }

            _occupancyPill?.EnableInClassList("occupancy-pill--full", isFull);
            _campusMapHud?.SetLibraryOccupancy(count, max);
        }

        public void ShowToast(string message)
        {
            if (string.IsNullOrWhiteSpace(message) || _toast == null || _toastLabel == null)
                return;

            _toastLabel.text = message;
            _toast.RemoveFromClassList("hidden");
            _toastVisible = true;
            _toastHideAt = Time.unscaledTime + Mathf.Max(1f, toastDurationSeconds);
        }

        private void UpdateSeatHoverTooltip()
        {
            if (_tooltip == null || _tooltipLabel == null) return;

            Camera? cam = Camera.main;
            Mouse? mouse = Mouse.current;
            if (cam == null || mouse == null)
            {
                _tooltip.AddToClassList("hidden");
                return;
            }

            Vector2 screenPos = mouse.position.ReadValue();
            if (screenPos.x < 0f || screenPos.x > Screen.width || screenPos.y < 0f || screenPos.y > Screen.height)
            {
                _tooltip.AddToClassList("hidden");
                return;
            }

            Ray ray = cam.ScreenPointToRay(screenPos);
            if (Physics.Raycast(ray, out RaycastHit hit, 100f, seatHoverMask, QueryTriggerInteraction.Ignore))
            {
                LibrarySeat? seat = hit.collider != null ? hit.collider.GetComponentInParent<LibrarySeat>() : null;
                if (seat != null && seat.IsOccupiedByOther && !string.IsNullOrWhiteSpace(seat.OccupantName))
                {
                    _tooltipLabel.text = $"{seat.OccupantName} đang học";
                    _tooltip.RemoveFromClassList("hidden");

                    float uiX = Mathf.Clamp(screenPos.x + 14f, 12f, Mathf.Max(12f, Screen.width - 200f));
                    float uiY = Mathf.Clamp(Screen.height - screenPos.y - 34f, 12f, Mathf.Max(12f, Screen.height - 48f));
                    _tooltip.style.left = uiX;
                    _tooltip.style.top = uiY;
                    return;
                }
            }

            _tooltip.AddToClassList("hidden");
        }
    }
}
