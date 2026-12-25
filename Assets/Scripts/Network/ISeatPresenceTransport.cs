#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;

namespace CozyFocus.Network
{
    /// <summary>
    /// Hợp đồng giao tiếp cho hệ thống đồng bộ ghế ngồi qua Presence (Task 4.1).
    /// Tách rời khỏi Supabase SDK để dễ kiểm thử và hỗ trợ Mock offline trong Editor.
    /// </summary>
    public interface ISeatPresenceTransport : IDisposable
    {
        bool IsJoined { get; }
        string? CurrentChannelName { get; }

        /// <summary>
        /// Phát danh sách phẳng toàn bộ Presence hiện tại trên channel (có thể chạy trên WebSocket thread).
        /// Consumer trên Unity phải chuyển về main thread trước khi chạm UI/GameObject.
        /// </summary>
        event Action<IReadOnlyList<SeatPresencePayload>>? OnPresenceSync;

        /// <summary>Phát khi kênh Realtime tự nối lại sau mất mạng (để caller Track lại payload cuối).</summary>
        event Action? OnReconnected;

        /// <summary>Phát mô tả lỗi transport (không làm sập game).</summary>
        event Action<string>? OnTransportError;

        Task JoinAsync(string roomChannelName, string presenceKey, CancellationToken ct = default);
        Task TrackAsync(SeatPresencePayload payload, CancellationToken ct = default);
        Task UntrackAsync(CancellationToken ct = default);
        Task LeaveAsync();
    }
}
