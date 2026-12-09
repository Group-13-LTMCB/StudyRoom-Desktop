using System;
using CozyFocus.Core;
using UnityEngine;
using UnityEngine.InputSystem;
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
        /// Cho phép các màn hình khác (như Modal Đăng nhập) báo cho SystemMenu biết
        /// đang có popup con mở, để phím ESC đóng popup con trước.
        /// </summary>
        public static Func<bool> ExternalEscapeInterceptor;

        public bool IsMenuOpen =>
            _exitMenuBackdrop != null && !_exitMenuBackdrop.ClassListContains("sys-hidden");

        private UIDocument _uiDocument;
        private VisualElement _exitMenuBackdrop;
        private Label _exitMenuTitleLabel;
        private Label _exitMenuSubtitleLabel;

        private VisualElement _exitMainSection;
        private Label _exitMenuNoticeLabel;
        private Button _exitResumeButton;
        private Button _exitSettingsButton;
        private Button _exitQuitButton;

        private VisualElement _exitQuitConfirmSection;
        private Label _exitQuitConfirmText;
        private Button _exitSignOutAndQuitButton;
        private Button _exitKeepSessionAndQuitButton;
        private Button _exitCancelQuitButton;

        private bool _isBusy;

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

            _exitMenuBackdrop = root.Q<VisualElement>("ExitMenuBackdrop");
            _exitMenuTitleLabel = root.Q<Label>("ExitMenuTitleLabel");
            _exitMenuSubtitleLabel = root.Q<Label>("ExitMenuSubtitleLabel");

            _exitMainSection = root.Q<VisualElement>("ExitMainSection");
            _exitMenuNoticeLabel = root.Q<Label>("ExitMenuNoticeLabel");
            _exitResumeButton = root.Q<Button>("ExitResumeButton");
            _exitSettingsButton = root.Q<Button>("ExitSettingsButton");
            _exitQuitButton = root.Q<Button>("ExitQuitButton");

            _exitQuitConfirmSection = root.Q<VisualElement>("ExitQuitConfirmSection");
            _exitQuitConfirmText = root.Q<Label>("ExitQuitConfirmText");
            _exitSignOutAndQuitButton = root.Q<Button>("ExitSignOutAndQuitButton");
            _exitKeepSessionAndQuitButton = root.Q<Button>("ExitKeepSessionAndQuitButton");
            _exitCancelQuitButton = root.Q<Button>("ExitCancelQuitButton");

            BindEvents();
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
                // Nếu đang có popup con ở Scene hiện tại (ví dụ modal Đăng nhập) -> nhường ESC cho popup đó đóng trước
                if (!IsMenuOpen && ExternalEscapeInterceptor != null && ExternalEscapeInterceptor.Invoke())
                    return;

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
            if (_exitMenuBackdrop != null)
            {
                _exitMenuBackdrop.RegisterCallback<ClickEvent>(evt =>
                {
                    if (evt.target == _exitMenuBackdrop)
                        CloseMenu();
                });
            }

            if (_exitResumeButton != null)
                _exitResumeButton.clicked += CloseMenu;

            if (_exitSettingsButton != null)
                _exitSettingsButton.clicked += HandleSettingsClick;

            if (_exitQuitButton != null)
                _exitQuitButton.clicked += HandleQuitClick;

            if (_exitSignOutAndQuitButton != null)
                _exitSignOutAndQuitButton.clicked += HandleSignOutAndQuit;

            if (_exitKeepSessionAndQuitButton != null)
                _exitKeepSessionAndQuitButton.clicked += HandleKeepSessionAndQuit;

            if (_exitCancelQuitButton != null)
            {
                _exitCancelQuitButton.clicked += () =>
                {
                    CozyUiAudio.PlayClick();
                    ShowMainStep();
                };
            }
        }

        public void OpenMenu()
        {
            if (_isBusy || _exitMenuBackdrop == null) return;
            CozyUiAudio.PlayClick();

            ShowMainStep();
            _exitMenuBackdrop.RemoveFromClassList("sys-hidden");
        }

        public void CloseMenu()
        {
            if (_isBusy) return;
            CozyUiAudio.PlayClick();
            _exitMenuBackdrop?.AddToClassList("sys-hidden");
        }

        private void ShowMainStep()
        {
            if (_exitMenuTitleLabel != null)
                _exitMenuTitleLabel.text = "Menu hệ thống";
            if (_exitMenuSubtitleLabel != null)
                _exitMenuSubtitleLabel.text = "Nhấn ESC hoặc Trở lại để tiếp tục";

            _exitMenuNoticeLabel?.AddToClassList("sys-hidden");
            _exitQuitConfirmSection?.AddToClassList("sys-hidden");
            _exitMainSection?.RemoveFromClassList("sys-hidden");
        }

        private void HandleSettingsClick()
        {
            CozyUiAudio.PlayClick();
            if (_exitMenuNoticeLabel != null)
            {
                _exitMenuNoticeLabel.text = "Cài đặt (Toàn màn hình, FPS, Độ phân giải, Âm thanh) sẽ được bổ sung sau.";
                _exitMenuNoticeLabel.RemoveFromClassList("sys-hidden");
            }
        }

        private void HandleQuitClick()
        {
            if (_isBusy) return;

            if (!AuthService.HasActiveOrSavedSession())
            {
                QuitApplication();
                return;
            }

            CozyUiAudio.PlayClick();
            string email = AuthService.GetActiveOrSavedEmail();

            if (_exitMenuTitleLabel != null)
                _exitMenuTitleLabel.text = "Xác nhận thoát";
            if (_exitMenuSubtitleLabel != null)
                _exitMenuSubtitleLabel.text = "Bạn đang đăng nhập trên thiết bị này";

            if (_exitQuitConfirmText != null)
            {
                _exitQuitConfirmText.text = string.IsNullOrEmpty(email)
                    ? "Tài khoản hiện vẫn chưa đăng xuất. Bạn có muốn đăng xuất trước khi thoát chương trình không?"
                    : $"Tài khoản {email} hiện vẫn chưa đăng xuất. Bạn có muốn đăng xuất trước khi thoát chương trình không?";
            }

            _exitMainSection?.AddToClassList("sys-hidden");
            _exitQuitConfirmSection?.RemoveFromClassList("sys-hidden");
        }

        private async void HandleSignOutAndQuit()
        {
            if (_isBusy) return;
            _isBusy = true;
            CozyUiAudio.PlayClick();

            if (_exitSignOutAndQuitButton != null)
            {
                _exitSignOutAndQuitButton.SetEnabled(false);
                _exitSignOutAndQuitButton.text = "Đang đăng xuất...";
            }

            try
            {
                if (FocusSessionService.GetRegisteredClient() != null)
                {
                    var authService = new AuthService();
                    await authService.SignOutAsync();
                }
                else
                {
                    AuthService.ClearSavedSessionStatic();
                }
            }
            finally
            {
                _isBusy = false;
                QuitApplication(playSound: false);
            }
        }

        private void HandleKeepSessionAndQuit()
        {
            if (_isBusy) return;

            if (FocusSessionService.GetRegisteredClient() != null)
            {
                var authService = new AuthService();
                string email = AuthService.GetActiveOrSavedEmail();
                authService.SaveCurrentSession(true, email);
            }

            QuitApplication(playSound: true);
        }

        private void QuitApplication(bool playSound = true)
        {
            if (playSound)
                CozyUiAudio.PlayClick();

            Debug.Log("[VNU Focus] Thoát chương trình theo yêu cầu người dùng.");

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
