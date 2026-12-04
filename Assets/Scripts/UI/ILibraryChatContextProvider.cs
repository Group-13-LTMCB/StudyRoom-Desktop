#nullable enable
using UnityEngine;

namespace CozyFocus.UI
{
    // ══════════════════════════════════════════════════════════════════════════
    //  ILibraryChatContextProvider
    //  Cung cấp thông tin ngữ cảnh cần thiết để LibraryChatController quyết
    //  định có nên hiển thị/kết nối chat hay không.
    //  Tách thành interface để dễ mock, test, và swap implementation.
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Trả về ngữ cảnh runtime mà <see cref="LibraryChatController"/> cần.
    /// Triển khai bởi:
    /// <list type="bullet">
    ///   <item><see cref="StandaloneLibraryChatContextProvider"/> — test độc lập trong scene trống.</item>
    ///   <item><see cref="RuntimeLibraryChatContextProvider"/> — production, đọc từ các Manager khác.</item>
    /// </list>
    /// </summary>
    public interface ILibraryChatContextProvider
    {
        /// <summary>Trả về true khi scene hiện tại là Library Scene.</summary>
        bool IsInLibraryScene { get; }

        /// <summary>Trả về true khi có phiên Focus đang chạy.</summary>
        bool IsFocusSessionActive { get; }

        /// <summary>Tên kênh Realtime, ví dụ "room:library_1".</summary>
        string RoomChannelName { get; }

        /// <summary>User ID của người dùng hiện tại (auth.uid hoặc GUID offline).</summary>
        string CurrentUserId { get; }

        /// <summary>Tên hiển thị của sinh viên (dùng cho StudentName khi gửi tin).</summary>
        string CurrentStudentName { get; }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  StandaloneLibraryChatContextProvider
    //  Luôn trả true để test hoàn toàn độc lập, không cần scene Library hay
    //  FocusSessionManager. Gắn trực tiếp lên GameObject khi test.
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Implementation đơn giản cho test độc lập.<br/>
    /// Mọi thuộc tính đều có thể chỉnh trong Inspector.
    /// </summary>
    public sealed class StandaloneLibraryChatContextProvider
        : MonoBehaviour, ILibraryChatContextProvider
    {
        [Header("Standalone Test Context")]
        [Tooltip("Giả lập đang ở Library Scene.")]
        [SerializeField] private bool _isInLibraryScene = true;

        [Tooltip("Giả lập có phiên Focus đang chạy.")]
        [SerializeField] private bool _isFocusSessionActive = true;

        [Tooltip("Tên kênh Realtime dùng khi test.")]
        [SerializeField] private string _roomChannelName = "room:library_1";

        [Tooltip("User ID giả (GUID ngẫu nhiên, hoặc điền tay).")]
        [SerializeField] private string _currentUserId = "standalone-user-001";

        [Tooltip("Tên hiển thị sinh viên khi test.")]
        [SerializeField] private string _currentStudentName = "SV Test";

        // ── ILibraryChatContextProvider ──────────────────────────────────────
        public bool   IsInLibraryScene     => _isInLibraryScene;
        public bool   IsFocusSessionActive => _isFocusSessionActive;
        public string RoomChannelName      => _roomChannelName;
        public string CurrentUserId        => string.IsNullOrWhiteSpace(_currentUserId)
            ? (_cachedFallbackUserId ??= System.Guid.NewGuid().ToString("N"))
            : _currentUserId;
        public string CurrentStudentName   => string.IsNullOrWhiteSpace(_currentStudentName)
            ? "SV Test"
            : _currentStudentName;

        private string? _cachedFallbackUserId;

        /// <summary>Đồng bộ cấu hình từ LibraryChatController khi tự động gắn component.</summary>
        public void Configure(string roomChannelName, string studentName)
        {
            if (!string.IsNullOrWhiteSpace(roomChannelName))
                _roomChannelName = roomChannelName;
            if (!string.IsNullOrWhiteSpace(studentName))
                _currentStudentName = studentName;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    //  RuntimeLibraryChatContextProvider
    //  Production implementation: đọc từ các Manager singleton.
    //  Fallback an toàn — không throw nếu manager chưa tồn tại (trả false/empty).
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Implementation production: đọc ngữ cảnh từ các Manager singleton.<br/>
    /// Fallback an toàn — KHÔNG throw khi manager chưa tồn tại.
    /// </summary>
    public sealed class RuntimeLibraryChatContextProvider
        : MonoBehaviour, ILibraryChatContextProvider
    {
        [Header("Runtime Channel Config")]
        [Tooltip("Kênh Realtime mặc định nếu không có Manager nào cung cấp.")]
        [SerializeField] private string _fallbackRoomChannelName = "room:library_1";

        [Tooltip("Tên sinh viên fallback khi chưa đăng nhập.")]
        [SerializeField] private string _fallbackStudentName = "Khách";

        // ── ILibraryChatContextProvider ──────────────────────────────────────

        /// <summary>
        /// Kiểm tra xem scene hiện tại có phải Library Scene không.
        /// Đọc từ SceneManager; nếu chưa thể xác định trả false (an toàn).
        /// </summary>
        public bool IsInLibraryScene
        {
            get
            {
                try
                {
                    // Quy ước: scene Library có tên chứa "Library" (không phân biệt hoa thường).
                    string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                    return sceneName.IndexOf("Library", System.StringComparison.OrdinalIgnoreCase) >= 0;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Đọc từ <see cref="CozyFocus.Core.FocusSessionManager.Instance"/> nếu có;
        /// nếu không có singleton trả false (an toàn).
        /// </summary>
        public bool IsFocusSessionActive
        {
            get
            {
                try
                {
                    // FocusSessionManager dùng singleton pattern với property "IsSessionActive"
                    return CozyFocus.Core.FocusSessionManager.Instance != null
                        && CozyFocus.Core.FocusSessionManager.Instance.IsSessionActive;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>Tên kênh Realtime từ config hoặc fallback.</summary>
        public string RoomChannelName => _fallbackRoomChannelName;

        /// <summary>
        /// Đọc User ID từ Supabase session nếu có; nếu không, trả GUID offline nhất quán.
        /// AuthService không lưu CurrentUserId dạng property — đọc từ SupabaseManager.
        /// </summary>
        public string CurrentUserId
        {
            get
            {
                try
                {
                    // SupabaseManager.Instance.Client?.Auth.CurrentUser?.Id
                    var client = SupabaseManager.Instance?.Client;
                    string? uid = client?.Auth?.CurrentUser?.Id;
                    if (!string.IsNullOrWhiteSpace(uid)) return uid!;
                }
                catch { /* fallback bên dưới */ }

                // Fallback: GUID ngẫu nhiên nhất quán trong session này
                return _cachedOfflineUserId ??= System.Guid.NewGuid().ToString("N");
            }
        }

        /// <summary>
        /// Đọc email/tên từ Supabase session nếu có; nếu không, trả fallback.
        /// (Không có ProfileManager trong codebase — dùng Supabase user metadata.)
        /// </summary>
        public string CurrentStudentName
        {
            get
            {
                try
                {
                    var client = SupabaseManager.Instance?.Client;
                    // Thử lấy display_name từ user_metadata
                    var user = client?.Auth?.CurrentUser;
                    if (user != null)
                    {
                        // user.UserMetadata là Dictionary<string, object>
                        if (user.UserMetadata != null
                            && user.UserMetadata.TryGetValue("display_name", out object? nameObj))
                        {
                            string? nameStr = nameObj?.ToString();
                            if (!string.IsNullOrWhiteSpace(nameStr))
                                return nameStr!;
                        }
                        // Fallback sang email prefix
                        if (!string.IsNullOrWhiteSpace(user.Email))
                            return user.Email!.Split('@')[0];
                    }
                }
                catch { /* fallback bên dưới */ }

                return _fallbackStudentName;
            }
        }

        // ── Internals ────────────────────────────────────────────────────────
        private string? _cachedOfflineUserId;
    }
}
