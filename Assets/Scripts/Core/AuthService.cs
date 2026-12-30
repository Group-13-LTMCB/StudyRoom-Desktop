using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Supabase.Gotrue;
using Supabase.Gotrue.Exceptions;
using UnityEngine;

namespace CozyFocus.Core
{
    public enum EmailRegistrationStatus
    {
        Available,
        Registered,
        Unconfirmed,
        Unknown
    }

    public class AuthService
    {
        private readonly Supabase.Client _client;

        public const string PrefKeySavedEmail = "VNUFocus_Email";
        public const string PrefKeyDisplayName = "VNUFocus_DisplayName";

        private const string PrefRememberMe = "VNUFocus_RememberMe";
        private const string PrefAccessToken = "VNUFocus_AccessToken";
        private const string PrefRefreshToken = "VNUFocus_RefreshToken";
        private const string PrefSavedEmail = PrefKeySavedEmail;
        private const string ExpiredPlaceholderJwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJleHAiOjF9.sig";

        public AuthService()
        {
            _client = FocusSessionService.GetRegisteredClient();
            if (_client == null)
            {
                throw new InvalidOperationException(
                    "Supabase Client chưa sẵn sàng. Hãy đảm bảo [Services] đã có trong Scene.");
            }
        }

        // 0. Kiểm tra trực tiếp trên Supabase xem email đã có dữ liệu tài khoản chưa
        public async Task<EmailRegistrationStatus> CheckEmailStatusAsync(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return EmailRegistrationStatus.Available;

            try
            {
                var rpcParams = new Dictionary<string, object>
                {
                    { "p_email", email.Trim() }
                };

                var response = await _client.Rpc("check_email_status", rpcParams);
                string raw = response?.Content?.Trim().Trim('"').Trim().ToLowerInvariant();

                return raw switch
                {
                    "registered" => EmailRegistrationStatus.Registered,
                    "unconfirmed" => EmailRegistrationStatus.Unconfirmed,
                    "available" => EmailRegistrationStatus.Available,
                    _ => EmailRegistrationStatus.Unknown
                };
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AuthService] Không thể gọi RPC check_email_status (hãy chạy file SQL 03_check_email_registered.sql): {ex.Message}");
                return EmailRegistrationStatus.Unknown;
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

        // 2. Đăng ký (Kiểm tra email trước trên Supabase để tránh gửi OTP cho email đã đăng ký)
        public async Task<bool> SignUpAsync(
            string email,
            string password,
            bool checkDuplicateBeforeSignUp = true,
            string displayName = null)
        {
            if (checkDuplicateBeforeSignUp)
            {
                var status = await CheckEmailStatusAsync(email);
                if (status == EmailRegistrationStatus.Registered)
                {
                    throw new InvalidOperationException("User already registered");
                }
            }

            SignUpOptions signUpOptions = null;
            string normalizedDisplayName = StudentDisplayNameService.NormalizeWhitespace(displayName);
            if (!StudentDisplayNameService.IsDefaultPlaceholderName(normalizedDisplayName))
            {
                signUpOptions = new SignUpOptions
                {
                    Data = new Dictionary<string, object>
                    {
                        { "student_name", normalizedDisplayName }
                    }
                };
            }

            var session = signUpOptions != null
                ? await _client.Auth.SignUp(email, password, signUpOptions)
                : await _client.Auth.SignUp(email, password);

            // Lớp bảo vệ thứ 2: Khi Supabase bật Email Enumeration Protection,
            // SignUp với email đã tồn tại sẽ trả về User có Identities rỗng.
            if (session?.User != null &&
                (session.User.Identities == null || session.User.Identities.Count == 0))
            {
                throw new InvalidOperationException("User already registered");
            }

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
            }
            else
            {
                ClearSavedSessionStatic();
            }
        }

        // 7. Khôi phục phiên thực tế: chỉ refresh 1 lần khi cần và chỉ xóa phiên nếu server auth từ chối
        public async Task<string> TryRestoreSessionAsync()
        {
            if (!HasSavedSession())
                return null;

            string accessToken = PlayerPrefs.GetString(PrefAccessToken, string.Empty);
            string refreshToken = PlayerPrefs.GetString(PrefRefreshToken, string.Empty);

            try
            {
                Session restoredSession;
                if (IsCompactJwt(accessToken))
                {
                    try
                    {
                        restoredSession = await _client.Auth.SetSession(
                            accessToken,
                            refreshToken,
                            forceAccessTokenRefresh: false);
                    }
                    catch (GotrueException ex) when (ex.StatusCode == 401 || ex.Reason == FailureHint.Reason.InvalidJwt)
                    {
                        // Access token bị từ chối trước hạn exp -> thử đổi bằng refresh token 1 lần
                        restoredSession = await _client.Auth.SetSession(
                            ExpiredPlaceholderJwt,
                            refreshToken,
                            forceAccessTokenRefresh: true);
                    }
                }
                else
                {
                    // Thiếu hoặc hỏng AccessToken -> dùng JWT hết hạn giả để SetSession kích hoạt đúng 1 lần refresh_token
                    restoredSession = await _client.Auth.SetSession(
                        ExpiredPlaceholderJwt,
                        refreshToken,
                        forceAccessTokenRefresh: true);
                }

                if (restoredSession?.User != null && !string.IsNullOrEmpty(restoredSession.RefreshToken))
                {
                    PlayerPrefs.SetString(PrefAccessToken, restoredSession.AccessToken ?? string.Empty);
                    PlayerPrefs.SetString(PrefRefreshToken, restoredSession.RefreshToken);
                    if (!string.IsNullOrEmpty(restoredSession.User.Email))
                        PlayerPrefs.SetString(PrefSavedEmail, restoredSession.User.Email);
                    PlayerPrefs.Save();

                    return restoredSession.User.Email;
                }
            }
            catch (Exception ex)
            {
                if (ShouldClearSessionOnRestoreError(ex))
                {
                    Debug.LogWarning($"[AuthService] Phiên đã hết hạn hoặc bị thu hồi: {ex.Message}");
                    ClearSavedSessionStatic();
                }
                else
                {
                    Debug.LogWarning($"[AuthService] Lỗi mạng/máy chủ tạm thời khi khôi phục phiên (giữ nguyên phiên đã lưu): {ex.Message}");
                }
            }

            return null;
        }

        public static bool IsCompactJwt(string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return false;
            string[] parts = token.Trim().Split('.');
            return parts.Length == 3
                && !string.IsNullOrEmpty(parts[0])
                && !string.IsNullOrEmpty(parts[1])
                && !string.IsNullOrEmpty(parts[2]);
        }

        /// <summary>
        /// Chỉ xóa phiên đã lưu khi máy chủ auth từ chối token rõ ràng (400/401/403 hoặc invalid_grant),
        /// không xóa khi mất mạng, timeout hay lỗi 5xx.
        /// </summary>
        public static bool ShouldClearSessionOnRestoreError(Exception ex)
        {
            if (ex == null) return false;
            if (ex is HttpRequestException || ex is TimeoutException || ex is OperationCanceledException)
                return false;

            if (!(ex is GotrueException ge))
                return false;

            if (ge.Reason == FailureHint.Reason.Offline
                || ge.Reason == FailureHint.Reason.NetworkError
                || ge.Reason == FailureHint.Reason.CloudflareNetworkError)
                return false;

            if (ge.StatusCode == 408 || ge.StatusCode == 429 || ge.StatusCode >= 500)
                return false;

            if (ge.StatusCode == 400 || ge.StatusCode == 401 || ge.StatusCode == 403)
                return true;

            if (ge.Reason == FailureHint.Reason.InvalidRefreshToken
                || ge.Reason == FailureHint.Reason.ExpiredRefreshToken
                || ge.Reason == FailureHint.Reason.InvalidJwt
                || ge.Reason == FailureHint.Reason.UserNotFound)
                return true;

            if (ge.InnerException is HttpRequestException
                || ge.InnerException is TimeoutException
                || ge.InnerException is OperationCanceledException)
                return false;

            string text = $"{ge.Content} {ge.Message}";
            return text.IndexOf("invalid_grant", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("refresh_token_not_found", StringComparison.OrdinalIgnoreCase) >= 0;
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
            StudentDisplayNameService.ClearCache();
            PlayerPrefs.DeleteKey(PrefRememberMe);
            PlayerPrefs.DeleteKey(PrefAccessToken);
            PlayerPrefs.DeleteKey(PrefRefreshToken);
            PlayerPrefs.DeleteKey(PrefSavedEmail);
            PlayerPrefs.DeleteKey(PrefKeyDisplayName);
            PlayerPrefs.Save();
        }

        // 10. Kiểm tra cả phiên đang đăng nhập trong RAM lẫn phiên đã lưu trên ổ đĩa
        public static bool HasActiveOrSavedSession()
        {
            if (HasSavedSession())
                return true;

            var client = FocusSessionService.GetRegisteredClient();
            return client?.Auth?.CurrentSession?.User != null;
        }

        public static string GetActiveOrSavedEmail()
        {
            var client = FocusSessionService.GetRegisteredClient();
            string activeEmail = client?.Auth?.CurrentSession?.User?.Email;
            if (!string.IsNullOrEmpty(activeEmail))
                return activeEmail;

            return GetSavedSessionEmail();
        }
    }
}
