using System;
using System.Collections.Generic;
using CozyFocus.Core;
using CozyFocus.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class SessionSetupController : MonoBehaviour
{
    [Header("Tùy chọn ghi đè loại phòng (để trống để tự nhận diện theo tên Scene)")]
    [SerializeField] private string overrideRoomType = "";

    private UIDocument _uiDocument;
    private VisualElement _sessionSetupModal;
    private SliderInt _durationSlider;
    private Label _durationValueLabel;
    private Label _estimatedRewardLabel;
    private TextField _sessionTagInput;
    private Button _startSessionButton;
    private Button _closeSetupButton;
    private Button _soundToggleButton;
    private VisualElement _soundToggleIcon;
    private VisualElement _errorBanner;
    private Label _errorMessageLabel;
    private Button _closeErrorButton;
    private Button _retryClaimButton;

    private readonly Dictionary<int, Button> _presetButtons = new Dictionary<int, Button>();
    private readonly List<Button> _quickTagButtons = new List<Button>();
    private readonly UIButtonClickSoundBinder _clickSoundBinder = new UIButtonClickSoundBinder();
    private IVisualElementScheduledItem _errorHideSchedule;
    private AudioManager _subscribedAudioManager;
    private CozyFocus.Gameplay.ClickToMoveController _seatSource;
    private bool _lockedPlayerInput;
    private Func<bool> _previousEscInterceptor;

    public string CurrentSessionTag =>
        (_sessionTagInput != null && !string.IsNullOrWhiteSpace(_sessionTagInput.value))
            ? _sessionTagInput.value.Trim()
            : "Study";

    public event Action<bool> OnSoundToggled;

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void OnEnable()
    {
        BindClickSounds();
        SubscribeAudioManager();
        RefreshSoundIcon();
    }

    private void OnDisable()
    {
        ReleasePlayerInputLock();
        RestoreEscapeInterceptor();
        _clickSoundBinder.Unbind();
        UnsubscribeAudioManager();
    }

    private void Start()
    {
        VisualElement root = _uiDocument.rootVisualElement;
        if (root == null) return;

        _sessionSetupModal = root.Q<VisualElement>("SessionSetupModal");
        _durationSlider = root.Q<SliderInt>("DurationSlider");
        _durationValueLabel = root.Q<Label>("DurationValueLabel");
        _estimatedRewardLabel = root.Q<Label>("EstimatedRewardLabel");
        _sessionTagInput = root.Q<TextField>("SessionTagInput");
        _startSessionButton = root.Q<Button>("StartSessionButton");
        _closeSetupButton = root.Q<Button>("CloseSetupButton");
        _soundToggleButton = root.Q<Button>("SoundToggleButton");
        _soundToggleIcon = root.Q<VisualElement>("SoundToggleIcon");
        _errorBanner = root.Q<VisualElement>("ErrorBanner");
        _errorMessageLabel = root.Q<Label>("ErrorMessageLabel");
        _closeErrorButton = root.Q<Button>("CloseErrorButton");
        _retryClaimButton = root.Q<Button>("RetryClaimButton");

        BindIcons(root);

        _durationSlider?.RegisterValueChangedCallback(OnSliderValueChanged);
        _sessionTagInput?.RegisterValueChangedCallback(OnSessionTagChanged);

        RegisterPresetButton(root, "Preset15Button", 15);
        RegisterPresetButton(root, "Preset25Button", 25);
        RegisterPresetButton(root, "Preset45Button", 45);
        RegisterPresetButton(root, "Preset60Button", 60);
        RegisterPresetButton(root, "Preset90Button", 90);

        RegisterQuickTagButton(root, "TagChipStudy");
        RegisterQuickTagButton(root, "TagChipExam");
        RegisterQuickTagButton(root, "TagChipCode");
        RegisterQuickTagButton(root, "TagChipMath");
        RegisterQuickTagButton(root, "TagChipEnglish");

        if (_startSessionButton != null)
            _startSessionButton.clicked += HandleStartClicked;
        if (_closeSetupButton != null)
            _closeSetupButton.clicked += HandleCloseClicked;
        if (_soundToggleButton != null)
            _soundToggleButton.clicked += HandleSoundToggled;
        if (_closeErrorButton != null)
            _closeErrorButton.clicked += HideError;
        if (_retryClaimButton != null)
            _retryClaimButton.clicked += HandleRetryClaimClicked;

        int initialMinutes = _durationSlider != null ? _durationSlider.value : 25;
        RefreshLabels(initialMinutes);
        RefreshQuickTagHighlight(CurrentSessionTag);
        SubscribeAudioManager();
        RefreshSoundIcon();
        BindClickSounds();

        if (FocusSessionManager.Instance != null)
        {
            FocusSessionManager.Instance.OnSessionStartPending += HandleStartPending;
            FocusSessionManager.Instance.OnSessionStarted += HandleSessionStarted;
            FocusSessionManager.Instance.OnSessionError += HandleSessionError;
            FocusSessionManager.Instance.OnRewardClaimed += HandleRewardClaimed;

            if (FocusSessionManager.Instance.CanRetryClaim)
                HandleSessionError("Không thể nhận Điểm rèn luyện. Vui lòng thử lại.");
        }

        _seatSource = FindFirstObjectByType<CozyFocus.Gameplay.ClickToMoveController>();
        if (_seatSource != null)
            _seatSource.OnSeatClicked += HandleSeatClicked;
    }

    private void OnDestroy()
    {
        if (_seatSource != null)
            _seatSource.OnSeatClicked -= HandleSeatClicked;

        _clickSoundBinder.Unbind();
        UnsubscribeAudioManager();
        _durationSlider?.UnregisterValueChangedCallback(OnSliderValueChanged);
        _sessionTagInput?.UnregisterValueChangedCallback(OnSessionTagChanged);

        if (_startSessionButton != null)
            _startSessionButton.clicked -= HandleStartClicked;
        if (_closeSetupButton != null)
            _closeSetupButton.clicked -= HandleCloseClicked;
        if (_soundToggleButton != null)
            _soundToggleButton.clicked -= HandleSoundToggled;
        if (_closeErrorButton != null)
            _closeErrorButton.clicked -= HideError;
        if (_retryClaimButton != null)
            _retryClaimButton.clicked -= HandleRetryClaimClicked;

        if (FocusSessionManager.Instance != null)
        {
            FocusSessionManager.Instance.OnSessionStartPending -= HandleStartPending;
            FocusSessionManager.Instance.OnSessionStarted -= HandleSessionStarted;
            FocusSessionManager.Instance.OnSessionError -= HandleSessionError;
            FocusSessionManager.Instance.OnRewardClaimed -= HandleRewardClaimed;
        }
    }

    private void BindIcons(VisualElement root)
    {
        Color cream = new Color(1f, 0.973f, 0.882f, 1f);
        Color green = new Color(0.18f, 0.49f, 0.20f, 1f);

        CozyIconBinder.Bind(root.Q<VisualElement>("RewardSparkleIcon"), CozyIconType.Sparkle, green);
        CozyIconBinder.Bind(root.Q<VisualElement>("CloseSetupIcon"), CozyIconType.Close, cream);
        CozyIconBinder.Bind(_soundToggleIcon, IsAudioMuted() ? CozyIconType.SoundOff : CozyIconType.SoundOn, cream, new Color(0.94f, 0.33f, 0.31f, 1f));
        CozyIconBinder.Bind(root.Q<VisualElement>("CloseErrorIcon"), CozyIconType.Close, cream);
    }

    private void BindClickSounds()
    {
        _uiDocument ??= GetComponent<UIDocument>();
        VisualElement root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
        if (root == null) return;

        _clickSoundBinder.Bind(root.Q<VisualElement>("SessionSetupModal"), "StartSessionButton", "SoundToggleButton");
        _clickSoundBinder.BindAdditional(root.Q<VisualElement>("ErrorBanner"));
    }

    private void RegisterPresetButton(VisualElement root, string buttonName, int minutes)
    {
        Button btn = root.Q<Button>(buttonName);
        if (btn == null) return;

        _presetButtons[minutes] = btn;
        btn.clicked += () =>
        {
            if (_durationSlider != null)
                _durationSlider.value = minutes;
        };
    }

    private void RegisterQuickTagButton(VisualElement root, string buttonName)
    {
        Button btn = root.Q<Button>(buttonName);
        if (btn == null) return;

        _quickTagButtons.Add(btn);
        btn.clicked += () =>
        {
            if (_sessionTagInput != null)
                _sessionTagInput.value = btn.text;
        };
    }

    private void OnSliderValueChanged(ChangeEvent<int> evt)
    {
        RefreshLabels(evt.newValue);
    }

    private void OnSessionTagChanged(ChangeEvent<string> evt)
    {
        RefreshQuickTagHighlight(evt.newValue);
        if (FocusSessionManager.Instance != null && !FocusSessionManager.Instance.IsSessionActive)
            FocusSessionManager.Instance.SetSessionTag(CurrentSessionTag);
    }

    private void RefreshLabels(int minutes)
    {
        if (_durationValueLabel != null)
            _durationValueLabel.text = minutes.ToString();

        if (_estimatedRewardLabel != null)
            _estimatedRewardLabel.text = $"Phần thưởng: +{minutes} Điểm rèn luyện";

        foreach (var pair in _presetButtons)
        {
            if (pair.Key == minutes)
                pair.Value.AddToClassList("preset-chip--active");
            else
                pair.Value.RemoveFromClassList("preset-chip--active");
        }
    }

    private void RefreshQuickTagHighlight(string currentTag)
    {
        string normalized = string.IsNullOrWhiteSpace(currentTag) ? string.Empty : currentTag.Trim();
        for (int i = 0; i < _quickTagButtons.Count; i++)
        {
            var btn = _quickTagButtons[i];
            if (string.Equals(btn.text, normalized, StringComparison.OrdinalIgnoreCase))
                btn.AddToClassList("quick-tag-chip--active");
            else
                btn.RemoveFromClassList("quick-tag-chip--active");
        }
    }

    private void HandleStartClicked()
    {
        int selectedMinutes = _durationSlider != null ? _durationSlider.value : 25;
        string roomType = ResolveRoomType();

        HideError();

        if (FocusSessionManager.Instance != null)
        {
            FocusSessionManager.Instance.SetSessionTag(CurrentSessionTag);
            FocusSessionManager.Instance.StartSession(selectedMinutes, roomType, CurrentSessionTag);
        }
        else
        {
            AudioManager.Instance?.PlayClickSfx();
            ShowError("Không tìm thấy FocusSessionManager trên [Services].");
        }
    }

    private void HandleSeatClicked()
    {
        FocusSessionManager manager = FocusSessionManager.Instance;
        if (IsOpen || (manager != null && (manager.IsSessionActive || manager.IsBusy)))
            return;
        Show();
    }

    private void HandleCloseClicked()
    {
        Hide();
    }

    private string ResolveRoomType()
    {
        if (!string.IsNullOrWhiteSpace(overrideRoomType))
            return overrideRoomType.Trim();

        string activeSceneName = SceneManager.GetActiveScene().name;
        if (!string.IsNullOrEmpty(activeSceneName) &&
            activeSceneName.IndexOf("library", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "library";
        }

        return "dorm";
    }

    private void HandleStartPending()
    {
        if (_startSessionButton != null)
        {
            _startSessionButton.SetEnabled(false);
            _startSessionButton.text = "Đang kết nối...";
        }
    }

    private void HandleSessionStarted(string sessionId, int durationMinutes, DateTime startUtc, DateTime endUtc)
    {
        ResetStartButton();
        HideError();
        Hide();
        AudioManager.Instance?.PlaySessionStartSfx();
    }

    private void HandleSessionError(string errorMessage)
    {
        ResetStartButton();
        ResetRetryClaimButton();
        bool canRetryClaim = FocusSessionManager.Instance != null &&
                             FocusSessionManager.Instance.CanRetryClaim;
        if (_retryClaimButton != null)
            _retryClaimButton.style.display = canRetryClaim ? DisplayStyle.Flex : DisplayStyle.None;
        if (_closeErrorButton != null)
            _closeErrorButton.style.display = canRetryClaim ? DisplayStyle.None : DisplayStyle.Flex;
        ShowError(errorMessage);
    }

    private void HandleRewardClaimed(CozyFocus.Models.ClaimRewardResult result)
    {
        ResetRetryClaimButton();
        HideError();
    }

    private void HandleRetryClaimClicked()
    {
        if (FocusSessionManager.Instance == null || !FocusSessionManager.Instance.CanRetryClaim)
            return;

        if (_retryClaimButton != null)
        {
            _retryClaimButton.SetEnabled(false);
            _retryClaimButton.text = "Đang thử lại...";
        }

        FocusSessionManager.Instance.RetryClaimReward();
    }

    private void ResetRetryClaimButton()
    {
        if (_retryClaimButton == null) return;
        _retryClaimButton.SetEnabled(true);
        _retryClaimButton.text = "Thử lại";
        _retryClaimButton.style.display = DisplayStyle.None;
    }

    private void ResetStartButton()
    {
        if (_startSessionButton != null)
        {
            _startSessionButton.SetEnabled(true);
            _startSessionButton.text = "Bắt đầu tập trung";
        }
    }

    private void HandleSoundToggled()
    {
        AudioManager manager = AudioManager.EnsureInstance();
        if (manager == null) return;

        SubscribeAudioManager();
        bool newMuted = manager.ToggleMute();
        RefreshSoundIcon();
        if (!newMuted) manager.PlayClickSfx();

        OnSoundToggled?.Invoke(newMuted);
    }

    private void SubscribeAudioManager()
    {
        AudioManager current = AudioManager.Instance;
        if (current == null || _subscribedAudioManager == current) return;

        UnsubscribeAudioManager();
        _subscribedAudioManager = current;
        _subscribedAudioManager.OnMuteChanged += HandleAudioMuteChanged;
    }

    private void UnsubscribeAudioManager()
    {
        if (_subscribedAudioManager == null) return;
        _subscribedAudioManager.OnMuteChanged -= HandleAudioMuteChanged;
        _subscribedAudioManager = null;
    }

    private void HandleAudioMuteChanged(bool _)
    {
        RefreshSoundIcon();
    }

    private static bool IsAudioMuted()
    {
        return AudioManager.Instance != null && AudioManager.Instance.IsMuted;
    }

    private void RefreshSoundIcon()
    {
        CozyIconBinder.UpdateType(_soundToggleIcon, IsAudioMuted() ? CozyIconType.SoundOff : CozyIconType.SoundOn);
    }

    public void Show()
    {
        ResetStartButton();
        HideError();
        RefreshSoundIcon();
        _sessionSetupModal?.RemoveFromClassList("hidden");
        AcquirePlayerInputLock();
        RegisterEscapeInterceptor();
        AudioManager.Instance?.PlayPopupOpenSfx();
    }

    public void Hide()
    {
        _sessionSetupModal?.AddToClassList("hidden");
        ReleasePlayerInputLock();
        RestoreEscapeInterceptor();
    }

    private void AcquirePlayerInputLock()
    {
        if (_lockedPlayerInput) return;
        if (_seatSource == null)
            _seatSource = FindFirstObjectByType<CozyFocus.Gameplay.ClickToMoveController>();
        if (_seatSource != null)
        {
            _seatSource.SetInputLocked(this, true);
            _lockedPlayerInput = true;
        }
    }

    private void ReleasePlayerInputLock()
    {
        if (!_lockedPlayerInput) return;
        _lockedPlayerInput = false;
        if (_seatSource != null)
            _seatSource.SetInputLocked(this, false);
    }

    private void RegisterEscapeInterceptor()
    {
        if (SystemMenuController.ExternalEscapeInterceptor == (Func<bool>)HandleEscapeKey)
            return;
        _previousEscInterceptor = SystemMenuController.ExternalEscapeInterceptor;
        SystemMenuController.ExternalEscapeInterceptor = HandleEscapeKey;
    }

    private void RestoreEscapeInterceptor()
    {
        if (SystemMenuController.ExternalEscapeInterceptor == (Func<bool>)HandleEscapeKey)
            SystemMenuController.ExternalEscapeInterceptor = _previousEscInterceptor;
        _previousEscInterceptor = null;
    }

    private bool HandleEscapeKey()
    {
        if (IsOpen)
        {
            Hide();
            return true;
        }
        return _previousEscInterceptor != null && _previousEscInterceptor.Invoke();
    }

    private void ShowError(string message)
    {
        if (_errorMessageLabel != null)
            _errorMessageLabel.text = message;

        _errorBanner?.RemoveFromClassList("hidden");
        _errorHideSchedule?.Pause();
        bool claimNeedsRetry = FocusSessionManager.Instance != null &&
                               FocusSessionManager.Instance.CanRetryClaim;
        if (_errorBanner != null && !claimNeedsRetry)
            _errorHideSchedule = _errorBanner.schedule.Execute(HideError).StartingIn(4500);
    }

    private void HideError()
    {
        _errorHideSchedule?.Pause();
        _errorBanner?.AddToClassList("hidden");
        ResetRetryClaimButton();
        if (_closeErrorButton != null)
            _closeErrorButton.style.display = DisplayStyle.Flex;
    }

    public bool IsOpen => _sessionSetupModal != null && !_sessionSetupModal.ClassListContains("hidden");
}
