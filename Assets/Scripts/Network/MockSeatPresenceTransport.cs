#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;
using UnityEngine;

namespace CozyFocus.Network
{
    /// <summary>
    /// 100% offline Presence transport để kiểm tra trực quan trong Editor mà không cần mở 2 máy.
    /// Giả lập sẵn 4 sinh viên VNU đang ngồi học tại các ghế thư viện.
    /// </summary>
    public sealed class MockSeatPresenceTransport : ISeatPresenceTransport
    {
        private readonly Dictionary<string, SeatPresencePayload> _state = new(StringComparer.Ordinal);
        private readonly bool _seedSimulatedPeers;

        public bool IsJoined { get; private set; }
        public string? CurrentChannelName { get; private set; }

        public event Action<IReadOnlyList<SeatPresencePayload>>? OnPresenceSync;
        public event Action? OnReconnected;
        public event Action<string>? OnTransportError;

        private string _localKey = string.Empty;
        private bool _disposed;

        public MockSeatPresenceTransport(bool seedSimulatedPeers = true)
        {
            _seedSimulatedPeers = seedSimulatedPeers;
        }

        public Task JoinAsync(string roomChannelName, string presenceKey, CancellationToken ct = default)
        {
            if (IsJoined) return Task.CompletedTask;

            CurrentChannelName = string.IsNullOrWhiteSpace(roomChannelName) ? "room:library_1" : roomChannelName;
            _localKey = string.IsNullOrWhiteSpace(presenceKey) ? "local-mock-user" : presenceKey;
            IsJoined = true;

            _state.Clear();
            if (_seedSimulatedPeers)
                SeedDefaultPeers();

            Debug.Log($"[MockSeatPresenceTransport] Joined offline channel '{CurrentChannelName}' ({_state.Count} peers).");
            EmitSnapshot();
            return Task.CompletedTask;
        }

        public Task TrackAsync(SeatPresencePayload payload, CancellationToken ct = default)
        {
            if (!IsJoined)
                throw new InvalidOperationException("[MockSeatPresenceTransport] Not joined.");

            string key = string.IsNullOrWhiteSpace(payload.UserId) ? _localKey : payload.UserId;
            _state[key] = new SeatPresencePayload
            {
                UserId = key,
                StudentName = payload.StudentName,
                SeatId = payload.SeatId,
                Status = payload.Status,
                SatAt = payload.SatAt
            };

            EmitSnapshot();
            return Task.CompletedTask;
        }

        public Task UntrackAsync(CancellationToken ct = default)
        {
            if (!IsJoined) return Task.CompletedTask;
            if (_state.Remove(_localKey))
                EmitSnapshot();
            return Task.CompletedTask;
        }

        public Task LeaveAsync()
        {
            if (!IsJoined) return Task.CompletedTask;
            _state.Remove(_localKey);
            IsJoined = false;
            CurrentChannelName = null;
            return Task.CompletedTask;
        }

        public void SimulatePeerSeated(string userId, string studentName, int seatId, long? satAtMs = null)
        {
            long ts = satAtMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _state[userId] = SeatPresencePayload.CreateSeated(userId, studentName, seatId, ts);
            if (IsJoined) EmitSnapshot();
        }

        public void SimulatePeerLeft(string userId)
        {
            if (_state.Remove(userId) && IsJoined)
                EmitSnapshot();
        }

        public void TriggerReconnectForTest() => OnReconnected?.Invoke();

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _state.Clear();
            IsJoined = false;
            CurrentChannelName = null;
            OnPresenceSync = null;
            OnReconnected = null;
            OnTransportError = null;
        }

        private void SeedDefaultPeers()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _state["mock-peer-1"] = SeatPresencePayload.CreateSeated("mock-peer-1", "Minh Anh · UIT", 2, now - 900_000);
            _state["mock-peer-2"] = SeatPresencePayload.CreateSeated("mock-peer-2", "Gia Bảo · HCMUT", 6, now - 600_000);
            _state["mock-peer-3"] = SeatPresencePayload.CreateSeated("mock-peer-3", "Thu Hà · HCMUS", 11, now - 420_000);
            _state["mock-peer-4"] = SeatPresencePayload.CreateSeated("mock-peer-4", "Hoàng Nam · UEL", 17, now - 180_000);
        }

        private void EmitSnapshot()
        {
            var list = new List<SeatPresencePayload>(_state.Count);
            foreach (SeatPresencePayload p in _state.Values)
                list.Add(p);

            OnPresenceSync?.Invoke(list);
        }
    }
}
