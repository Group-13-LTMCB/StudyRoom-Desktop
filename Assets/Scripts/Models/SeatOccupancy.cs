#nullable enable
using System;

namespace CozyFocus.Models
{
    /// <summary>
    /// View model nội bộ (chỉ ở client, không gửi lên mạng) mô tả một ghế đang có người ngồi.
    /// </summary>
    public readonly struct SeatOccupancy : IEquatable<SeatOccupancy>
    {
        public int SeatId { get; }
        public string UserId { get; }
        public string StudentName { get; }
        public long SatAtMs { get; }
        public bool IsMine { get; }

        public SeatOccupancy(int seatId, string userId, string studentName, long satAtMs, bool isMine)
        {
            SeatId = seatId;
            UserId = userId ?? string.Empty;
            StudentName = string.IsNullOrWhiteSpace(studentName) ? "Sinh viên" : studentName.Trim();
            SatAtMs = satAtMs;
            IsMine = isMine;
        }

        public bool Equals(SeatOccupancy other)
        {
            return SeatId == other.SeatId
                && string.Equals(UserId, other.UserId, StringComparison.Ordinal)
                && string.Equals(StudentName, other.StudentName, StringComparison.Ordinal)
                && SatAtMs == other.SatAtMs
                && IsMine == other.IsMine;
        }

        public override bool Equals(object? obj) => obj is SeatOccupancy other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(SeatId, UserId, StudentName, SatAtMs, IsMine);

        public static bool operator ==(SeatOccupancy left, SeatOccupancy right) => left.Equals(right);
        public static bool operator !=(SeatOccupancy left, SeatOccupancy right) => !left.Equals(right);
    }
}
