using System;
using CozyFocus.Core;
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
    [SerializeField] private string nextSceneName = "CozyCampScene";

    [Header("Hình nền tĩnh")]
    [SerializeField] private Texture2D staticBackground;

    [Header("Thời gian tự chuyển Tab tính năng (giây)")]
    [SerializeField] private float featureAutoSlideSeconds = 5.0f;

    private UIDocument _uiDocument;
    private VisualElement _loginRoot;
    private VisualElement _bgViewport;

    private Label _subtitleLabel;
    private Label _statusMessageLabel;

    // Landing Buttons
    private Button _enterFocustownButton;
    private Button _alreadyAccountButton;

    // App Features Showcase & Tab Strip
    private VisualElement _featureShowcaseContainer;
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

    private VisualElement _authFormSection;
    private VisualElement _verifyOtpSection;
    private VisualElement _forgotEmailSection;
    private VisualElement _resetPasswordSection;

    private TextField _emailInput;
    private TextField _passwordInput;
    private Button _forgotPasswordButton;
    private Button _submitButton;
    private Button _toggleModeButton;

    private Label _verifyEmailHintLabel;
    private TextField _signUpOtpInput;
    private Button _verifySignUpOtpButton;
    private Button _resendSignUpOtpButton;
    private Button _backFromVerifyButton;

    private TextField _resetEmailInput;
    private Button _sendResetOtpButton;
    private Button _backFromForgotButton;
    private Label _resetEmailHintLabel;
    private TextField _resetOtpInput;
    private TextField _newPasswordInput;
    private Button _confirmResetButton;
    private Button _resendResetOtpButton;
    private Button _backFromResetButton;

    private AuthViewState _currentState = AuthViewState.SignIn;
    private string _pendingEmail;
    private string _pendingPassword;
    private bool _isBusy;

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
        if (_loginRoot != null)
        {
            _loginRoot.RegisterCallback<GeometryChangedEvent>(OnRootGeometryChanged);
            UpdateCompactLayout(_loginRoot.resolvedStyle.width, _loginRoot.resolvedStyle.height);
        }

        _bgViewport = root.Q<VisualElement>("BackgroundViewport");
        ApplyStaticBackground();

        // Gắn icon vector
        Color woodBrownIcon = new Color(0.243f, 0.153f, 0.137f, 1f); // #3E2723
        CozyIconBinder.Bind(root.Q<VisualElement>("PrevFeatureIcon"), CozyIconType.ChevronLeft, woodBrownIcon);
        CozyIconBinder.Bind(root.Q<VisualElement>("NextFeatureIcon"), CozyIconType.ChevronRight, woodBrownIcon);
        CozyIconBinder.Bind(root.Q<VisualElement>("CloseModalIcon"), CozyIconType.Close, woodBrownIcon);

        // Landing Buttons
        _enterFocustownButton = root.Q<Button>("EnterFocustownButton");
        _alreadyAccountButton = root.Q<Button>("AlreadyAccountButton");

        // App Features Tabs & Card
        _featureShowcaseContainer = root.Q<VisualElement>("FeatureShowcaseContainer");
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
        _subtitleLabel = root.Q<Label>("SubtitleLabel");
        _statusMessageLabel = root.Q<Label>("StatusMessageLabel");

        _authFormSection = root.Q<VisualElement>("AuthFormSection");
        _verifyOtpSection = root.Q<VisualElement>("VerifyOtpSection");
        _forgotEmailSection = root.Q<VisualElement>("ForgotEmailSection");
        _resetPasswordSection = root.Q<VisualElement>("ResetPasswordSection");

        _emailInput = root.Q<TextField>("EmailInput");
        _passwordInput = root.Q<TextField>("PasswordInput");
        _forgotPasswordButton = root.Q<Button>("ForgotPasswordButton");
        _submitButton = root.Q<Button>("SubmitButton");
        _toggleModeButton = root.Q<Button>("ToggleModeButton");

        _verifyEmailHintLabel = root.Q<Label>("VerifyEmailHintLabel");
        _signUpOtpInput = root.Q<TextField>("SignUpOtpInput");
        _verifySignUpOtpButton = root.Q<Button>("VerifySignUpOtpButton");
        _resendSignUpOtpButton = root.Q<Button>("ResendSignUpOtpButton");
        _backFromVerifyButton = root.Q<Button>("BackFromVerifyButton");

        _resetEmailInput = root.Q<TextField>("ResetEmailInput");
        _sendResetOtpButton = root.Q<Button>("SendResetOtpButton");
        _backFromForgotButton = root.Q<Button>("BackFromForgotButton");

        _resetEmailHintLabel = root.Q<Label>("ResetEmailHintLabel");
        _resetOtpInput = root.Q<TextField>("ResetOtpInput");
        _newPasswordInput = root.Q<TextField>("NewPasswordInput");
        _confirmResetButton = root.Q<Button>("ConfirmResetButton");
        _resendResetOtpButton = root.Q<Button>("ResendResetOtpButton");
        _backFromResetButton = root.Q<Button>("BackFromResetButton");

        BindEvents();
        SelectFeatureTab(0, playSound: false);
    }

    private void ApplyStaticBackground()
    {
        if (_bgViewport == null)
        {
            Debug.LogWarning("[LoginUIController] Không tìm thấy phần tử BackgroundViewport trong LoginScreen.uxml!");
            return;
        }

        _bgViewport.style.position = Position.Absolute;
        _bgViewport.style.left = 0;
        _bgViewport.style.top = 0;
        _bgViewport.style.right = 0;
        _bgViewport.style.bottom = 0;
        _bgViewport.style.backgroundColor = Color.clear;

        if (staticBackground == null)
        {
            Debug.LogWarning("[LoginUIController] Chưa gắn ảnh vào ô Static Background trên Inspector!");
            return;
        }

        _bgViewport.style.backgroundImage = Background.FromTexture2D(staticBackground);
        _bgViewport.MarkDirtyRepaint();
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
        bool isModalClosed = _authModalBackdrop == null || _authModalBackdrop.ClassListContains("hidden");
        if (isModalClosed && !_isHoveringFeatures)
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
            if (_authModalBackdrop != null && !_authModalBackdrop.ClassListContains("hidden"))
            {
                CloseAuthModal();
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
            _enterFocustownButton.clicked += () => OpenAuthModal(AuthViewState.SignUp);

        if (_alreadyAccountButton != null)
            _alreadyAccountButton.clicked += () => OpenAuthModal(AuthViewState.SignIn);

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

        if (_submitButton != null) _submitButton.clicked += HandleAuthSubmit;
        if (_toggleModeButton != null) _toggleModeButton.clicked += HandleToggleSignInSignUp;
        if (_forgotPasswordButton != null) _forgotPasswordButton.clicked += () =>
        {
            if (_resetEmailInput != null && _emailInput != null)
                _resetEmailInput.value = _emailInput.value;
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
                _authFormSection?.RemoveFromClassList("hidden");
                _forgotPasswordButton?.RemoveFromClassList("hidden");
                if (_subtitleLabel != null) _subtitleLabel.text = "Đăng nhập nhanh để vào chọn ghế";
                if (_submitButton != null) _submitButton.text = "Đăng nhập";
                if (_toggleModeButton != null) _toggleModeButton.text = "Chưa có tài khoản? Đăng ký ngay";
                break;

            case AuthViewState.SignUp:
                _authFormSection?.RemoveFromClassList("hidden");
                _forgotPasswordButton?.AddToClassList("hidden");
                if (_subtitleLabel != null) _subtitleLabel.text = "Tạo tài khoản sinh viên mới";
                if (_submitButton != null) _submitButton.text = "Đăng ký & Gửi mã OTP";
                if (_toggleModeButton != null) _toggleModeButton.text = "Đã có tài khoản? Đăng nhập ngay";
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

    private async void HandleAuthSubmit()
    {
        if (_isBusy) return;

        string email = _emailInput?.value?.Trim();
        string password = _passwordInput?.value;

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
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

            if (_currentState == AuthViewState.SignUp)
            {
                _pendingEmail = email;
                _pendingPassword = password;

                bool autoSignedIn = await authService.SignUpAsync(email, password);
                SetBusy(false, _submitButton, "Đăng ký & Gửi mã OTP");

                if (autoSignedIn)
                {
                    EnterStudyRoomScene(email);
                    return;
                }

                SwitchViewState(AuthViewState.VerifySignUpOtp, clearMessage: false);
                ShowMessage("Đã gửi mã xác minh về email của bạn!", isSuccess: true);
            }
            else
            {
                var result = await authService.SignInAsync(email, password);
                _pendingEmail = result.email;

                SetBusy(false, _submitButton, "Đăng nhập");
                EnterStudyRoomScene(result.email);
            }
        }
        catch (Exception ex)
        {
            ShowMessage(FormatAuthError(ex.Message), isSuccess: false);
        }
        finally
        {
            if (_isBusy)
            {
                string defaultText = _currentState == AuthViewState.SignUp ? "Đăng ký & Gửi mã OTP" : "Đăng nhập";
                SetBusy(false, _submitButton, defaultText);
            }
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
            ShowMessage($"Chưa tìm thấy scene '{targetScene}' trong Build Settings.", isSuccess: false);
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