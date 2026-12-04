#nullable enable
using System;

namespace CozyFocus.Core
{
    /// <summary>
    /// Trừu tượng hoá việc đọc thời gian UTC hiện tại.
    /// Cho phép thay thế bằng <see cref="FakeClock"/> trong unit test để kiểm soát
    /// thời gian TTL 10 phút một cách xác định (deterministic), không phụ thuộc
    /// đồng hồ hệ thống.
    /// </summary>
    public interface IClock
    {
        /// <summary>Thời gian UTC hiện tại tính bằng giây Unix (seconds since 1970-01-01T00:00:00Z).</summary>
        long UtcNowUnixSeconds { get; }
    }

    /// <summary>
    /// Triển khai sản phẩm: đọc thực từ <see cref="DateTimeOffset.UtcNow"/>.
    /// </summary>
    public sealed class SystemClock : IClock
    {
        /// <summary>Singleton dùng cho runtime; không cần DI container.</summary>
        public static readonly SystemClock Instance = new SystemClock();

        // Constructor private để khuyến khích dùng Instance
        private SystemClock() { }

        /// <inheritdoc/>
        public long UtcNowUnixSeconds => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
