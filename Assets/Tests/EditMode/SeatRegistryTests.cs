using System.Collections.Generic;
using CozyFocus.Core;
using CozyFocus.Models;
using NUnit.Framework;

namespace CozyFocus.Tests.EditMode
{
    public sealed class SeatRegistryTests
    {
        [Test]
        public void ApplySnapshot_TracksIdleAndSeatedUsersSeparately()
        {
            var registry = new SeatRegistry("me", maxCapacity: 20);
            var list = new List<SeatPresencePayload>
            {
                SeatPresencePayload.CreateIdle("me", "Tôi"),
                SeatPresencePayload.CreateSeated("u2", "Minh Anh", 4, 1000L),
                SeatPresencePayload.CreateIdle("u3", "Gia Bảo")
            };

            bool changed = registry.ApplyPresenceSnapshot(list, localClaimedSeatId: null, out bool lostConflict);

            Assert.IsTrue(changed);
            Assert.IsFalse(lostConflict);
            Assert.AreEqual(3, registry.TotalOnlineUsers);
            Assert.AreEqual(2, registry.OtherUsersCount);
            Assert.AreEqual(1, registry.SeatedCount);
            Assert.IsNull(registry.MySeatId);
            Assert.IsFalse(registry.IsSeatFree(4));
            Assert.IsTrue(registry.IsSeatFree(5));
            Assert.IsTrue(registry.TryGetOccupant(4, out SeatOccupancy occ));
            Assert.AreEqual("Minh Anh", occ.StudentName);
            Assert.IsFalse(occ.IsMine);
        }

        [Test]
        public void ApplySnapshot_SeatConflict_EarlierSatAtWins_AndLoserGetsFlagged()
        {
            var registry = new SeatRegistry("u-late", maxCapacity: 20);
            var list = new List<SeatPresencePayload>
            {
                SeatPresencePayload.CreateSeated("u-late", "Người đến sau", 7, 2000L),
                SeatPresencePayload.CreateSeated("u-early", "Người ngồi trước", 7, 1500L)
            };

            registry.ApplyPresenceSnapshot(list, localClaimedSeatId: 7, out bool lostConflict);

            Assert.IsTrue(lostConflict);
            Assert.IsNull(registry.MySeatId);
            Assert.IsTrue(registry.TryGetOccupant(7, out SeatOccupancy winner));
            Assert.AreEqual("u-early", winner.UserId);
            Assert.AreEqual("Người ngồi trước", winner.StudentName);
        }

        [Test]
        public void ApplySnapshot_SeatConflict_SameTimestamp_LowerUserIdWins()
        {
            var registry = new SeatRegistry("user-b", maxCapacity: 20);
            var list = new List<SeatPresencePayload>
            {
                SeatPresencePayload.CreateSeated("user-b", "Bạn B", 3, 5000L),
                SeatPresencePayload.CreateSeated("user-a", "Bạn A", 3, 5000L)
            };

            registry.ApplyPresenceSnapshot(list, localClaimedSeatId: 3, out bool lostConflict);

            Assert.IsTrue(lostConflict);
            Assert.IsTrue(registry.TryGetOccupant(3, out SeatOccupancy winner));
            Assert.AreEqual("user-a", winner.UserId);
        }

        [Test]
        public void ApplySnapshot_IdenticalState_DoesNotFireOnSeatsChangedTwice()
        {
            var registry = new SeatRegistry("me", maxCapacity: 20);
            int eventCount = 0;
            registry.OnSeatsChanged += () => eventCount++;

            var snap = new List<SeatPresencePayload>
            {
                SeatPresencePayload.CreateSeated("me", "Tôi", 1, 1000L),
                SeatPresencePayload.CreateSeated("u2", "Bạn 2", 2, 1100L)
            };

            bool first = registry.ApplyPresenceSnapshot(snap, 1, out _);
            bool second = registry.ApplyPresenceSnapshot(snap, 1, out _);

            Assert.IsTrue(first);
            Assert.IsFalse(second);
            Assert.AreEqual(1, eventCount);
        }

        [Test]
        public void ApplySnapshot_Capacity20_DetectsFullAndOverCapacity()
        {
            var registry = new SeatRegistry("me", maxCapacity: 20);
            var snap = new List<SeatPresencePayload>();
            for (int i = 1; i <= 20; i++)
                snap.Add(SeatPresencePayload.CreateSeated($"peer-{i:00}", $"SV {i}", i, 1000L + i));

            registry.ApplyPresenceSnapshot(snap, null, out _);

            Assert.IsTrue(registry.IsFull);
            Assert.IsTrue(registry.IsOverCapacityForLocalUser());
            Assert.AreEqual(20, registry.OtherUsersCount);
        }
    }
}
