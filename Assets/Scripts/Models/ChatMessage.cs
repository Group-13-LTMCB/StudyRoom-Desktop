#nullable enable
using System;

namespace CozyFocus.Models
{
    /// <summary>
    /// Immutable model đại diện cho một tin nhắn trong phòng chat Thư viện.
    /// Pure C# - KHÔNG có MonoBehaviour hay bất kỳ phụ thuộc UnityEngine nào.
    /// Tin nhắn chỉ sống trong RAM và tự động bị xóa sau TTL.
    /// </summary>
    public sealed class ChatMessage
    {
        /// <summary>GUID dạng chuỗi, dùng để chống trùng lặp O(1) qua HashSet.</summary>
        public string MessageId { get; }

        /// <summary>User ID của người gửi (auth.uid hoặc chuỗi định danh tuỳ chỉnh).</summary>
        public string SenderId { get; }

        /// <summary>Tên hiển thị của sinh viên. Fallback: "Sinh viên".</summary>
        public string StudentName { get; }

        /// <summary>Nội dung tin nhắn đã được sanitize.</summary>
        public string Content { get; }

        /// <summary>Unix timestamp (giây UTC) của thời điểm tin nhắn được tạo phía người gửi.</summary>
        public long CreatedAtUtcSeconds { get; }

        /// <param name="messageId">GUID không rỗng để định danh tin nhắn.</param>
        /// <param name="senderId">ID người gửi.</param>
        /// <param name="studentName">Tên sinh viên hiển thị trong chat.</param>
        /// <param name="content">Nội dung tin nhắn.</param>
        /// <param name="createdAtUtcSeconds">Unix timestamp UTC tính bằng giây.</param>
        /// <exception cref="ArgumentException">Khi <paramref name="messageId"/> rỗng hoặc null.</exception>
        public ChatMessage(
            string messageId,
            string senderId,
            string studentName,
            string content,
            long createdAtUtcSeconds)
        {
            if (string.IsNullOrWhiteSpace(messageId))
                throw new ArgumentException("MessageId must not be null or whitespace.", nameof(messageId));

            MessageId           = messageId;
            SenderId            = senderId    ?? string.Empty;
            StudentName         = studentName ?? string.Empty;
            Content             = content     ?? string.Empty;
            CreatedAtUtcSeconds = createdAtUtcSeconds;
        }

        /// <summary>
        /// Trả về dòng hiển thị theo đúng quy ước UI_UX.md:
        /// <c>[Tên sinh viên]: Tin nhắn</c>
        /// </summary>
        public string FormatDisplayLine() => $"[{StudentName}]: {Content}";

        public override string ToString() => FormatDisplayLine();
    }
}
