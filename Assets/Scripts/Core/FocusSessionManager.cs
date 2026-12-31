using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CozyFocus.Models;
using Supabase.Postgrest.Exceptions;
using UnityEngine;

namespace CozyFocus.Core
{
    /// <summary>
    /// Quản lý vòng đời phiên Pomodoro theo cơ chế 2-Token RPC:
    /// 1 lần <c>start_focus_session</c> khi bắt đầu, 1 lần <c>claim_focus_reward</c> khi về 00:00.
    /// Timer chạy cục bộ theo mốc thời gian kết thúc (không heartbeat), tồn tại xuyên Scene.
    /// </summary>
    public class FocusSessionManager : MonoBehaviour
    {
        public const int MinDurationMinutes = 1;
        public const int MaxDurationMinutes = 90;
        public const int DefaultDailyGoalMinutes = 120;
        private const float SupabaseReadyTimeoutSeconds = 6f;

        public static FocusSessionManager Instance { get; private set; }

        public bool IsSessionActive { get; private set; }
        public bool IsBusy { get; private set; }
        public string SessionId { get; private set; }
        public string RoomType { get; private set; }
        public string CurrentSessionTag { get; private set; } = "Study";
        public int DurationMinutes { get; private set; } = 25;
        public float RemainingSeconds { get; private set; }
        public DateTime StartUtc { get; private set; }
        public DateTime EndUtc { get; private set; }
        public bool CanRetryClaim { get; private set; }
        public int TodayFocusMinutes { get; private set; }
        public int TodayCompletedSessions { get; private set; }

        public event Action OnSessionStartPending;
        public event Action<string, int, DateTime, DateTime> OnSessionStarted;
        public event Action<float> OnTimerTick;
        public event Action<string> OnSessionError;
        public event Action<ClaimRewardResult> OnRewardClaimed;
        public event Action OnSessionCancelled;
        public event Action<int> OnInitialPointsLoaded;
        public event Action<int, int> OnTodayStatsLoaded;

        private bool _claimInFlight;
        private double _sessionEndRealtimeSeconds;
        private bool _useMonotonicClock;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;
            new GameObject("[FocusSessionManager]").AddComponent<FocusSessionManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (Application.isPlaying)
                    Destroy(this);
                else
                    DestroyImmediate(this);
                return;
            }

            Instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsSessionActive || _claimInFlight || CanRetryClaim) return;

            RemainingSeconds = _useMonotonicClock
                ? ComputeRemainingSecondsMonotonic(_sessionEndRealtimeSeconds, Time.realtimeSinceStartupAsDouble)
                : ComputeRemainingSeconds(EndUtc, DateTime.UtcNow);
            OnTimerTick?.Invoke(RemainingSeconds);

            if (RemainingSeconds <= 0f)
                _ = ClaimRewardAsync();
        }

        // ------------------------------------------------------------------ Start

        public void StartSession(int durationMinutes, string roomType, string sessionTag = "Study")
        {
            _ = StartSessionAsync(durationMinutes, roomType, sessionTag);
        }

        public void SetSessionTag(string sessionTag)
        {
            CurrentSessionTag = NormalizeSessionTag(sessionTag);
        }

        private async Task StartSessionAsync(int durationMinutes, string roomType, string sessionTag)
        {
            if (IsBusy) return;
            if (IsSessionActive)
            {
                OnSessionError?.Invoke("Bạn đang có một phiên học chưa kết thúc.");
                return;
            }
            if (!IsValidDuration(durationMinutes))
            {
                OnSessionError?.Invoke($"Thời gian học phải từ {MinDurationMinutes} đến {MaxDurationMinutes} phút.");
                return;
            }
            if (!IsValidRoomType(roomType))
            {
                OnSessionError?.Invoke("Loại phòng không hợp lệ.");
                return;
            }

            var client = FocusSessionService.GetRegisteredClient();
            if (client == null)
            {
                OnSessionError?.Invoke("Chưa kết nối được máy chủ. Vui lòng thử lại sau.");
                return;
            }
            if (client.Auth.CurrentUser == null)
            {
                OnSessionError?.Invoke("Bạn cần đăng nhập để bắt đầu phiên học.");
                return;
            }

            IsBusy = true;
            OnSessionStartPending?.Invoke();

            try
            {
                var response = await client.Rpc("start_focus_session", new Dictionary<string, object>
                {
                    { "p_duration_minutes", durationMinutes },
                    { "p_room_type", roomType }
                });
                if (this == null) return;

                if (!TryParseSessionId(response?.Content, out string sessionId))
                    throw new InvalidOperationException($"Phản hồi start_focus_session không hợp lệ: {response?.Content}");

                SessionId = sessionId;
                RoomType = roomType;
                CurrentSessionTag = NormalizeSessionTag(sessionTag);
                DurationMinutes = durationMinutes;
                StartUtc = DateTime.UtcNow;
                EndUtc = StartUtc.AddMinutes(durationMinutes);
                _sessionEndRealtimeSeconds = Time.realtimeSinceStartupAsDouble + (durationMinutes * 60d);
                _useMonotonicClock = true;
                RemainingSeconds = durationMinutes * 60f;
                CanRetryClaim = false;
                IsSessionActive = true;

                OnSessionStarted?.Invoke(SessionId, DurationMinutes, StartUtc, EndUtc);
                OnTimerTick?.Invoke(RemainingSeconds);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FocusSessionManager] start_focus_session thất bại: {ex}");
                if (this != null)
                    OnSessionError?.Invoke("Không thể bắt đầu phiên học: " + ToUserMessage(ex));
            }
            finally
            {
                IsBusy = false;
            }
        }

        // ------------------------------------------------------------------ Claim

        public void RetryClaimReward()
        {
            if (!CanRetryClaim || _claimInFlight) return;
            _ = ClaimRewardAsync();
        }

        private async Task ClaimRewardAsync()
        {
            if (_claimInFlight || string.IsNullOrEmpty(SessionId)) return;

            _claimInFlight = true;
            CanRetryClaim = false;
            RemainingSeconds = 0f;

            var client = FocusSessionService.GetRegisteredClient();
            try
            {
                if (client == null)
                    throw new InvalidOperationException("Mất kết nối tới máy chủ.");

                Supabase.Postgrest.Responses.BaseResponse response;
                try
                {
                    response = await client.Rpc("claim_focus_reward", new Dictionary<string, object>
                    {
                        { "p_session_id", SessionId }
                    });
                }
                catch (PostgrestException pe) when (pe.StatusCode == 401 && client.Auth != null)
                {
                    // Phiên > 60 phút có thể làm JWT hết hạn trước khi claim -> làm mới token rồi thử lại 1 lần
                    await client.Auth.RefreshSession();
                    if (this == null) return;

                    response = await client.Rpc("claim_focus_reward", new Dictionary<string, object>
                    {
                        { "p_session_id", SessionId }
                    });
                }

                if (this == null) return;

                if (!TryParseClaimResult(response?.Content, out ClaimRewardResult result))
                    throw new InvalidOperationException($"Phản hồi claim_focus_reward không hợp lệ: {response?.Content}");

                ClearSession(resetTag: false);
                TodayFocusMinutes += Mathf.Max(0, result.PointsEarned);
                TodayCompletedSessions += 1;
                OnTodayStatsLoaded?.Invoke(TodayFocusMinutes, TodayCompletedSessions);
                OnRewardClaimed?.Invoke(result);
                if (!IsSessionActive)
                    CurrentSessionTag = "Study";
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FocusSessionManager] claim_focus_reward thất bại: {ex}");
                if (this == null) return;

                if (IsRetryable(ex))
                {
                    // Giữ SessionId để người dùng bấm "Thử lại" khi có mạng trở lại.
                    CanRetryClaim = true;
                    OnSessionError?.Invoke("Không thể nhận Điểm rèn luyện: " + ToUserMessage(ex));
                }
                else
                {
                    // Server đã từ chối (phiên không hợp lệ/đã xử lý) → thử lại vô ích.
                    ClearSession();
                    OnSessionCancelled?.Invoke();
                    OnSessionError?.Invoke("Phiên học không được ghi nhận: " + ToUserMessage(ex));
                }
            }
            finally
            {
                _claimInFlight = false;
            }
        }

        // ------------------------------------------------------------------ Cancel & Points

        /// <summary>
        /// Hủy phiên ở client. Theo PRD, hủy giữa chừng không nhận điểm; bản ghi in_progress trên server
        /// sẽ bị <c>start_focus_session</c> tự hủy ở lần bắt đầu kế tiếp (giữ đúng 2-Token RPC).
        /// </summary>
        public void CancelLocalSession()
        {
            if (!IsSessionActive) return;
            ClearSession();
            OnSessionCancelled?.Invoke();
        }

        public void LoadInitialTrainingPoints()
        {
            _ = LoadInitialTrainingPointsAsync();
        }

        private async Task LoadInitialTrainingPointsAsync()
        {
            float waited = 0f;
            while ((SupabaseManager.Instance == null || !SupabaseManager.Instance.IsInitialized)
                   && waited < SupabaseReadyTimeoutSeconds)
            {
                await Task.Delay(250);
                waited += 0.25f;
                if (this == null) return;
            }

            var client = FocusSessionService.GetRegisteredClient();
            string userId = client?.Auth.CurrentUser?.Id;
            if (string.IsNullOrEmpty(userId)) return;

            try
            {
                var profile = await client.From<ProfileModel>()
                    .Filter("id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                    .Single();
                if (this == null || profile == null) return;

                OnInitialPointsLoaded?.Invoke(profile.TrainingPoints);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FocusSessionManager] Không tải được Điểm rèn luyện: {ex.Message}");
            }

            try
            {
                var sessionsResp = await client.From<FocusSessionModel>()
                    .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                    .Filter("status", Supabase.Postgrest.Constants.Operator.Equals, "completed")
                    .Get();
                if (this == null) return;

                var stats = AggregateTodaySessions(sessionsResp?.Models, DateTime.Now);
                TodayFocusMinutes = stats.totalMinutes;
                TodayCompletedSessions = stats.sessionCount;
                OnTodayStatsLoaded?.Invoke(TodayFocusMinutes, TodayCompletedSessions);
            }
            catch (Exception statsEx)
            {
                Debug.LogWarning($"[FocusSessionManager] Không tải được thống kê phiên học hôm nay: {statsEx.Message}");
            }
        }

        private void ClearSession(bool resetTag = true)
        {
            IsSessionActive = false;
            CanRetryClaim = false;
            SessionId = null;
            RemainingSeconds = 0f;
            _useMonotonicClock = false;
            _sessionEndRealtimeSeconds = 0d;
            if (resetTag)
                CurrentSessionTag = "Study";
        }

        private static string NormalizeSessionTag(string sessionTag)
            => string.IsNullOrWhiteSpace(sessionTag) ? "Study" : sessionTag.Trim();

        // ------------------------------------------------------------------ Pure helpers (unit-tested)

        public static bool IsValidDuration(int minutes)
            => minutes >= MinDurationMinutes && minutes <= MaxDurationMinutes;

        public static bool IsValidRoomType(string roomType)
            => roomType == "dorm" || roomType == "library";

        public static float ComputeRemainingSeconds(DateTime endUtc, DateTime nowUtc)
            => Mathf.Max(0f, (float)(endUtc - nowUtc).TotalSeconds);

        public static float ComputeRemainingSecondsMonotonic(double endRealtimeSeconds, double nowRealtimeSeconds)
            => Mathf.Max(0f, (float)(endRealtimeSeconds - nowRealtimeSeconds));

        public static (int totalMinutes, int sessionCount) AggregateTodaySessions(
            IEnumerable<FocusSessionModel> sessions,
            DateTime localDate)
        {
            if (sessions == null)
                return (0, 0);

            int totalMinutes = 0;
            int sessionCount = 0;
            DateTime targetDate = localDate.Date;

            foreach (FocusSessionModel s in sessions)
            {
                if (s == null) continue;
                if (!string.Equals(s.Status, "completed", StringComparison.OrdinalIgnoreCase))
                    continue;

                DateTime refUtc = s.CompletedAt ?? s.StartedAt;
                if (refUtc.ToLocalTime().Date != targetDate)
                    continue;

                totalMinutes += Mathf.Max(0, s.DurationMinutes);
                sessionCount++;
            }

            return (totalMinutes, sessionCount);
        }

        /// <summary>RPC trả về UUID dạng chuỗi JSON, ví dụ <c>"3f2b..."</c>.</summary>
        public static bool TryParseSessionId(string rpcContent, out string sessionId)
        {
            sessionId = null;
            if (string.IsNullOrWhiteSpace(rpcContent)) return false;

            string raw = rpcContent.Trim().Trim('"').Trim();
            if (!Guid.TryParse(raw, out Guid id)) return false;

            sessionId = id.ToString();
            return true;
        }

        public static bool TryParseClaimResult(string rpcContent, out ClaimRewardResult result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(rpcContent)) return false;

            try
            {
                var parsed = JsonUtility.FromJson<ClaimRewardResult>(rpcContent);
                if (parsed == null || !parsed.success) return false;

                result = parsed;
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>Lấy trường "message" từ lỗi JSON của PostgREST (RAISE EXCEPTION trong SQL).</summary>
        public static string ExtractServerMessage(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            try
            {
                var err = JsonUtility.FromJson<PostgrestError>(raw);
                if (err != null && !string.IsNullOrWhiteSpace(err.message)) return err.message;
            }
            catch (ArgumentException) { }
            return raw;
        }

        public static bool IsRetryableStatusCode(int statusCode)
            => statusCode == 0 || statusCode == 401 || statusCode == 408 || statusCode == 429 || statusCode >= 500;

        public static bool IsRetryable(Exception ex)
            => !(ex is PostgrestException pe) || IsRetryableStatusCode(pe.StatusCode);

        private static string ToUserMessage(Exception ex)
        {
            if (ex is PostgrestException pe)
            {
                string msg = ExtractServerMessage(pe.Message);
                return string.IsNullOrWhiteSpace(msg) ? "Lỗi máy chủ." : msg;
            }
            return "Lỗi kết nối mạng.";
        }

        [Serializable]
        private class PostgrestError
        {
            public string message;
        }
    }
}
