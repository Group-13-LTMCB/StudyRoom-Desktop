#nullable enable
using System.Threading.Tasks;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Controls the VNU Campus Map modal triggered by clicking DormDoor_Right.
    /// Enforces PRD §3.2: entering LibraryRoom requires an active Pomodoro focus session.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class CampusMapHudController : MonoBehaviour
    {
        [Header("Scene Targets")]
        [SerializeField] private string dormSceneName = "DormRoom";
        [SerializeField] private string librarySceneName = "LibraryRoom";
        [SerializeField] private string campSceneName = "CozyCampScene";
        [SerializeField] private bool campUnlocked;

        [Header("Access Rule (Optional)")]
        [Tooltip("Mặc định tắt để sinh viên tự do từ KTX qua Thư viện tìm ghế rồi mới bấm bắt đầu phiên học.")]
        [SerializeField] private bool gateLibraryByActiveSession = false;
        [SerializeField] private string libraryLockedMessage = "Hãy bắt đầu một phiên học trước khi vào Thư viện!";

        [Header("Location Thumbnails")]
        [SerializeField] private Texture2D? dormThumbnail;
        [SerializeField] private Texture2D? libraryThumbnail;
        [SerializeField] private Texture2D? campThumbnail;

        [Header("Scene Hooks")]
        [SerializeField] private ClickToMoveController? playerController;

        private UIDocument? _uiDocument;
        private VisualElement? _backdrop;
        private VisualElement? _noticeBanner;
        private Label? _noticeLabel;
        private Label? _dormStatusLabel;
        private Label? _libraryStatusLabel;
        private Label? _campStatusLabel;
        private VisualElement? _badgeDorm;
        private VisualElement? _badgeLibrary;
        private VisualElement? _badgeCamp;
        private VisualElement? _cardCamp;
        private Button? _btnGoDorm;
        private Button? _btnGoLibrary;
        private Button? _btnGoCamp;
        private Button? _btnClose;

        private VisualElement? _leafLeft;
        private VisualElement? _leafRight;
        private VisualElement? _iconClose;
        private VisualElement? _iconPin;
        private VisualElement? _iconBook;
        private VisualElement? _iconLock;

        private bool _isOpen;
        private bool _isTransitioning;
        private bool _isMandatoryExit;
        private float _openedAtUnscaledTime = -10f;
        private float _closedAtUnscaledTime = -10f;
        private bool _hasLastOccupancy;
        private int _lastOccupiedCount;
        private int _lastMaxSeats = 20;
        private string? _pendingCancelTargetScene;
        private float _pendingCancelExpiresAt;

        public bool IsMandatoryExit => _isMandatoryExit;

        private static readonly Color WoodBrown = new Color(0.32f, 0.21f, 0.14f, 1f);
        private static readonly Color LeafTan = new Color(0.72f, 0.56f, 0.39f, 1f);
        private static readonly Color SageGreen = new Color(0.28f, 0.48f, 0.30f, 1f);
        private static readonly Color MutedGray = new Color(0.54f, 0.47f, 0.42f, 1f);

        private void OnEnable()
        {
            if (playerController == null)
                playerController = FindFirstObjectByType<ClickToMoveController>();

            BindUi();
            CampusMapDoorHotspot.OnCampusMapRequested += OpenModal;
        }

        private void OnDisable()
        {
            CampusMapDoorHotspot.OnCampusMapRequested -= OpenModal;
            SystemMenuController.RemoveEscapeHandler(this);
            UnbindUi();
            _isMandatoryExit = false;
            if (_isOpen && playerController != null)
                playerController.SetInputLocked(this, false);
        }

        private void BindUi()
        {
            _uiDocument = GetComponent<UIDocument>();
            if (_uiDocument == null || _uiDocument.rootVisualElement == null)
                return;

            VisualElement root = _uiDocument.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;

            _backdrop = root.Q<VisualElement>("CampusMapBackdrop");
            _noticeBanner = root.Q<VisualElement>("CampusNoticeBanner");
            _noticeLabel = root.Q<Label>("CampusNoticeLabel");

            _dormStatusLabel = root.Q<Label>("LabelDormStatus");
            _libraryStatusLabel = root.Q<Label>("LabelLibraryStatus");
            _campStatusLabel = root.Q<Label>("LabelCampStatus");

            _badgeDorm = root.Q<VisualElement>("BadgeDorm");
            _badgeLibrary = root.Q<VisualElement>("BadgeLibrary");
            _badgeCamp = root.Q<VisualElement>("BadgeCamp");
            _cardCamp = root.Q<VisualElement>("CardCamp");

            _btnGoDorm = root.Q<Button>("BtnGoDorm");
            _btnGoLibrary = root.Q<Button>("BtnGoLibrary");
            _btnGoCamp = root.Q<Button>("BtnGoCamp");
            _btnClose = root.Q<Button>("BtnCloseCampusMap");

            ApplyThumbnail(root.Q<VisualElement>("ThumbDorm"), dormThumbnail);
            ApplyThumbnail(root.Q<VisualElement>("ThumbLibrary"), libraryThumbnail);
            ApplyThumbnail(root.Q<VisualElement>("ThumbCamp"), campThumbnail);

            _leafLeft = root.Q<VisualElement>("HeaderLeafLeft");
            _leafRight = root.Q<VisualElement>("HeaderLeafRight");
            _iconClose = root.Q<VisualElement>("IconCloseCampusMap");
            _iconPin = root.Q<VisualElement>("IconDormPin");
            _iconBook = root.Q<VisualElement>("IconLibraryBook");
            _iconLock = root.Q<VisualElement>("IconCampLock");

            if (_leafLeft != null) _leafLeft.generateVisualContent += DrawLeafLeft;
            if (_leafRight != null) _leafRight.generateVisualContent += DrawLeafRight;
            if (_iconClose != null) _iconClose.generateVisualContent += DrawCloseIcon;
            if (_iconPin != null) _iconPin.generateVisualContent += DrawPinIcon;
            if (_iconBook != null) _iconBook.generateVisualContent += DrawBookIcon;
            if (_iconLock != null) _iconLock.generateVisualContent += DrawLockIcon;

            if (_btnClose != null) _btnClose.clicked += CloseModal;
            if (_btnGoDorm != null) _btnGoDorm.clicked += HandleGoDorm;
            if (_btnGoLibrary != null) _btnGoLibrary.clicked += HandleGoLibrary;
            if (_btnGoCamp != null) _btnGoCamp.clicked += HandleGoCamp;

            if (_backdrop != null)
                _backdrop.RegisterCallback<PointerDownEvent>(OnBackdropPointerDown);

            RefreshCardStates();
        }

        private void UnbindUi()
        {
            if (_leafLeft != null) _leafLeft.generateVisualContent -= DrawLeafLeft;
            if (_leafRight != null) _leafRight.generateVisualContent -= DrawLeafRight;
            if (_iconClose != null) _iconClose.generateVisualContent -= DrawCloseIcon;
            if (_iconPin != null) _iconPin.generateVisualContent -= DrawPinIcon;
            if (_iconBook != null) _iconBook.generateVisualContent -= DrawBookIcon;
            if (_iconLock != null) _iconLock.generateVisualContent -= DrawLockIcon;

            if (_btnClose != null) _btnClose.clicked -= CloseModal;
            if (_btnGoDorm != null) _btnGoDorm.clicked -= HandleGoDorm;
            if (_btnGoLibrary != null) _btnGoLibrary.clicked -= HandleGoLibrary;
            if (_btnGoCamp != null) _btnGoCamp.clicked -= HandleGoCamp;

            if (_backdrop != null)
                _backdrop.UnregisterCallback<PointerDownEvent>(OnBackdropPointerDown);
        }

        public void OpenModal()
        {
            if (_isOpen || _isTransitioning || _backdrop == null) return;
            if (Time.unscaledTime - _closedAtUnscaledTime < 0.22f) return;

            AudioManager.EnsureInstance()?.PlayClickSfx();
            _isOpen = true;
            _isMandatoryExit = false;
            _btnClose?.RemoveFromClassList("hidden");
            _openedAtUnscaledTime = Time.unscaledTime;
            _pendingCancelTargetScene = null;
            _noticeBanner?.AddToClassList("hidden");
            RefreshCardStates();
            _backdrop.RemoveFromClassList("hidden");

            if (playerController != null)
                playerController.SetInputLocked(this, true);

            SystemMenuController.PushEscapeHandler(this, HandleEscapeKey);
        }

        public void CloseModal()
        {
            if (!_isOpen || _isMandatoryExit || _backdrop == null) return;

            AudioManager.EnsureInstance()?.PlayClickSfx();
            _isOpen = false;
            _closedAtUnscaledTime = Time.unscaledTime;
            _pendingCancelTargetScene = null;
            _backdrop.AddToClassList("hidden");
            _noticeBanner?.AddToClassList("hidden");

            if (playerController != null)
                playerController.SetInputLocked(this, false);

            SystemMenuController.RemoveEscapeHandler(this);
        }

        /// <summary>Updates live Library occupancy label (ready for Task 4.1 Presence).</summary>
        public void SetLibraryOccupancy(int occupiedCount, int maxSeats = 20)
        {
            _hasLastOccupancy = true;
            _lastOccupiedCount = Mathf.Clamp(occupiedCount, 0, maxSeats);
            _lastMaxSeats = maxSeats;

            if (_libraryStatusLabel == null) return;

            bool inLibrary = string.Equals(SceneManager.GetActiveScene().name, librarySceneName, System.StringComparison.OrdinalIgnoreCase);
            if (inLibrary)
            {
                _libraryStatusLabel.text = "Đang ở đây";
                return;
            }

            _libraryStatusLabel.text = $"{_lastOccupiedCount}/{maxSeats} đang học";
        }

        public void ShowNotice(string message, bool openModalIfClosed, bool forceReturnOnly = false)
        {
            if (openModalIfClosed && !_isOpen)
                OpenModal();

            if (forceReturnOnly)
            {
                _isMandatoryExit = true;
                _btnClose?.AddToClassList("hidden");
            }

            ShowNotice(message);
        }

        private bool HandleEscapeKey()
        {
            if (_isMandatoryExit)
                return false;

            if (_isOpen)
            {
                CloseModal();
                return true;
            }
            return false;
        }

        private void OnBackdropPointerDown(PointerDownEvent evt)
        {
            if (_isMandatoryExit)
                return;

            if (Time.unscaledTime - _openedAtUnscaledTime < 0.25f)
                return;

            if (evt.target == _backdrop)
            {
                evt.StopPropagation();
                if (playerController == null)
                    playerController = FindFirstObjectByType<ClickToMoveController>();
                playerController?.SuppressPointerClickThisFrame();
                CloseModal();
            }
        }

        private void RefreshCardStates()
        {
            string activeScene = SceneManager.GetActiveScene().name;
            bool inDorm = string.Equals(activeScene, dormSceneName, System.StringComparison.OrdinalIgnoreCase);
            bool inLibrary = string.Equals(activeScene, librarySceneName, System.StringComparison.OrdinalIgnoreCase);
            bool inCamp = string.Equals(activeScene, campSceneName, System.StringComparison.OrdinalIgnoreCase);

            // Dorm card
            if (_dormStatusLabel != null)
                _dormStatusLabel.text = inDorm ? "Đang ở đây" : "Phòng riêng";
            UpdateBadgeVisual(_badgeDorm, _dormStatusLabel, isHere: inDorm);
            _btnGoDorm?.EnableInClassList("hidden", inDorm);

            // Library card
            if (_libraryStatusLabel != null)
            {
                if (inLibrary)
                    _libraryStatusLabel.text = "Đang ở đây";
                else if (_hasLastOccupancy)
                    _libraryStatusLabel.text = $"{_lastOccupiedCount}/{_lastMaxSeats} đang học";
                else
                    _libraryStatusLabel.text = "Phòng học chung";
            }
            UpdateBadgeVisual(_badgeLibrary, _libraryStatusLabel, isHere: inLibrary);
            _btnGoLibrary?.EnableInClassList("hidden", inLibrary);

            // Camp card
            _cardCamp?.EnableInClassList("hidden", !campUnlocked);
            if (_campStatusLabel != null)
                _campStatusLabel.text = inCamp ? "Đang ở đây" : (campUnlocked ? "Ngoài trời" : "Sắp mở");
            UpdateBadgeVisual(_badgeCamp, _campStatusLabel, isHere: inCamp, isLocked: !campUnlocked);
            _btnGoCamp?.EnableInClassList("hidden", inCamp || !campUnlocked);
        }

        private static void UpdateBadgeVisual(VisualElement? badge, Label? label, bool isHere, bool isLocked = false)
        {
            if (badge != null)
            {
                badge.EnableInClassList("campus-status-badge--here", isHere);
                badge.EnableInClassList("campus-status-badge--live", !isHere && !isLocked);
                badge.EnableInClassList("campus-status-badge--locked", !isHere && isLocked);
            }

            if (label != null)
            {
                label.EnableInClassList("campus-badge-text--here", isHere);
                label.EnableInClassList("campus-badge-text--live", !isHere && !isLocked);
                label.EnableInClassList("campus-badge-text--locked", !isHere && isLocked);
            }
        }

        private void HandleGoDorm()
        {
            AudioManager.EnsureInstance()?.PlayClickSfx();
            if (!ConfirmActiveSessionLeaveIfNeeded(dormSceneName, allowKeepActiveSession: false))
                return;
            NavigateToScene(dormSceneName, "from_library");
        }

        private void HandleGoLibrary()
        {
            AudioManager.EnsureInstance()?.PlayClickSfx();

            bool hasActiveSession = FocusSessionManager.Instance != null
                                    && FocusSessionManager.Instance.IsSessionActive;

            DoorTraverseResult result = DoorTeleporter.CanTraverse(
                librarySceneName,
                gateLibraryByActiveSession,
                hasActiveSession,
                _isTransitioning,
                10f,
                0f);

            if (result == DoorTraverseResult.BlockedNoSession)
            {
                ShowNotice(libraryLockedMessage);
                return;
            }

            if (result != DoorTraverseResult.Allowed)
                return;

            if (!ConfirmActiveSessionLeaveIfNeeded(librarySceneName, allowKeepActiveSession: gateLibraryByActiveSession))
                return;

            NavigateToScene(librarySceneName, "from_dorm");
        }

        private void HandleGoCamp()
        {
            if (!campUnlocked) return;
            AudioManager.EnsureInstance()?.PlayClickSfx();
            if (!ConfirmActiveSessionLeaveIfNeeded(campSceneName, allowKeepActiveSession: false))
                return;
            NavigateToScene(campSceneName, SpawnPoint.DefaultSpawnId);
        }

        private bool ConfirmActiveSessionLeaveIfNeeded(string targetSceneName, bool allowKeepActiveSession)
        {
            if (allowKeepActiveSession)
                return true;

            FocusSessionManager? fsm = FocusSessionManager.Instance;
            if (fsm == null || !fsm.IsSessionActive)
                return true;

            if (string.Equals(_pendingCancelTargetScene, targetSceneName, System.StringComparison.OrdinalIgnoreCase)
                && Time.unscaledTime <= _pendingCancelExpiresAt)
            {
                _pendingCancelTargetScene = null;
                fsm.CancelLocalSession();
                return true;
            }

            _pendingCancelTargetScene = targetSceneName;
            _pendingCancelExpiresAt = Time.unscaledTime + 6f;

            int totalSecs = Mathf.Max(0, Mathf.CeilToInt(fsm.RemainingSeconds));
            int mins = totalSecs / 60;
            int secs = totalSecs % 60;
            ShowNotice($"Đang có phiên học còn {mins:00}:{secs:00}. Bấm 'Đi đến' lần nữa để dừng phiên và chuyển phòng.");
            return false;
        }

        private void NavigateToScene(string sceneName, string spawnId)
        {
            _ = NavigateToSceneAsync(sceneName, spawnId);
        }

        private async Task NavigateToSceneAsync(string sceneName, string spawnId)
        {
            if (_isTransitioning || string.IsNullOrWhiteSpace(sceneName))
                return;

            string trimmedScene = sceneName.Trim();
            if (!Application.CanStreamedLevelBeLoaded(trimmedScene))
            {
                ShowNotice($"Chưa tìm thấy scene '{trimmedScene}' trong Build Settings.");
                return;
            }

            _isTransitioning = true;
            _isMandatoryExit = false;
            SetNavigationButtonsEnabled(false);
            SystemMenuController.RemoveEscapeHandler(this);

            if (LibraryPresenceManager.Instance != null)
            {
                try
                {
                    Task leaveTask = LibraryPresenceManager.LeaveActiveRoomAsync();
                    await Task.WhenAny(leaveTask, Task.Delay(1500));
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[CampusMapHudController] LeaveActiveRoomAsync warning: {ex.Message}");
                }
            }

            if (this == null)
                return;

            SpawnPoint.SetPendingSpawn(spawnId);
            AsyncOperation? op = SceneManager.LoadSceneAsync(trimmedScene);
            if (op == null)
            {
                _isTransitioning = false;
                SetNavigationButtonsEnabled(true);
                SpawnPoint.ClearPendingSpawn();
                ShowNotice($"Không thể chuyển sang scene '{trimmedScene}'.");
            }
        }

        private void SetNavigationButtonsEnabled(bool enabled)
        {
            _btnGoDorm?.SetEnabled(enabled);
            _btnGoLibrary?.SetEnabled(enabled);
            _btnGoCamp?.SetEnabled(enabled);
        }

        private void ShowNotice(string message)
        {
            if (_noticeLabel != null)
                _noticeLabel.text = message;
            _noticeBanner?.RemoveFromClassList("hidden");
        }

        private static void ApplyThumbnail(VisualElement? target, Texture2D? tex)
        {
            if (target == null || tex == null) return;
            target.style.backgroundImage = new StyleBackground(tex);
        }

        // =====================================================================
        // Painter2D Crisp Cozy Vector Icons
        // =====================================================================

        private static void DrawLeafLeft(MeshGenerationContext ctx) => DrawTwig(ctx.painter2D, false);
        private static void DrawLeafRight(MeshGenerationContext ctx) => DrawTwig(ctx.painter2D, true);

        private static void DrawTwig(Painter2D p, bool mirrored)
        {
            float sx = mirrored ? -1f : 1f;
            float ox = mirrored ? 18f : 0f;
            Vector2 P(float x, float y) => new Vector2(ox + x * sx, y);

            p.strokeColor = LeafTan;
            p.fillColor = LeafTan;
            p.lineWidth = 1.6f;
            p.lineCap = LineCap.Round;

            p.BeginPath();
            p.MoveTo(P(14f, 15f));
            p.QuadraticCurveTo(P(9f, 10f), P(5f, 3f));
            p.Stroke();

            p.BeginPath();
            p.Arc(P(6.2f, 5.2f), 2.3f, 0f, 360f);
            p.Arc(P(11.4f, 9.2f), 2.1f, 0f, 360f);
            p.Arc(P(8.2f, 12.2f), 2.0f, 0f, 360f);
            p.Fill();
        }

        private static void DrawCloseIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            p.strokeColor = WoodBrown;
            p.lineWidth = 2.6f;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(4.2f, 4.2f));
            p.LineTo(new Vector2(13.8f, 13.8f));
            p.MoveTo(new Vector2(13.8f, 4.2f));
            p.LineTo(new Vector2(4.2f, 13.8f));
            p.Stroke();
        }

        private static void DrawPinIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            p.fillColor = WoodBrown;
            p.BeginPath();
            p.Arc(new Vector2(6.5f, 4.8f), 3.6f, 0f, 360f);
            p.Fill();
            p.BeginPath();
            p.MoveTo(new Vector2(3.3f, 6.2f));
            p.LineTo(new Vector2(9.7f, 6.2f));
            p.LineTo(new Vector2(6.5f, 12.0f));
            p.ClosePath();
            p.Fill();
        }

        private static void DrawBookIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            p.strokeColor = SageGreen;
            p.lineWidth = 1.6f;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(new Vector2(1.8f, 3.0f));
            p.LineTo(new Vector2(6.5f, 4.2f));
            p.LineTo(new Vector2(11.2f, 3.0f));
            p.LineTo(new Vector2(11.2f, 10.6f));
            p.LineTo(new Vector2(6.5f, 11.6f));
            p.LineTo(new Vector2(1.8f, 10.6f));
            p.ClosePath();
            p.MoveTo(new Vector2(6.5f, 4.2f));
            p.LineTo(new Vector2(6.5f, 11.6f));
            p.Stroke();
        }

        private static void DrawLockIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            p.fillColor = MutedGray;
            p.strokeColor = MutedGray;
            p.lineWidth = 1.6f;

            // Shackle
            p.BeginPath();
            p.Arc(new Vector2(6.5f, 5.2f), 2.5f, 180f, 360f);
            p.Stroke();

            // Body
            p.BeginPath();
            p.MoveTo(new Vector2(2.8f, 5.6f));
            p.LineTo(new Vector2(10.2f, 5.6f));
            p.LineTo(new Vector2(10.2f, 11.4f));
            p.LineTo(new Vector2(2.8f, 11.4f));
            p.ClosePath();
            p.Fill();
        }
    }
}
