#nullable enable
using System;
using System.Threading.Tasks;
using CozyFocus.Core;
using CozyFocus.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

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
    //  Production implementation: đọc từ các Manager singleton & hồ sơ Supabase.
    //  Fallback an toàn — không throw nếu manager chưa tồn tại (trả false/fallback).
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Implementation production: đọc ngữ cảnh từ các Manager singleton và bảng <c>profiles</c>.<br/>
    /// Fallback an toàn — KHÔNG throw khi manager chưa tồn tại hoặc chưa đăng nhập.
    /// </summary>
    public sealed class RuntimeLibraryChatContextProvider
        : MonoBehaviour, ILibraryChatContextProvider
    {
        private const string DefaultRoomChannel = "room:library_1";

        [Header("Runtime Channel Config")]
        [Tooltip("Mã phòng thư viện hiện tại (ví dụ 'library_2' hoặc 'room:library_2'). Để trống để dùng fallback.")]
        [SerializeField] private string _runtimeRoomCode = string.Empty;

        [Tooltip("Kênh Realtime mặc định nếu không có Manager nào cung cấp.")]
        [SerializeField] private string _fallbackRoomChannelName = DefaultRoomChannel;

        [Tooltip("Tên sinh viên fallback khi chưa đăng nhập.")]
        [SerializeField] private string _fallbackStudentName = "Khách";

        // ── Cached Runtime State ─────────────────────────────────────────────
        private string? _cachedOfflineUserId;
        private string? _cachedProfileUserId;
        private string? _cachedProfileStudentName;
        private bool    _profileFetchAttempted;
        private bool    _isFetchingProfile;

        private LibraryChatController? _chatController;
        private FocusSessionManager?   _subscribedSessionManager;
        private FocusStudyController?  _cachedStudyController;
        private float                  _nextStudyLookupTime;
        private float                  _nextActivationPollTime;
        private bool                   _lastSyncedShouldActivate;
        private string                 _lastSyncedChannelName = string.Empty;

        // ── Unity Lifecycle ──────────────────────────────────────────────────

        private void Start()
        {
            _chatController = GetComponent<LibraryChatController>();
            _lastSyncedShouldActivate = _chatController != null && _chatController.enabled;

            EnsureSessionManagerSubscription();
            TryEnsureProfileFetchForCurrentUser();
            SyncChatControllerActivation();
        }

        private void Update()
        {
            EnsureSessionManagerSubscription();
            TryEnsureProfileFetchForCurrentUser();

            if (Time.unscaledTime >= _nextActivationPollTime)
            {
                _nextActivationPollTime = Time.unscaledTime + 0.25f;
                SyncChatControllerActivation();
                SyncChatRoomChannelChange();
            }
        }

        private void OnDestroy()
        {
            UnsubscribeSessionManager();
        }

        /// <summary>
        /// Cập nhật mã phòng thư viện hiện tại từ Manager bên ngoài (ví dụ "library_2" hoặc "room:library_2").
        /// Truyền null/rỗng để quay về fallback mặc định.
        /// </summary>
        public void SetRoomChannel(string? roomCodeOrChannel)
        {
            _runtimeRoomCode = roomCodeOrChannel?.Trim() ?? string.Empty;
        }

        // ── ILibraryChatContextProvider ──────────────────────────────────────

        /// <summary>
        /// Trả về <c>true</c> khi đang ở scene <c>LibraryRoom</c> (hoặc scene có tên chứa "Library");
        /// tuyệt đối trả <c>false</c> khi ở <c>DormRoom</c> hoặc các scene không phải Thư viện.
        /// </summary>
        public bool IsInLibraryScene
        {
            get
            {
                try
                {
                    string sceneName = SceneManager.GetActiveScene().name;
                    if (string.IsNullOrWhiteSpace(sceneName))
                        return false;

                    // Guard tuyệt đối cho DormRoom / các scene KTX
                    if (string.Equals(sceneName, "DormRoom", StringComparison.OrdinalIgnoreCase)
                        || sceneName.IndexOf("Dorm", StringComparison.OrdinalIgnoreCase) >= 0)
                        return false;

                    return string.Equals(sceneName, "LibraryRoom", StringComparison.OrdinalIgnoreCase)
                        || sceneName.IndexOf("Library", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Nối với trạng thái phiên học Pomodoro đang chạy từ <see cref="FocusSessionManager"/>
        /// (hoặc <see cref="FocusStudyController"/> cục bộ nếu có).
        /// </summary>
        public bool IsFocusSessionActive
        {
            get
            {
                try
                {
                    if (FocusSessionManager.Instance != null && FocusSessionManager.Instance.IsSessionActive)
                        return true;

                    FocusStudyController? study = GetCachedStudyController();
                    if (study != null && study.CurrentPhase == FocusStudyController.StudyPhase.Running)
                        return true;

                    return false;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Mã kênh phòng thư viện hiện tại (chuẩn hóa dạng <c>room:&lt;code&gt;</c>),
        /// fallback về <c>"room:library_1"</c> khi chưa có GameManager/RoomManager.
        /// </summary>
        public string RoomChannelName
        {
            get
            {
                if (LibraryPresenceManager.Instance != null
                    && !string.IsNullOrWhiteSpace(LibraryPresenceManager.Instance.CurrentChannelName))
                {
                    return LibraryPresenceManager.Instance.CurrentChannelName;
                }

                if (!string.IsNullOrWhiteSpace(_runtimeRoomCode))
                {
                    string code = _runtimeRoomCode.Trim();
                    return code.StartsWith("room:", StringComparison.OrdinalIgnoreCase)
                        ? code
                        : $"room:{code}";
                }

                return string.IsNullOrWhiteSpace(_fallbackRoomChannelName)
                    ? DefaultRoomChannel
                    : _fallbackRoomChannelName.Trim();
            }
        }

        /// <summary>
        /// Lấy User ID từ phiên đăng nhập trên <see cref="SupabaseManager"/>;
        /// fallback về GUID offline nhất quán trong phiên chạy nếu chưa đăng nhập.
        /// </summary>
        public string CurrentUserId
        {
            get
            {
                try
                {
                    var client = SupabaseManager.Instance?.Client;
                    string? uid = client?.Auth?.CurrentUser?.Id
                               ?? client?.Auth?.CurrentSession?.User?.Id;
                    if (!string.IsNullOrWhiteSpace(uid))
                        return uid!;
                }
                catch { /* fallback bên dưới */ }

                return _cachedOfflineUserId ??= Guid.NewGuid().ToString("N");
            }
        }

        /// <summary>
        /// Lấy tên sinh viên từ bảng <c>profiles</c> (<see cref="ProfileModel.StudentName"/>)
        /// của người dùng đang đăng nhập trên <see cref="SupabaseManager"/>;
        /// fallback tuần tự sang user_metadata, email prefix, PlayerPrefs (khi đang login), hoặc <c>"Khách"</c>.
        /// </summary>
        public string CurrentStudentName
        {
            get
            {
                try
                {
                    var user = TryEnsureProfileFetchForCurrentUser();

                    if (user != null)
                    {
                        if (!string.IsNullOrWhiteSpace(_cachedProfileStudentName))
                            return _cachedProfileStudentName!;

                        if (user.UserMetadata != null)
                        {
                            if (TryReadMetadataString(user.UserMetadata, "student_name", out string metaStudent))
                                return metaStudent;
                            if (TryReadMetadataString(user.UserMetadata, "display_name", out string metaDisplay))
                                return metaDisplay;
                            if (TryReadMetadataString(user.UserMetadata, "full_name", out string metaFull))
                                return metaFull;
                        }

                        if (!string.IsNullOrWhiteSpace(user.Email))
                        {
                            int atIdx = user.Email!.IndexOf('@');
                            string prefix = atIdx > 0 ? user.Email.Substring(0, atIdx) : user.Email;
                            if (!string.IsNullOrWhiteSpace(prefix))
                                return prefix;
                        }

                        string prefName = PlayerPrefs.GetString("VNUFocus_DisplayName", string.Empty);
                        if (!string.IsNullOrWhiteSpace(prefName))
                            return prefName.Trim();

                        string prefUsername = PlayerPrefs.GetString("VNUFocus_Username", string.Empty);
                        if (!string.IsNullOrWhiteSpace(prefUsername))
                            return prefUsername.Trim();
                    }
                }
                catch { /* fallback bên dưới */ }

                return string.IsNullOrWhiteSpace(_fallbackStudentName) ? "Khách" : _fallbackStudentName;
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private Supabase.Gotrue.User? TryEnsureProfileFetchForCurrentUser()
        {
            var manager = SupabaseManager.Instance;
            var client  = manager?.Client;
            var user    = client?.Auth?.CurrentUser ?? client?.Auth?.CurrentSession?.User;

            if (user == null || string.IsNullOrWhiteSpace(user.Id))
            {
                _cachedProfileUserId      = null;
                _cachedProfileStudentName = null;
                _profileFetchAttempted    = false;
                return null;
            }

            if (!string.Equals(_cachedProfileUserId, user.Id, StringComparison.Ordinal))
            {
                _cachedProfileUserId      = user.Id;
                _cachedProfileStudentName = null;
                _profileFetchAttempted    = false;
            }

            if (!_profileFetchAttempted && !_isFetchingProfile
                && manager != null && manager.IsInitialized && client != null)
            {
                _ = FetchProfileStudentNameAsync(client, user.Id);
            }

            return user;
        }

        private async Task FetchProfileStudentNameAsync(Supabase.Client client, string userId)
        {
            _isFetchingProfile    = true;
            _cachedProfileUserId  = userId;

            try
            {
                var response = await client
                    .From<ProfileModel>()
                    .Where(p => p.Id == userId)
                    .Get();

                ProfileModel? profile = response?.Models != null && response.Models.Count > 0
                    ? response.Models[0]
                    : null;

                if (profile != null && !string.IsNullOrWhiteSpace(profile.StudentName)
                    && string.Equals(_cachedProfileUserId, userId, StringComparison.Ordinal))
                {
                    _cachedProfileStudentName = profile.StudentName.Trim();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[RuntimeLibraryChatContextProvider] Không thể đọc bảng profiles: {ex.Message}");
            }
            finally
            {
                _profileFetchAttempted = true;
                _isFetchingProfile     = false;
            }
        }

        private static bool TryReadMetadataString(
            System.Collections.Generic.IDictionary<string, object> metadata,
            string key,
            out string value)
        {
            if (metadata.TryGetValue(key, out object? raw) && raw != null)
            {
                string? str = raw.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(str))
                {
                    value = str!;
                    return true;
                }
            }

            value = string.Empty;
            return false;
        }

        private FocusStudyController? GetCachedStudyController()
        {
            if (_cachedStudyController != null)
                return _cachedStudyController;

            if (Time.unscaledTime < _nextStudyLookupTime)
                return null;

            _nextStudyLookupTime   = Time.unscaledTime + 2f;
            _cachedStudyController = FindFirstObjectByType<FocusStudyController>();
            return _cachedStudyController;
        }

        private void EnsureSessionManagerSubscription()
        {
            var current = FocusSessionManager.Instance;
            if (current == _subscribedSessionManager)
                return;

            UnsubscribeSessionManager();
            _subscribedSessionManager = current;

            if (_subscribedSessionManager != null)
            {
                _subscribedSessionManager.OnSessionStarted   += HandleSessionStarted;
                _subscribedSessionManager.OnSessionCancelled += HandleSessionStopped;
                _subscribedSessionManager.OnRewardClaimed    += HandleRewardClaimed;
            }
        }

        private void UnsubscribeSessionManager()
        {
            if (_subscribedSessionManager == null) return;

            _subscribedSessionManager.OnSessionStarted   -= HandleSessionStarted;
            _subscribedSessionManager.OnSessionCancelled -= HandleSessionStopped;
            _subscribedSessionManager.OnRewardClaimed    -= HandleRewardClaimed;
            _subscribedSessionManager = null;
        }

        private void HandleSessionStarted(string sessionId, int durationMinutes, DateTime startUtc, DateTime endUtc)
            => SyncChatControllerActivation();

        private void HandleSessionStopped()
            => SyncChatControllerActivation();

        private void HandleRewardClaimed(ClaimRewardResult result)
            => SyncChatControllerActivation();

        private void SyncChatControllerActivation()
        {
            if (_chatController == null || _chatController.IsStandaloneTestMode)
                return;

            bool shouldActivate = IsInLibraryScene;
            if (shouldActivate == _lastSyncedShouldActivate)
                return;

            _lastSyncedShouldActivate = shouldActivate;
            _lastSyncedChannelName    = RoomChannelName;
            _chatController.enabled   = shouldActivate;
        }

        private void SyncChatRoomChannelChange()
        {
            if (_chatController == null || !_chatController.isActiveAndEnabled)
                return;

            string currentChannel = RoomChannelName;
            if (string.IsNullOrEmpty(_lastSyncedChannelName))
            {
                _lastSyncedChannelName = currentChannel;
                return;
            }

            if (!string.Equals(currentChannel, _lastSyncedChannelName, StringComparison.OrdinalIgnoreCase))
            {
                _lastSyncedChannelName = currentChannel;
                _chatController.ReconnectToCurrentRoomChannel();
            }
        }
    }
}
