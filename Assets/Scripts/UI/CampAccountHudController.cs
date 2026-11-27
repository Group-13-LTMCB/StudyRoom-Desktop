using System;
using CozyFocus.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CozyFocus.UI
{
    public class CampAccountHudController : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Button logoutButton;
        [SerializeField] private TMP_Text logoutButtonLabel;
        [SerializeField] private TMP_Text displayNameLabel;
        [SerializeField] private string loginSceneName = "LoginScene";

        private bool _isLoggingOut;

        private void Awake()
        {
            if (logoutButton != null)
                logoutButton.onClick.AddListener(HandleLogoutClicked);
        }

        private void Start()
        {
            RefreshAccountName();
        }

        private void OnDestroy()
        {
            if (logoutButton != null)
                logoutButton.onClick.RemoveListener(HandleLogoutClicked);
        }

        private void RefreshAccountName()
        {
            if (displayNameLabel == null) return;

            string displayName = PlayerPrefs.GetString("VNUFocus_DisplayName", string.Empty);
            if (string.IsNullOrWhiteSpace(displayName))
            {
                string email = PlayerPrefs.GetString("VNUFocus_Email", string.Empty);
                int atIndex = email.IndexOf('@');
                displayName = atIndex > 0 ? email.Substring(0, atIndex) : email;
            }

            displayNameLabel.text = string.IsNullOrWhiteSpace(displayName) ? "Sinh viên" : displayName;
        }

        private async void HandleLogoutClicked()
        {
            if (_isLoggingOut) return;
            _isLoggingOut = true;

            if (logoutButton != null) logoutButton.interactable = false;
            if (logoutButtonLabel != null) logoutButtonLabel.text = "Đang thoát...";

            try
            {
                if (FocusSessionService.GetRegisteredClient() != null)
                {
                    var authService = new AuthService();
                    await authService.SignOutAsync();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CampAccountHudController] Cảnh báo khi đăng xuất: {ex.Message}");
            }
            finally
            {
                PlayerPrefs.DeleteKey("VNUFocus_Email");
                PlayerPrefs.DeleteKey("VNUFocus_DisplayName");
                PlayerPrefs.Save();

                string targetScene = string.IsNullOrWhiteSpace(loginSceneName) ? "LoginScene" : loginSceneName.Trim();
                if (Application.CanStreamedLevelBeLoaded(targetScene))
                {
                    SceneManager.LoadScene(targetScene);
                }
                else
                {
                    Debug.LogError($"[CampAccountHudController] Không tìm thấy scene '{targetScene}' trong Build Settings.");
                    _isLoggingOut = false;
                    if (logoutButton != null) logoutButton.interactable = true;
                    if (logoutButtonLabel != null) logoutButtonLabel.text = "Đăng xuất";
                }
            }
        }
    }
}
