using System;
using System.Threading.Tasks;
using Supabase.Gotrue;

namespace CozyFocus.Core
{
    public class AuthService
    {
        private readonly Supabase.Client _client;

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
            // Trả về true nếu server đã cấp luôn phiên đăng nhập (tắt Confirm Email),
            // trả về false nếu đang chờ người dùng nhập mã OTP xác minh.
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

        // 6. Đăng xuất khỏi phiên hiện tại
        public async Task SignOutAsync()
        {
            if (_client.Auth != null)
            {
                await _client.Auth.SignOut();
            }
        }
    }
}