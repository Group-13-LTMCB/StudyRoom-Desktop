using System;

namespace CozyFocus.Core
{
    /// <summary>
    /// Formats raw Supabase Auth errors into concise, user-friendly Vietnamese messages.
    /// </summary>
    public static class AuthErrorFormatter
    {
        public static string Format(string rawMessage)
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
}
