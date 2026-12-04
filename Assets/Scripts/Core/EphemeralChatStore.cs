#nullable enable
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CozyFocus.Models;

namespace CozyFocus.Core
{
    /// <summary>
    /// Bộ nhớ RAM ephemeral cho tin nhắn chat Thư viện.
    /// <list type="bullet">
    ///   <item>Không ghi vào Database, không đọc từ Database (Zero-Cost).</item>
    ///   <item>Tin nhắn tự hủy sau <c>ttlSeconds</c> giây (mặc định 600 = 10 phút).</item>
    ///   <item>TTL tính theo thời điểm <b>nhận</b> tại client (clock cục bộ), không phải timestamp sender,
    ///         tránh trường hợp sender lệch giờ làm tin mới bị xóa oan.</item>
    ///   <item>Chống trùng lặp <c>MessageId</c> với HashSet O(1).</item>
    ///   <item>KHÔNG phụ thuộc MonoBehaviour, UnityEngine, hay Supabase.</item>
    /// </list>
    /// </summary>
    public sealed class EphemeralChatStore
    {
        // ───────────────────────────── Internal state ─────────────────────────────

        private sealed class StoredEntry
        {
            public ChatMessage  Message          { get; }
            public long         StoredAtUtcSecs  { get; }

            public StoredEntry(ChatMessage message, long storedAtUtcSecs)
            {
                Message         = message;
                StoredAtUtcSecs = storedAtUtcSecs;
            }
        }

        private readonly IClock           _clock;
        private readonly int              _ttlSeconds;
        private readonly int              _maxMessages;
        private readonly int              _maxContentLength;

        // Index 0 = tin cũ nhất, cuối = tin mới nhất (FIFO eviction)
        private readonly List<StoredEntry>  _entries;
        private readonly HashSet<string>    _messageIds;   // O(1) dup-check

        // Pre-compiled regex để tránh allocate mỗi lần gọi
        private static readonly Regex _newlineRegex  = new Regex(@"[\r\n\t]+",  RegexOptions.Compiled);
        private static readonly Regex _multiSpaceRegex = new Regex(@"  +",      RegexOptions.Compiled);
        private static readonly Regex _richTagRegex  = new Regex(@"<[^>]*>",   RegexOptions.Compiled);

        // ──────────────────────────── Constructor ─────────────────────────────────

        /// <param name="clock">Nguồn thời gian (dùng <see cref="SystemClock.Instance"/> trong runtime).</param>
        /// <param name="ttlSeconds">Thời gian sống của tin nhắn tính bằng giây. Mặc định 600 (10 phút).</param>
        /// <param name="maxMessages">Số tin tối đa trong bộ nhớ; vượt ngưỡng → loại tin cũ nhất.</param>
        /// <param name="maxContentLength">Độ dài tối đa của nội dung sau khi sanitize.</param>
        public EphemeralChatStore(
            IClock clock,
            int    ttlSeconds        = 600,
            int    maxMessages       = 100,
            int    maxContentLength  = 200)
        {
            if (clock is null) throw new ArgumentNullException(nameof(clock));
            if (ttlSeconds       <= 0) throw new ArgumentOutOfRangeException(nameof(ttlSeconds),       "Must be > 0.");
            if (maxMessages      <= 0) throw new ArgumentOutOfRangeException(nameof(maxMessages),      "Must be > 0.");
            if (maxContentLength <= 0) throw new ArgumentOutOfRangeException(nameof(maxContentLength), "Must be > 0.");

            _clock            = clock;
            _ttlSeconds       = ttlSeconds;
            _maxMessages      = maxMessages;
            _maxContentLength = maxContentLength;
            _entries          = new List<StoredEntry>(Math.Min(maxMessages + 1, 128));
            _messageIds       = new HashSet<string>(StringComparer.Ordinal);
        }

        // ────────────────────────────── Public API ────────────────────────────────

        /// <summary>
        /// Thêm tin nhắn vào store sau khi validate và sanitize.
        /// </summary>
        /// <param name="rawMessage">Tin nhắn thô nhận được (chưa qua xử lý).</param>
        /// <param name="sanitizedMessage">
        ///   Tin nhắn đã làm sạch nếu thành công; <c>null</c> nếu bị từ chối.
        /// </param>
        /// <param name="evictedMessageIds">
        ///   Danh sách <c>MessageId</c> bị loại (do vượt <c>maxMessages</c>).
        ///   Luôn được khởi tạo, không bao giờ null.
        /// </param>
        /// <returns>
        ///   <c>true</c> nếu tin nhắn hợp lệ và đã được lưu;
        ///   <c>false</c> nếu bị từ chối (null, nội dung rỗng, hoặc trùng MessageId).
        /// </returns>
        public bool TryAddMessage(
            ChatMessage        rawMessage,
            out ChatMessage?   sanitizedMessage,
            out List<string>   evictedMessageIds)
        {
            sanitizedMessage  = null;
            evictedMessageIds = new List<string>();

            // ─── Validate đầu vào ───
            if (rawMessage is null) return false;

            // Trùng MessageId → từ chối (O(1))
            if (_messageIds.Contains(rawMessage.MessageId)) return false;

            // ─── Sanitize nội dung ───
            string content = rawMessage.Content ?? string.Empty;

            // 1. Trim đầu/cuối
            content = content.Trim();
            if (content.Length == 0) return false;

            // 2. Gộp xuống dòng/tab thành khoảng trắng (chống spam multiline)
            content = _newlineRegex.Replace(content, " ");
            content = _multiSpaceRegex.Replace(content, " ");

            // 3. Strip rich-text tags (<b>, </b>, <color=red>, v.v.) tránh lỗi UI Toolkit
            content = _richTagRegex.Replace(content, string.Empty);

            // 4. Trim lại sau khi strip tag (có thể xuất hiện khoảng trắng thừa)
            content = content.Trim();
            if (content.Length == 0) return false;

            // 5. Cắt đến maxContentLength
            if (content.Length > _maxContentLength)
                content = content.Substring(0, _maxContentLength);

            // ─── Sanitize tên sinh viên ───
            string studentName = string.IsNullOrWhiteSpace(rawMessage.StudentName)
                ? "Sinh viên"
                : rawMessage.StudentName.Trim();

            // ─── Tạo tin nhắn đã làm sạch ───
            sanitizedMessage = new ChatMessage(
                messageId:           rawMessage.MessageId,
                senderId:            rawMessage.SenderId,
                studentName:         studentName,
                content:             content,
                createdAtUtcSeconds: rawMessage.CreatedAtUtcSeconds);

            // ─── Evict tin cũ nhất nếu vượt maxMessages ───
            while (_entries.Count >= _maxMessages)
            {
                StoredEntry oldest = _entries[0];
                _entries.RemoveAt(0);
                _messageIds.Remove(oldest.Message.MessageId);
                evictedMessageIds.Add(oldest.Message.MessageId);
            }

            // ─── Lưu vào store (timestamp nhận tại client) ───
            _entries.Add(new StoredEntry(sanitizedMessage, _clock.UtcNowUnixSeconds));
            _messageIds.Add(sanitizedMessage.MessageId);

            return true;
        }

        /// <summary>
        /// Xóa tất cả tin nhắn đã quá <c>ttlSeconds</c> kể từ lúc nhận.
        /// <para>Gọi từ Unity <c>Update()</c> hoặc theo timer cố định (ví dụ: mỗi 30 giây).</para>
        /// </summary>
        /// <returns>
        ///   Danh sách <c>MessageId</c> vừa bị xóa, dùng để UI gỡ đúng phần tử tương ứng.
        /// </returns>
        public IReadOnlyList<string> PurgeExpiredMessages()
        {
            long now    = _clock.UtcNowUnixSeconds;
            var  purged = new List<string>();

            int i = 0;
            while (i < _entries.Count)
            {
                StoredEntry entry   = _entries[i];
                long        elapsed = now - entry.StoredAtUtcSecs;

                if (elapsed >= _ttlSeconds)
                {
                    purged.Add(entry.Message.MessageId);
                    _messageIds.Remove(entry.Message.MessageId);
                    _entries.RemoveAt(i);
                    // Không tăng i — phần tử tiếp theo đã dịch về vị trí i
                }
                else
                {
                    i++;
                }
            }

            return purged;
        }

        /// <summary>Trả về snapshot danh sách tin nhắn còn hiệu lực, từ cũ đến mới.</summary>
        public IReadOnlyList<ChatMessage> GetActiveMessages()
        {
            var result = new List<ChatMessage>(_entries.Count);
            foreach (StoredEntry entry in _entries)
                result.Add(entry.Message);
            return result;
        }

        /// <summary>Xóa toàn bộ tin nhắn trong store (ví dụ: khi thoát phòng Thư viện).</summary>
        public void Clear()
        {
            _entries.Clear();
            _messageIds.Clear();
        }

        /// <summary>Số tin nhắn hiện đang được lưu.</summary>
        public int Count => _entries.Count;
    }
}
