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
        private readonly object _stateLock = new();
        private readonly object _snapshotLock = new();

        public bool IsJoined { get; private set; }
        public string? CurrentChannelName { get; private set; }

        public event Action<IReadOnlyList<SeatPresencePayload>>? OnPresenceSync;
        public event Action? OnReconnected;
        public event Action<string>? OnTransportError;

        private LibraryRealtimeChannel? _sharedChannel;
        private RealtimePresence<SeatPresencePayload>? _presence;
        private IRealtimePresence.PresenceEventHandler? _presenceHandler;
        private bool _isJoining;
        private int _joinEpoch;
        private bool _disposed;

        public SupabaseSeatPresenceTransport(Func<Supabase.Client?> clientProvider)
        {
            _clientProvider = clientProvider ?? throw new ArgumentNullException(nameof(clientProvider));
        }

        public async Task JoinAsync(string roomChannelName, string presenceKey, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(roomChannelName))
                throw new ArgumentException("Channel name must not be empty.", nameof(roomChannelName));

            int epoch;
            lock (_stateLock)
            {
                if (_disposed)
                    throw new ObjectDisposedException(nameof(SupabaseSeatPresenceTransport));
                if (IsJoined)
                    return;
                if (_isJoining)
                    throw new InvalidOperationException("[SupabaseSeatPresenceTransport] JoinAsync is already in progress.");

                _isJoining = true;
                epoch = _joinEpoch;
            }

            LibraryRealtimeChannel? acquired = null;
            try
            {
                Supabase.Client? client = _clientProvider();
                if (client == null)
                    throw new InvalidOperationException("[SupabaseSeatPresenceTransport] Supabase client is not initialised.");

                ct.ThrowIfCancellationRequested();

                acquired = await LibraryRealtimeChannel
                    .GetOrCreate(roomChannelName)
                    .AcquireAsync(client, presenceKey, ct)
                    .ConfigureAwait(false);

                bool aborted;
                lock (_stateLock)
                {
                    aborted = _disposed || ct.IsCancellationRequested || epoch != _joinEpoch;
                    if (aborted)
                        _isJoining = false;
                }

                if (aborted)
                {
                    await acquired.ReleaseAsync().ConfigureAwait(false);
                    acquired = null;
                    ct.ThrowIfCancellationRequested();
                    return;
                }

                RealtimePresence<SeatPresencePayload>? presence = acquired.Presence;
                if (presence == null)
                    throw new InvalidOperationException("[SupabaseSeatPresenceTransport] Presence was not registered on shared channel.");

                IRealtimePresence.PresenceEventHandler handler = (_, _) => EmitCurrentStateSnapshot();
                presence.AddPresenceEventHandler(IRealtimePresence.EventType.Sync, handler);
                presence.AddPresenceEventHandler(IRealtimePresence.EventType.Join, handler);
                presence.AddPresenceEventHandler(IRealtimePresence.EventType.Leave, handler);
                acquired.OnResubscribed += HandleResubscribed;

                lock (_stateLock)
                {
                    if (_disposed || epoch != _joinEpoch)
                    {
                        _isJoining = false;
                        aborted = true;
                    }
                    else
                    {
                        _sharedChannel = acquired;
                        _presence = presence;
                        _presenceHandler = handler;
                        CurrentChannelName = roomChannelName;
                        IsJoined = true;
                        _isJoining = false;
                    }
                }

                if (aborted)
                {
                    DetachPresenceHandlers(presence, handler);
                    acquired.OnResubscribed -= HandleResubscribed;
                    await acquired.ReleaseAsync().ConfigureAwait(false);
                    acquired = null;
                    return;
                }

                acquired = null;

                // Only emit initial snapshot if server already delivered non-empty presence_state during Subscribe;
                // otherwise wait for the server Sync/Join event so we never lock capacity checks on empty state.
                if (HasNonEmptyState(presence))
                    EmitCurrentStateSnapshot(presence);

                Debug.Log($"[SupabaseSeatPresenceTransport] Joined presence on '{roomChannelName}'.");
            }
            catch
            {
                lock (_stateLock)
                {
                    _isJoining = false;
                }

                if (acquired != null)
                {
                    try
                    {
                        await acquired.ReleaseAsync().ConfigureAwait(false);
                    }
                    catch (Exception releaseEx)
                    {
                        Debug.LogWarning($"[SupabaseSeatPresenceTransport] Release after failed JoinAsync: {releaseEx.Message}");
                    }
                }

                throw;
            }
        }

        public async Task TrackAsync(SeatPresencePayload payload, CancellationToken ct = default)
        {
            RealtimePresence<SeatPresencePayload>? presence;
            lock (_stateLock)
            {
                if (!IsJoined || _presence == null || _disposed)
                    throw new InvalidOperationException("[SupabaseSeatPresenceTransport] Not joined. Call JoinAsync first.");
                presence = _presence;
            }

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

            await presence.Track(outbound).ConfigureAwait(false);
        }

        public async Task UntrackAsync(CancellationToken ct = default)
        {
            RealtimePresence<SeatPresencePayload>? presence;
            lock (_stateLock)
            {
                if (!IsJoined || _presence == null || _disposed) return;
                presence = _presence;
            }

            ct.ThrowIfCancellationRequested();

            try
            {
                await presence.Untrack().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseSeatPresenceTransport] Untrack warning: {ex.Message}");
            }
        }

        public async Task LeaveAsync()
        {
            RealtimePresence<SeatPresencePayload>? presence;
            IRealtimePresence.PresenceEventHandler? handler;
            LibraryRealtimeChannel? shared;

            lock (_stateLock)
            {
                _joinEpoch++;
                if (!IsJoined && _sharedChannel == null && _presence == null)
                    return;

                presence = _presence;
                handler = _presenceHandler;
                shared = _sharedChannel;

                _presence = null;
                _presenceHandler = null;
                _sharedChannel = null;
                IsJoined = false;
                CurrentChannelName = null;
            }

            try
            {
                if (presence != null)
                {
                    DetachPresenceHandlers(presence, handler);
                    try
                    {
                        await presence.Untrack().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[SupabaseSeatPresenceTransport] Untrack on leave warning: {ex.Message}");
                    }
                }
            }
            finally
            {
                if (shared != null)
                {
                    shared.OnResubscribed -= HandleResubscribed;
                    await shared.ReleaseAsync().ConfigureAwait(false);
                }

                Debug.Log("[SupabaseSeatPresenceTransport] Left presence channel.");
            }
        }

        public void Dispose()
        {
            RealtimePresence<SeatPresencePayload>? presence;
            IRealtimePresence.PresenceEventHandler? handler;
            LibraryRealtimeChannel? shared;

            lock (_stateLock)
            {
                if (_disposed) return;
                _disposed = true;
                _joinEpoch++;

                presence = _presence;
                handler = _presenceHandler;
                shared = _sharedChannel;

                _presence = null;
                _presenceHandler = null;
                _sharedChannel = null;
                IsJoined = false;
                CurrentChannelName = null;
            }

            try
            {
                if (presence != null)
                {
                    DetachPresenceHandlers(presence, handler);
                    _ = presence.Untrack();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseSeatPresenceTransport] Dispose warning: {ex.Message}");
            }

            if (shared != null)
            {
                shared.OnResubscribed -= HandleResubscribed;
                shared.Release();
            }

            OnPresenceSync = null;
            OnReconnected = null;
            OnTransportError = null;
        }

        private static void DetachPresenceHandlers(
            RealtimePresence<SeatPresencePayload> presence,
            IRealtimePresence.PresenceEventHandler? handler)
        {
            if (handler == null) return;
            presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Sync, handler);
            presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Join, handler);
            presence.RemovePresenceEventHandlers(IRealtimePresence.EventType.Leave, handler);
        }

        private static bool HasNonEmptyState(RealtimePresence<SeatPresencePayload> presence)
        {
            try
            {
                Dictionary<string, List<SeatPresencePayload>>? state = presence.CurrentState;
                return state != null && state.Count > 0;
            }
            catch
            {
                return false;
            }
        }

        private void HandleResubscribed()
        {
            if (!_disposed)
                OnReconnected?.Invoke();
        }

        private void EmitCurrentStateSnapshot(RealtimePresence<SeatPresencePayload>? presenceOverride = null)
        {
            RealtimePresence<SeatPresencePayload>? presence = presenceOverride ?? _presence;
            if (_disposed || presence == null) return;

            lock (_snapshotLock)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        Dictionary<string, List<SeatPresencePayload>>? state = presence.CurrentState;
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

                        if (!_disposed)
                            OnPresenceSync?.Invoke(list);
                        return;
                    }
                    catch (InvalidOperationException) when (attempt == 0)
                    {
                        // Concurrent mutation by Realtime WebSocket thread during initial Subscribe->Sync handoff; retry once.
                    }
                    catch (Exception ex)
                    {
                        string err = $"[SupabaseSeatPresenceTransport] Failed to read presence state: {ex.Message}";
                        Debug.LogWarning(err);
                        OnTransportError?.Invoke(err);
                        return;
                    }
                }
            }
        }
    }
}
