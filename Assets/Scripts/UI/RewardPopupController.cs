using System;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using CozyFocus.Models;
using CozyFocus.UI;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class RewardPopupController : MonoBehaviour
{
    private UIDocument _uiDocument;
    private VisualElement _completionModal;
    private Label _completionSummaryLabel;
    private Label _earnedPointsLabel;
    private Label _totalPointsAfterLabel;
    private Button _continueButton;
    private Button _startBreakButton;
    private SessionSetupController _setupController;
    private readonly UIButtonClickSoundBinder _clickSoundBinder = new UIButtonClickSoundBinder();
    private ClickToMoveController _playerController;
    private bool _lockedPlayerInput;

    public event Action OnFlowCompleted;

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
        ReleasePlayerInputLock();
        SystemMenuController.RemoveEscapeHandler(this);
        _clickSoundBinder.Unbind();
    }

    private void Start()
    {
        VisualElement root = _uiDocument.rootVisualElement;
        if (root == null) return;

        _completionModal = root.Q<VisualElement>("CompletionModal");
        _completionSummaryLabel = root.Q<Label>("CompletionSummaryLabel");
        _earnedPointsLabel = root.Q<Label>("EarnedPointsLabel");
        _totalPointsAfterLabel = root.Q<Label>("TotalPointsAfterLabel");
        _continueButton = root.Q<Button>("ContinueButton");
        _startBreakButton = root.Q<Button>("StartBreakButton");
        _setupController = GetComponent<SessionSetupController>();

        CozyIconBinder.Bind(
            root.Q<VisualElement>("CompletionFlameIcon"),
            CozyIconType.Flame,
            new Color(1f, 0.44f, 0.26f, 1f),
            new Color(1f, 0.84f, 0.31f, 1f));

        Hide();

        if (_continueButton != null)
            _continueButton.clicked += HandleContinueClicked;
        if (_startBreakButton != null)
            _startBreakButton.clicked += HandleStartBreakClicked;

        BindClickSounds();

        if (FocusSessionManager.Instance != null)
            FocusSessionManager.Instance.OnRewardClaimed += HandleRewardClaimed;
    }

    private void OnDestroy()
    {
        _clickSoundBinder.Unbind();

        if (_continueButton != null)
            _continueButton.clicked -= HandleContinueClicked;
        if (_startBreakButton != null)
            _startBreakButton.clicked -= HandleStartBreakClicked;

        if (FocusSessionManager.Instance != null)
            FocusSessionManager.Instance.OnRewardClaimed -= HandleRewardClaimed;
    }

    private void HandleRewardClaimed(ClaimRewardResult result)
    {
        if (result == null) return;

        int minutes = FocusSessionManager.Instance != null ? FocusSessionManager.Instance.DurationMinutes : result.PointsEarned;
        string tag = FocusSessionManager.Instance != null && !string.IsNullOrWhiteSpace(FocusSessionManager.Instance.CurrentSessionTag)
            ? FocusSessionManager.Instance.CurrentSessionTag
            : (_setupController != null ? _setupController.CurrentSessionTag : "Study");

        if (_completionSummaryLabel != null)
            _completionSummaryLabel.text = $"{minutes} phút tập trung • {tag}";

        if (_earnedPointsLabel != null)
            _earnedPointsLabel.text = $"+{result.PointsEarned} Điểm rèn luyện";

        if (_totalPointsAfterLabel != null)
            _totalPointsAfterLabel.text = $"Tổng tích lũy: {result.NewTotalPoints} ĐRL";

        _completionModal?.RemoveFromClassList("hidden");
        AcquirePlayerInputLock();
        SystemMenuController.PushEscapeHandler(this, HandleEscapeKey);
        AudioManager.Instance?.PlayCompleteDingSfx();
    }

    private void BindClickSounds()
    {
        _uiDocument ??= GetComponent<UIDocument>();
        VisualElement root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
        if (root == null) return;

        _clickSoundBinder.Bind(root.Q<VisualElement>("CompletionModal"));
    }

    private void HandleContinueClicked()
    {
        Hide();
        OnFlowCompleted?.Invoke();
    }

    private void HandleStartBreakClicked()
    {
        Hide();
        GetComponent<FocusTimerController>()?.StartBreakTimer();
        OnFlowCompleted?.Invoke();
    }

    private void Hide()
    {
        _completionModal?.AddToClassList("hidden");
        ReleasePlayerInputLock();
        SystemMenuController.RemoveEscapeHandler(this);
    }

    private bool IsCompletionModalOpen => _completionModal != null && !_completionModal.ClassListContains("hidden");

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
        if (IsCompletionModalOpen)
        {
            HandleContinueClicked();
            return true;
        }
        return false;
    }
}
