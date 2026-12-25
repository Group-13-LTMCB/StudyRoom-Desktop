using System.Text.Json;
using CozyFocus.Models;
using NUnit.Framework;

namespace CozyFocus.Tests.EditMode
{
    public sealed class SeatPresencePayloadTests
    {
        [Test]
        public void CreateSeated_SerializesOnlySpecFields_NoTimerFields()
        {
            SeatPresencePayload payload = SeatPresencePayload.CreateSeated(
                userId: "user-123",
                studentName: "Nguyễn Văn A",
                seatId: 4,
                satAtMs: 1794724000000L);

            string json = JsonSerializer.Serialize(payload);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            Assert.AreEqual("user-123", root.GetProperty("user_id").GetString());
            Assert.AreEqual("Nguyễn Văn A", root.GetProperty("student_name").GetString());
            Assert.AreEqual(4, root.GetProperty("seat_id").GetInt32());
            Assert.AreEqual(PresenceStatus.Studying, root.GetProperty("status").GetString());
            Assert.AreEqual(1794724000000L, root.GetProperty("sat_at").GetInt64());

            // Spec constraint: NEVER broadcast countdown timer fields
            Assert.IsFalse(root.TryGetProperty("remaining_seconds", out _));
            Assert.IsFalse(root.TryGetProperty("remaining", out _));
            Assert.IsFalse(root.TryGetProperty("timer", out _));
            Assert.IsFalse(root.TryGetProperty("end_utc", out _));
        }

        [Test]
        public void CreateIdle_HasNullSeatAndNullSatAt()
        {
            SeatPresencePayload payload = SeatPresencePayload.CreateIdle("user-idle", "  ");

            Assert.AreEqual("user-idle", payload.UserId);
            Assert.AreEqual("Sinh viên", payload.StudentName);
            Assert.IsNull(payload.SeatId);
            Assert.AreEqual(PresenceStatus.Idle, payload.Status);
            Assert.IsNull(payload.SatAt);
            Assert.IsTrue(PresenceStatus.IsValid(payload.Status));
        }

        [Test]
        public void Deserialize_RoundTripsSpecJsonCorrectly()
        {
            const string raw = "{\"user_id\":\"u-9\",\"student_name\":\"Thu Hà\",\"seat_id\":12,\"status\":\"studying\",\"sat_at\":1794724123456}";
            SeatPresencePayload parsed = JsonSerializer.Deserialize<SeatPresencePayload>(raw);

            Assert.NotNull(parsed);
            Assert.AreEqual("u-9", parsed.UserId);
            Assert.AreEqual("Thu Hà", parsed.StudentName);
            Assert.AreEqual(12, parsed.SeatId);
            Assert.AreEqual(PresenceStatus.Studying, parsed.Status);
            Assert.AreEqual(1794724123456L, parsed.SatAt);
        }
    }
}
