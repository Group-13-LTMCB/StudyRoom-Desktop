#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;
using Supabase.Realtime;
using Supabase.Realtime.Interfaces;
using UnityEngine;

namespace CozyFocus.Network
{
    /// <summary>
    /// Production transport cho Task 4.1: bọc <see cref="RealtimePresence{SeatPresencePayload}"/>
    /// trên shared channel <see cref="LibraryRealtimeChannel"/>.
    ///
    /// Tuân thủ kiến trúc 0đ:
    /// - Không gọi Postgres hay RPC.
    /// - Chỉ Track/Untrack theo 4 sự kiện vòng đời (vào phòng, ngồi ghế, rời ghế, thoát phòng).
    /// </summary>
    public sealed class SupabaseSeatPresenceTransport : ISeatPresenceTransport
    {
        private readonly Func<Supabase.Client?> _clientProvider;

        public bool IsJoined { get; private set; }
        public string? CurrentChannelName { get; private set; }

        public event Action<IReadOnlyList<SeatPresencePayload>>? OnPresenceSync;
        public event Action? OnReconnected;
        public event Action<string>? OnTransportError;

        private LibraryRealtimeChannel? _sharedChannel;
        private RealtimePresence<SeatPresencePayload>? _presence;
        private IRealtimePresence.PresenceEventHandler? _presenceHandler;
        private bool _disposed;

        public SupabaseSeatPresenceTransport(Func<Supabase.Client?> clientProvider)
        {
            _clientProvider = clientProvider ?? throw new ArgumentNullException(nameof(clientProvider));
        }

        public async Task JoinAsync(string roomChannelName, string presenceKey, CancellationToken ct = default)
        {
            if (IsJoined) return;

            if (string.IsNullOrWhiteSpace(roomChannelName))
                throw new ArgumentException("Channel name must not be empty.", nameof(roomChannelName));

            Supabase.Client? client = _clientProvider();
            if (client == null)
                throw new InvalidOperationException("[SupabaseSeatPresenceTransport] Supabase client is not initialised.");

            ct.ThrowIfCancellationRequested();

            _sharedChannel = await LibraryRealtimeChannel
                .GetOrCreate(roomChannelName)
                .AcquireAsync(client, presenceKey, ct);

            _presence = _sharedChannel.Presence
                ?? throw new InvalidOperationException("[SupabaseSeatPresenceTransport] Presence was not registered on shared channel.");

            _presenceHandler = (_, _) => EmitCurrentStateSnapshot();
            _presence.AddPresenceEventHandler(IRealtimePresence.EventType.Sync, _presenceHandler);
            _presence.AddPresenceEventHandler(IRealtimePresence.EventType.Join, _presenceHandler);
            _presence.AddPresenceEventHandler(IRealtimePresence.EventType.Leave, _presenceHandler);
            _sharedChannel.OnResubscribed += HandleResubscribed;

            CurrentChannelName = roomChannelName;
            IsJoined = true;

            // Emit initial snapshot if server already delivered presence_state during Subscribe
            EmitCurrentStateSnapshot();
            Debug.Log($"[SupabaseSeatPresenceTransport] Joined presence on '{roomChannelName}'.");
        }

        public async Task TrackAsync(SeatPresencePayload payload, CancellationToken ct = default)
        {
            if (!IsJoined || _presence == null)
                throw new InvalidOperationException("[SupabaseSeatPresenceTransport] Not joined. Call JoinAsync first.");

            if (payload == null) throw new ArgumentNullException(nameof(payload));
            ct.ThrowIfCancellationRequested();

            // IMPORTANT: Send a clean dictionary with ONLY the 5 spec fields.
            // Never serialize BasePresence's inherited "phx_ref: null" / "phx_ref_prev: null"
            // into outbound Phoenix Presence track updates, otherwise Elixir Tracker drops the entry.
            var outbound = new Dictionary<string, object?>(5)
            {
                ["user_id"] = payload.UserId,
                ["student_name"] = payload.StudentName,
                ["seat_id"] = payload.SeatId,
                ["status"] = payload.Status,
                ["sat_at"] = payload.SatAt
            };

            await _presence.Track(outbound);
        }

        public async Task UntrackAsync(CancellationToken ct = default)
        {
            if (!IsJoined || _presence == null) return;
            ct.ThrowIfCancellationRequested();

            try
            {
                await _presence.Untrack();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseSeatPresenceTransport] Untrack warning: {ex.Message}");
            }
        }

        public async Task LeaveAsync()
        {
            if (!IsJoined) return;

            try
            {
                if (_presence != null && _presenceHandler != null)
                {
                    _presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Sync, _presenceHandler);
                    _presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Join, _presenceHandler);
                    _presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Leave, _presenceHandler);
                    try
                    {
                        await _presence.Untrack();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[SupabaseSeatPresenceTransport] Untrack on leave warning: {ex.Message}");
                    }
                }
            }
            finally
            {
                if (_sharedChannel != null)
                {
                    _sharedChannel.OnResubscribed -= HandleResubscribed;
                    _sharedChannel.Release();
                    _sharedChannel = null;
                }

                _presence = null;
                IsJoined = false;
                CurrentChannelName = null;
                Debug.Log("[SupabaseSeatPresenceTransport] Left presence channel.");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try
            {
                if (_presence != null && _presenceHandler != null)
                {
                    _presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Sync, _presenceHandler);
                    _presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Join, _presenceHandler);
                    _presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Leave, _presenceHandler);
                    _ = _presence.Untrack();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseSeatPresenceTransport] Dispose warning: {ex.Message}");
            }

            if (_sharedChannel != null)
            {
                _sharedChannel.OnResubscribed -= HandleResubscribed;
                _sharedChannel.Release();
                _sharedChannel = null;
            }

            _presence = null;
            IsJoined = false;
            CurrentChannelName = null;
            OnPresenceSync = null;
            OnReconnected = null;
            OnTransportError = null;
        }

        private void HandleResubscribed()
        {
            OnReconnected?.Invoke();
        }

        private void EmitCurrentStateSnapshot()
        {
            if (_presence == null) return;

            try
            {
                Dictionary<string, List<SeatPresencePayload>>? state = _presence.CurrentState;
                var list = new List<SeatPresencePayload>(state != null ? state.Count : 0);

                if (state != null)
                {
                    foreach (KeyValuePair<string, List<SeatPresencePayload>> kv in state)
                    {
                        List<SeatPresencePayload>? metas = kv.Value;
                        if (metas == null) continue;

                        for (int i = 0; i < metas.Count; i++)
                        {
                            SeatPresencePayload? item = metas[i];
                            if (item == null) continue;

                            if (string.IsNullOrWhiteSpace(item.UserId))
                                item.UserId = kv.Key;

                            list.Add(item);
                        }
                    }
                }

                OnPresenceSync?.Invoke(list);
            }
            catch (Exception ex)
            {
                string err = $"[SupabaseSeatPresenceTransport] Failed to read presence state: {ex.Message}";
                Debug.LogWarning(err);
                OnTransportError?.Invoke(err);
            }
        }
    }
}
