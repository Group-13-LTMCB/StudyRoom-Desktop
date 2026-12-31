using System;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using CozyFocus.Models;
using CozyFocus.UI;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class FocusTimerController : MonoBehaviour
{
    private UIDocument _uiDocument;
    private VisualElement _timerWidget;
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

    private VisualElement _cancelSessionModal;
    private Button _keepStudyingButton;
    private Button _confirmCancelButton;

    private float _totalDurationSeconds;
    private float _currentProgress = 1f;
    private int _lastDisplayedTotalSeconds = -1;
    private float _lastPaintedProgress = -1f;
    private bool _isZenMode;
    private readonly UIButtonClickSoundBinder _clickSoundBinder = new UIButtonClickSoundBinder();
    private ClickToMoveController _playerController;
    private bool _lockedPlayerInput;
    private Func<bool> _canStandUpGuard;

    private const float ProgressRepaintThreshold = 0.002f;

    /// <summary>Phát khi người chơi bật/tắt Zen Mode để các HUD phụ (DormAtmosphere, LibraryChat) đồng bộ ẩn/hiện.</summary>
    public static event Action<bool> OnZenModeChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        OnZenModeChanged = null;
    }

    private static readonly Color TrackRingColor = new Color(1f, 0.97f, 0.88f, 0.16f);
    private static readonly Color ActiveRingColor = new Color(0.40f, 0.73f, 0.42f, 1f); // #66BB6A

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
    }

    private void Start()
    {
        VisualElement root = _uiDocument.rootVisualElement;
        if (root == null) return;

        _timerWidget = root.Q<VisualElement>("TimerWidget");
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

        _cancelSessionModal = root.Q<VisualElement>("CancelSessionModal");
        _keepStudyingButton = root.Q<Button>("KeepStudyingButton");
        _confirmCancelButton = root.Q<Button>("ConfirmCancelButton");

        Color cream = new Color(1f, 0.973f, 0.882f, 1f);
        CozyIconBinder.Bind(_zenModeIcon, CozyIconType.Expand, cream);
        CozyIconBinder.Bind(_stopSessionIcon, CozyIconType.Stop, cream);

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

        BindClickSounds();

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

    private void OnDestroy()
    {
        _clickSoundBinder.Unbind();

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

        if (_playerController != null)
        {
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

        _chairHintPill?.AddToClassList("hidden");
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
        CloseCancelConfirmModal();
        SetZenMode(false);
        HideTimer();
    }

    private void HandleSessionCancelled()
    {
        CloseCancelConfirmModal();
        SetZenMode(false);
        HideTimer();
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

        // 2. Vẽ viền tiến trình xanh lá theo % thời gian còn lại
        if (_currentProgress > 0.001f)
        {
            painter.strokeColor = ActiveRingColor;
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
