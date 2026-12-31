using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using CozyFocus.Models;
using Supabase.Gotrue;
using UnityEngine;

namespace CozyFocus.Core
{
    /// <summary>
    /// Quản lý thống nhất Tên hiển thị (Username) của người chơi trên toàn hệ thống:
    /// - Đồng bộ hai chiều với cột <c>public.profiles.student_name</c> trên Supabase (không cần sửa SQL).
    /// - Tự động bỏ qua chuỗi mặc định <c>"Sinh viên VNU"</c> của tài khoản cũ để fallback sang tiền tố email.
    /// - Phát sự kiện <see cref="OnDisplayNameChanged"/> để HUD góc trái, bảng [TAB], bảng tên 3D và thanh Chat cập nhật tức thì.
    /// </summary>
    public static class StudentDisplayNameService
    {
        public const int MinLength = 3;
        public const int MaxLength = 18;
        public const string DefaultDatabasePlaceholder = "Sinh viên VNU";
        public const string PrefKeyDisplayNameUid = "VNUFocus_DisplayName_Uid";

        public static event Action<string> OnDisplayNameChanged;

        private static string _cachedUserId;
        private static string _cachedServerName;
        private static string _syncedUserId;
        private static bool _isSyncing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            OnDisplayNameChanged = null;
            ClearCache();
        }

        public static void ClearCache()
        {
            _cachedUserId = null;
            _cachedServerName = null;
            _syncedUserId = null;
            _isSyncing = false;
        }

        /// <summary>
        /// Kiểm tra tên có phải là giá trị mặc định chưa được người chơi đặt riêng hay không.
        /// </summary>
        public static bool IsDefaultPlaceholderName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return true;

            string trimmed = name.Trim();
            return string.Equals(trimmed, "Sinh viên VNU", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Sinh vien VNU", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Sinh viên", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Sinh vien", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Khách", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "Khach", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Gọt khoảng trắng đầu/cuối, bỏ ký tự '@' ở đầu (nếu có) và gộp nhiều khoảng trắng liên tiếp thành 1 dấu cách.
        /// </summary>
        public static string NormalizeWhitespace(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            string trimmed = raw.Trim().TrimStart('@').Trim();
            if (trimmed.Length == 0)
                return string.Empty;

            var sb = new StringBuilder(trimmed.Length);
            bool previousWasSpace = false;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsWhiteSpace(c))
                {
                    if (!previousWasSpace)
                    {
                        sb.Append(' ');
                        previousWasSpace = true;
                    }
                }
                else
                {
                    sb.Append(c);
                    previousWasSpace = false;
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Kiểm tra tính hợp lệ của Tên hiển thị (3–18 ký tự, không chứa ký tự điều khiển / thẻ nhọn, không trùng tên mặc định).
        /// </summary>
        public static bool TryValidateDisplayName(string rawInput, out string normalized, out string errorMessage)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(rawInput))
            {
                errorMessage = "Vui lòng nhập tên hiển thị của bạn.";
                return false;
            }

            for (int i = 0; i < rawInput.Length; i++)
            {
                char c = rawInput[i];
                if (char.IsControl(c) || c == '<' || c == '>')
                {
                    errorMessage = "Tên hiển thị không được chứa ký tự đặc biệt < > hoặc xuống dòng.";
                    return false;
                }
            }

            string candidate = NormalizeWhitespace(rawInput);
            if (candidate.Length == 0)
            {
                errorMessage = "Vui lòng nhập tên hiển thị của bạn.";
                return false;
            }

            if (candidate.Length < MinLength)
            {
                errorMessage = $"Tên hiển thị cần ít nhất {MinLength} ký tự.";
                return false;
            }

            if (candidate.Length > MaxLength)
            {
                errorMessage = $"Tên hiển thị tối đa {MaxLength} ký tự.";
                return false;
            }

            if (IsDefaultPlaceholderName(candidate))
            {
                errorMessage = "Hãy chọn một tên hiển thị riêng thay vì tên mặc định.";
                return false;
            }

            normalized = candidate;
            errorMessage = string.Empty;
            return true;
        }

        public static string ExtractEmailPrefix(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return string.Empty;

            string trimmed = email.Trim();
            int atIdx = trimmed.IndexOf('@');
            string prefix = atIdx > 0 ? trimmed.Substring(0, atIdx).Trim() : trimmed;
            if (prefix.Length > MaxLength)
                prefix = prefix.Substring(0, MaxLength).Trim();
            return prefix;
        }

        /// <summary>
        /// Phân giải Tên hiển thị hiện tại theo thứ tự ưu tiên thống nhất toàn app:
        /// 1. Cache phiên hiện tại từ bảng <c>profiles.student_name</c>
        /// 2. Tên đã lưu cục bộ trong <c>PlayerPrefs</c> khớp đúng <c>userId</c> (tránh nháy lại metadata cũ)
        /// 3. Tên riêng trong <c>user_metadata.student_name</c>
        /// 4. Tên đã lưu cục bộ chưa gắn UID (tương thích dữ liệu cũ)
        /// 5. Tiền tố trước '@' của email đang đăng nhập / đã lưu
        /// 6. Giá trị <paramref name="fallback"/> ("Sinh viên" / "Khách")
        /// </summary>
        public static string ResolveCurrentDisplayName(string fallback = "Sinh viên")
        {
            string userId = null;
            IDictionary<string, object> metadata = null;

            try
            {
                var client = FocusSessionService.GetRegisteredClient();
                var user = client?.Auth?.CurrentUser ?? client?.Auth?.CurrentSession?.User;
                if (user != null)
                {
                    userId = user.Id;
                    metadata = user.UserMetadata;
                }
            }
            catch
            {
                // Bỏ qua lỗi đọc session tạm thời và tiếp tục chuỗi fallback an toàn
            }

            return ResolveDisplayNameForUser(userId, metadata, fallback);
        }

        public static string ResolveDisplayNameForUser(
            string userId,
            IDictionary<string, object> metadata,
            string fallback = "Sinh viên")
        {
            if (!string.IsNullOrWhiteSpace(userId)
                && string.Equals(_cachedUserId, userId, StringComparison.Ordinal)
                && !IsDefaultPlaceholderName(_cachedServerName))
            {
                return _cachedServerName;
            }

            string storedDisplay = NormalizeWhitespace(PlayerPrefs.GetString(AuthService.PrefKeyDisplayName, string.Empty));
            string storedUid = PlayerPrefs.GetString(PrefKeyDisplayNameUid, string.Empty);
            bool hasStoredDisplay = !IsDefaultPlaceholderName(storedDisplay);

            if (hasStoredDisplay
                && (string.IsNullOrWhiteSpace(userId) || string.Equals(storedUid, userId, StringComparison.Ordinal)))
            {
                return storedDisplay;
            }

            if (TryExtractMetadataDisplayName(metadata, out string metaName))
                return metaName;

            if (hasStoredDisplay && string.IsNullOrWhiteSpace(storedUid))
                return storedDisplay;

            string legacyUsername = NormalizeWhitespace(PlayerPrefs.GetString("VNUFocus_Username", string.Empty));
            if (!IsDefaultPlaceholderName(legacyUsername))
                return legacyUsername;

            string email = AuthService.GetActiveOrSavedEmail();
            string emailPrefix = ExtractEmailPrefix(email);
            if (!string.IsNullOrWhiteSpace(emailPrefix))
                return emailPrefix;

            return string.IsNullOrWhiteSpace(fallback) ? "Sinh viên" : fallback.Trim();
        }

        /// <summary>
        /// Cập nhật cache cục bộ &amp; PlayerPrefs rồi thông báo cho toàn bộ UI/Realtime.
        /// </summary>
        public static void SetLocalCachedDisplayName(string displayName, string userId = null)
        {
            string normalized = NormalizeWhitespace(displayName);
            if (IsDefaultPlaceholderName(normalized))
                return;

            if (string.IsNullOrWhiteSpace(userId))
            {
                var client = FocusSessionService.GetRegisteredClient();
                userId = client?.Auth?.CurrentUser?.Id ?? client?.Auth?.CurrentSession?.User?.Id;
            }

            if (!string.IsNullOrWhiteSpace(userId))
            {
                _cachedUserId = userId;
                _cachedServerName = normalized;
                _syncedUserId = userId;
                PlayerPrefs.SetString(PrefKeyDisplayNameUid, userId);
            }
            else
            {
                PlayerPrefs.DeleteKey(PrefKeyDisplayNameUid);
            }

            PlayerPrefs.SetString(AuthService.PrefKeyDisplayName, normalized);
            PlayerPrefs.Save();

            OnDisplayNameChanged?.Invoke(normalized);
        }

        /// <summary>
        /// Kích hoạt đồng bộ ngầm tên hiển thị từ bảng <c>profiles</c> nếu phiên hiện tại chưa đồng bộ.
        /// </summary>
        public static void EnsureServerSyncStarted()
        {
            if (_isSyncing) return;

            var client = FocusSessionService.GetRegisteredClient();
            var user = client?.Auth?.CurrentUser ?? client?.Auth?.CurrentSession?.User;
            if (user == null || string.IsNullOrWhiteSpace(user.Id))
                return;

            if (string.Equals(_syncedUserId, user.Id, StringComparison.Ordinal))
                return;

            _ = SyncFromServerAsync(forceRefresh: false);
        }

        /// <summary>
        /// Đọc <c>public.profiles.student_name</c> từ Supabase và đồng bộ về cache + PlayerPrefs.
        /// Nếu tài khoản cũ vẫn đang giữ mặc định <c>"Sinh viên VNU"</c>, tự động giữ fallback tiền tố email.
        /// </summary>
        public static async Task<string> SyncFromServerAsync(bool forceRefresh = false)
        {
            var client = FocusSessionService.GetRegisteredClient();
            var user = client?.Auth?.CurrentUser ?? client?.Auth?.CurrentSession?.User;
            if (client == null || user == null || string.IsNullOrWhiteSpace(user.Id))
                return ResolveCurrentDisplayName();

            string userId = user.Id;
            if (!forceRefresh && string.Equals(_syncedUserId, userId, StringComparison.Ordinal))
                return ResolveCurrentDisplayName();

            if (_isSyncing)
                return ResolveCurrentDisplayName();

            _isSyncing = true;
            string beforeName = ResolveCurrentDisplayName();

            try
            {
                var response = await client
                    .From<ProfileModel>()
                    .Where(p => p.Id == userId)
                    .Get();

                ProfileModel profile = response?.Models != null && response.Models.Count > 0
                    ? response.Models[0]
                    : null;

                string profileName = profile != null ? NormalizeWhitespace(profile.StudentName) : string.Empty;

                if (!IsDefaultPlaceholderName(profileName))
                {
                    if (profileName.Length > MaxLength)
                        profileName = profileName.Substring(0, MaxLength).Trim();

                    _cachedUserId = userId;
                    _cachedServerName = profileName;
                    _syncedUserId = userId;

                    PlayerPrefs.SetString(AuthService.PrefKeyDisplayName, profileName);
                    PlayerPrefs.SetString(PrefKeyDisplayNameUid, userId);
                    PlayerPrefs.Save();

                    if (!string.Equals(beforeName, profileName, StringComparison.Ordinal))
                        OnDisplayNameChanged?.Invoke(profileName);

                    return profileName;
                }

                // Nếu bảng profiles vẫn còn "Sinh viên VNU" nhưng user_metadata đã có tên lúc đăng ký -> đồng bộ lên bảng profiles
                if (TryExtractMetadataDisplayName(user.UserMetadata, out string metadataName))
                {
                    _cachedUserId = userId;
                    _cachedServerName = metadataName;
                    _syncedUserId = userId;

                    PlayerPrefs.SetString(AuthService.PrefKeyDisplayName, metadataName);
                    PlayerPrefs.SetString(PrefKeyDisplayNameUid, userId);
                    PlayerPrefs.Save();

                    try
                    {
                        await client
                            .From<ProfileModel>()
                            .Where(p => p.Id == userId)
                            .Set(p => p.StudentName, metadataName)
                            .Set(p => p.UpdatedAt, DateTime.UtcNow)
                            .Update();
                    }
                    catch (Exception pushEx)
                    {
                        Debug.LogWarning($"[StudentDisplayNameService] Không thể đồng bộ metadata lên profiles: {pushEx.Message}");
                    }

                    if (!string.Equals(beforeName, metadataName, StringComparison.Ordinal))
                        OnDisplayNameChanged?.Invoke(metadataName);

                    return metadataName;
                }

                // Tài khoản cũ chưa đặt tên riêng -> xoá placeholder mặc định khỏi PlayerPrefs để dùng tiền tố email
                _cachedUserId = userId;
                _cachedServerName = null;
                _syncedUserId = userId;

                string existingPref = PlayerPrefs.GetString(AuthService.PrefKeyDisplayName, string.Empty);
                if (IsDefaultPlaceholderName(existingPref))
                {
                    string emailPrefix = ExtractEmailPrefix(user.Email ?? AuthService.GetActiveOrSavedEmail());
                    if (!string.IsNullOrWhiteSpace(emailPrefix))
                    {
                        PlayerPrefs.SetString(AuthService.PrefKeyDisplayName, emailPrefix);
                        PlayerPrefs.SetString(PrefKeyDisplayNameUid, userId);
                        PlayerPrefs.Save();
                    }
                    else
                    {
                        PlayerPrefs.DeleteKey(AuthService.PrefKeyDisplayName);
                        PlayerPrefs.DeleteKey(PrefKeyDisplayNameUid);
                        PlayerPrefs.Save();
                    }
                }

                string resolvedAfter = ResolveCurrentDisplayName();
                if (!string.Equals(beforeName, resolvedAfter, StringComparison.Ordinal))
                    OnDisplayNameChanged?.Invoke(resolvedAfter);

                return resolvedAfter;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[StudentDisplayNameService] Không thể tải tên hiển thị từ profiles: {ex.Message}");
                return ResolveCurrentDisplayName();
            }
            finally
            {
                _isSyncing = false;
            }
        }

        /// <summary>
        /// Kiểm tra hợp lệ và cập nhật Tên hiển thị mới lên cột <c>public.profiles.student_name</c>
        /// (chỉ gửi <c>student_name</c> và <c>updated_at</c> để khớp quyền RLS column-level GRANT).
        /// </summary>
        public static async Task<(bool Success, string DisplayName, string ErrorMessage)> UpdateDisplayNameAsync(string rawInput)
        {
            if (!TryValidateDisplayName(rawInput, out string normalized, out string validationError))
                return (false, string.Empty, validationError);

            var client = FocusSessionService.GetRegisteredClient();
            var user = client?.Auth?.CurrentUser ?? client?.Auth?.CurrentSession?.User;

            if (client != null && user != null && !string.IsNullOrWhiteSpace(user.Id))
            {
                try
                {
                    await client
                        .From<ProfileModel>()
                        .Where(p => p.Id == user.Id)
                        .Set(p => p.StudentName, normalized)
                        .Set(p => p.UpdatedAt, DateTime.UtcNow)
                        .Update();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[StudentDisplayNameService] Lỗi cập nhật profiles.student_name: {ex.Message}");
                    return (false, string.Empty, "Không thể lưu tên lên máy chủ. Vui lòng kiểm tra kết nối mạng.");
                }

                // Đồng bộ best-effort user_metadata để lần đăng nhập sau không nháy tên cũ lúc đăng ký
                try
                {
                    if (client.Auth != null)
                    {
                        await client.Auth.Update(new UserAttributes
                        {
                            Data = new Dictionary<string, object>
                            {
                                { "student_name", normalized }
                            }
                        });
                    }
                }
                catch (Exception metaEx)
                {
                    Debug.LogWarning($"[StudentDisplayNameService] Không thể đồng bộ user_metadata.student_name: {metaEx.Message}");
                }
            }

            SetLocalCachedDisplayName(normalized, user?.Id);
            return (true, normalized, string.Empty);
        }

        private static bool TryExtractMetadataDisplayName(IDictionary<string, object> metadata, out string displayName)
        {
            displayName = string.Empty;
            if (metadata == null)
                return false;

            string[] keys = { "student_name", "display_name", "full_name" };
            for (int i = 0; i < keys.Length; i++)
            {
                if (metadata.TryGetValue(keys[i], out object raw) && raw != null)
                {
                    string candidate = NormalizeWhitespace(raw.ToString());
                    if (!IsDefaultPlaceholderName(candidate))
                    {
                        if (candidate.Length > MaxLength)
                            candidate = candidate.Substring(0, MaxLength).Trim();
                        if (candidate.Length >= MinLength)
                        {
                            displayName = candidate;
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
