#nullable enable
using System;

namespace CozyFocus.Models
{
    /// <summary>
    /// Hằng số giá trị <c>status</c> trong Supabase Presence payload (specs/DATABASE_API.md §3.1).
    /// </summary>
    public static class PresenceStatus
    {
        /// <summary>Đã vào phòng thư viện nhưng chưa ngồi vào ghế.</summary>
        public const string Idle = "idle";

        /// <summary>Đang ngồi tại một ghế trong thư viện.</summary>
        public const string Studying = "studying";

        public static bool IsValid(string? status)
        {
            return string.Equals(status, Idle, StringComparison.Ordinal)
                || string.Equals(status, Studying, StringComparison.Ordinal);
        }
    }
}
