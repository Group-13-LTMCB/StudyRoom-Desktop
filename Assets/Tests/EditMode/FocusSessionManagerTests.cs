using System;
using CozyFocus.Core;
using CozyFocus.Models;
using NUnit.Framework;

namespace CozyFocus.Tests.EditMode
{
    public class FocusSessionManagerTests
    {
        [TestCase(0, false)]
        [TestCase(1, true)]
        [TestCase(25, true)]
        [TestCase(90, true)]
        [TestCase(91, false)]
        public void IsValidDuration_EnforcesOneToNinetyMinutes(int minutes, bool expected)
        {
            Assert.AreEqual(expected, FocusSessionManager.IsValidDuration(minutes));
        }

        [TestCase("dorm", true)]
        [TestCase("library", true)]
        [TestCase("Library", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void IsValidRoomType_MatchesDatabaseCheckConstraint(string roomType, bool expected)
        {
            Assert.AreEqual(expected, FocusSessionManager.IsValidRoomType(roomType));
        }

        [Test]
        public void ComputeRemainingSeconds_CountsDownFromEndTime()
        {
            var start = new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
            var end = start.AddMinutes(25);

            Assert.AreEqual(1500f, FocusSessionManager.ComputeRemainingSeconds(end, start), 0.001f);
            Assert.AreEqual(1499f, FocusSessionManager.ComputeRemainingSeconds(end, start.AddSeconds(1)), 0.001f);
            Assert.AreEqual(0.5f, FocusSessionManager.ComputeRemainingSeconds(end, end.AddSeconds(-0.5)), 0.001f);
        }

        [Test]
        public void ComputeRemainingSeconds_NeverNegative()
        {
            var end = new DateTime(2026, 12, 24, 9, 25, 0, DateTimeKind.Utc);
            Assert.AreEqual(0f, FocusSessionManager.ComputeRemainingSeconds(end, end.AddMinutes(3)));
        }

        [Test]
        public void ComputeRemainingSecondsMonotonic_CountsDownAndNeverNegative()
        {
            Assert.AreEqual(1500f, FocusSessionManager.ComputeRemainingSecondsMonotonic(2000d, 500d), 0.001f);
            Assert.AreEqual(0.5f, FocusSessionManager.ComputeRemainingSecondsMonotonic(2000d, 1999.5d), 0.001f);
            Assert.AreEqual(0f, FocusSessionManager.ComputeRemainingSecondsMonotonic(2000d, 2045d), 0.001f);
        }

        [TestCase("\"3f2b8c1e-5a6d-4e7f-8a9b-0c1d2e3f4a5b\"")]
        [TestCase("3f2b8c1e-5a6d-4e7f-8a9b-0c1d2e3f4a5b")]
        [TestCase("  \"3F2B8C1E-5A6D-4E7F-8A9B-0C1D2E3F4A5B\"\n")]
        public void TryParseSessionId_AcceptsUuidRpcResponse(string content)
        {
            Assert.IsTrue(FocusSessionManager.TryParseSessionId(content, out string id));
            Assert.AreEqual("3f2b8c1e-5a6d-4e7f-8a9b-0c1d2e3f4a5b", id);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("null")]
        [TestCase("{\"message\":\"error\"}")]
        public void TryParseSessionId_RejectsInvalidContent(string content)
        {
            Assert.IsFalse(FocusSessionManager.TryParseSessionId(content, out string id));
            Assert.IsNull(id);
        }

        [Test]
        public void TryParseClaimResult_ReadsJsonbFromRpc()
        {
            const string json = "{\"success\": true, \"points_earned\": 25, \"new_total_points\": 140}";

            Assert.IsTrue(FocusSessionManager.TryParseClaimResult(json, out ClaimRewardResult result));
            Assert.AreEqual(25, result.PointsEarned);
            Assert.AreEqual(140, result.NewTotalPoints);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("{\"success\": false}")]
        [TestCase("not json")]
        public void TryParseClaimResult_RejectsFailureOrGarbage(string content)
        {
            Assert.IsFalse(FocusSessionManager.TryParseClaimResult(content, out ClaimRewardResult result));
            Assert.IsNull(result);
        }

        [Test]
        public void ExtractServerMessage_ReturnsSqlExceptionText()
        {
            const string raw = "{\"code\":\"P0001\",\"details\":null,\"hint\":null,\"message\":\"Chưa đủ thời gian tập trung để nhận điểm.\"}";
            Assert.AreEqual("Chưa đủ thời gian tập trung để nhận điểm.", FocusSessionManager.ExtractServerMessage(raw));
        }

        [Test]
        public void ExtractServerMessage_FallsBackToRawText()
        {
            Assert.AreEqual("Bad Gateway", FocusSessionManager.ExtractServerMessage("Bad Gateway"));
        }

        [Test]
        public void AggregateTodaySessions_CountsOnlyTodayCompletedSessions()
        {
            DateTime todayLocal = new DateTime(2026, 12, 31, 14, 0, 0, DateTimeKind.Local);
            DateTime todayUtc = todayLocal.ToUniversalTime();
            DateTime yesterdayUtc = todayLocal.AddDays(-1).ToUniversalTime();

            var sessions = new[]
            {
                new FocusSessionModel { Status = "completed", DurationMinutes = 25, CompletedAt = todayUtc, StartedAt = todayUtc.AddMinutes(-25) },
                new FocusSessionModel { Status = "completed", DurationMinutes = 45, CompletedAt = null, StartedAt = todayUtc.AddHours(-1) },
                new FocusSessionModel { Status = "cancelled", DurationMinutes = 60, CompletedAt = todayUtc, StartedAt = todayUtc.AddMinutes(-60) },
                new FocusSessionModel { Status = "in_progress", DurationMinutes = 15, CompletedAt = null, StartedAt = todayUtc },
                new FocusSessionModel { Status = "completed", DurationMinutes = 90, CompletedAt = yesterdayUtc, StartedAt = yesterdayUtc.AddMinutes(-90) }
            };

            var stats = FocusSessionManager.AggregateTodaySessions(sessions, todayLocal);
            Assert.AreEqual(70, stats.totalMinutes);
            Assert.AreEqual(2, stats.sessionCount);
        }
    }
}
