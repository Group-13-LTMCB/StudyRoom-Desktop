#nullable enable
using System;
using System.Text.Json.Serialization;

namespace CozyFocus.Models
{
    /// <summary>
    /// DTO gửi/nhận qua Supabase Realtime Broadcast.
    /// Event: "new_chat_message" — Channel: "room:library_1"
    ///
    /// Dùng [JsonPropertyName] vì supabase-csharp v8 (Supabase.Realtime 8.11.0)
    /// sử dụng System.Text.Json (thay vì Newtonsoft.Json trong v5–v7).
    /// Tham chiếu: Supabase.Realtime.nuspec → dependency System.Text.Json 8.0.6.
    ///
    /// Pure C# - KHÔNG có MonoBehaviour hay phụ thuộc UnityEngine nào.
    /// </summary>
    public sealed class ChatBroadcastPayload
    {
        /// <summary>GUID của tin nhắn, dùng để loại trùng lặp.</summary>
        [JsonPropertyName("message_id")]
        public string MessageId { get; set; } = string.Empty;

        /// <summary>User ID của người gửi (auth.uid).</summary>
        [JsonPropertyName("sender_id")]
        public string SenderId { get; set; } = string.Empty;

        /// <summary>Tên hiển thị của sinh viên.</summary>
        [JsonPropertyName("student_name")]
        public string StudentName { get; set; } = string.Empty;

        /// <summary>Nội dung tin nhắn (chưa sanitize phía nhận).</summary>
        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;

        /// <summary>Unix timestamp UTC (giây) lúc gửi từ phía người gửi.</summary>
        [JsonPropertyName("sent_at_utc")]
        public long SentAtUtc { get; set; }

        // ─────────────────────────── Conversion helpers ───────────────────────────

        /// <summary>
        /// Chuyển payload thành <see cref="ChatMessage"/> thô (chưa sanitize).
        /// <para>Tầng <c>EphemeralChatStore</c> sẽ sanitize thêm sau đó.</para>
        /// </summary>
        /// <param name="fallbackUtcSeconds">
        /// Thời điểm nhận phía client (Unix seconds UTC), dùng khi <see cref="SentAtUtc"/> không hợp lệ (&lt;= 0).
        /// </param>
        public ChatMessage ToChatMessage(long fallbackUtcSeconds)
        {
            long timestamp = SentAtUtc > 0 ? SentAtUtc : fallbackUtcSeconds;

            // Nếu message_id rỗng, tạo GUID mới để không bị từ chối bởi EphemeralChatStore
            string messageId = string.IsNullOrWhiteSpace(MessageId)
                ? Guid.NewGuid().ToString("N")
                : MessageId;

            return new ChatMessage(
                messageId:           messageId,
                senderId:            SenderId,
                studentName:         StudentName,
                content:             Content,
                createdAtUtcSeconds: timestamp);
        }

        /// <summary>
        /// Tạo payload từ <see cref="ChatMessage"/> đã sanitize, sẵn sàng để broadcast.
        /// </summary>
        public static ChatBroadcastPayload FromChatMessage(ChatMessage msg)
        {
            if (msg is null) throw new ArgumentNullException(nameof(msg));

            return new ChatBroadcastPayload
            {
                MessageId   = msg.MessageId,
                SenderId    = msg.SenderId,
                StudentName = msg.StudentName,
                Content     = msg.Content,
                SentAtUtc   = msg.CreatedAtUtcSeconds,
            };
        }
    }
}
