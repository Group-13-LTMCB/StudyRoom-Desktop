using System;
using CozyFocus.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class LogoutHudController : MonoBehaviour
{
    [SerializeField] private string loginSceneName = "LoginScene";

    private static readonly string[] UniversityShortCodes =
    {
        "UIT", "HCMUT", "HCMUS", "IU", "UEL", "USSH", "AGU", "UHS"
    };

    private static readonly Color[] UniversityColors =
    {
        new Color(0.05f, 0.42f, 0.85f, 1f),
        new Color(0.06f, 0.22f, 0.58f, 1f),
        new Color(0.02f, 0.56f, 0.78f, 1f),
        new Color(0.55f, 0.11f, 0.24f, 1f),
        new Color(0.85f, 0.35f, 0.10f, 1f),
        new Color(0.82f, 0.55f, 0.08f, 1f),
        new Color(0.10f, 0.55f, 0.28f, 1f),
        new Color(0.05f, 0.58f, 0.53f, 1f)
    };

    private UIDocument _uiDocument;
    private Button _profileHudPill;
    private VisualElement _profileDropdownMenu;
    private Button _menuSoundToggleButton;
    private VisualElement _menuSoundIcon;
    private Label _menuSoundLabel;
    private Label _logoutWarningLabel;
    private Button _logoutButton;
    private bool _isLoggingOut;

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void Start()
    {
        VisualElement root = _uiDocument.rootVisualElement;
        if (root == null) return;

        _profileHudPill = root.Q<Button>("ProfileHudPill");
        _profileDropdownMenu = root.Q<VisualElement>("ProfileDropdownMenu");
        _menuSoundToggleButton = root.Q<Button>("MenuSoundToggleButton");
        _menuSoundIcon = root.Q<VisualElement>("MenuSoundIcon");
        _menuSoundLabel = root.Q<Label>("MenuSoundLabel");
        _logoutWarningLabel = root.Q<Label>("LogoutWarningLabel");
        _logoutButton = root.Q<Button>("LogoutButton");

        if (_logoutButton == null)
        {
            _logoutButton = CreateFallbackLogoutButton();
            root.Add(_logoutButton);
        }

        PopulateStudentProfile(root);
        BindMenuIcons(root);
        RefreshSoundMenuItem();

        if (_profileHudPill != null)
            _profileHudPill.clicked += ToggleDropdownMenu;

        if (_menuSoundToggleButton != null)
            _menuSoundToggleButton.clicked += HandleSoundMenuToggle;

        _logoutButton.clicked += HandleLogoutClicked;
    }

    private void OnDestroy()
    {
        if (_profileHudPill != null)
            _profileHudPill.clicked -= ToggleDropdownMenu;
        if (_menuSoundToggleButton != null)
            _menuSoundToggleButton.clicked -= HandleSoundMenuToggle;
        if (_logoutButton != null)
            _logoutButton.clicked -= HandleLogoutClicked;
    }

    private void PopulateStudentProfile(VisualElement root)
    {
        string username = PlayerPrefs.GetString("VNUFocus_Username", string.Empty);
        int uniIndex = PlayerPrefs.GetInt("VNUFocus_UniversityIndex", 0);
        if (uniIndex < 0 || uniIndex >= UniversityShortCodes.Length)
            uniIndex = 0;

        var usernameLabel = root.Q<Label>("ProfileUsernameLabel");
        if (usernameLabel != null)
            usernameLabel.text = string.IsNullOrWhiteSpace(username) ? "@sinhvien.vnu" : $"@{username}";

        var uniCodeLabel = root.Q<Label>("ProfileUniCodeLabel");
        if (uniCodeLabel != null)
            uniCodeLabel.text = UniversityShortCodes[uniIndex];

        var uniBadge = root.Q<VisualElement>("ProfileUniBadge");
        if (uniBadge != null)
            uniBadge.style.backgroundColor = UniversityColors[uniIndex];

        var roomTagLabel = root.Q<Label>("ProfileRoomTagLabel");
        if (roomTagLabel != null)
        {
            string sceneName = SceneManager.GetActiveScene().name;
            bool isLibrary = !string.IsNullOrEmpty(sceneName) &&
                             sceneName.IndexOf("library", StringComparison.OrdinalIgnoreCase) >= 0;
            roomTagLabel.text = isLibrary ? "Thư viện trung tâm" : "Kí túc xá ĐHQG";
        }
    }

    private void BindMenuIcons(VisualElement root)
    {
        Color brown = new Color(0.243f, 0.153f, 0.137f, 1f);
        Color red = new Color(0.776f, 0.157f, 0.157f, 1f);

        CozyIconBinder.Bind(_menuSoundIcon, CozyUiAudio.IsMuted ? CozyIconType.SoundOff : CozyIconType.SoundOn, brown, red);
        CozyIconBinder.Bind(root.Q<VisualElement>("MenuLogoutIcon"), CozyIconType.Logout, red);
    }

    private void ToggleDropdownMenu()
    {
        if (_profileDropdownMenu == null) return;
        CozyUiAudio.PlayClick();

        bool willShow = _profileDropdownMenu.ClassListContains("hidden");
        if (willShow)
        {
            RefreshSoundMenuItem();
            bool sessionActive = FocusSessionManager.Instance != null && FocusSessionManager.Instance.IsSessionActive;
            if (sessionActive)
                _logoutWarningLabel?.RemoveFromClassList("hidden");
            else
                _logoutWarningLabel?.AddToClassList("hidden");

            _profileDropdownMenu.RemoveFromClassList("hidden");
        }
        else
        {
            _profileDropdownMenu.AddToClassList("hidden");
        }
    }

    private void HandleSoundMenuToggle()
    {
        bool newMuted = !CozyUiAudio.IsMuted;
        CozyUiAudio.SetMuted(newMuted);
        RefreshSoundMenuItem();
        if (!newMuted) CozyUiAudio.PlayClick();
    }

    private void RefreshSoundMenuItem()
    {
        CozyIconBinder.UpdateType(_menuSoundIcon, CozyUiAudio.IsMuted ? CozyIconType.SoundOff : CozyIconType.SoundOn);
        if (_menuSoundLabel != null)
            _menuSoundLabel.text = CozyUiAudio.IsMuted ? "Âm thanh: Đang tắt" : "Âm thanh: Đang bật";
    }

    private Button CreateFallbackLogoutButton()
    {
        var btn = new Button { name = "LogoutButton", text = "Đăng xuất" };
        btn.style.position = Position.Absolute;
        btn.style.top = 20;
        btn.style.left = 20;
        btn.style.height = 38;
        return btn;
    }

    private async void HandleLogoutClicked()
    {
        if (_isLoggingOut) return;
        _isLoggingOut = true;

        _logoutButton.SetEnabled(false);
        var logoutText = _logoutButton.Q<Label>("LogoutLabel");
        if (logoutText != null)
            logoutText.text = "Đang thoát...";
        else
            _logoutButton.text = "Đang thoát...";

        try
        {
            if (FocusSessionManager.Instance != null && FocusSessionManager.Instance.IsSessionActive)
            {
                FocusSessionManager.Instance.CancelLocalSession();
            }

            var authService = new AuthService();
            await authService.SignOutAsync();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[LogoutHudController] Cảnh báo khi đăng xuất: {ex.Message}");
        }
        finally
        {
            SceneManager.LoadScene(loginSceneName);
        }
    }
}
