#nullable enable
using System.Text.Json.Serialization;
using Supabase.Realtime.Models;

namespace CozyFocus.Models
{
    /// <summary>
    /// DTO siêu nhẹ gửi/nhận qua Supabase Realtime Presence trên channel <c>room:library_1</c>.
    /// Đúng 5 field theo <c>specs/DATABASE_API.md</c> §3.1 — TUYỆT ĐỐI không chứa field đồng hồ/timer.
    /// Chỉ được Track khi: Vào phòng / Ngồi vào ghế / Rời ghế / Thoát phòng.
    /// </summary>
    public sealed class SeatPresencePayload : BasePresence
    {
        /// <summary>ID người dùng (auth.uid).</summary>
        [JsonPropertyName("user_id")]
        public string UserId { get; set; } = string.Empty;

        /// <summary>Tên hiển thị của sinh viên.</summary>
        [JsonPropertyName("student_name")]
        public string StudentName { get; set; } = string.Empty;

        /// <summary>ID ghế đang ngồi (1..20), hoặc <c>null</c> khi đang đứng trong phòng.</summary>
        [JsonPropertyName("seat_id")]
        public int? SeatId { get; set; }

        /// <summary>Trạng thái: <see cref="PresenceStatus.Idle"/> hoặc <see cref="PresenceStatus.Studying"/>.</summary>
        [JsonPropertyName("status")]
        public string Status { get; set; } = PresenceStatus.Idle;

        /// <summary>
        /// Unix timestamp UTC (ms) lúc ngồi xuống ghế — dùng để phân giải xung đột
        /// theo quy tắc "ai ngồi trước thắng". Là <c>null</c> khi chưa ngồi ghế.
        /// </summary>
        [JsonPropertyName("sat_at")]
        public long? SatAt { get; set; }

        public static SeatPresencePayload CreateIdle(string userId, string studentName)
        {
            return new SeatPresencePayload
            {
                UserId = userId ?? string.Empty,
                StudentName = string.IsNullOrWhiteSpace(studentName) ? "Sinh viên" : studentName.Trim(),
                SeatId = null,
                Status = PresenceStatus.Idle,
                SatAt = null
            };
        }

        public static SeatPresencePayload CreateSeated(string userId, string studentName, int seatId, long satAtMs)
        {
            return new SeatPresencePayload
            {
                UserId = userId ?? string.Empty,
                StudentName = string.IsNullOrWhiteSpace(studentName) ? "Sinh viên" : studentName.Trim(),
                SeatId = seatId,
                Status = PresenceStatus.Studying,
                SatAt = satAtMs
            };
        }
    }
}
