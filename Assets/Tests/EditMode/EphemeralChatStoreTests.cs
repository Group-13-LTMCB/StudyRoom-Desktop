#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using CozyFocus.Core;
using CozyFocus.Models;

namespace CozyFocus.Tests.EditMode
{
    /// <summary>
    /// Unit tests cho <see cref="EphemeralChatStore"/>.
    /// EditMode – chạy trong Unity Test Runner (Window → General → Test Runner → EditMode).
    /// Không phụ thuộc MonoBehaviour, Supabase, hay đồng hồ hệ thống.
    /// </summary>
    [TestFixture]
    public class EphemeralChatStoreTests
    {
        // ─────────────────────────── Helpers ────────────────────────────────────

        /// <summary>
        /// Fake clock giúp kiểm soát thời gian TTL xác định (deterministic).
        /// </summary>
        private sealed class FakeClock : IClock
        {
            private long _utcSeconds;

            public FakeClock(long initialUtcSeconds = 0) => _utcSeconds = initialUtcSeconds;

            public long UtcNowUnixSeconds => _utcSeconds;

            /// <summary>Tiến thêm <paramref name="seconds"/> giây (không thể lùi về âm).</summary>
            public void AdvanceSeconds(long seconds) => _utcSeconds += seconds;
        }

        /// <summary>Tạo nhanh ChatMessage với giá trị mặc định hợp lý.</summary>
        private static ChatMessage MakeMessage(
            string messageId,
            string studentName,
            string content,
            string senderId    = "user-01",
            long   createdAt   = 1_000_000L)
            => new ChatMessage(messageId, senderId, studentName, content, createdAt);

        // ═══════════════════════════════════════════════════════════════════════
        // Test 1: Thêm tin hợp lệ + kiểm tra FormatDisplayLine
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void TryAddMessage_ValidMessage_SucceedsAndFormatsCorrectly()
        {
            var clock = new FakeClock(1_000_000L);
            var store = new EphemeralChatStore(clock);

            var msg   = MakeMessage("id-001", "Nguyễn Văn A", "Cùng cố gắng vượt qua kỳ thi nhé!");
            bool added = store.TryAddMessage(msg, out var sanitized, out var evicted);

            Assert.IsTrue(added,                       "Tin hợp lệ phải được chấp nhận.");
            Assert.IsNotNull(sanitized,                "sanitizedMessage phải khác null khi thành công.");
            Assert.AreEqual(
                "[Nguyễn Văn A]: Cùng cố gắng vượt qua kỳ thi nhé!",
                sanitized!.FormatDisplayLine(),
                "FormatDisplayLine() phải khớp quy ước [Tên]: Nội dung.");
            Assert.AreEqual(0, evicted.Count,          "Chưa đủ maxMessages nên không có tin bị loại.");
            Assert.AreEqual(1, store.Count,            "Store phải chứa đúng 1 tin.");
        }

        [Test]
        public void TryAddMessage_ValidMessage_ContentAndNamePreserved()
        {
            var clock = new FakeClock();
            var store = new EphemeralChatStore(clock);
            var msg   = MakeMessage("id-002", "Trần Thị B", "Đang ôn Giải tích 1 căng quá...");

            store.TryAddMessage(msg, out var sanitized, out _);

            Assert.AreEqual("Trần Thị B",                    sanitized!.StudentName);
            Assert.AreEqual("Đang ôn Giải tích 1 căng quá...", sanitized.Content);
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Test 2: Chống trùng MessageId
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void TryAddMessage_DuplicateMessageId_ReturnsFalseAndCountUnchanged()
        {
            var clock = new FakeClock();
            var store = new EphemeralChatStore(clock);
            var msg   = MakeMessage("id-dup", "Lê Văn C", "Hello");

            bool first  = store.TryAddMessage(msg, out _, out _);
            bool second = store.TryAddMessage(msg, out _, out _);

            Assert.IsTrue(first,                       "Lần đầu thêm phải thành công.");
            Assert.IsFalse(second,                     "Lần thứ hai cùng MessageId phải bị từ chối.");
            Assert.AreEqual(1, store.Count,            "Tổng số tin không được thay đổi sau khi trùng.");
        }

        [Test]
        public void TryAddMessage_DuplicateId_SanitizedMessageIsNull()
        {
            var clock = new FakeClock();
            var store = new EphemeralChatStore(clock);
            var msg   = MakeMessage("id-dup2", "User", "Nội dung");

            store.TryAddMessage(msg, out _, out _);
            store.TryAddMessage(msg, out var sanitized2, out _);

            Assert.IsNull(sanitized2, "sanitizedMessage phải null khi bị từ chối.");
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Test 3: Validate & Sanitize nội dung
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void TryAddMessage_EmptyContent_ReturnsFalse()
        {
            var store = new EphemeralChatStore(new FakeClock());
            Assert.IsFalse(
                store.TryAddMessage(MakeMessage("id-e1", "User", ""), out _, out _),
                "Nội dung rỗng phải bị từ chối.");
        }

        [Test]
        public void TryAddMessage_WhitespaceOnlyContent_ReturnsFalse()
        {
            var store = new EphemeralChatStore(new FakeClock());
            Assert.IsFalse(
                store.TryAddMessage(MakeMessage("id-e2", "User", "   \t\n  "), out _, out _),
                "Nội dung chỉ có khoảng trắng/newline phải bị từ chối.");
        }

        [Test]
        public void TryAddMessage_NullMessage_ReturnsFalse()
        {
            var store = new EphemeralChatStore(new FakeClock());
            Assert.IsFalse(
                store.TryAddMessage(null!, out _, out _),
                "null phải bị từ chối.");
        }

        [Test]
        public void TryAddMessage_ContentExceedsMaxLength_IsTruncatedTo50()
        {
            var store = new EphemeralChatStore(new FakeClock(), maxContentLength: 50);
            string longContent = new string('A', 120);

            bool added = store.TryAddMessage(MakeMessage("id-long", "User", longContent), out var sanitized, out _);

            Assert.IsTrue(added, "Tin dài vẫn được chấp nhận (chỉ cắt ngắn).");
            Assert.AreEqual(50, sanitized!.Content.Length, "Nội dung phải được cắt đúng 50 ký tự.");
        }

        [Test]
        public void TryAddMessage_ContentExceedsDefaultMaxLength_IsTruncatedTo200()
        {
            var store = new EphemeralChatStore(new FakeClock());
            string longContent = new string('X', 500);

            store.TryAddMessage(MakeMessage("id-long2", "User", longContent), out var sanitized, out _);

            Assert.AreEqual(200, sanitized!.Content.Length, "Mặc định maxContentLength = 200.");
        }

        [Test]
        public void TryAddMessage_RichTextBoldTag_IsStripped()
        {
            var store = new EphemeralChatStore(new FakeClock());
            var msg   = MakeMessage("id-rich1", "User", "<b>Hello</b> World");

            store.TryAddMessage(msg, out var sanitized, out _);

            Assert.AreEqual("Hello World", sanitized!.Content, "Tag <b>...</b> phải bị loại bỏ.");
        }

        [Test]
        public void TryAddMessage_RichTextColorTag_IsStripped()
        {
            var store = new EphemeralChatStore(new FakeClock());
            var msg   = MakeMessage("id-rich2", "User", "<color=red>World</color>");

            store.TryAddMessage(msg, out var sanitized, out _);

            Assert.AreEqual("World", sanitized!.Content, "Tag <color=red>...</color> phải bị loại bỏ.");
        }

        [Test]
        public void TryAddMessage_MultipleRichTextTags_AllStripped()
        {
            var store = new EphemeralChatStore(new FakeClock());
            var msg   = MakeMessage("id-rich3", "User", "<b>Hello</b> <color=red>World</color>");

            store.TryAddMessage(msg, out var sanitized, out _);

            Assert.AreEqual("Hello World", sanitized!.Content, "Nhiều tag phải bị loại hết.");
        }

        [Test]
        public void TryAddMessage_ContentBecomesEmptyAfterTagStrip_ReturnsFalse()
        {
            // Nếu nội dung chỉ toàn tag rỗng thì sau khi strip = chuỗi rỗng → từ chối
            var store = new EphemeralChatStore(new FakeClock());
            var msg   = MakeMessage("id-rich4", "User", "<b></b>  <i></i>");

            bool added = store.TryAddMessage(msg, out _, out _);
            Assert.IsFalse(added, "Nội dung chỉ toàn tag sau khi strip sẽ rỗng → phải từ chối.");
        }

        [Test]
        public void TryAddMessage_MultilineContent_CollapsedToSingleLine()
        {
            var store = new EphemeralChatStore(new FakeClock());
            var msg   = MakeMessage("id-ml", "User", "Dòng 1\nDòng 2\nDòng 3");

            store.TryAddMessage(msg, out var sanitized, out _);

            Assert.IsFalse(sanitized!.Content.Contains('\n'), "Ký tự newline phải được gộp thành khoảng trắng.");
        }

        [Test]
        public void TryAddMessage_EmptyStudentName_FallsBackToDefault()
        {
            var store = new EphemeralChatStore(new FakeClock());
            var msg   = MakeMessage("id-noname", "", "Có ai không?");

            store.TryAddMessage(msg, out var sanitized, out _);

            Assert.AreEqual("Sinh viên", sanitized!.StudentName,
                "StudentName rỗng phải được fallback thành \"Sinh viên\".");
        }

        [Test]
        public void TryAddMessage_WhitespaceStudentName_FallsBackToDefault()
        {
            var store = new EphemeralChatStore(new FakeClock());
            var msg   = MakeMessage("id-wsname", "   ", "Hello");

            store.TryAddMessage(msg, out var sanitized, out _);

            Assert.AreEqual("Sinh viên", sanitized!.StudentName,
                "StudentName chỉ toàn khoảng trắng phải fallback.");
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Test 4: TTL 10 phút (600 giây) — boundary test
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void PurgeExpiredMessages_At599Seconds_MessagesStillPresent()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock, ttlSeconds: 600);

            store.TryAddMessage(MakeMessage("id-ttl-a", "User", "Tin nhắn test"), out _, out _);

            // Tua tới 599 giây (< 600) → chưa hết hạn
            clock.AdvanceSeconds(599);
            var purged = store.PurgeExpiredMessages();

            Assert.AreEqual(0, purged.Count,  "Tại 599s tin chưa hết hạn — không được xóa.");
            Assert.AreEqual(1, store.Count,   "Store vẫn phải còn 1 tin.");
        }

        [Test]
        public void PurgeExpiredMessages_AtExactly600Seconds_MessageEvicted()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock, ttlSeconds: 600);

            store.TryAddMessage(MakeMessage("id-ttl-b", "User", "Tin nhắn test"), out _, out _);

            // Tua tới đúng 600 giây → hết hạn (elapsed >= ttlSeconds)
            clock.AdvanceSeconds(600);
            var purged = store.PurgeExpiredMessages();

            Assert.AreEqual(1, purged.Count,       "Tại 600s tin phải bị xóa.");
            Assert.AreEqual("id-ttl-b", purged[0], "MessageId trong kết quả purge phải khớp.");
            Assert.AreEqual(0, store.Count,        "Store phải rỗng sau khi purge.");
        }

        [Test]
        public void PurgeExpiredMessages_FullSequence_599ThenPlus1()
        {
            // Mô phỏng đầy đủ: add @ t=0 → check @ t=599 → check @ t=600
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock, ttlSeconds: 600);

            store.TryAddMessage(MakeMessage("id-seq", "User", "Seq test"), out _, out _);

            // Bước 1: t=599 — không được xóa
            clock.AdvanceSeconds(599);
            var purged599 = store.PurgeExpiredMessages();
            Assert.AreEqual(0, purged599.Count, "Tại t=599 chưa hết hạn.");
            Assert.AreEqual(1, store.Count,     "Vẫn còn 1 tin sau t=599.");

            // Bước 2: thêm 1 giây → t=600 — phải xóa
            clock.AdvanceSeconds(1);
            var purged600 = store.PurgeExpiredMessages();
            Assert.AreEqual(1, purged600.Count,       "Tại t=600 phải xóa 1 tin.");
            Assert.AreEqual("id-seq", purged600[0],   "Đúng MessageId bị purge.");
            Assert.AreEqual(0, store.Count,           "Store rỗng sau t=600.");
        }

        [Test]
        public void PurgeExpiredMessages_MultipleMessages_OnlyExpiredAreRemoved()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock, ttlSeconds: 600);

            // Thêm 2 tin tại t=0
            store.TryAddMessage(MakeMessage("id-old-1", "A", "Tin cũ 1"), out _, out _);
            store.TryAddMessage(MakeMessage("id-old-2", "B", "Tin cũ 2"), out _, out _);

            // Tua t=500 — thêm 1 tin mới
            clock.AdvanceSeconds(500);
            store.TryAddMessage(MakeMessage("id-new", "C", "Tin mới"), out _, out _);

            // Tua t=600 — 2 tin cũ hết hạn, tin mới còn 100s nữa
            clock.AdvanceSeconds(100); // total = 600
            var purged = store.PurgeExpiredMessages();

            Assert.AreEqual(2, purged.Count,  "Phải xóa đúng 2 tin cũ.");
            Assert.IsTrue(purged.Contains("id-old-1") && purged.Contains("id-old-2"),
                "Danh sách purge phải chứa đúng 2 MessageId cũ.");
            Assert.AreEqual(1, store.Count,   "Tin mới phải còn lại.");
            Assert.AreEqual("id-new", store.GetActiveMessages()[0].MessageId,
                "Tin còn lại phải là tin mới.");
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Test 5a: maxMessages — evict tin cũ nhất
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void TryAddMessage_ExceedsMaxMessages_OldestIsEvicted()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock, maxMessages: 3);

            store.TryAddMessage(MakeMessage("id-m1", "A", "Msg 1"), out _, out _);
            store.TryAddMessage(MakeMessage("id-m2", "B", "Msg 2"), out _, out _);
            store.TryAddMessage(MakeMessage("id-m3", "C", "Msg 3"), out _, out _);

            // Thêm tin thứ 4 → phải đẩy tin thứ 1 ra
            bool added = store.TryAddMessage(MakeMessage("id-m4", "D", "Msg 4"), out _, out var evicted);

            Assert.IsTrue(added,                        "Tin thứ 4 phải được chấp nhận.");
            Assert.AreEqual(3, store.Count,             "Store không được vượt maxMessages = 3.");
            Assert.AreEqual(1, evicted.Count,           "Phải evict đúng 1 tin.");
            Assert.AreEqual("id-m1", evicted[0],        "Tin cũ nhất (id-m1) phải bị evict.");

            // Kiểm tra id-m1 không còn trong store nhưng có thể thêm lại (đã bị xóa khỏi HashSet)
            bool reAdd = store.TryAddMessage(MakeMessage("id-m1", "A", "Msg 1 lại"), out _, out _);
            Assert.IsTrue(reAdd, "MessageId đã bị evict nên có thể thêm lại.");
        }

        [Test]
        public void TryAddMessage_ExceedsMaxMessagesByMany_MultipleEvictions()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock, maxMessages: 2);

            store.TryAddMessage(MakeMessage("id-x1", "A", "1"), out _, out _);
            store.TryAddMessage(MakeMessage("id-x2", "B", "2"), out _, out _);

            // Thêm tin thứ 3 → evict id-x1
            store.TryAddMessage(MakeMessage("id-x3", "C", "3"), out _, out var evicted1);
            Assert.AreEqual("id-x1", evicted1[0]);

            // Thêm tin thứ 4 → evict id-x2
            store.TryAddMessage(MakeMessage("id-x4", "D", "4"), out _, out var evicted2);
            Assert.AreEqual("id-x2", evicted2[0]);

            Assert.AreEqual(2, store.Count, "Store luôn giữ maxMessages = 2.");
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Test 5b: Clear
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void Clear_RemovesAllMessages()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock);

            store.TryAddMessage(MakeMessage("id-c1", "A", "Hello"), out _, out _);
            store.TryAddMessage(MakeMessage("id-c2", "B", "World"), out _, out _);

            store.Clear();

            Assert.AreEqual(0, store.Count,                       "Store phải rỗng sau Clear().");
            Assert.AreEqual(0, store.GetActiveMessages().Count,   "GetActiveMessages() phải trả về rỗng.");
        }

        [Test]
        public void Clear_AllowsReAddingSameMessageIds()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock);

            store.TryAddMessage(MakeMessage("id-reuse", "A", "Lần 1"), out _, out _);
            store.Clear();

            // Sau Clear, MessageId đã bị giải phóng → thêm lại được
            bool reAdded = store.TryAddMessage(MakeMessage("id-reuse", "A", "Lần 2"), out _, out _);
            Assert.IsTrue(reAdded, "Sau Clear() phải có thể thêm lại cùng MessageId.");
            Assert.AreEqual(1, store.Count);
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Test: GetActiveMessages — snapshot không ảnh hưởng store
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void GetActiveMessages_ReturnsSnapshotInChronologicalOrder()
        {
            var clock = new FakeClock(0);
            var store = new EphemeralChatStore(clock);

            store.TryAddMessage(MakeMessage("id-o1", "A", "Cũ nhất"), out _, out _);
            clock.AdvanceSeconds(1);
            store.TryAddMessage(MakeMessage("id-o2", "B", "Giữa"), out _, out _);
            clock.AdvanceSeconds(1);
            store.TryAddMessage(MakeMessage("id-o3", "C", "Mới nhất"), out _, out _);

            var messages = store.GetActiveMessages();

            Assert.AreEqual(3,      messages.Count);
            Assert.AreEqual("id-o1", messages[0].MessageId, "Tin cũ nhất ở index 0.");
            Assert.AreEqual("id-o2", messages[1].MessageId);
            Assert.AreEqual("id-o3", messages[2].MessageId, "Tin mới nhất ở cuối.");
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Test: Constructor validation
        // ═══════════════════════════════════════════════════════════════════════

        [Test]
        public void Constructor_NullClock_ThrowsArgumentNullException()
        {
            Assert.Throws<ArgumentNullException>(() => new EphemeralChatStore(null!));
        }

        [Test]
        public void Constructor_ZeroTtl_ThrowsArgumentOutOfRangeException()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new EphemeralChatStore(new FakeClock(), ttlSeconds: 0));
        }

        [Test]
        public void Constructor_ZeroMaxMessages_ThrowsArgumentOutOfRangeException()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new EphemeralChatStore(new FakeClock(), maxMessages: 0));
        }
    }
}
