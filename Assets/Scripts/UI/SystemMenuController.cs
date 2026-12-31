using System;
using System.Collections.Generic;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class SystemMenuController : MonoBehaviour
    {
        public static SystemMenuController Instance { get; private set; }

        [Header("Tùy chọn tồn tại xuyên suốt các Scene")]
        [SerializeField] private bool persistAcrossScenes = true;

        /// <summary>
        /// Legacy fallback interceptor. New modals should prefer <see cref="PushEscapeHandler"/>
        /// and <see cref="RemoveEscapeHandler"/> so out-of-order closes never corrupt the ESC chain.
        /// </summary>
        public static Func<bool> ExternalEscapeInterceptor;

        private struct EscapeHandlerEntry
        {
            public object Owner;
            public Func<bool> Handler;
        }

        private static readonly List<EscapeHandlerEntry> EscapeStack = new List<EscapeHandlerEntry>();
        private static int _escapeConsumedFrame = -1;

        public static bool IsEscapeConsumedThisFrame => _escapeConsumedFrame == Time.frameCount;

        public static void ConsumeEscapeThisFrame()
        {
            _escapeConsumedFrame = Time.frameCount;
        }

        public static int ActiveEscapeHandlerCount
        {
            get
            {
                PruneDeadEscapeHandlers();
                return EscapeStack.Count;
            }
        }

        public static void PushEscapeHandler(object owner, Func<bool> handler)
        {
            if (owner == null || handler == null) return;
            RemoveEscapeHandler(owner);
            EscapeStack.Add(new EscapeHandlerEntry { Owner = owner, Handler = handler });
        }

        public static void RemoveEscapeHandler(object owner)
        {
            if (owner == null) return;
            for (int i = EscapeStack.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(EscapeStack[i].Owner, owner))
                    EscapeStack.RemoveAt(i);
            }
        }

        public static void ClearEscapeHandlers()
        {
            EscapeStack.Clear();
            _escapeConsumedFrame = -1;
        }

        public static bool TryInvokeEscapeHandlers()
        {
            for (int i = EscapeStack.Count - 1; i >= 0; i--)
            {
                EscapeHandlerEntry entry = EscapeStack[i];
                if (entry.Owner is UnityEngine.Object unityObj && unityObj == null)
                {
                    EscapeStack.RemoveAt(i);
                    continue;
                }

                if (entry.Handler != null && entry.Handler.Invoke())
                    return true;
            }

            return ExternalEscapeInterceptor != null && ExternalEscapeInterceptor.Invoke();
        }

        private static void PruneDeadEscapeHandlers()
        {
            for (int i = EscapeStack.Count - 1; i >= 0; i--)
            {
                if (EscapeStack[i].Owner is UnityEngine.Object unityObj && unityObj == null)
                    EscapeStack.RemoveAt(i);
            }
        }

        public bool IsMenuOpen =>
            _exitMenuBackdrop != null && !_exitMenuBackdrop.ClassListContains("sys-hidden");

        private UIDocument _uiDocument;
        private VisualElement _exitMenuBackdrop;
        private Label _exitMenuTitleLabel;
        private Label _exitMenuSubtitleLabel;

        private VisualElement _exitMainSection;
        private Label _exitMenuNoticeLabel;
        private Button _exitResumeButton;
        private Button _exitLogoutToLoginButton;
        private Label _exitLogoutToLoginLabel;
        private Button _exitQuitButton;

        private VisualElement _exitQuitConfirmSection;
        private Label _exitQuitConfirmText;
        private Button _exitSignOutAndQuitButton;
        private Button _exitKeepSessionAndQuitButton;
        private Button _exitCancelQuitButton;

        private Slider _bgmVolumeSlider;
        private Slider _sfxVolumeSlider;
        private Label _bgmVolumeValueLabel;
        private Label _sfxVolumeValueLabel;
        private Button _muteToggleButton;
        private AudioManager _subscribedAudioManager;

        private readonly UIButtonClickSoundBinder _clickSoundBinder = new UIButtonClickSoundBinder();
        private ClickToMoveController _lockedPlayerController;
        private bool _isBusy;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            ExternalEscapeInterceptor = null;
            EscapeStack.Clear();
            _escapeConsumedFrame = -1;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            if (persistAcrossScenes)
            {
                // DontDestroyOnLoad chỉ hoạt động với root GameObject
                if (transform.parent != null)
                    transform.SetParent(null);

                DontDestroyOnLoad(gameObject);
            }

            _uiDocument = GetComponent<UIDocument>();
            if (_uiDocument != null)
            {
                // Đảm bảo luôn nằm trên cùng mọi UI của Scene (LoginScene, CozyCampScene, ...)
                _uiDocument.sortingOrder = 500;
            }
        }

        private void OnEnable()
        {
            if (_uiDocument == null)
                _uiDocument = GetComponent<UIDocument>();

            var root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
            if (root == null) return;

            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.top = 0;
            root.style.right = 0;
            root.style.bottom = 0;

            _exitMenuBackdrop = root.Q<VisualElement>("ExitMenuBackdrop");
            _exitMenuTitleLabel = root.Q<Label>("ExitMenuTitleLabel");
            _exitMenuSubtitleLabel = root.Q<Label>("ExitMenuSubtitleLabel");

            _exitMainSection = root.Q<VisualElement>("ExitMainSection");
            _exitMenuNoticeLabel = root.Q<Label>("ExitMenuNoticeLabel");
            _exitResumeButton = root.Q<Button>("ExitResumeButton");
            _exitLogoutToLoginButton = root.Q<Button>("ExitLogoutToLoginButton");
            _exitLogoutToLoginLabel = root.Q<Label>("ExitLogoutToLoginLabel");
            _exitQuitButton = root.Q<Button>("ExitQuitButton");

            _exitQuitConfirmSection = root.Q<VisualElement>("ExitQuitConfirmSection");
            _exitQuitConfirmText = root.Q<Label>("ExitQuitConfirmText");
            _exitSignOutAndQuitButton = root.Q<Button>("ExitSignOutAndQuitButton");
            _exitKeepSessionAndQuitButton = root.Q<Button>("ExitKeepSessionAndQuitButton");
            _exitCancelQuitButton = root.Q<Button>("ExitCancelQuitButton");

            _bgmVolumeSlider = root.Q<Slider>("SysBgmVolumeSlider");
            _sfxVolumeSlider = root.Q<Slider>("SysSfxVolumeSlider");
            _bgmVolumeValueLabel = root.Q<Label>("SysBgmVolumeValue");
            _sfxVolumeValueLabel = root.Q<Label>("SysSfxVolumeValue");
            _muteToggleButton = root.Q<Button>("SysMuteToggleButton");

            BindIcons(root);
            SubscribeAudioManager();
            RefreshAudioControls();
            BindEvents();
            _clickSoundBinder.Bind(_uiDocument, "SysMuteToggleButton");
        }

        private static void BindIcons(VisualElement root)
        {
            CozyIconBinder.Bind(root.Q<VisualElement>("SysBrandLeafIcon"), CozyIconType.Leaf, new Color(0.180f, 0.435f, 0.251f, 1f));
            CozyIconBinder.Bind(root.Q<VisualElement>("SysDividerLeafIcon"), CozyIconType.Leaf, new Color(0.557f, 0.608f, 0.510f, 1f));
            CozyIconBinder.Bind(root.Q<VisualElement>("SysFooterLeafIcon"), CozyIconType.Leaf, new Color(0.420f, 0.482f, 0.380f, 1f));
            CozyIconBinder.Bind(root.Q<VisualElement>("SysResumeIcon"), CozyIconType.ReturnArrow, new Color(0.969f, 0.961f, 0.933f, 1f));
            CozyIconBinder.Bind(root.Q<VisualElement>("SysLogoutIcon"), CozyIconType.Logout, new Color(0.290f, 0.220f, 0.180f, 1f));
            CozyIconBinder.Bind(root.Q<VisualElement>("SysQuitIcon"), CozyIconType.Power, new Color(0.969f, 0.961f, 0.933f, 1f));
        }

        private void OnDisable()
        {
            UnsubscribeAudioManager();
            ReleasePlayerInputLock();
            _clickSoundBinder.Unbind();
            UnbindEvents();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (IsEscapeConsumedThisFrame)
                    return;

                // Nếu đang có popup con ở Scene hiện tại (ví dụ modal Đăng nhập) -> nhường ESC cho popup đó đóng trước
                if (!IsMenuOpen && TryInvokeEscapeHandlers())
                {
                    ConsumeEscapeThisFrame();
                    return;
                }

                if (IsMenuOpen)
                {
                    if (_exitQuitConfirmSection != null && !_exitQuitConfirmSection.ClassListContains("sys-hidden"))
                        ShowMainStep();
                    else
                        CloseMenu();
                }
                else
                {
                    OpenMenu();
                }
            }
        }

        private void BindEvents()
        {
            UnbindEvents();

            if (_exitMenuBackdrop != null)
                _exitMenuBackdrop.RegisterCallback<ClickEvent>(HandleBackdropClicked);

            if (_exitResumeButton != null)
                _exitResumeButton.clicked += HandleResumeClicked;

            if (_exitLogoutToLoginButton != null)
                _exitLogoutToLoginButton.clicked += HandleLogoutToLoginClick;

            if (_exitQuitButton != null)
                _exitQuitButton.clicked += HandleQuitClick;

            if (_exitSignOutAndQuitButton != null)
                _exitSignOutAndQuitButton.clicked += HandleSignOutAndQuit;

            if (_exitKeepSessionAndQuitButton != null)
                _exitKeepSessionAndQuitButton.clicked += HandleKeepSessionAndQuit;

            if (_exitCancelQuitButton != null)
                _exitCancelQuitButton.clicked += HandleCancelQuitClicked;

            if (_muteToggleButton != null)
                _muteToggleButton.clicked += HandleMuteToggleClicked;

            _bgmVolumeSlider?.RegisterValueChangedCallback(HandleBgmSliderChanged);
            _sfxVolumeSlider?.RegisterValueChangedCallback(HandleSfxSliderChanged);
        }

        private void UnbindEvents()
        {
            if (_exitMenuBackdrop != null)
                _exitMenuBackdrop.UnregisterCallback<ClickEvent>(HandleBackdropClicked);

            if (_exitResumeButton != null)
                _exitResumeButton.clicked -= HandleResumeClicked;

            if (_exitLogoutToLoginButton != null)
                _exitLogoutToLoginButton.clicked -= HandleLogoutToLoginClick;

            if (_exitQuitButton != null)
                _exitQuitButton.clicked -= HandleQuitClick;

            if (_exitSignOutAndQuitButton != null)
                _exitSignOutAndQuitButton.clicked -= HandleSignOutAndQuit;

            if (_exitKeepSessionAndQuitButton != null)
                _exitKeepSessionAndQuitButton.clicked -= HandleKeepSessionAndQuit;

            if (_exitCancelQuitButton != null)
                _exitCancelQuitButton.clicked -= HandleCancelQuitClicked;

            if (_muteToggleButton != null)
                _muteToggleButton.clicked -= HandleMuteToggleClicked;

            _bgmVolumeSlider?.UnregisterValueChangedCallback(HandleBgmSliderChanged);
            _sfxVolumeSlider?.UnregisterValueChangedCallback(HandleSfxSliderChanged);
        }

        private void SubscribeAudioManager()
        {
            AudioManager current = AudioManager.Instance ?? AudioManager.EnsureInstance();
            if (current == null || _subscribedAudioManager == current) return;

            UnsubscribeAudioManager();
            _subscribedAudioManager = current;
            _subscribedAudioManager.OnMuteChanged += HandleAudioStateChanged;
            _subscribedAudioManager.OnVolumeChanged += HandleAudioVolumeChanged;
        }

        private void UnsubscribeAudioManager()
        {
            if (_subscribedAudioManager == null) return;
            _subscribedAudioManager.OnMuteChanged -= HandleAudioStateChanged;
            _subscribedAudioManager.OnVolumeChanged -= HandleAudioVolumeChanged;
            _subscribedAudioManager = null;
        }

        private void HandleAudioStateChanged(bool _) => RefreshAudioControls();
        private void HandleAudioVolumeChanged(float _, float __) => RefreshAudioControls();

        private void HandleBgmSliderChanged(ChangeEvent<float> evt)
        {
            float clamped = Mathf.Clamp(evt.newValue, 0f, 100f);
            AudioManager mgr = AudioManager.EnsureInstance();
            if (mgr != null)
            {
                if (clamped > 0f && mgr.IsMuted)
                    mgr.SetMuted(false);
                mgr.SetBgmVolume(clamped / 100f);
            }
            if (_bgmVolumeValueLabel != null)
                _bgmVolumeValueLabel.text = $"{Mathf.RoundToInt(clamped)}%";
        }

        private void HandleSfxSliderChanged(ChangeEvent<float> evt)
        {
            float clamped = Mathf.Clamp(evt.newValue, 0f, 100f);
            AudioManager mgr = AudioManager.EnsureInstance();
            if (mgr != null)
            {
                if (clamped > 0f && mgr.IsMuted)
                    mgr.SetMuted(false);
                mgr.SetSfxVolume(clamped / 100f);
            }
            if (_sfxVolumeValueLabel != null)
                _sfxVolumeValueLabel.text = $"{Mathf.RoundToInt(clamped)}%";
        }

        private void HandleMuteToggleClicked()
        {
            AudioManager mgr = AudioManager.EnsureInstance();
            if (mgr == null) return;
            SubscribeAudioManager();
            bool muted = mgr.ToggleMute();
            if (!muted)
                mgr.PlayClickSfx();
            RefreshAudioControls();
        }

        private void RefreshAudioControls()
        {
            AudioManager mgr = AudioManager.Instance ?? _subscribedAudioManager;
            if (mgr == null) return;

            int bgmPct = Mathf.RoundToInt(Mathf.Clamp01(mgr.BgmVolume) * 100f);
            int sfxPct = Mathf.RoundToInt(Mathf.Clamp01(mgr.SfxVolume) * 100f);
            bool muted = mgr.IsMuted;

            _bgmVolumeSlider?.SetValueWithoutNotify(bgmPct);
            _sfxVolumeSlider?.SetValueWithoutNotify(sfxPct);

            if (_bgmVolumeValueLabel != null)
                _bgmVolumeValueLabel.text = $"{bgmPct}%";
            if (_sfxVolumeValueLabel != null)
                _sfxVolumeValueLabel.text = $"{sfxPct}%";

            if (_muteToggleButton != null)
            {
                _muteToggleButton.text = muted ? "Đang tắt tiếng" : "Tắt tiếng";
                _muteToggleButton.EnableInClassList("sys-mute-pill--muted", muted);
            }
        }

        private void HandleBackdropClicked(ClickEvent evt)
        {
            if (evt.target == _exitMenuBackdrop)
            {
                _lockedPlayerController?.SuppressPointerClickThisFrame();
                CloseMenu();
            }
        }

        private void HandleResumeClicked()
        {
            CloseMenuInternal(playSound: false);
        }

        private void HandleCancelQuitClicked()
        {
            ShowMainStep();
        }

        public void OpenMenu()
        {
            if (_isBusy || _exitMenuBackdrop == null) return;
            AudioManager.Instance?.PlayClickSfx();

            ShowMainStep();
            _exitMenuBackdrop.RemoveFromClassList("sys-hidden");
            AcquirePlayerInputLock();
        }

        public void CloseMenu()
        {
            CloseMenuInternal(playSound: true);
        }

        private void CloseMenuInternal(bool playSound)
        {
            if (_isBusy) return;
            if (playSound)
                AudioManager.Instance?.PlayClickSfx();

            _exitMenuBackdrop?.AddToClassList("sys-hidden");
            ReleasePlayerInputLock();
        }

        private void AcquirePlayerInputLock()
        {
            if (_lockedPlayerController == null)
                _lockedPlayerController = FindFirstObjectByType<ClickToMoveController>();

            if (_lockedPlayerController != null)
                _lockedPlayerController.SetInputLocked(this, true);
        }

        private void ReleasePlayerInputLock()
        {
            if (_lockedPlayerController != null)
            {
                _lockedPlayerController.SetInputLocked(this, false);
                _lockedPlayerController = null;
            }
        }

        private void ShowMainStep()
        {
            if (_exitMenuTitleLabel != null)
                _exitMenuTitleLabel.text = "Menu hệ thống";
            if (_exitMenuSubtitleLabel != null)
                _exitMenuSubtitleLabel.text = "Nhấn ESC hoặc Trở lại để tiếp tục";

            if (TryGetActiveSessionCountdown(out string remaining) && _exitMenuNoticeLabel != null)
            {
                _exitMenuNoticeLabel.text = $"Đang trong phiên học (còn {remaining}) — đăng xuất hoặc thoát sẽ hủy phiên hiện tại.";
                _exitMenuNoticeLabel.RemoveFromClassList("sys-hidden");
            }
            else
            {
                _exitMenuNoticeLabel?.AddToClassList("sys-hidden");
            }

            _exitQuitConfirmSection?.AddToClassList("sys-hidden");
            _exitMainSection?.RemoveFromClassList("sys-hidden");
            RefreshAudioControls();

            bool onLoginScene = string.Equals(SceneManager.GetActiveScene().name, "LoginScene", StringComparison.OrdinalIgnoreCase);
            bool showLogoutToLogin = !onLoginScene || AuthService.HasActiveOrSavedSession();
            if (_exitLogoutToLoginButton != null)
            {
                _exitLogoutToLoginButton.SetEnabled(true);
                if (_exitLogoutToLoginLabel != null)
                    _exitLogoutToLoginLabel.text = "Đăng xuất tài khoản";
                _exitLogoutToLoginButton.EnableInClassList("sys-hidden", !showLogoutToLogin);
            }
        }

        private async void HandleLogoutToLoginClick()
        {
            if (_isBusy) return;
            _isBusy = true;

            if (_exitLogoutToLoginButton != null)
                _exitLogoutToLoginButton.SetEnabled(false);
            if (_exitLogoutToLoginLabel != null)
                _exitLogoutToLoginLabel.text = "Đang đăng xuất...";

            try
            {
                await LibraryPresenceManager.LeaveActiveRoomAsync();

                if (FocusSessionManager.Instance != null && FocusSessionManager.Instance.IsSessionActive)
                    FocusSessionManager.Instance.CancelLocalSession();

                if (FocusSessionService.GetRegisteredClient() != null)
                {
                    var authService = new AuthService();
                    await authService.SignOutAsync();
                }

                ClearLocalSessionPrefs();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SystemMenuController] Cảnh báo khi đăng xuất: {ex.Message}");
                ClearLocalSessionPrefs();
            }
            finally
            {
                _isBusy = false;
                _exitMenuBackdrop?.AddToClassList("sys-hidden");
                ReleasePlayerInputLock();
                if (!string.Equals(SceneManager.GetActiveScene().name, "LoginScene", StringComparison.OrdinalIgnoreCase))
                {
                    _ = SceneTransitionOverlay.TransitionToSceneAsync("LoginScene");
                }
                else
                {
                    var loginUi = FindFirstObjectByType<LoginUIController>();
                    if (loginUi != null)
                    {
                        loginUi.enabled = false;
                        loginUi.enabled = true;
                    }
                }
            }
        }

        private static bool TryGetActiveSessionCountdown(out string formattedRemaining)
        {
            FocusSessionManager fsm = FocusSessionManager.Instance;
            if (fsm != null && fsm.IsSessionActive)
            {
                int totalSecs = Mathf.Max(0, Mathf.CeilToInt(fsm.RemainingSeconds));
                formattedRemaining = $"{totalSecs / 60:00}:{totalSecs % 60:00}";
                return true;
            }

            formattedRemaining = string.Empty;
            return false;
        }

        private void HandleQuitClick()
        {
            if (_isBusy) return;

            bool hasSession = TryGetActiveSessionCountdown(out string remaining);
            bool hasAccount = AuthService.HasActiveOrSavedSession();

            if (!hasAccount && !hasSession)
            {
                QuitApplication();
                return;
            }

            string email = AuthService.GetActiveOrSavedEmail();

            if (_exitMenuTitleLabel != null)
                _exitMenuTitleLabel.text = "Xác nhận thoát";
            if (_exitMenuSubtitleLabel != null)
                _exitMenuSubtitleLabel.text = hasSession
                    ? $"Đang có phiên học còn {remaining} chưa hoàn thành"
                    : "Bạn đang đăng nhập trên thiết bị này";

            if (hasAccount)
            {
                _exitSignOutAndQuitButton?.RemoveFromClassList("sys-hidden");
                if (_exitKeepSessionAndQuitButton != null)
                    _exitKeepSessionAndQuitButton.text = "Không, giữ tài khoản & Thoát";

                string accountPrompt = string.IsNullOrEmpty(email)
                    ? "Tài khoản hiện vẫn chưa đăng xuất. Bạn có muốn đăng xuất trước khi thoát chương trình không?"
                    : $"Tài khoản {email} hiện vẫn chưa đăng xuất. Bạn có muốn đăng xuất trước khi thoát chương trình không?";

                if (_exitQuitConfirmText != null)
                {
                    _exitQuitConfirmText.text = hasSession
                        ? $"Bạn đang có phiên học còn {remaining} — thoát ngay sẽ mất Điểm rèn luyện phiên này.\n\n{accountPrompt}"
                        : accountPrompt;
                }
            }
            else
            {
                _exitSignOutAndQuitButton?.AddToClassList("sys-hidden");
                if (_exitKeepSessionAndQuitButton != null)
                    _exitKeepSessionAndQuitButton.text = "Dừng phiên & Thoát";

                if (_exitQuitConfirmText != null)
                    _exitQuitConfirmText.text = $"Bạn đang có phiên học còn {remaining} chưa hoàn thành. Thoát ngay sẽ hủy phiên và không nhận được Điểm rèn luyện. Bạn chắc chắn muốn thoát?";
            }

            _exitMainSection?.AddToClassList("sys-hidden");
            _exitQuitConfirmSection?.RemoveFromClassList("sys-hidden");
        }

        private static void ClearLocalSessionPrefs()
        {
            AuthService.ClearSavedSessionStatic();
            PlayerPrefs.DeleteKey("VNUFocus_Email");
            PlayerPrefs.DeleteKey("VNUFocus_DisplayName");
            PlayerPrefs.Save();
        }

        private void SetQuitConfirmButtonsEnabled(bool enabled)
        {
            _exitSignOutAndQuitButton?.SetEnabled(enabled);
            _exitKeepSessionAndQuitButton?.SetEnabled(enabled);
            _exitCancelQuitButton?.SetEnabled(enabled);
        }

        private async void HandleSignOutAndQuit()
        {
            if (_isBusy) return;
            _isBusy = true;

            SetQuitConfirmButtonsEnabled(false);
            if (_exitSignOutAndQuitButton != null)
                _exitSignOutAndQuitButton.text = "Đang đăng xuất...";

            try
            {
                await LibraryPresenceManager.LeaveActiveRoomAsync();

                if (FocusSessionManager.Instance != null && FocusSessionManager.Instance.IsSessionActive)
                    FocusSessionManager.Instance.CancelLocalSession();

                if (FocusSessionService.GetRegisteredClient() != null)
                {
                    var authService = new AuthService();
                    await authService.SignOutAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SystemMenuController] Cảnh báo khi đăng xuất & thoát: {ex.Message}");
            }
            finally
            {
                ClearLocalSessionPrefs();
                _isBusy = false;
                QuitApplication();
            }
        }

        private async void HandleKeepSessionAndQuit()
        {
            if (_isBusy) return;
            _isBusy = true;
            SetQuitConfirmButtonsEnabled(false);

            try
            {
                await LibraryPresenceManager.LeaveActiveRoomAsync();

                if (FocusSessionManager.Instance != null && FocusSessionManager.Instance.IsSessionActive)
                    FocusSessionManager.Instance.CancelLocalSession();

                if (FocusSessionService.GetRegisteredClient() != null)
                {
                    var authService = new AuthService();
                    string email = AuthService.GetActiveOrSavedEmail();
                    authService.SaveCurrentSession(true, email);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SystemMenuController] Cảnh báo khi giữ phiên & thoát: {ex.Message}");
            }
            finally
            {
                _isBusy = false;
                QuitApplication();
            }
        }

        private void QuitApplication()
        {
            Debug.Log("[VNU Focus] Thoát chương trình theo yêu cầu người dùng.");

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
