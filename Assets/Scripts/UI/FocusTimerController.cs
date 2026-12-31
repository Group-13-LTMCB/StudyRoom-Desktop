using System;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using CozyFocus.Models;
using CozyFocus.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class FocusTimerController : MonoBehaviour
{
    public const int DefaultBreakDurationSeconds = 5 * 60;

    private UIDocument _uiDocument;
    private VisualElement _timerWidget;
    private VisualElement _timerStatusDot;
    private Label _timerTagLabel;
    private Label _timerLabel;
    private VisualElement _timerProgressRing;
    private TextField _sessionTagInput;

    private Button _zenModeButton;
    private VisualElement _zenModeIcon;
    private Button _stopSessionButton;
    private VisualElement _stopSessionIcon;

    private VisualElement _profileHudContainer;
    private VisualElement _trainingPointsHud;
    private VisualElement _chairHintPill;
    private Label _chairHintLabel;
    private Button _standUpButton;

    private VisualElement _cancelSessionModal;
    private Button _keepStudyingButton;
    private Button _confirmCancelButton;

    private float _totalDurationSeconds;
    private float _currentProgress = 1f;
    private int _lastDisplayedTotalSeconds = -1;
    private float _lastPaintedProgress = -1f;
    private bool _isZenMode;
    private bool _isBreakActive;
    private double _breakEndRealtimeSeconds;
    private float _sceneHintExpiresAt;
    private bool _hasSatOnce;
    private int _lastChairHintMode = -1;
    private readonly UIButtonClickSoundBinder _clickSoundBinder = new UIButtonClickSoundBinder();
    private readonly CozyRuntimeTooltipBinder _tooltipBinder = new CozyRuntimeTooltipBinder();
    private ClickToMoveController _playerController;
    private bool _lockedPlayerInput;
    private Func<bool> _canStandUpGuard;

    public bool IsBreakActive => _isBreakActive;

    private const float ProgressRepaintThreshold = 0.002f;

    private static readonly Color TrackRingColor = new Color(1f, 0.97f, 0.88f, 0.16f);
    private static readonly Color ActiveRingColor = new Color(0.40f, 0.73f, 0.42f, 1f); // #66BB6A
    private static readonly Color BreakRingColor = new Color(0.957f, 0.722f, 0.376f, 1f); // #F4B860

    /// <summary>Phát khi người chơi bật/tắt Zen Mode để các HUD phụ (DormAtmosphere, LibraryChat) đồng bộ ẩn/hiện.</summary>
    public static event Action<bool> OnZenModeChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnZenModeChanged = null;
    }

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void OnEnable()
    {
        BindClickSounds();
    }

    private void OnDisable()
    {
        if (_isZenMode)
            SetZenMode(false);
        ReleasePlayerInputLock();
        SystemMenuController.RemoveEscapeHandler(this);
        _clickSoundBinder.Unbind();
        _tooltipBinder.Unbind();
    }

    private void Start()
    {
        VisualElement root = _uiDocument.rootVisualElement;
        if (root == null) return;

        _timerWidget = root.Q<VisualElement>("TimerWidget");
        _timerStatusDot = _timerWidget?.Q<VisualElement>(className: "green-dot");
        _timerTagLabel = root.Q<Label>("TimerTagLabel");
        _timerLabel = root.Q<Label>("TimerLabel");
        _timerProgressRing = root.Q<VisualElement>("TimerProgressRing");
        _sessionTagInput = root.Q<TextField>("SessionTagInput");

        _zenModeButton = root.Q<Button>("ZenModeButton");
        _zenModeIcon = root.Q<VisualElement>("ZenModeIcon");
        _stopSessionButton = root.Q<Button>("StopSessionButton");
        _stopSessionIcon = root.Q<VisualElement>("StopSessionIcon");

        _profileHudContainer = root.Q<VisualElement>("ProfileHudContainer");
        _trainingPointsHud = root.Q<VisualElement>("TrainingPointsHUD");
        _chairHintPill = root.Q<VisualElement>("ChairHintPill");
        _chairHintLabel = root.Q<Label>("ChairHintLabel");
        _standUpButton = root.Q<Button>("StandUpButton");

        _cancelSessionModal = root.Q<VisualElement>("CancelSessionModal");
        _keepStudyingButton = root.Q<Button>("KeepStudyingButton");
        _confirmCancelButton = root.Q<Button>("ConfirmCancelButton");

        Color cream = new Color(1f, 0.973f, 0.882f, 1f);
        CozyIconBinder.Bind(_zenModeIcon, CozyIconType.Expand, cream);
        CozyIconBinder.Bind(_stopSessionIcon, CozyIconType.Stop, cream);
        CozyIconBinder.Bind(root.Q<VisualElement>("ChairHintIcon"), CozyIconType.Chair, cream);

        if (_timerProgressRing != null)
            _timerProgressRing.generateVisualContent += OnGenerateProgressRing;

        if (_zenModeButton != null)
            _zenModeButton.clicked += ToggleZenMode;
        if (_stopSessionButton != null)
            _stopSessionButton.clicked += OpenCancelConfirmModal;
        if (_keepStudyingButton != null)
            _keepStudyingButton.clicked += CloseCancelConfirmModal;
        if (_confirmCancelButton != null)
            _confirmCancelButton.clicked += ConfirmCancelSession;
        if (_standUpButton != null)
            _standUpButton.clicked += HandleStandUpButtonClicked;

        BindClickSounds();
        _tooltipBinder.Bind(_uiDocument);
        _sceneHintExpiresAt = Time.unscaledTime + 8f;
        _lastChairHintMode = -1;

        if (_playerController == null)
            _playerController = FindFirstObjectByType<ClickToMoveController>();
        if (_playerController != null)
        {
            _canStandUpGuard = CanPlayerStandUp;
            _playerController.CanStandUpGuard = _canStandUpGuard;
            _playerController.OnStandUpBlocked += HandleStandUpBlocked;
        }

        if (FocusSessionManager.Instance != null)
        {
            FocusSessionManager.Instance.OnSessionStarted += HandleSessionStarted;
            FocusSessionManager.Instance.OnTimerTick += HandleTimerTick;
            FocusSessionManager.Instance.OnRewardClaimed += HandleRewardClaimed;
            FocusSessionManager.Instance.OnSessionCancelled += HandleSessionCancelled;

            if (FocusSessionManager.Instance.IsSessionActive)
            {
                _totalDurationSeconds = Mathf.Max(1f, FocusSessionManager.Instance.DurationMinutes * 60f);
                if (_timerTagLabel != null)
                {
                    _timerTagLabel.text = string.IsNullOrWhiteSpace(FocusSessionManager.Instance.CurrentSessionTag)
                        ? "Study"
                        : FocusSessionManager.Instance.CurrentSessionTag;
                }
                _playerController?.SetFocusStudyMode(true);
                ShowTimer();
                HandleTimerTick(FocusSessionManager.Instance.RemainingSeconds);
            }
            else
            {
                HideTimer();
            }
        }
        else
        {
            HideTimer();
        }
    }

    private void Update()
    {
        if (_isBreakActive)
        {
            float rem = FocusSessionManager.ComputeRemainingSecondsMonotonic(_breakEndRealtimeSeconds, Time.realtimeSinceStartupAsDouble);
            HandleTimerTick(rem);
            if (rem <= 0f)
            {
                StopBreakTimer(hideWidget: true);
                AudioManager.Instance?.PlayCompleteDingSfx();
                LibraryOccupancyHudController.Instance?.ShowToast("Hết giờ nghỉ giải lao! Sẵn sàng cho phiên học tiếp theo nhé.");
            }
        }

        UpdateChairHintAndSpaceShortcut();
    }

    private void OnDestroy()
    {
        _clickSoundBinder.Unbind();
        _tooltipBinder.Unbind();

        if (_timerProgressRing != null)
            _timerProgressRing.generateVisualContent -= OnGenerateProgressRing;

        if (_zenModeButton != null)
            _zenModeButton.clicked -= ToggleZenMode;
        if (_stopSessionButton != null)
            _stopSessionButton.clicked -= OpenCancelConfirmModal;
        if (_keepStudyingButton != null)
            _keepStudyingButton.clicked -= CloseCancelConfirmModal;
        if (_confirmCancelButton != null)
            _confirmCancelButton.clicked -= ConfirmCancelSession;
        if (_standUpButton != null)
            _standUpButton.clicked -= HandleStandUpButtonClicked;

        if (_playerController != null)
        {
            _playerController.SetFocusStudyMode(false);
            if (_playerController.CanStandUpGuard == _canStandUpGuard)
                _playerController.CanStandUpGuard = null;
            _playerController.OnStandUpBlocked -= HandleStandUpBlocked;
        }

        if (FocusSessionManager.Instance != null)
        {
            FocusSessionManager.Instance.OnSessionStarted -= HandleSessionStarted;
            FocusSessionManager.Instance.OnTimerTick -= HandleTimerTick;
            FocusSessionManager.Instance.OnRewardClaimed -= HandleRewardClaimed;
            FocusSessionManager.Instance.OnSessionCancelled -= HandleSessionCancelled;
        }
    }

    private void HandleSessionStarted(string sessionId, int durationMinutes, DateTime startUtc, DateTime endUtc)
    {
        StopBreakTimer(hideWidget: false);
        _totalDurationSeconds = Mathf.Max(1f, durationMinutes * 60f);

        if (_timerTagLabel != null)
        {
            string tagText = FocusSessionManager.Instance != null && !string.IsNullOrWhiteSpace(FocusSessionManager.Instance.CurrentSessionTag)
                ? FocusSessionManager.Instance.CurrentSessionTag
                : ((_sessionTagInput != null && !string.IsNullOrWhiteSpace(_sessionTagInput.value))
                    ? _sessionTagInput.value.Trim()
                    : "Study");
            _timerTagLabel.text = tagText;
        }

        _playerController?.SetFocusStudyMode(true);
        _chairHintPill?.AddToClassList("hidden");
        _lastChairHintMode = 0;
        ShowTimer();
        HandleTimerTick(_totalDurationSeconds);
    }

    private void HandleTimerTick(float remainingSeconds)
    {
        int totalSeconds = Mathf.Max(0, Mathf.CeilToInt(remainingSeconds));
        if (_timerLabel != null && totalSeconds != _lastDisplayedTotalSeconds)
        {
            _lastDisplayedTotalSeconds = totalSeconds;
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            _timerLabel.text = $"{minutes:00}:{seconds:00}";
        }

        float newProgress = _totalDurationSeconds > 0f
            ? Mathf.Clamp01(remainingSeconds / _totalDurationSeconds)
            : 0f;

        _currentProgress = newProgress;

        bool shouldRepaint = _lastPaintedProgress < 0f
            || Mathf.Abs(newProgress - _lastPaintedProgress) >= ProgressRepaintThreshold
            || (newProgress <= 0f && _lastPaintedProgress > 0f);

        if (shouldRepaint)
        {
            _lastPaintedProgress = newProgress;
            _timerProgressRing?.MarkDirtyRepaint();
        }
    }

    private void HandleRewardClaimed(ClaimRewardResult result)
    {
        _playerController?.SetFocusStudyMode(false);
        CloseCancelConfirmModal();
        SetZenMode(false);
        HideTimer();
    }

    private void HandleSessionCancelled()
    {
        _playerController?.SetFocusStudyMode(false);
        CloseCancelConfirmModal();
        SetZenMode(false);
        HideTimer();
    }

    public void StartBreakTimer(int durationSeconds = DefaultBreakDurationSeconds)
    {
        int clampedSeconds = Mathf.Max(60, durationSeconds);
        _isBreakActive = true;
        _totalDurationSeconds = clampedSeconds;
        _breakEndRealtimeSeconds = Time.realtimeSinceStartupAsDouble + clampedSeconds;

        if (_timerTagLabel != null)
            _timerTagLabel.text = "Nghỉ giải lao";

        _timerWidget?.AddToClassList("timer-card--break");
        _timerStatusDot?.AddToClassList("green-dot--break");
        _chairHintPill?.AddToClassList("hidden");
        _lastChairHintMode = 0;

        ShowTimer();
        HandleTimerTick(clampedSeconds);
    }

    public void StopBreakTimer(bool hideWidget = true)
    {
        _isBreakActive = false;
        _breakEndRealtimeSeconds = 0d;
        _timerWidget?.RemoveFromClassList("timer-card--break");
        _timerStatusDot?.RemoveFromClassList("green-dot--break");

        if (hideWidget)
            HideTimer();
    }

    private void HandleStandUpButtonClicked()
    {
        AudioManager.Instance?.PlayClickSfx();
        _playerController?.ToggleSitOrStand();
    }

    private void UpdateChairHintAndSpaceShortcut()
    {
        if (_chairHintPill == null) return;

        bool sessionActive = FocusSessionManager.Instance != null && FocusSessionManager.Instance.IsSessionActive;
        bool menuOpen = SystemMenuController.Instance != null && SystemMenuController.Instance.IsMenuOpen;
        bool blocked = _isZenMode
            || _isBreakActive
            || sessionActive
            || menuOpen
            || _playerController == null
            || _playerController.IsInputLocked;

        int mode = 0;
        if (!blocked)
        {
            if (_playerController.IsSeated)
            {
                _hasSatOnce = true;
                mode = 1;

                Keyboard kb = Keyboard.current;
                if (kb != null && kb.spaceKey.wasPressedThisFrame && !IsAnyTextFieldFocused())
                    _playerController.ToggleSitOrStand();
            }
            else if (!_hasSatOnce && Time.unscaledTime < _sceneHintExpiresAt)
            {
                mode = 2;
            }
        }

        if (mode == _lastChairHintMode) return;
        _lastChairHintMode = mode;

        if (mode == 0)
        {
            _chairHintPill.AddToClassList("hidden");
            _chairHintPill.pickingMode = PickingMode.Ignore;
            _standUpButton?.AddToClassList("hidden");
        }
        else if (mode == 1)
        {
            if (_chairHintLabel != null)
                _chairHintLabel.text = "Đang ngồi · Nhấn ra sàn hoặc [Space] để đứng dậy";
            _standUpButton?.RemoveFromClassList("hidden");
            _chairHintPill.RemoveFromClassList("hidden");
            _chairHintPill.pickingMode = PickingMode.Ignore;
        }
        else
        {
            if (_chairHintLabel != null)
                _chairHintLabel.text = "Nhấn vào ghế để học · Nhấn cửa để mở Bản đồ";
            _standUpButton?.AddToClassList("hidden");
            _chairHintPill.RemoveFromClassList("hidden");
            _chairHintPill.pickingMode = PickingMode.Ignore;
        }
    }

    private bool IsAnyTextFieldFocused()
    {
        UIDocument[] docs = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude);
        for (int i = 0; i < docs.Length; i++)
        {
            VisualElement root = docs[i] != null ? docs[i].rootVisualElement : null;
            Focusable focused = root?.focusController?.focusedElement;
            if (focused is TextField)
                return true;
            if (focused is VisualElement ve && ve.GetFirstAncestorOfType<TextField>() != null)
                return true;
        }
        return false;
    }

    private void BindClickSounds()
    {
        _uiDocument ??= GetComponent<UIDocument>();
        VisualElement root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
        if (root == null) return;

        _clickSoundBinder.Bind(root.Q<VisualElement>("TimerWidget"));
        _clickSoundBinder.BindAdditional(root.Q<VisualElement>("CancelSessionModal"));
    }

    private void ToggleZenMode()
    {
        SetZenMode(!_isZenMode);
    }

    private void SetZenMode(bool enabled)
    {
        _isZenMode = enabled;
        CozyIconBinder.UpdateType(_zenModeIcon, enabled ? CozyIconType.Minimize : CozyIconType.Expand);

        if (enabled)
        {
            _profileHudContainer?.AddToClassList("hidden");
            _trainingPointsHud?.AddToClassList("hidden");
            _chairHintPill?.AddToClassList("hidden");
        }
        else
        {
            _profileHudContainer?.RemoveFromClassList("hidden");
            _trainingPointsHud?.RemoveFromClassList("hidden");
        }

        OnZenModeChanged?.Invoke(enabled);
    }

    private void OpenCancelConfirmModal()
    {
        if (_isBreakActive)
        {
            StopBreakTimer(hideWidget: true);
            return;
        }

        _cancelSessionModal?.RemoveFromClassList("hidden");
        AcquirePlayerInputLock();
        SystemMenuController.PushEscapeHandler(this, HandleEscapeKey);
    }

    private void CloseCancelConfirmModal()
    {
        _cancelSessionModal?.AddToClassList("hidden");
        ReleasePlayerInputLock();
        SystemMenuController.RemoveEscapeHandler(this);
    }

    private bool IsCancelModalOpen => _cancelSessionModal != null && !_cancelSessionModal.ClassListContains("hidden");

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
        if (IsCancelModalOpen)
        {
            CloseCancelConfirmModal();
            return true;
        }
        return false;
    }

    private void ConfirmCancelSession()
    {
        CloseCancelConfirmModal();
        FocusSessionManager.Instance?.CancelLocalSession();
        if (_playerController != null && _playerController.IsSeated)
            _playerController.StandUp();
    }

    private static bool CanPlayerStandUp()
    {
        return FocusSessionManager.Instance == null || !FocusSessionManager.Instance.IsSessionActive;
    }

    private void HandleStandUpBlocked()
    {
        if (!IsCancelModalOpen)
            OpenCancelConfirmModal();
    }

    private void OnGenerateProgressRing(MeshGenerationContext mgc)
    {
        Rect rect = _timerProgressRing.contentRect;
        if (rect.width <= 4f || rect.height <= 4f) return;

        const float strokeWidth = 4f;
        const float borderRadius = 20f;
        float inset = strokeWidth * 0.5f;

        float left = inset;
        float top = inset;
        float right = rect.width - inset;
        float bottom = rect.height - inset;
        float w = right - left;
        float h = bottom - top;
        float r = Mathf.Clamp(borderRadius - inset, 0f, Mathf.Min(w, h) * 0.5f);

        var painter = mgc.painter2D;
        painter.lineWidth = strokeWidth;
        painter.lineCap = LineCap.Round;

        // 1. Vẽ viền nền mờ toàn chu vi
        painter.strokeColor = TrackRingColor;
        StrokeRoundedRectProgress(painter, left, top, right, bottom, r, 1f);

        // 2. Vẽ viền tiến trình xanh lá (hoặc vàng ấm khi nghỉ giải lao) theo % thời gian còn lại
        if (_currentProgress > 0.001f)
        {
            painter.strokeColor = _isBreakActive ? BreakRingColor : ActiveRingColor;
            StrokeRoundedRectProgress(painter, left, top, right, bottom, r, _currentProgress);
        }
    }

    private void StrokeRoundedRectProgress(
        Painter2D painter, float left, float top, float right, float bottom, float r, float progress)
    {
        float w = right - left;
        float h = bottom - top;
        float cx = left + w * 0.5f;

        float halfTop = Mathf.Max(0f, (w * 0.5f) - r);
        float verticalLen = Mathf.Max(0f, h - 2f * r);
        float bottomLen = Mathf.Max(0f, w - 2f * r);
        float arcLen = 0.5f * Mathf.PI * r;

        float totalPerimeter = (2f * halfTop) + (2f * verticalLen) + bottomLen + (4f * arcLen);
        float remaining = totalPerimeter * Mathf.Clamp01(progress);
        if (remaining <= 0f) return;

        painter.BeginPath();
        painter.MoveTo(new Vector2(cx, top));

        if (!DrawLineStep(painter, new Vector2(cx, top), new Vector2(right - r, top), halfTop, ref remaining))
        { painter.Stroke(); return; }

        if (!DrawArcStep(painter, new Vector2(right - r, top + r), r, -90f, 90f, arcLen, ref remaining))
        { painter.Stroke(); return; }

        if (!DrawLineStep(painter, new Vector2(right, top + r), new Vector2(right, bottom - r), verticalLen, ref remaining))
        { painter.Stroke(); return; }

        if (!DrawArcStep(painter, new Vector2(right - r, bottom - r), r, 0f, 90f, arcLen, ref remaining))
        { painter.Stroke(); return; }

        if (!DrawLineStep(painter, new Vector2(right - r, bottom), new Vector2(left + r, bottom), bottomLen, ref remaining))
        { painter.Stroke(); return; }

        if (!DrawArcStep(painter, new Vector2(left + r, bottom - r), r, 90f, 90f, arcLen, ref remaining))
        { painter.Stroke(); return; }

        if (!DrawLineStep(painter, new Vector2(left, bottom - r), new Vector2(left, top + r), verticalLen, ref remaining))
        { painter.Stroke(); return; }

        if (!DrawArcStep(painter, new Vector2(left + r, top + r), r, 180f, 90f, arcLen, ref remaining))
        { painter.Stroke(); return; }

        DrawLineStep(painter, new Vector2(left + r, top), new Vector2(cx, top), halfTop, ref remaining);
        painter.Stroke();
    }

    private bool DrawLineStep(Painter2D painter, Vector2 from, Vector2 to, float segLen, ref float remaining)
    {
        if (segLen <= 0.0001f) return true;

        if (remaining >= segLen)
        {
            painter.LineTo(to);
            remaining -= segLen;
            return true;
        }

        float t = remaining / segLen;
        painter.LineTo(Vector2.Lerp(from, to, t));
        remaining = 0f;
        return false;
    }

    private bool DrawArcStep(Painter2D painter, Vector2 center, float r, float startDeg, float sweepDeg, float arcLen, ref float remaining)
    {
        if (arcLen <= 0.0001f) return true;

        if (remaining >= arcLen)
        {
            painter.Arc(center, r, Angle.Degrees(startDeg), Angle.Degrees(startDeg + sweepDeg), ArcDirection.Clockwise);
            remaining -= arcLen;
            return true;
        }

        float t = remaining / arcLen;
        painter.Arc(center, r, Angle.Degrees(startDeg), Angle.Degrees(startDeg + sweepDeg * t), ArcDirection.Clockwise);
        remaining = 0f;
        return false;
    }

    private void ShowTimer()
    {
        _lastDisplayedTotalSeconds = -1;
        _lastPaintedProgress = -1f;
        _timerWidget?.RemoveFromClassList("hidden");
    }

    private void HideTimer()
    {
        _lastDisplayedTotalSeconds = -1;
        _lastPaintedProgress = -1f;
        _timerWidget?.AddToClassList("hidden");
    }
}
