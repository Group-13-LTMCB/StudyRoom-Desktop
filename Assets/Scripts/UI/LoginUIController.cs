using System;
using CozyFocus.Core;
using CozyFocus.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class LoginUIController : MonoBehaviour
{
    private enum AuthViewState
    {
        SignIn,
        SignUp,
        VerifySignUpOtp,
        ForgotPasswordEmail,
        ResetPasswordOtp
    }

    private struct AppFeatureSlide
    {
        public string TabName;
        public string Title;
        public string BadgeTag;
        public string Description;
        public string PreviewHighlight;
        public CozyIconType IconType;
        public Color AccentColor;
    }

    [Header("Cấu hình chuyển Scene sau khi đăng nhập")]
    [SerializeField] private string nextSceneName = "DormRoom";

    [Header("Hình nền tĩnh")]
    [SerializeField] private Texture2D staticBackground;

    [Header("Thời gian tự chuyển Tab tính năng (giây)")]
    [SerializeField] private float featureAutoSlideSeconds = 5.0f;

    private UIDocument _uiDocument;
    private VisualElement _loginRoot;
    private VisualElement _bgViewport;

    private Label _subtitleLabel;
    private Label _statusMessageLabel;

    // Top-Left Compact Account Status Bar
    private VisualElement _accountStatusDot;
    private Label _accountStatusLabel;
    private Button _accountQuickLogoutBtn;

    // Landing Buttons
    private Button _enterFocustownButton;
    private Label _loginLinkHintLabel;
    private Button _alreadyAccountButton;

    // App Features Showcase & Collapsible Controls
    private VisualElement _featureShowcaseContainer;
    private VisualElement _expandFeaturesBar;
    private VisualElement _featureCardRow;
    private VisualElement _featureTabBar;
    private Button _hideFeaturesButton;
    private Button _showFeaturesButton;
    private bool _isFeaturesHidden;

    private Button _prevFeatureButton;
    private Button _nextFeatureButton;
    private readonly Button[] _featureTabs = new Button[5];

    private VisualElement _featureAccentBar;
    private VisualElement _featureIconBadge;
    private VisualElement _featureIcon;
    private Label _featureStepLabel;
    private Label _featureTitleLabel;
    private VisualElement _featureTagPill;
    private Label _featureTagText;
    private Label _featureDescLabel;
    private VisualElement _featurePreviewDot;
    private Label _featurePreviewText;

    private int _currentFeatureIndex;
    private float _featureTimer;
    private bool _isHoveringFeatures;

    // Auth Modal Refs
    private VisualElement _authModalBackdrop;
    private Button _closeModalButton;
    private VisualElement _brandLeafIcon;

    // Exit / Pause Modal Refs (ESC + Two-Step Quit Confirmation)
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

    private VisualElement _authFormSection;
    private VisualElement _verifyOtpSection;
    private VisualElement _forgotEmailSection;
    private VisualElement _resetPasswordSection;

    private TextField _emailInput;
    private Label _emailPlaceholder;
    private TextField _passwordInput;
    private Label _passwordPlaceholder;
    private Button _togglePasswordVisibilityButton;
    private VisualElement _passwordEyeSlash;
    private bool _isPasswordVisible;

    private VisualElement _rememberMeRow;
    private Button _rememberMeBoxButton;
    private VisualElement _rememberCheckBox;
    private VisualElement _rememberCheckMark;
    private bool _isRememberMeChecked = true;

    private Button _forgotPasswordButton;
    private Button _submitButton;
    private Label _toggleModeHintLabel;
    private Button _toggleModeButton;

    private Label _verifyEmailHintLabel;
    private TextField _signUpOtpInput;
    private Button _verifySignUpOtpButton;
    private Button _resendSignUpOtpButton;
    private Button _backFromVerifyButton;

    private TextField _resetEmailInput;
    private Label _resetEmailPlaceholder;
    private Button _sendResetOtpButton;
    private Button _backFromForgotButton;
    private Label _resetEmailHintLabel;
    private TextField _resetOtpInput;
    private TextField _newPasswordInput;
    private Button _toggleNewPasswordVisibilityButton;
    private VisualElement _newPasswordEyeSlash;
    private bool _isNewPasswordVisible;
    private Button _confirmResetButton;
    private Button _resendResetOtpButton;
    private Button _backFromResetButton;

    private AuthViewState _currentState = AuthViewState.SignIn;
    private string _pendingEmail;
    private string _pendingPassword;
    private bool _isBusy;
    private bool _isCheckingEmail;
    private string _lastCheckedEmail;
    private bool _isEmailAlreadyRegistered;
    private IVisualElementScheduledItem _emailCheckDebounce;

    private readonly AppFeatureSlide[] _appFeatures =
    {
        new AppFeatureSlide
        {
            TabName = "Pomodoro",
            Title = "Đồng hồ Pomodoro",
            BadgeTag = "1 – 90 PHÚT",
            Description = "Tùy chỉnh thời gian tập trung linh hoạt kèm vòng tiến trình trực quan.",
            PreviewHighlight = "Study  25:00  •  Gắn thẻ mục tiêu cho từng phiên",
            IconType = CozyIconType.Flame,
            AccentColor = new Color(0.298f, 0.686f, 0.314f, 1f) // #4CAF50
        },
        new AppFeatureSlide
        {
            TabName = "Điểm Rèn Luyện",
            Title = "Tích lũy Điểm Rèn Luyện",
            BadgeTag = "+ĐRL",
            Description = "Hoàn thành trọn vẹn phiên học để nhận ngay Điểm rèn luyện.",
            PreviewHighlight = "Hoàn thành 25 phút  →  +25 Điểm rèn luyện",
            IconType = CozyIconType.Medal,
            AccentColor = new Color(0.259f, 0.647f, 0.961f, 1f) // #42A5F5
        },
        new AppFeatureSlide
        {
            TabName = "Thư viện 3D",
            Title = "Thư viện 3D ĐHQG-HCM",
            BadgeTag = "CHỌN GHẾ",
            Description = "Tự do di chuyển và chọn bàn học yêu thích trong không gian 3D.",
            PreviewHighlight = "Nhấn vào ghế trống bất kỳ để bắt đầu phiên học",
            IconType = CozyIconType.Chair,
            AccentColor = new Color(0.400f, 0.733f, 0.416f, 1f) // #66BB6A
        },
        new AppFeatureSlide
        {
            TabName = "Không gian",
            Title = "Không gian tối giản",
            BadgeTag = "YÊN TĨNH",
            Description = "Giao diện gọn nhẹ, loại bỏ xao nhãng để giữ trọn sự tập trung.",
            PreviewHighlight = "Chế độ tập trung sâu • Âm thanh nền thư giãn",
            IconType = CozyIconType.Sparkle,
            AccentColor = new Color(0.118f, 0.533f, 0.898f, 1f) // #1E88E5
        },
        new AppFeatureSlide
        {
            TabName = "Chat nhóm",
            Title = "Chat nhóm thư viện",
            BadgeTag = "TỰ ẨN 10P",
            Description = "Nhắn gửi động lực cùng bạn bè với khung chat tự ẩn gọn gàng.",
            PreviewHighlight = "Cùng nhau hoàn thành mục tiêu hôm nay nhé!",
            IconType = CozyIconType.SoundOn,
            AccentColor = new Color(0.306f, 0.204f, 0.180f, 1f) // #4E342E
        }
    };

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void OnEnable()
    {
        VisualElement root = _uiDocument.rootVisualElement;
        if (root == null) return;

        _loginRoot = root.Q<VisualElement>("LoginRoot");
        _bgViewport = root.Q<VisualElement>("BackgroundViewport");

        ApplyStaticBackground();

        if (_loginRoot != null)
        {
            _loginRoot.RegisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);
            UpdateCompactLayout(_loginRoot.resolvedStyle.width, _loginRoot.resolvedStyle.height);
        }

        // Gắn icon vector đồng bộ tông gỗ trầm #3E2723
        Color woodBrownIcon = new Color(0.243f, 0.153f, 0.137f, 1f); // #3E2723
        CozyIconBinder.Bind(root.Q<VisualElement>("PrevFeatureIcon"), CozyIconType.ChevronLeft, woodBrownIcon);
        CozyIconBinder.Bind(root.Q<VisualElement>("NextFeatureIcon"), CozyIconType.ChevronRight, woodBrownIcon);
        CozyIconBinder.Bind(root.Q<VisualElement>("CloseModalIcon"), CozyIconType.Close, woodBrownIcon);
        CozyIconBinder.Bind(root.Q<VisualElement>("HideFeaturesIcon"), CozyIconType.ChevronRight, woodBrownIcon);
        CozyIconBinder.Bind(root.Q<VisualElement>("ShowFeaturesIcon"), CozyIconType.ChevronRight, woodBrownIcon);

        // Top-Left Account Status Bar
        _accountStatusDot = root.Q<VisualElement>("AccountStatusDot");
        _accountStatusLabel = root.Q<Label>("AccountStatusLabel");
        _accountQuickLogoutBtn = root.Q<Button>("AccountQuickLogoutBtn");

        // Landing Buttons
        _enterFocustownButton = root.Q<Button>("EnterFocustownButton");
        _loginLinkHintLabel = root.Q<Label>("LoginLinkHintLabel");
        _alreadyAccountButton = root.Q<Button>("AlreadyAccountButton");

        // App Features Tabs, Card & Collapsible Controls
        _featureShowcaseContainer = root.Q<VisualElement>("FeatureShowcaseContainer");
        _expandFeaturesBar = root.Q<VisualElement>("ExpandFeaturesBar");
        _featureCardRow = root.Q<VisualElement>("FeatureCardRow");
        _featureTabBar = root.Q<VisualElement>("FeatureTabBar");
        _hideFeaturesButton = root.Q<Button>("HideFeaturesButton");
        _showFeaturesButton = root.Q<Button>("ShowFeaturesButton");

        _prevFeatureButton = root.Q<Button>("PrevFeatureButton");
        _nextFeatureButton = root.Q<Button>("NextFeatureButton");

        for (int i = 0; i < 5; i++)
        {
            _featureTabs[i] = root.Q<Button>($"FeatureTab{i}");
            if (_featureTabs[i] != null)
            {
                int idx = i;
                _featureTabs[i].text = _appFeatures[i].TabName;
                _featureTabs[i].clicked += () => SelectFeatureTab(idx, playSound: true);
            }
        }

        _featureAccentBar = root.Q<VisualElement>("FeatureAccentBar");
        _featureIconBadge = root.Q<VisualElement>("FeatureIconBadge");
        _featureIcon = root.Q<VisualElement>("FeatureIcon");
        _featureStepLabel = root.Q<Label>("FeatureStepLabel");
        _featureTitleLabel = root.Q<Label>("FeatureTitleLabel");
        _featureTagPill = root.Q<VisualElement>("FeatureTagPill");
        _featureTagText = root.Q<Label>("FeatureTagText");
        _featureDescLabel = root.Q<Label>("FeatureDescLabel");
        _featurePreviewDot = root.Q<VisualElement>("FeaturePreviewDot");
        _featurePreviewText = root.Q<Label>("FeaturePreviewText");

        // Modal Auth Refs
        _authModalBackdrop = root.Q<VisualElement>("AuthModalBackdrop");
        _closeModalButton = root.Q<Button>("CloseModalButton");
        _brandLeafIcon = root.Q<VisualElement>("BrandLeafIcon");
        if (_brandLeafIcon != null)
            _brandLeafIcon.generateVisualContent += DrawCozyLeafLogo;

        // Exit / Pause Modal Refs (ESC + Two-Step Quit Confirmation)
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
        _subtitleLabel = root.Q<Label>("SubtitleLabel");
        _statusMessageLabel = root.Q<Label>("StatusMessageLabel");

        _authFormSection = root.Q<VisualElement>("AuthFormSection");
        _verifyOtpSection = root.Q<VisualElement>("VerifyOtpSection");
        _forgotEmailSection = root.Q<VisualElement>("ForgotEmailSection");
        _resetPasswordSection = root.Q<VisualElement>("ResetPasswordSection");

        _emailInput = root.Q<TextField>("EmailInput");
        _emailPlaceholder = root.Q<Label>("EmailPlaceholder");
        _passwordInput = root.Q<TextField>("PasswordInput");
        _passwordPlaceholder = root.Q<Label>("PasswordPlaceholder");
        _togglePasswordVisibilityButton = root.Q<Button>("TogglePasswordVisibilityButton");
        _passwordEyeSlash = root.Q<VisualElement>("PasswordEyeSlash");

        _rememberMeRow = root.Q<VisualElement>("RememberMeRow");
        _rememberMeBoxButton = root.Q<Button>("RememberMeBoxButton");
        _rememberCheckBox = root.Q<VisualElement>("RememberCheckBox");
        _rememberCheckMark = root.Q<VisualElement>("RememberCheckMark");

        _forgotPasswordButton = root.Q<Button>("ForgotPasswordButton");
        _submitButton = root.Q<Button>("SubmitButton");
        _toggleModeHintLabel = root.Q<Label>("ToggleModeHintLabel");
        _toggleModeButton = root.Q<Button>("ToggleModeButton");

        _verifyEmailHintLabel = root.Q<Label>("VerifyEmailHintLabel");
        _signUpOtpInput = root.Q<TextField>("SignUpOtpInput");
        _verifySignUpOtpButton = root.Q<Button>("VerifySignUpOtpButton");
        _resendSignUpOtpButton = root.Q<Button>("ResendSignUpOtpButton");
        _backFromVerifyButton = root.Q<Button>("BackFromVerifyButton");

        _resetEmailInput = root.Q<TextField>("ResetEmailInput");
        _resetEmailPlaceholder = root.Q<Label>("ResetEmailPlaceholder");
        _sendResetOtpButton = root.Q<Button>("SendResetOtpButton");
        _backFromForgotButton = root.Q<Button>("BackFromForgotButton");

        _resetEmailHintLabel = root.Q<Label>("ResetEmailHintLabel");
        _resetOtpInput = root.Q<TextField>("ResetOtpInput");
        _newPasswordInput = root.Q<TextField>("NewPasswordInput");
        _toggleNewPasswordVisibilityButton = root.Q<Button>("ToggleNewPasswordVisibilityButton");
        _newPasswordEyeSlash = root.Q<VisualElement>("NewPasswordEyeSlash");
        _confirmResetButton = root.Q<Button>("ConfirmResetButton");
        _resendResetOtpButton = root.Q<Button>("ResendResetOtpButton");
        _backFromResetButton = root.Q<Button>("BackFromResetButton");

        // Điền sẵn email cũ nếu có
        string savedEmail = PlayerPrefs.GetString("VNUFocus_Email", string.Empty);
        if (_emailInput != null && !string.IsNullOrEmpty(savedEmail))
            _emailInput.value = savedEmail;

        _isRememberMeChecked = PlayerPrefs.GetInt("VNUFocus_RememberMe", 1) == 1;
        UpdateRememberMeVisual();

        SetupInputPlaceholders();
        UpdateAllPlaceholders();

        BindEvents();
        SelectFeatureTab(0, playSound: false);
        SetFeaturesHidden(false, playSound: false);
        RefreshAccountStatusBar();

        SystemMenuController.ExternalEscapeInterceptor = () =>
        {
            if (_authModalBackdrop != null && !_authModalBackdrop.ClassListContains("hidden"))
            {
                CloseAuthModal();
                return true;
            }
            return false;
        };
    }

    private void OnDisable()
    {
        if (_brandLeafIcon != null)
            _brandLeafIcon.generateVisualContent -= DrawCozyLeafLogo;
        SystemMenuController.ExternalEscapeInterceptor = null;
    }

    private static void DrawCozyLeafLogo(MeshGenerationContext ctx)
    {
        Painter2D p = ctx.painter2D;
        Color leafFill = new Color(0.49f, 0.69f, 0.43f, 1f);
        Color leafStroke = new Color(0.28f, 0.42f, 0.25f, 1f);

        p.fillColor = leafFill;
        p.strokeColor = leafStroke;
        p.lineWidth = 1.9f;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;

        p.BeginPath();
        p.MoveTo(new Vector2(6.5f, 23.5f));
        p.BezierCurveTo(new Vector2(4.5f, 13.0f), new Vector2(12.0f, 5.2f), new Vector2(24.8f, 5.0f));
        p.BezierCurveTo(new Vector2(24.2f, 17.5f), new Vector2(16.8f, 24.5f), new Vector2(6.5f, 23.5f));
        p.ClosePath();
        p.Fill();
        p.Stroke();

        p.lineWidth = 1.7f;
        p.BeginPath();
        p.MoveTo(new Vector2(4.2f, 26.2f));
        p.QuadraticCurveTo(new Vector2(11.8f, 18.2f), new Vector2(20.5f, 9.6f));
        p.Stroke();
    }

    private void SetFeaturesHidden(bool hidden, bool playSound)
    {
        if (playSound)
            CozyUiAudio.PlayClick();

        _isFeaturesHidden = hidden;

        if (hidden)
        {
            _featureCardRow?.AddToClassList("hidden");
            _featureTabBar?.AddToClassList("hidden");
            _expandFeaturesBar?.RemoveFromClassList("hidden");
        }
        else
        {
            _featureCardRow?.RemoveFromClassList("hidden");
            _featureTabBar?.RemoveFromClassList("hidden");
            _expandFeaturesBar?.AddToClassList("hidden");
            _featureTimer = 0f;
        }
    }

    private void UpdateRememberMeVisual()
    {
        if (_rememberCheckBox != null)
        {
            if (_isRememberMeChecked)
                _rememberCheckBox.AddToClassList("remember-checkbox--checked");
            else
                _rememberCheckBox.RemoveFromClassList("remember-checkbox--checked");
        }

        if (_rememberCheckMark != null)
        {
            if (_isRememberMeChecked)
                _rememberCheckMark.RemoveFromClassList("hidden");
            else
                _rememberCheckMark.AddToClassList("hidden");
        }
    }

    private void RefreshAccountStatusBar()
    {
        bool hasSavedSession = AuthService.HasSavedSession();

        if (!hasSavedSession)
        {
            _accountStatusDot?.RemoveFromClassList("account-status-dot--saved");
            _accountStatusDot?.AddToClassList("account-status-dot--empty");

            if (_accountStatusLabel != null)
                _accountStatusLabel.text = "Chưa đăng nhập";

            _accountQuickLogoutBtn?.AddToClassList("hidden");

            if (_loginLinkHintLabel != null)
                _loginLinkHintLabel.text = "Đã có tài khoản?";
            return;
        }

        string savedEmail = AuthService.GetSavedSessionEmail();
        _accountStatusDot?.RemoveFromClassList("account-status-dot--empty");
        _accountStatusDot?.AddToClassList("account-status-dot--saved");

        if (_accountStatusLabel != null)
            _accountStatusLabel.text = string.IsNullOrEmpty(savedEmail) ? "Tài khoản đã lưu" : savedEmail;

        _accountQuickLogoutBtn?.RemoveFromClassList("hidden");

        if (_loginLinkHintLabel != null)
            _loginLinkHintLabel.text = "Đổi tài khoản khác?";
    }

    private void SetupInputPlaceholders()
    {
        BindPlaceholder(_emailInput, _emailPlaceholder);
        BindPlaceholder(_passwordInput, _passwordPlaceholder);
        BindPlaceholder(_resetEmailInput, _resetEmailPlaceholder);
    }

    private void BindPlaceholder(TextField field, Label placeholder)
    {
        if (field == null || placeholder == null) return;
        field.RegisterValueChangedCallback(evt =>
        {
            UpdatePlaceholderVisibility(evt.newValue, placeholder);
        });
    }

    private void UpdateAllPlaceholders()
    {
        UpdatePlaceholderVisibility(_emailInput?.value, _emailPlaceholder);
        UpdatePlaceholderVisibility(_passwordInput?.value, _passwordPlaceholder);
        UpdatePlaceholderVisibility(_resetEmailInput?.value, _resetEmailPlaceholder);
    }

    private void UpdatePlaceholderVisibility(string currentValue, Label placeholder)
    {
        if (placeholder == null) return;
        if (string.IsNullOrEmpty(currentValue))
            placeholder.RemoveFromClassList("hidden");
        else
            placeholder.AddToClassList("hidden");
    }

    private async void HandleEnterStudyRoomClick()
    {
        if (_isBusy) return;
        CozyUiAudio.PlayClick();

        // Chưa có phiên đăng nhập lưu trên máy -> Mở form Đăng ký tài khoản
        if (!AuthService.HasSavedSession())
        {
            OpenAuthModal(AuthViewState.SignUp);
            return;
        }

        // Đã lưu phiên đăng nhập -> Tự động làm mới phiên & vào thẳng CozyCampScene
        _isBusy = true;
        if (_enterFocustownButton != null)
        {
            _enterFocustownButton.SetEnabled(false);
            _enterFocustownButton.text = "Đang vào góc học tập...";
        }

        try
        {
            float waited = 0f;
            while ((FocusSessionService.GetRegisteredClient() == null) && waited < 4.0f)
            {
                await System.Threading.Tasks.Task.Delay(100);
                waited += 0.1f;
            }

            if (this == null) return;

            if (FocusSessionService.GetRegisteredClient() == null)
            {
                OpenAuthModal(AuthViewState.SignIn);
                ShowMessage("Máy chủ xác thực chưa sẵn sàng. Vui lòng thử lại.", isSuccess: false);
                return;
            }

            var authService = new AuthService();
            string restoredEmail = await authService.TryRestoreSessionAsync();
            RefreshAccountStatusBar();

            if (!string.IsNullOrEmpty(restoredEmail))
            {
                EnterStudyRoomScene(restoredEmail);
            }
            else
            {
                OpenAuthModal(AuthViewState.SignIn);
                ShowMessage("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.", isSuccess: false);
            }
        }
        finally
        {
            _isBusy = false;
            if (_enterFocustownButton != null)
            {
                _enterFocustownButton.SetEnabled(true);
                _enterFocustownButton.text = "Vào góc học tập";
            }
        }
    }

    private async void HandleClearSavedSession()
    {
        if (_isBusy) return;
        CozyUiAudio.PlayClick();

        if (FocusSessionService.GetRegisteredClient() != null)
        {
            var authService = new AuthService();
            await authService.SignOutAsync();
        }
        else
        {
            AuthService.ClearSavedSessionStatic();
        }

        RefreshAccountStatusBar();
    }

    private void ApplyStaticBackground()
    {
        if (_bgViewport == null) return;

        _bgViewport.style.position = Position.Absolute;
        _bgViewport.style.backgroundColor = Color.clear;

        if (staticBackground == null) return;

        _bgViewport.style.backgroundImage = Background.FromTexture2D(staticBackground);
        _bgViewport.style.unityBackgroundScaleMode = ScaleMode.ScaleAndCrop;

        if (_loginRoot != null)
            FitBackgroundViewportCover(_loginRoot.resolvedStyle.width, _loginRoot.resolvedStyle.height);

        _bgViewport.MarkDirtyRepaint();
    }

    private void FitBackgroundViewportCover(float rootWidth, float rootHeight)
    {
        if (_bgViewport == null) return;

        if (staticBackground == null || staticBackground.width <= 0 || staticBackground.height <= 0
            || float.IsNaN(rootWidth) || float.IsNaN(rootHeight) || rootWidth <= 0f || rootHeight <= 0f)
        {
            _bgViewport.style.left = 0f;
            _bgViewport.style.top = 0f;
            _bgViewport.style.width = Length.Percent(100f);
            _bgViewport.style.height = Length.Percent(100f);
            return;
        }

        float texAspect = (float)staticBackground.width / staticBackground.height;
        float rootAspect = rootWidth / rootHeight;

        float targetWidth;
        float targetHeight;

        if (rootAspect > texAspect)
        {
            targetWidth = rootWidth;
            targetHeight = rootWidth / texAspect;
        }
        else
        {
            targetHeight = rootHeight;
            targetWidth = rootHeight * texAspect;
        }

        _bgViewport.style.width = targetWidth;
        _bgViewport.style.height = targetHeight;
        _bgViewport.style.left = (rootWidth - targetWidth) * 0.5f;
        _bgViewport.style.top = (rootHeight - targetHeight) * 0.5f;
    }

    private void OnDestroy()
    {
        if (_loginRoot != null)
            _loginRoot.UnregisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);
    }

    private void OnRootGeometryChanged(GeometryChangedEvent evt)
    {
        UpdateCompactLayout(evt.newRect.width, evt.newRect.height);
    }

    private void UpdateCompactLayout(float width, float height)
    {
        if (_loginRoot == null || float.IsNaN(width) || width <= 0f) return;

        FitBackgroundViewportCover(width, height);

        if (width < 1100f)
            _loginRoot.AddToClassList("landing-root--compact");
        else
            _loginRoot.RemoveFromClassList("landing-root--compact");

        if (!float.IsNaN(height) && height > 0f && height < 820f)
            _loginRoot.AddToClassList("landing-root--short");
        else
            _loginRoot.RemoveFromClassList("landing-root--short");
    }

    private void Update()
    {
        bool isAuthClosed = _authModalBackdrop == null || _authModalBackdrop.ClassListContains("hidden");
        bool isExitClosed = _exitMenuBackdrop == null || _exitMenuBackdrop.ClassListContains("hidden");
        if (isAuthClosed && isExitClosed && !_isHoveringFeatures && !_isFeaturesHidden)
        {
            _featureTimer += Time.unscaledDeltaTime;
            if (_featureTimer >= featureAutoSlideSeconds)
            {
                SelectFeatureTab((_currentFeatureIndex + 1) % _appFeatures.Length, playSound: false);
            }
        }

        var keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            // Nếu đã gắn SystemMenuController dùng chung toàn game thì nhường phím ESC cho SystemMenuController
            if (SystemMenuController.Instance != null)
                return;

            if (_authModalBackdrop != null && !_authModalBackdrop.ClassListContains("hidden"))
            {
                CloseAuthModal();
            }
            else if (_exitMenuBackdrop != null && !_exitMenuBackdrop.ClassListContains("hidden"))
            {
                if (_exitQuitConfirmSection != null && !_exitQuitConfirmSection.ClassListContains("hidden"))
                    ShowExitMainStep();
                else
                    CloseExitMenu();
            }
            else
            {
                OpenExitMenu();
            }
        }
        else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            if (_isBusy) return;

            if (_authModalBackdrop != null && !_authModalBackdrop.ClassListContains("hidden"))
            {
                switch (_currentState)
                {
                    case AuthViewState.SignIn:
                    case AuthViewState.SignUp:
                        HandleAuthSubmit();
                        break;
                    case AuthViewState.VerifySignUpOtp:
                        HandleVerifySignUpOtp();
                        break;
                    case AuthViewState.ForgotPasswordEmail:
                        HandleSendResetOtp();
                        break;
                    case AuthViewState.ResetPasswordOtp:
                        HandleConfirmResetPassword();
                        break;
                }
            }
        }
    }

    private void BindEvents()
    {
        if (_hideFeaturesButton != null)
            _hideFeaturesButton.clicked += () => SetFeaturesHidden(true, playSound: true);

        if (_showFeaturesButton != null)
            _showFeaturesButton.clicked += () => SetFeaturesHidden(false, playSound: true);

        if (_prevFeatureButton != null)
            _prevFeatureButton.clicked += () => SelectFeatureTab(_currentFeatureIndex - 1, playSound: true);

        if (_nextFeatureButton != null)
            _nextFeatureButton.clicked += () => SelectFeatureTab(_currentFeatureIndex + 1, playSound: true);

        if (_featureShowcaseContainer != null)
        {
            _featureShowcaseContainer.RegisterCallback<PointerEnterEvent>(_ => _isHoveringFeatures = true);
            _featureShowcaseContainer.RegisterCallback<PointerLeaveEvent>(_ => _isHoveringFeatures = false);
        }

        if (_enterFocustownButton != null)
            _enterFocustownButton.clicked += HandleEnterStudyRoomClick;

        if (_alreadyAccountButton != null)
            _alreadyAccountButton.clicked += () => OpenAuthModal(AuthViewState.SignIn);

        if (_accountQuickLogoutBtn != null)
            _accountQuickLogoutBtn.clicked += HandleClearSavedSession;

        if (_closeModalButton != null)
            _closeModalButton.clicked += CloseAuthModal;

        if (_authModalBackdrop != null)
        {
            _authModalBackdrop.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target == _authModalBackdrop)
                    CloseAuthModal();
            });
        }

        if (_exitMenuBackdrop != null)
        {
            _exitMenuBackdrop.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target == _exitMenuBackdrop)
                    CloseExitMenu();
            });
        }

        if (_exitResumeButton != null)
            _exitResumeButton.clicked += CloseExitMenu;

        if (_exitSettingsButton != null)
            _exitSettingsButton.clicked += HandleExitSettingsClick;

        if (_exitQuitButton != null)
            _exitQuitButton.clicked += HandleExitQuitClick;

        if (_exitSignOutAndQuitButton != null)
            _exitSignOutAndQuitButton.clicked += HandleSignOutAndQuit;

        if (_exitKeepSessionAndQuitButton != null)
            _exitKeepSessionAndQuitButton.clicked += HandleKeepSessionAndQuit;

        if (_exitCancelQuitButton != null)
            _exitCancelQuitButton.clicked += () =>
            {
                CozyUiAudio.PlayClick();
                ShowExitMainStep();
            };

        if (_rememberMeBoxButton != null)
        {
            _rememberMeBoxButton.clicked += () =>
            {
                CozyUiAudio.PlayClick();
                _isRememberMeChecked = !_isRememberMeChecked;
                UpdateRememberMeVisual();
            };
        }

        if (_togglePasswordVisibilityButton != null)
        {
            _togglePasswordVisibilityButton.clicked += () =>
            {
                _isPasswordVisible = !_isPasswordVisible;
                if (_passwordInput != null)
                    _passwordInput.isPasswordField = !_isPasswordVisible;
                if (_passwordEyeSlash != null)
                {
                    if (_isPasswordVisible)
                        _passwordEyeSlash.AddToClassList("hidden");
                    else
                        _passwordEyeSlash.RemoveFromClassList("hidden");
                }
            };
        }

        if (_toggleNewPasswordVisibilityButton != null)
        {
            _toggleNewPasswordVisibilityButton.clicked += () =>
            {
                _isNewPasswordVisible = !_isNewPasswordVisible;
                if (_newPasswordInput != null)
                    _newPasswordInput.isPasswordField = !_isNewPasswordVisible;
                if (_newPasswordEyeSlash != null)
                {
                    if (_isNewPasswordVisible)
                        _newPasswordEyeSlash.AddToClassList("hidden");
                    else
                        _newPasswordEyeSlash.RemoveFromClassList("hidden");
                }
            };
        }

        if (_emailInput != null)
        {
            _emailInput.RegisterValueChangedCallback(evt =>
            {
                string current = evt.newValue?.Trim() ?? string.Empty;
                if (!string.Equals(current, _lastCheckedEmail, StringComparison.OrdinalIgnoreCase))
                {
                    _isEmailAlreadyRegistered = false;
                    _emailCheckDebounce?.Pause();

                    if (_currentState == AuthViewState.SignUp && !_isBusy)
                    {
                        _submitButton?.SetEnabled(true);
                        HideMessage();

                        if (IsValidEmailFormat(current))
                        {
                            _emailCheckDebounce = _emailInput.schedule
                                .Execute(TriggerAutoCheckEmail)
                                .StartingIn(450);
                        }
                    }
                }
            });

            _emailInput.RegisterCallback<FocusOutEvent>(evt =>
            {
                _emailCheckDebounce?.Pause();
                if (_currentState == AuthViewState.SignUp)
                    TriggerAutoCheckEmail();
            });
        }

        if (_submitButton != null) _submitButton.clicked += HandleAuthSubmit;
        if (_toggleModeButton != null) _toggleModeButton.clicked += HandleToggleSignInSignUp;
        if (_forgotPasswordButton != null) _forgotPasswordButton.clicked += () =>
        {
            if (_resetEmailInput != null && _emailInput != null)
            {
                _resetEmailInput.value = _emailInput.value;
                UpdatePlaceholderVisibility(_resetEmailInput.value, _resetEmailPlaceholder);
            }
            SwitchViewState(AuthViewState.ForgotPasswordEmail, clearMessage: true);
        };

        if (_verifySignUpOtpButton != null) _verifySignUpOtpButton.clicked += HandleVerifySignUpOtp;
        if (_resendSignUpOtpButton != null) _resendSignUpOtpButton.clicked += HandleResendSignUpOtp;
        if (_backFromVerifyButton != null) _backFromVerifyButton.clicked += () =>
            SwitchViewState(AuthViewState.SignUp, clearMessage: true);

        if (_sendResetOtpButton != null) _sendResetOtpButton.clicked += HandleSendResetOtp;
        if (_backFromForgotButton != null) _backFromForgotButton.clicked += () =>
            SwitchViewState(AuthViewState.SignIn, clearMessage: true);

        if (_confirmResetButton != null) _confirmResetButton.clicked += HandleConfirmResetPassword;
        if (_resendResetOtpButton != null) _resendResetOtpButton.clicked += HandleResendResetOtp;
        if (_backFromResetButton != null) _backFromResetButton.clicked += () =>
            SwitchViewState(AuthViewState.ForgotPasswordEmail, clearMessage: true);
    }

    private void SelectFeatureTab(int index, bool playSound)
    {
        if (playSound)
            CozyUiAudio.PlayClick();

        int count = _appFeatures.Length;
        _currentFeatureIndex = ((index % count) + count) % count;
        _featureTimer = 0f;

        var active = _appFeatures[_currentFeatureIndex];

        for (int i = 0; i < _featureTabs.Length; i++)
        {
            if (_featureTabs[i] == null) continue;
            if (i == _currentFeatureIndex)
                _featureTabs[i].AddToClassList("feature-tab-chip--active");
            else
                _featureTabs[i].RemoveFromClassList("feature-tab-chip--active");
        }

        if (_featureAccentBar != null)
            _featureAccentBar.style.backgroundColor = active.AccentColor;

        if (_featureIconBadge != null)
            _featureIconBadge.style.backgroundColor = active.AccentColor;

        if (_featureIcon != null)
        {
            Color creamGlyph = new Color(1f, 0.992f, 0.906f, 1f);
            CozyIconBinder.Bind(_featureIcon, active.IconType, creamGlyph, creamGlyph);
        }

        if (_featureStepLabel != null)
            _featureStepLabel.text = $"0{_currentFeatureIndex + 1} / 0{count}";

        if (_featureTitleLabel != null)
            _featureTitleLabel.text = active.Title;

        if (_featureTagText != null)
            _featureTagText.text = active.BadgeTag;

        if (_featureDescLabel != null)
            _featureDescLabel.text = active.Description;

        if (_featurePreviewDot != null)
            _featurePreviewDot.style.backgroundColor = active.AccentColor;

        if (_featurePreviewText != null)
            _featurePreviewText.text = active.PreviewHighlight;
    }

    private void OpenAuthModal(AuthViewState initialState)
    {
        CozyUiAudio.PlayClick();
        _authModalBackdrop?.RemoveFromClassList("hidden");
        UpdateAllPlaceholders();
        SwitchViewState(initialState, clearMessage: true);
    }

    private void CloseAuthModal()
    {
        if (_isBusy) return;
        _authModalBackdrop?.AddToClassList("hidden");
    }

    private void OpenExitMenu()
    {
        if (_isBusy || _exitMenuBackdrop == null) return;
        CozyUiAudio.PlayClick();

        ShowExitMainStep();
        _exitMenuBackdrop.RemoveFromClassList("hidden");
    }

    private void CloseExitMenu()
    {
        if (_isBusy) return;
        CozyUiAudio.PlayClick();
        _exitMenuBackdrop?.AddToClassList("hidden");
    }

    private void ShowExitMainStep()
    {
        if (_exitMenuTitleLabel != null)
            _exitMenuTitleLabel.text = "Menu hệ thống";
        if (_exitMenuSubtitleLabel != null)
            _exitMenuSubtitleLabel.text = "Nhấn ESC hoặc Trở lại để tiếp tục";

        _exitMenuNoticeLabel?.AddToClassList("hidden");
        _exitQuitConfirmSection?.AddToClassList("hidden");
        _exitMainSection?.RemoveFromClassList("hidden");
    }

    private void HandleExitSettingsClick()
    {
        CozyUiAudio.PlayClick();
        if (_exitMenuNoticeLabel != null)
        {
            _exitMenuNoticeLabel.text = "Cài đặt (Toàn màn hình, FPS, Độ phân giải, Âm thanh) sẽ được bổ sung sau.";
            _exitMenuNoticeLabel.RemoveFromClassList("hidden");
        }
    }

    // Bước 2: Chỉ hiện thông báo hỏi đăng xuất khi người dùng bấm "Thoát chương trình"
    private void HandleExitQuitClick()
    {
        if (_isBusy) return;

        bool isSignedIn = AuthService.HasActiveOrSavedSession();
        if (!isSignedIn)
        {
            // Chưa đăng nhập -> thoát thẳng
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

        _exitMainSection?.AddToClassList("hidden");
        _exitQuitConfirmSection?.RemoveFromClassList("hidden");
    }

    // Chọn "Có, đăng xuất & Thoát" -> Xóa phiên đăng nhập rồi thoát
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

            RefreshAccountStatusBar();
        }
        finally
        {
            _isBusy = false;
            QuitApplication(playSound: false);
        }
    }

    // Chọn "Không, giữ tài khoản & Thoát" -> Giữ nguyên phiên đăng nhập và thoát chương trình
    private void HandleKeepSessionAndQuit()
    {
        if (_isBusy) return;

        // Bảo toàn phiên hiện tại xuống PlayerPrefs nếu đang có session trong RAM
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

    private void SwitchViewState(AuthViewState newState, bool clearMessage)
    {
        if (_isBusy) return;
        _currentState = newState;

        if (clearMessage) HideMessage();

        _authFormSection?.AddToClassList("hidden");
        _verifyOtpSection?.AddToClassList("hidden");
        _forgotEmailSection?.AddToClassList("hidden");
        _resetPasswordSection?.AddToClassList("hidden");

        switch (newState)
        {
            case AuthViewState.SignIn:
                _isEmailAlreadyRegistered = false;
                _submitButton?.SetEnabled(true);
                _authFormSection?.RemoveFromClassList("hidden");
                _forgotPasswordButton?.RemoveFromClassList("hidden");
                _rememberMeRow?.RemoveFromClassList("hidden");
                if (_subtitleLabel != null) _subtitleLabel.text = "Chào mừng trở lại";
                if (_submitButton != null) _submitButton.text = "Đăng nhập";
                if (_toggleModeHintLabel != null) _toggleModeHintLabel.text = "Chưa có tài khoản?";
                if (_toggleModeButton != null) _toggleModeButton.text = "Đăng ký";
                break;

            case AuthViewState.SignUp:
                _lastCheckedEmail = string.Empty;
                _isEmailAlreadyRegistered = false;
                _submitButton?.SetEnabled(true);
                _authFormSection?.RemoveFromClassList("hidden");
                _forgotPasswordButton?.AddToClassList("hidden");
                _rememberMeRow?.AddToClassList("hidden");
                if (_subtitleLabel != null) _subtitleLabel.text = "Tạo tài khoản mới";
                if (_submitButton != null) _submitButton.text = "Đăng ký";
                if (_toggleModeHintLabel != null) _toggleModeHintLabel.text = "Đã có tài khoản?";
                if (_toggleModeButton != null) _toggleModeButton.text = "Đăng nhập";
                break;

            case AuthViewState.VerifySignUpOtp:
                _verifyOtpSection?.RemoveFromClassList("hidden");
                if (_subtitleLabel != null) _subtitleLabel.text = "Xác minh địa chỉ Email";
                if (_verifyEmailHintLabel != null)
                    _verifyEmailHintLabel.text = $"Nhập mã xác minh đã gửi tới:\n{_pendingEmail}";
                if (_signUpOtpInput != null) _signUpOtpInput.value = string.Empty;
                break;

            case AuthViewState.ForgotPasswordEmail:
                _forgotEmailSection?.RemoveFromClassList("hidden");
                if (_subtitleLabel != null) _subtitleLabel.text = "Khôi phục mật khẩu";
                break;

            case AuthViewState.ResetPasswordOtp:
                _resetPasswordSection?.RemoveFromClassList("hidden");
                if (_subtitleLabel != null) _subtitleLabel.text = "Đặt lại mật khẩu mới";
                if (_resetEmailHintLabel != null)
                    _resetEmailHintLabel.text = $"Mã khôi phục đã gửi tới:\n{_pendingEmail}";
                if (_resetOtpInput != null) _resetOtpInput.value = string.Empty;
                if (_newPasswordInput != null) _newPasswordInput.value = string.Empty;
                break;
        }
    }

    private void HandleToggleSignInSignUp()
    {
        if (_currentState == AuthViewState.SignIn)
            SwitchViewState(AuthViewState.SignUp, clearMessage: true);
        else
            SwitchViewState(AuthViewState.SignIn, clearMessage: true);
    }

    private async void TriggerAutoCheckEmail()
    {
        await AutoCheckEmailAvailabilityAsync();
    }

    private static bool IsValidEmailFormat(string email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        int atIdx = email.IndexOf('@');
        if (atIdx <= 0 || atIdx >= email.Length - 3)
            return false;

        int dotIdx = email.IndexOf('.', atIdx + 2);
        return dotIdx > atIdx + 1 && dotIdx < email.Length - 1;
    }

    private async System.Threading.Tasks.Task AutoCheckEmailAvailabilityAsync()
    {
        if (_isBusy || _isCheckingEmail || _currentState != AuthViewState.SignUp)
            return;

        string email = _emailInput?.value?.Trim();
        if (!IsValidEmailFormat(email))
            return;

        if (string.Equals(email, _lastCheckedEmail, StringComparison.OrdinalIgnoreCase))
            return;

        _isCheckingEmail = true;
        try
        {
            var authService = new AuthService();
            var status = await authService.CheckEmailStatusAsync(email);

            // Kiểm tra lại xem người dùng có vừa đổi sang email khác hoặc chuyển tab trong lúc chờ mạng không
            string latestEmail = _emailInput?.value?.Trim();
            if (_currentState != AuthViewState.SignUp ||
                !string.Equals(email, latestEmail, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastCheckedEmail = email;

            if (status == EmailRegistrationStatus.Registered)
            {
                _isEmailAlreadyRegistered = true;
                _submitButton?.SetEnabled(false);
                ShowMessage("Email này đã được đăng ký tài khoản trên hệ thống. Vui lòng chuyển sang Đăng nhập.", isSuccess: false);
            }
            else if (status == EmailRegistrationStatus.Unconfirmed)
            {
                _isEmailAlreadyRegistered = false;
                _submitButton?.SetEnabled(true);
                ShowMessage("Email này đã tạo tài khoản nhưng chưa xác minh OTP. Nhập mật khẩu và bấm Đăng ký để nhận lại mã.", isSuccess: true);
            }
            else
            {
                _isEmailAlreadyRegistered = false;
                _submitButton?.SetEnabled(true);
                HideMessage();
            }
        }
        catch
        {
            // Bỏ qua lỗi mạng nhẹ khi kiểm tra nền; HandleAuthSubmit sẽ kiểm tra lại khi bấm Đăng ký
        }
        finally
        {
            _isCheckingEmail = false;
        }
    }

    private async void HandleAuthSubmit()
    {
        if (_isBusy) return;

        string email = _emailInput?.value?.Trim();
        string password = _passwordInput?.value;

        if (string.IsNullOrEmpty(email))
        {
            ShowMessage("Vui lòng nhập địa chỉ email của bạn.", isSuccess: false);
            return;
        }

        if (!IsValidEmailFormat(email))
        {
            ShowMessage("Định dạng email không hợp lệ.", isSuccess: false);
            return;
        }

        // Ở chế độ Đăng ký: LUÔN kiểm tra email trên Supabase DB TRƯỚC khi kiểm tra mật khẩu
        if (_currentState == AuthViewState.SignUp)
        {
            if (_isEmailAlreadyRegistered &&
                string.Equals(email, _lastCheckedEmail, StringComparison.OrdinalIgnoreCase))
            {
                _submitButton?.SetEnabled(false);
                ShowMessage("Email này đã được đăng ký tài khoản trên hệ thống. Vui lòng chuyển sang Đăng nhập.", isSuccess: false);
                return;
            }

            SetBusy(true, _submitButton, "Đang kiểm tra email...");
            HideMessage();

            EmailRegistrationStatus emailStatus;
            try
            {
                var checkService = new AuthService();
                emailStatus = await checkService.CheckEmailStatusAsync(email);
                _lastCheckedEmail = email;
            }
            catch (Exception ex)
            {
                SetBusy(false, _submitButton, "Đăng ký");
                ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
                return;
            }

            if (emailStatus == EmailRegistrationStatus.Registered)
            {
                _isEmailAlreadyRegistered = true;
                SetBusy(false, _submitButton, "Đăng ký");
                _submitButton?.SetEnabled(false);
                ShowMessage("Email này đã được đăng ký tài khoản trên hệ thống. Vui lòng chuyển sang Đăng nhập.", isSuccess: false);
                return;
            }

            // Email chưa đăng ký -> bây giờ mới kiểm tra mật khẩu trước khi gọi SignUp
            if (string.IsNullOrEmpty(password))
            {
                SetBusy(false, _submitButton, "Đăng ký");
                ShowMessage("Vui lòng nhập mật khẩu để tạo tài khoản.", isSuccess: false);
                return;
            }

            if (password.Length < 6)
            {
                SetBusy(false, _submitButton, "Đăng ký");
                ShowMessage("Mật khẩu phải có ít nhất 6 ký tự.", isSuccess: false);
                return;
            }

            SetBusy(true, _submitButton, "Đang đăng ký...");
            try
            {
                var authService = new AuthService();
                _pendingEmail = email;
                _pendingPassword = password;

                bool autoSignedIn = await authService.SignUpAsync(email, password, checkDuplicateBeforeSignUp: false);
                SetBusy(false, _submitButton, "Đăng ký");

                if (autoSignedIn)
                {
                    authService.SaveCurrentSession(true, email);
                    RefreshAccountStatusBar();
                    EnterStudyRoomScene(email);
                    return;
                }

                SwitchViewState(AuthViewState.VerifySignUpOtp, clearMessage: false);
                string otpMsg = emailStatus == EmailRegistrationStatus.Unconfirmed
                    ? "Email này đang chờ xác minh. Đã gửi lại mã OTP mới về email của bạn!"
                    : "Đã gửi mã xác minh về email của bạn!";
                ShowMessage(otpMsg, isSuccess: true);
            }
            catch (Exception ex)
            {
                ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
            }
            finally
            {
                if (_isBusy)
                    SetBusy(false, _submitButton, "Đăng ký");
            }
            return;
        }

        // Chế độ Đăng nhập (SignIn)
        if (string.IsNullOrEmpty(password))
        {
            ShowMessage("Vui lòng nhập đầy đủ email và mật khẩu.", isSuccess: false);
            return;
        }

        if (password.Length < 6)
        {
            ShowMessage("Mật khẩu phải có ít nhất 6 ký tự.", isSuccess: false);
            return;
        }

        SetBusy(true, _submitButton, "Đang xử lý...");
        HideMessage();

        try
        {
            var authService = new AuthService();
            var result = await authService.SignInAsync(email, password);
            _pendingEmail = result.email;

            authService.SaveCurrentSession(_isRememberMeChecked, result.email);
            RefreshAccountStatusBar();
            SetBusy(false, _submitButton, "Đăng nhập");
            EnterStudyRoomScene(result.email);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            if (_isBusy)
                SetBusy(false, _submitButton, "Đăng nhập");
        }
    }

    private async void HandleVerifySignUpOtp()
    {
        if (_isBusy) return;

        string otp = _signUpOtpInput?.value?.Trim();
        if (string.IsNullOrEmpty(otp))
        {
            ShowMessage("Vui lòng nhập mã xác minh từ email.", isSuccess: false);
            return;
        }

        SetBusy(true, _verifySignUpOtpButton, "Đang xác minh...");
        HideMessage();

        try
        {
            var authService = new AuthService();
            await authService.VerifySignUpOtpAsync(_pendingEmail, otp);

            authService.SaveCurrentSession(true, _pendingEmail);
            RefreshAccountStatusBar();
            SetBusy(false, _verifySignUpOtpButton, "Xác nhận & Vào phòng học");
            EnterStudyRoomScene(_pendingEmail);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            if (_isBusy) SetBusy(false, _verifySignUpOtpButton, "Xác nhận & Vào phòng học");
        }
    }

    private void EnterStudyRoomScene(string email)
    {
        string safeEmail = email ?? string.Empty;
        int atIndex = safeEmail.IndexOf('@');
        string displayName = atIndex > 0 ? safeEmail.Substring(0, atIndex) : safeEmail;

        PlayerPrefs.SetString("VNUFocus_Email", safeEmail);
        PlayerPrefs.SetString("VNUFocus_DisplayName", displayName);
        PlayerPrefs.Save();

        string targetScene = string.IsNullOrWhiteSpace(nextSceneName) ? "CozyCampScene" : nextSceneName.Trim();
        if (!Application.CanStreamedLevelBeLoaded(targetScene))
        {
            ShowMessage($"Đăng nhập hợp lệ ({safeEmail}), nhưng chưa có scene '{targetScene}' trong Build Settings.", isSuccess: true);
            return;
        }

        SceneManager.LoadScene(targetScene);
    }

    private async void HandleResendSignUpOtp()
    {
        if (_isBusy || string.IsNullOrEmpty(_pendingEmail) || string.IsNullOrEmpty(_pendingPassword)) return;

        SetBusy(true, _resendSignUpOtpButton, "Đang gửi...");
        try
        {
            var authService = new AuthService();
            await authService.SignUpAsync(_pendingEmail, _pendingPassword);
            ShowMessage("Đã gửi lại mã xác minh mới!", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            SetBusy(false, _resendSignUpOtpButton, "Gửi lại mã");
        }
    }

    private async void HandleSendResetOtp()
    {
        if (_isBusy) return;

        string email = _resetEmailInput?.value?.Trim();
        if (string.IsNullOrEmpty(email))
        {
            ShowMessage("Vui lòng nhập email của bạn.", isSuccess: false);
            return;
        }

        SetBusy(true, _sendResetOtpButton, "Đang gửi mã...");
        HideMessage();

        try
        {
            var authService = new AuthService();
            await authService.SendPasswordResetOtpAsync(email);
            _pendingEmail = email;

            SetBusy(false, _sendResetOtpButton, "Gửi mã khôi phục");
            SwitchViewState(AuthViewState.ResetPasswordOtp, clearMessage: false);
            ShowMessage("Đã gửi mã khôi phục về email!", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            if (_isBusy) SetBusy(false, _sendResetOtpButton, "Gửi mã khôi phục");
        }
    }

    private async void HandleConfirmResetPassword()
    {
        if (_isBusy) return;

        string otp = _resetOtpInput?.value?.Trim();
        string newPassword = _newPasswordInput?.value;

        if (string.IsNullOrEmpty(otp))
        {
            ShowMessage("Vui lòng nhập mã khôi phục OTP.", isSuccess: false);
            return;
        }

        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 6)
        {
            ShowMessage("Mật khẩu mới phải có ít nhất 6 ký tự.", isSuccess: false);
            return;
        }

        SetBusy(true, _confirmResetButton, "Đang cập nhật...");
        HideMessage();

        try
        {
            var authService = new AuthService();
            await authService.ResetPasswordWithOtpAsync(_pendingEmail, otp, newPassword);

            if (_emailInput != null) _emailInput.value = _pendingEmail;
            if (_passwordInput != null) _passwordInput.value = string.Empty;
            UpdateAllPlaceholders();

            SetBusy(false, _confirmResetButton, "Đổi mật khẩu");
            SwitchViewState(AuthViewState.SignIn, clearMessage: false);
            ShowMessage("Đổi mật khẩu thành công! Hãy đăng nhập lại.", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            if (_isBusy) SetBusy(false, _confirmResetButton, "Đổi mật khẩu");
        }
    }

    private async void HandleResendResetOtp()
    {
        if (_isBusy || string.IsNullOrEmpty(_pendingEmail)) return;

        SetBusy(true, _resendResetOtpButton, "Đang gửi...");
        try
        {
            var authService = new AuthService();
            await authService.SendPasswordResetOtpAsync(_pendingEmail);
            ShowMessage("Đã gửi lại mã khôi phục mới!", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            SetBusy(false, _resendResetOtpButton, "Gửi lại mã");
        }
    }

    private void SetBusy(bool busy, Button targetButton, string label)
    {
        _isBusy = busy;
        if (targetButton != null)
        {
            targetButton.SetEnabled(!busy);
            targetButton.text = label;
        }
    }

    private void ShowMessage(string message, bool isSuccess)
    {
        if (_statusMessageLabel == null) return;

        _statusMessageLabel.text = message;
        _statusMessageLabel.RemoveFromClassList("hidden");

        if (isSuccess)
            _statusMessageLabel.AddToClassList("status-message--success");
        else
            _statusMessageLabel.RemoveFromClassList("status-message--success");
    }

    private void HideMessage()
    {
        _statusMessageLabel?.AddToClassList("hidden");
    }

    private string FormatAuthError(string rawMessage)
    {
        if (string.IsNullOrEmpty(rawMessage))
            return "Không thể kết nối máy chủ xác thực.";

        if (rawMessage.Contains("Invalid login credentials", StringComparison.OrdinalIgnoreCase))
            return "Email hoặc mật khẩu không chính xác.";

        if (rawMessage.Contains("Email not confirmed", StringComparison.OrdinalIgnoreCase))
            return "Email chưa được xác nhận. Vui lòng kiểm tra mã OTP.";

        if (rawMessage.Contains("User already registered", StringComparison.OrdinalIgnoreCase))
            return "Email này đã được đăng ký trước đó. Hãy chuyển sang Đăng nhập.";

        if (rawMessage.Contains("Token has expired or is invalid", StringComparison.OrdinalIgnoreCase))
            return "Mã OTP không đúng hoặc đã hết hạn.";

        if (rawMessage.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
            return "Bạn thao tác quá nhanh. Vui lòng đợi 60 giây rồi thử lại.";

        return $"Lỗi: {rawMessage}";
    }
}
