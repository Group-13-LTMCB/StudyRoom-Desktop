using System;
using System.Threading.Tasks;
using Supabase.Gotrue;
using UnityEngine;

namespace CozyFocus.Core
{
    public class AuthService
    {
        private readonly Supabase.Client _client;

        private const string PrefRememberMe = "VNUFocus_RememberMe";
        private const string PrefAccessToken = "VNUFocus_AccessToken";
        private const string PrefRefreshToken = "VNUFocus_RefreshToken";
        private const string PrefSavedEmail = "VNUFocus_Email";

        public AuthService()
        {
            _client = FocusSessionService.GetRegisteredClient();
            if (_client == null)
            {
                throw new InvalidOperationException(
                    "Supabase Client chưa sẵn sàng. Hãy đảm bảo [Services] đã có trong Scene.");
            }
        }

        // 1. Đăng nhập
        public async Task<(string email, string userId)> SignInAsync(string email, string password)
        {
            var session = await _client.Auth.SignIn(email, password);
            if (session == null || session.User == null)
                throw new Exception("Sai email hoặc mật khẩu.");

            return (session.User.Email, session.User.Id);
        }

        // 2. Đăng ký (Supabase sẽ gửi email chứa mã xác minh OTP nếu bật Confirm Email)
        public async Task<bool> SignUpAsync(string email, string password)
        {
            var session = await _client.Auth.SignUp(email, password);
            return session != null && session.User != null && !string.IsNullOrEmpty(session.AccessToken);
        }

        // 3. Xác minh mã OTP sau khi đăng ký
        public async Task<(string email, string userId)> VerifySignUpOtpAsync(string email, string otpToken)
        {
            var session = await _client.Auth.VerifyOTP(email, otpToken, Constants.EmailOtpType.Signup);
            if (session == null || session.User == null)
                throw new Exception("Mã xác minh không hợp lệ hoặc đã hết hạn.");

            return (session.User.Email, session.User.Id);
        }

        // 4. Gửi mã OTP khôi phục mật khẩu về email
        public async Task SendPasswordResetOtpAsync(string email)
        {
            await _client.Auth.ResetPasswordForEmail(email);
        }

        // 5. Xác minh mã OTP khôi phục và cập nhật mật khẩu mới
        public async Task ResetPasswordWithOtpAsync(string email, string otpToken, string newPassword)
        {
            var session = await _client.Auth.VerifyOTP(email, otpToken, Constants.EmailOtpType.Recovery);
            if (session == null || session.User == null)
                throw new Exception("Mã khôi phục không hợp lệ hoặc đã hết hạn.");

            var updatedUser = await _client.Auth.Update(new UserAttributes
            {
                Password = newPassword
            });

            if (updatedUser == null)
                throw new Exception("Không thể cập nhật mật khẩu mới.");
        }

        // 6. Lưu phiên hiện tại nếu người dùng tích chọn "Ghi nhớ đăng nhập"
        public void SaveCurrentSession(bool rememberMe, string fallbackEmail = null)
        {
            var session = _client.Auth.CurrentSession;
            if (rememberMe && session != null && !string.IsNullOrEmpty(session.RefreshToken))
            {
                string emailToSave = !string.IsNullOrEmpty(session.User?.Email)
                    ? session.User.Email
                    : (fallbackEmail ?? string.Empty);

                PlayerPrefs.SetInt(PrefRememberMe, 1);
                PlayerPrefs.SetString(PrefAccessToken, session.AccessToken ?? string.Empty);
                PlayerPrefs.SetString(PrefRefreshToken, session.RefreshToken);
                if (!string.IsNullOrEmpty(emailToSave))
                    PlayerPrefs.SetString(PrefSavedEmail, emailToSave);

                PlayerPrefs.Save();
                Debug.Log($"[AuthService] Đã lưu Session Token thành công (Email: {emailToSave}, RefreshToken length: {session.RefreshToken.Length}).");
            }
            else
            {
                ClearSavedSessionStatic();
                Debug.Log("[AuthService] Không bật 'Ghi nhớ đăng nhập' -> đã xóa Session Token cũ.");
            }
        }

        // 7. Thử khôi phục phiên tự động (Auto-Login)
        public async Task<string> TryRestoreSessionAsync()
        {
            if (!HasSavedSession())
                return null;

            string accessToken = PlayerPrefs.GetString(PrefAccessToken, string.Empty);
            string refreshToken = PlayerPrefs.GetString(PrefRefreshToken, string.Empty);

            try
            {
                Debug.Log("[AuthService] Đang gửi RefreshToken lên Supabase để khôi phục phiên...");
                var session = await _client.Auth.SetSession(accessToken, refreshToken);
                if (session?.User != null)
                {
                    PlayerPrefs.SetString(PrefAccessToken, session.AccessToken ?? string.Empty);
                    PlayerPrefs.SetString(PrefRefreshToken, session.RefreshToken ?? refreshToken);
                    if (!string.IsNullOrEmpty(session.User.Email))
                        PlayerPrefs.SetString(PrefSavedEmail, session.User.Email);
                    PlayerPrefs.Save();

                    Debug.Log($"[AuthService] Khôi phục phiên hợp lệ! User: {session.User.Email}");
                    return session.User.Email;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthService] Không thể khôi phục phiên (token hết hạn/thu hồi): {ex.Message}");
                ClearSavedSessionStatic();
            }

            return null;
        }

        // 8. Đăng xuất khỏi phiên hiện tại và xóa session lưu trữ
        public async Task SignOutAsync()
        {
            ClearSavedSessionStatic();
            if (_client.Auth != null)
            {
                try { await _client.Auth.SignOut(); } catch { }
            }
        }

        // 9. Các hàm tiện ích tĩnh để kiểm tra / xóa phiên từ bất kỳ Scene nào
        public static bool HasSavedSession()
        {
            return PlayerPrefs.GetInt(PrefRememberMe, 0) == 1
                && !string.IsNullOrEmpty(PlayerPrefs.GetString(PrefRefreshToken, string.Empty));
        }

        public static string GetSavedSessionEmail()
        {
            return PlayerPrefs.GetString(PrefSavedEmail, string.Empty);
        }

        public static void ClearSavedSessionStatic()
        {
            PlayerPrefs.DeleteKey(PrefRememberMe);
            PlayerPrefs.DeleteKey(PrefAccessToken);
            PlayerPrefs.DeleteKey(PrefRefreshToken);
            PlayerPrefs.Save();
        }

        public static string GetSessionDebugSummary()
        {
            int remember = PlayerPrefs.GetInt(PrefRememberMe, 0);
            string email = PlayerPrefs.GetString(PrefSavedEmail, "(trống)");
            string access = PlayerPrefs.GetString(PrefAccessToken, string.Empty);
            string refresh = PlayerPrefs.GetString(PrefRefreshToken, string.Empty);

            return $"[VNUFocus Session Check]\n" +
                   $"- RememberMe: {remember}\n" +
                   $"- Saved Email: {email}\n" +
                   $"- AccessToken: {(string.IsNullOrEmpty(access) ? "Trống" : $"Có ({access.Length} ký tự)")}\n" +
                   $"- RefreshToken: {(string.IsNullOrEmpty(refresh) ? "Trống" : $"Có ({refresh.Length} ký tự)")}";
        }
    }
}
