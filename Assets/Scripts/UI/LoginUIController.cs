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

    [Header("Cấu hình chuyển Scene sau khi đăng nhập")]
    [SerializeField] private string nextSceneName = "DormRoom";

    [Header("Hình nền tĩnh")]
    [SerializeField] private Texture2D staticBackground;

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

    // Auth Modal Refs
    private VisualElement _authModalBackdrop;
    private Button _closeModalButton;
    private VisualElement _brandLeafIcon;

    private VisualElement _authFormSection;
    private VisualElement _verifyOtpSection;
    private VisualElement _forgotEmailSection;
    private VisualElement _resetPasswordSection;

    private VisualElement _displayNameGroup;
    private TextField _displayNameInput;
    private Label _displayNamePlaceholder;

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
    private string _pendingDisplayName;
    private bool _isBusy;
    private bool _isCheckingEmail;
    private string _lastCheckedEmail;
    private bool _isEmailAlreadyRegistered;
    private IVisualElementScheduledItem _emailCheckDebounce;

    public const float OtpResendCooldownSeconds = 60f;
    private float _signUpResendReadyAt = -1f;
    private float _resetResendReadyAt = -1f;
    private int _lastSignUpCooldownSec = -1;
    private int _lastResetCooldownSec = -1;

    public static int ComputeRemainingCooldownSeconds(float readyAtUnscaledTime, float nowUnscaledTime)
    {
        float diff = readyAtUnscaledTime - nowUnscaledTime;
        return diff > 0f ? Mathf.CeilToInt(diff) : 0;
    }

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void OnEnable()
    {
        UnbindEvents();

        VisualElement root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
        if (root == null) return;

        _loginRoot = root.Q<VisualElement>("LoginRoot");
        _bgViewport = root.Q<VisualElement>("BackgroundViewport");

        ApplyStaticBackground();

        if (_loginRoot != null)
            UpdateCompactLayout(_loginRoot.resolvedStyle.width, _loginRoot.resolvedStyle.height);

        // Gắn icon vector đồng bộ tông gỗ trầm #3E2723
        Color woodBrownIcon = new Color(0.243f, 0.153f, 0.137f, 1f); // #3E2723
        CozyIconBinder.Bind(root.Q<VisualElement>("CloseModalIcon"), CozyIconType.Close, woodBrownIcon);

        // Top-Left Account Status Bar
        _accountStatusDot = root.Q<VisualElement>("AccountStatusDot");
        _accountStatusLabel = root.Q<Label>("AccountStatusLabel");
        _accountQuickLogoutBtn = root.Q<Button>("AccountQuickLogoutBtn");

        // Landing Buttons
        _enterFocustownButton = root.Q<Button>("EnterFocustownButton");
        _loginLinkHintLabel = root.Q<Label>("LoginLinkHintLabel");
        _alreadyAccountButton = root.Q<Button>("AlreadyAccountButton");

        // Modal Auth Refs
        _authModalBackdrop = root.Q<VisualElement>("AuthModalBackdrop");
        _closeModalButton = root.Q<Button>("CloseModalButton");
        _brandLeafIcon = root.Q<VisualElement>("BrandLeafIcon");
        _subtitleLabel = root.Q<Label>("SubtitleLabel");
        _statusMessageLabel = root.Q<Label>("StatusMessageLabel");

        _authFormSection = root.Q<VisualElement>("AuthFormSection");
        _verifyOtpSection = root.Q<VisualElement>("VerifyOtpSection");
        _forgotEmailSection = root.Q<VisualElement>("ForgotEmailSection");
        _resetPasswordSection = root.Q<VisualElement>("ResetPasswordSection");

        _displayNameGroup = root.Q<VisualElement>("DisplayNameGroup");
        _displayNameInput = root.Q<TextField>("DisplayNameInput");
        _displayNamePlaceholder = root.Q<Label>("DisplayNamePlaceholder");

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

        UpdateAllPlaceholders();

        BindEvents();
        RefreshAccountStatusBar();
        SystemMenuController.PushEscapeHandler(this, HandleEscapeKey);
    }

    private void OnDisable()
    {
        UnbindEvents();
        SystemMenuController.RemoveEscapeHandler(this);
    }

    private bool HandleEscapeKey()
    {
        if (_authModalBackdrop != null && !_authModalBackdrop.ClassListContains("hidden"))
        {
            CloseAuthModal();
            return true;
        }
        return false;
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
        string savedDisplayName = StudentDisplayNameService.ResolveCurrentDisplayName(string.Empty);
        string statusText = !string.IsNullOrEmpty(savedDisplayName)
            ? savedDisplayName
            : (string.IsNullOrEmpty(savedEmail) ? "Tài khoản đã lưu" : savedEmail);

        _accountStatusDot?.RemoveFromClassList("account-status-dot--empty");
        _accountStatusDot?.AddToClassList("account-status-dot--saved");

        if (_accountStatusLabel != null)
            _accountStatusLabel.text = statusText;

        _accountQuickLogoutBtn?.RemoveFromClassList("hidden");

        if (_loginLinkHintLabel != null)
            _loginLinkHintLabel.text = "Đổi tài khoản khác?";
    }

    private void UpdateAllPlaceholders()
    {
        UpdatePlaceholderVisibility(_displayNameInput?.value, _displayNamePlaceholder);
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
            if (SupabaseManager.Instance != null)
                await SupabaseManager.Instance.EnsureInitializedAsync();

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
            if (!string.IsNullOrEmpty(restoredEmail))
                await StudentDisplayNameService.SyncFromServerAsync(forceRefresh: true);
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
        catch (Exception ex)
        {
            Debug.LogWarning($"[LoginUIController] Không thể khôi phục phiên đăng nhập: {ex.Message}");
            if (this == null) return;
            OpenAuthModal(AuthViewState.SignIn);
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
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
        _isBusy = true;
        CozyUiAudio.PlayClick();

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
        catch (Exception ex)
        {
            Debug.LogWarning($"[LoginUIController] Lỗi khi xóa phiên đã lưu: {ex.Message}");
            AuthService.ClearSavedSessionStatic();
        }
        finally
        {
            _isBusy = false;
            if (this != null)
                RefreshAccountStatusBar();
        }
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
        UnbindEvents();
        SystemMenuController.RemoveEscapeHandler(this);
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
    }

    private void Update()
    {
        UpdateOtpResendCooldownUi();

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
        }
        else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            if (_isBusy || (SystemMenuController.Instance != null && SystemMenuController.Instance.IsMenuOpen))
                return;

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
        UnbindEvents();

        if (_loginRoot != null)
            _loginRoot.RegisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);

        if (_brandLeafIcon != null)
            _brandLeafIcon.generateVisualContent += DrawCozyLeafLogo;

        if (_enterFocustownButton != null)
            _enterFocustownButton.clicked += HandleEnterStudyRoomClick;

        if (_alreadyAccountButton != null)
            _alreadyAccountButton.clicked += HandleAlreadyAccountClick;

        if (_accountQuickLogoutBtn != null)
            _accountQuickLogoutBtn.clicked += HandleClearSavedSession;

        if (_closeModalButton != null)
            _closeModalButton.clicked += CloseAuthModal;

        if (_authModalBackdrop != null)
            _authModalBackdrop.RegisterCallback<ClickEvent>(HandleAuthModalBackdropClick);

        if (_rememberMeBoxButton != null)
            _rememberMeBoxButton.clicked += HandleRememberMeClick;

        if (_togglePasswordVisibilityButton != null)
            _togglePasswordVisibilityButton.clicked += HandleTogglePasswordVisibility;

        if (_toggleNewPasswordVisibilityButton != null)
            _toggleNewPasswordVisibilityButton.clicked += HandleToggleNewPasswordVisibility;

        if (_displayNameInput != null)
            _displayNameInput.RegisterValueChangedCallback(HandleDisplayNamePlaceholderChanged);

        if (_emailInput != null)
        {
            _emailInput.RegisterValueChangedCallback(HandleEmailPlaceholderChanged);
            _emailInput.RegisterValueChangedCallback(HandleEmailInputChanged);
            _emailInput.RegisterCallback<FocusOutEvent>(HandleEmailInputFocusOut);
        }

        if (_passwordInput != null)
            _passwordInput.RegisterValueChangedCallback(HandlePasswordPlaceholderChanged);

        if (_resetEmailInput != null)
            _resetEmailInput.RegisterValueChangedCallback(HandleResetEmailPlaceholderChanged);

        if (_submitButton != null) _submitButton.clicked += HandleAuthSubmit;
        if (_toggleModeButton != null) _toggleModeButton.clicked += HandleToggleSignInSignUp;
        if (_forgotPasswordButton != null) _forgotPasswordButton.clicked += HandleForgotPasswordClick;

        if (_verifySignUpOtpButton != null) _verifySignUpOtpButton.clicked += HandleVerifySignUpOtp;
        if (_resendSignUpOtpButton != null) _resendSignUpOtpButton.clicked += HandleResendSignUpOtp;
        if (_backFromVerifyButton != null) _backFromVerifyButton.clicked += HandleBackFromVerifyClick;

        if (_sendResetOtpButton != null) _sendResetOtpButton.clicked += HandleSendResetOtp;
        if (_backFromForgotButton != null) _backFromForgotButton.clicked += HandleBackFromForgotClick;

        if (_confirmResetButton != null) _confirmResetButton.clicked += HandleConfirmResetPassword;
        if (_resendResetOtpButton != null) _resendResetOtpButton.clicked += HandleResendResetOtp;
        if (_backFromResetButton != null) _backFromResetButton.clicked += HandleBackFromResetClick;
    }

    private void UnbindEvents()
    {
        _emailCheckDebounce?.Pause();
        _emailCheckDebounce = null;

        if (_loginRoot != null)
            _loginRoot.UnregisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);

        if (_brandLeafIcon != null)
            _brandLeafIcon.generateVisualContent -= DrawCozyLeafLogo;

        if (_enterFocustownButton != null)
            _enterFocustownButton.clicked -= HandleEnterStudyRoomClick;

        if (_alreadyAccountButton != null)
            _alreadyAccountButton.clicked -= HandleAlreadyAccountClick;

        if (_accountQuickLogoutBtn != null)
            _accountQuickLogoutBtn.clicked -= HandleClearSavedSession;

        if (_closeModalButton != null)
            _closeModalButton.clicked -= CloseAuthModal;

        if (_authModalBackdrop != null)
            _authModalBackdrop.UnregisterCallback<ClickEvent>(HandleAuthModalBackdropClick);

        if (_rememberMeBoxButton != null)
            _rememberMeBoxButton.clicked -= HandleRememberMeClick;

        if (_togglePasswordVisibilityButton != null)
            _togglePasswordVisibilityButton.clicked -= HandleTogglePasswordVisibility;

        if (_toggleNewPasswordVisibilityButton != null)
            _toggleNewPasswordVisibilityButton.clicked -= HandleToggleNewPasswordVisibility;

        if (_displayNameInput != null)
            _displayNameInput.UnregisterValueChangedCallback(HandleDisplayNamePlaceholderChanged);

        if (_emailInput != null)
        {
            _emailInput.UnregisterValueChangedCallback(HandleEmailPlaceholderChanged);
            _emailInput.UnregisterValueChangedCallback(HandleEmailInputChanged);
            _emailInput.UnregisterCallback<FocusOutEvent>(HandleEmailInputFocusOut);
        }

        if (_passwordInput != null)
            _passwordInput.UnregisterValueChangedCallback(HandlePasswordPlaceholderChanged);

        if (_resetEmailInput != null)
            _resetEmailInput.UnregisterValueChangedCallback(HandleResetEmailPlaceholderChanged);

        if (_submitButton != null) _submitButton.clicked -= HandleAuthSubmit;
        if (_toggleModeButton != null) _toggleModeButton.clicked -= HandleToggleSignInSignUp;
        if (_forgotPasswordButton != null) _forgotPasswordButton.clicked -= HandleForgotPasswordClick;

        if (_verifySignUpOtpButton != null) _verifySignUpOtpButton.clicked -= HandleVerifySignUpOtp;
        if (_resendSignUpOtpButton != null) _resendSignUpOtpButton.clicked -= HandleResendSignUpOtp;
        if (_backFromVerifyButton != null) _backFromVerifyButton.clicked -= HandleBackFromVerifyClick;

        if (_sendResetOtpButton != null) _sendResetOtpButton.clicked -= HandleSendResetOtp;
        if (_backFromForgotButton != null) _backFromForgotButton.clicked -= HandleBackFromForgotClick;

        if (_confirmResetButton != null) _confirmResetButton.clicked -= HandleConfirmResetPassword;
        if (_resendResetOtpButton != null) _resendResetOtpButton.clicked -= HandleResendResetOtp;
        if (_backFromResetButton != null) _backFromResetButton.clicked -= HandleBackFromResetClick;
    }

    private void HandleAlreadyAccountClick() => OpenAuthModal(AuthViewState.SignIn);

    private void HandleAuthModalBackdropClick(ClickEvent evt)
    {
        if (evt.target == _authModalBackdrop)
            CloseAuthModal();
    }

    private void HandleRememberMeClick()
    {
        CozyUiAudio.PlayClick();
        _isRememberMeChecked = !_isRememberMeChecked;
        UpdateRememberMeVisual();
    }

    private void HandleTogglePasswordVisibility()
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
    }

    private void HandleToggleNewPasswordVisibility()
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
    }

    private void HandleDisplayNamePlaceholderChanged(ChangeEvent<string> evt)
        => UpdatePlaceholderVisibility(evt.newValue, _displayNamePlaceholder);

    private void HandleEmailPlaceholderChanged(ChangeEvent<string> evt)
        => UpdatePlaceholderVisibility(evt.newValue, _emailPlaceholder);

    private void HandlePasswordPlaceholderChanged(ChangeEvent<string> evt)
        => UpdatePlaceholderVisibility(evt.newValue, _passwordPlaceholder);

    private void HandleResetEmailPlaceholderChanged(ChangeEvent<string> evt)
        => UpdatePlaceholderVisibility(evt.newValue, _resetEmailPlaceholder);

    private void HandleEmailInputChanged(ChangeEvent<string> evt)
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
    }

    private void HandleEmailInputFocusOut(FocusOutEvent evt)
    {
        _emailCheckDebounce?.Pause();
        if (_currentState == AuthViewState.SignUp)
            TriggerAutoCheckEmail();
    }

    private void HandleForgotPasswordClick()
    {
        if (_resetEmailInput != null && _emailInput != null)
        {
            _resetEmailInput.value = _emailInput.value;
            UpdatePlaceholderVisibility(_resetEmailInput.value, _resetEmailPlaceholder);
        }
        SwitchViewState(AuthViewState.ForgotPasswordEmail, clearMessage: true);
    }

    private void HandleBackFromVerifyClick() => SwitchViewState(AuthViewState.SignUp, clearMessage: true);
    private void HandleBackFromForgotClick() => SwitchViewState(AuthViewState.SignIn, clearMessage: true);
    private void HandleBackFromResetClick() => SwitchViewState(AuthViewState.ForgotPasswordEmail, clearMessage: true);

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
                _displayNameGroup?.AddToClassList("hidden");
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
                _displayNameGroup?.RemoveFromClassList("hidden");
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

        // Ở chế độ Đăng ký: kiểm tra Tên hiển thị (3–18 ký tự) + kiểm tra email trên Supabase DB
        if (_currentState == AuthViewState.SignUp)
        {
            if (!StudentDisplayNameService.TryValidateDisplayName(
                _displayNameInput?.value,
                out string validDisplayName,
                out string displayNameError))
            {
                ShowMessage(displayNameError, isSuccess: false);
                return;
            }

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
                _pendingDisplayName = validDisplayName;

                bool autoSignedIn = await authService.SignUpAsync(
                    email,
                    password,
                    checkDuplicateBeforeSignUp: false,
                    displayName: validDisplayName);
                SetBusy(false, _submitButton, "Đăng ký");

                if (autoSignedIn)
                {
                    authService.SaveCurrentSession(true, email);
                    StudentDisplayNameService.SetLocalCachedDisplayName(validDisplayName);
                    RefreshAccountStatusBar();
                    EnterStudyRoomScene(email, validDisplayName);
                    return;
                }

                SwitchViewState(AuthViewState.VerifySignUpOtp, clearMessage: false);
                StartSignUpOtpCooldown();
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
            await StudentDisplayNameService.SyncFromServerAsync(forceRefresh: true);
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
            if (!StudentDisplayNameService.IsDefaultPlaceholderName(_pendingDisplayName))
                await StudentDisplayNameService.UpdateDisplayNameAsync(_pendingDisplayName);
            else
                await StudentDisplayNameService.SyncFromServerAsync(forceRefresh: true);

            RefreshAccountStatusBar();
            SetBusy(false, _verifySignUpOtpButton, "Xác nhận & Vào phòng học");
            EnterStudyRoomScene(_pendingEmail, _pendingDisplayName);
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

    private void EnterStudyRoomScene(string email, string explicitDisplayName = null)
    {
        string safeEmail = email ?? string.Empty;
        PlayerPrefs.SetString("VNUFocus_Email", safeEmail);

        if (!StudentDisplayNameService.IsDefaultPlaceholderName(explicitDisplayName))
        {
            StudentDisplayNameService.SetLocalCachedDisplayName(explicitDisplayName);
        }
        else
        {
            string resolved = StudentDisplayNameService.ResolveCurrentDisplayName(string.Empty);
            if (string.IsNullOrWhiteSpace(resolved))
                resolved = StudentDisplayNameService.ExtractEmailPrefix(safeEmail);
            if (!string.IsNullOrWhiteSpace(resolved))
                PlayerPrefs.SetString("VNUFocus_DisplayName", resolved);
        }

        PlayerPrefs.Save();

        string targetScene = string.IsNullOrWhiteSpace(nextSceneName) ? "DormRoom" : nextSceneName.Trim();
        if (!Application.CanStreamedLevelBeLoaded(targetScene))
        {
            ShowMessage($"Đăng nhập hợp lệ ({safeEmail}), nhưng chưa có scene '{targetScene}' trong Build Settings.", isSuccess: true);
            return;
        }

        SceneManager.LoadScene(targetScene);
    }

    private void StartSignUpOtpCooldown()
    {
        _signUpResendReadyAt = Time.unscaledTime + OtpResendCooldownSeconds;
        _lastSignUpCooldownSec = -1;
        UpdateOtpResendCooldownUi(force: true);
    }

    private void StartResetOtpCooldown()
    {
        _resetResendReadyAt = Time.unscaledTime + OtpResendCooldownSeconds;
        _lastResetCooldownSec = -1;
        UpdateOtpResendCooldownUi(force: true);
    }

    private void UpdateOtpResendCooldownUi(bool force = false)
    {
        float now = Time.unscaledTime;

        if (_resendSignUpOtpButton != null)
        {
            int rem = ComputeRemainingCooldownSeconds(_signUpResendReadyAt, now);
            if (force || rem != _lastSignUpCooldownSec)
            {
                _lastSignUpCooldownSec = rem;
                _resendSignUpOtpButton.text = rem > 0 ? $"Gửi lại mã ({rem}s)" : "Gửi lại mã";
                _resendSignUpOtpButton.SetEnabled(rem <= 0 && !_isBusy);
            }
        }

        if (_resendResetOtpButton != null)
        {
            int rem = ComputeRemainingCooldownSeconds(_resetResendReadyAt, now);
            if (force || rem != _lastResetCooldownSec)
            {
                _lastResetCooldownSec = rem;
                _resendResetOtpButton.text = rem > 0 ? $"Gửi lại mã ({rem}s)" : "Gửi lại mã";
                _resendResetOtpButton.SetEnabled(rem <= 0 && !_isBusy);
            }
        }
    }

    private async void HandleResendSignUpOtp()
    {
        if (_isBusy || string.IsNullOrEmpty(_pendingEmail) || string.IsNullOrEmpty(_pendingPassword)) return;
        if (ComputeRemainingCooldownSeconds(_signUpResendReadyAt, Time.unscaledTime) > 0) return;

        SetBusy(true, _resendSignUpOtpButton, "Đang gửi...");
        try
        {
            var authService = new AuthService();
            await authService.SignUpAsync(
                _pendingEmail,
                _pendingPassword,
                checkDuplicateBeforeSignUp: false,
                displayName: _pendingDisplayName);
            StartSignUpOtpCooldown();
            ShowMessage("Đã gửi lại mã xác minh mới!", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            SetBusy(false, _resendSignUpOtpButton, "Gửi lại mã");
            UpdateOtpResendCooldownUi(force: true);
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
            StartResetOtpCooldown();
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
        if (ComputeRemainingCooldownSeconds(_resetResendReadyAt, Time.unscaledTime) > 0) return;

        SetBusy(true, _resendResetOtpButton, "Đang gửi...");
        try
        {
            var authService = new AuthService();
            await authService.SendPasswordResetOtpAsync(_pendingEmail);
            StartResetOtpCooldown();
            ShowMessage("Đã gửi lại mã khôi phục mới!", isSuccess: true);
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            SetBusy(false, _resendResetOtpButton, "Gửi lại mã");
            UpdateOtpResendCooldownUi(force: true);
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
