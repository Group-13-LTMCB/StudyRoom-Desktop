using CozyFocus.Core;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class LogoutHudController : MonoBehaviour
{
    private UIDocument _uiDocument;

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void OnEnable()
    {
        RefreshStudentProfile();
    }

    private void Start()
    {
        RefreshStudentProfile();
    }

    public void RefreshStudentProfile()
    {
        _uiDocument ??= GetComponent<UIDocument>();
        VisualElement root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
        if (root == null) return;

        var usernameLabel = root.Q<Label>("ProfileUsernameLabel");
        if (usernameLabel != null)
            usernameLabel.text = ResolveDisplayName();
    }

    private static string ResolveDisplayName()
    {
        string displayName = PlayerPrefs.GetString("VNUFocus_DisplayName", string.Empty);
        if (!string.IsNullOrWhiteSpace(displayName))
            return displayName.Trim().TrimStart('@');

        string legacyUsername = PlayerPrefs.GetString("VNUFocus_Username", string.Empty);
        if (!string.IsNullOrWhiteSpace(legacyUsername))
            return legacyUsername.Trim().TrimStart('@');

        string email = AuthService.GetActiveOrSavedEmail();
        if (!string.IsNullOrWhiteSpace(email))
        {
            int atIdx = email.IndexOf('@');
            string prefix = atIdx > 0 ? email.Substring(0, atIdx) : email;
            if (!string.IsNullOrWhiteSpace(prefix))
                return prefix.Trim();
        }

        return "Sinh viên";
    }
}
