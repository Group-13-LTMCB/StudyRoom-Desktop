#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;
using Supabase.Realtime;
using Supabase.Realtime.Interfaces;
using Supabase.Realtime.Models;
using UnityEngine;

namespace CozyFocus.Network
{
    /// <summary>
    /// Lớp duy nhất sở hữu và quản lý vòng đời <see cref="RealtimeChannel"/> cho phòng Thư viện
    /// (ví dụ <c>room:library_1</c>) bằng cơ chế ref-count.
    ///
    /// Lý do tồn tại:
    /// - Chat (Task 4.2 Broadcast) và Ghế ngồi (Task 4.1 Presence) dùng chung 1 channel.
    /// - Supabase Realtime yêu cầu đăng ký cả Broadcast lẫn Presence TRƯỚC khi gọi <c>Subscribe()</c>.
    /// - Khi Chat đóng panel hoặc Presence rời phòng, chỉ người dùng cuối cùng trả ref mới <c>Unsubscribe()</c>.
    /// </summary>
    public sealed class LibraryRealtimeChannel
    {
        private static readonly object RegistryLock = new();
        private static readonly Dictionary<string, LibraryRealtimeChannel> Channels = new(StringComparer.Ordinal);

        private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
        private readonly object _refLock = new();

        public string ChannelName { get; }
        public RealtimeChannel? Channel { get; private set; }
        public RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? Broadcast { get; private set; }
        public RealtimePresence<SeatPresencePayload>? Presence { get; private set; }
        public bool IsSubscribed => Channel != null && Channel.IsJoined;

        /// <summary>Phát khi channel tự kết nối lại thành công sau khi từng bị ngắt.</summary>
        public event Action? OnResubscribed;

        /// <summary>Phát khi channel chuyển sang trạng thái Closed hoặc Errored sau khi đã từng tham gia.</summary>
        public event Action? OnDisconnected;

        private IRealtimeClient<RealtimeSocket, RealtimeChannel>? _realtimeClient;
        private int _refCount;
        private volatile bool _hasJoinedOnce;
        private volatile bool _wasDisconnectedAfterJoin;
        private IRealtimeChannel.StateChangedHandler? _stateHandler;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            List<LibraryRealtimeChannel> snapshot;
            lock (RegistryLock)
            {
                snapshot = new List<LibraryRealtimeChannel>(Channels.Values);
                Channels.Clear();
            }

            for (int i = 0; i < snapshot.Count; i++)
                snapshot[i].ReleaseAllOnReset();
        }

        private LibraryRealtimeChannel(string channelName)
        {
            ChannelName = channelName;
        }

        public static LibraryRealtimeChannel GetOrCreate(string channelName)
        {
            if (string.IsNullOrWhiteSpace(channelName))
                throw new ArgumentException("Channel name must not be empty.", nameof(channelName));

            string key = channelName.Trim();
            lock (RegistryLock)
            {
                if (!Channels.TryGetValue(key, out LibraryRealtimeChannel? instance))
                {
                    instance = new LibraryRealtimeChannel(key);
                    Channels[key] = instance;
                }
                return instance;
            }
        }

        /// <summary>
        /// Mượn channel chung. Nếu chưa subscribe thì đăng ký cả Broadcast + Presence rồi mới Subscribe.
        /// </summary>
        public Task<LibraryRealtimeChannel> AcquireAsync(
            Supabase.Client client,
            string? presenceKey = null,
            CancellationToken ct = default)
        {
            if (client is null)
                throw new ArgumentNullException(nameof(client));

            string resolvedKey = !string.IsNullOrWhiteSpace(presenceKey)
                ? presenceKey.Trim()
                : client.Auth?.CurrentUser?.Id ?? Guid.NewGuid().ToString("N");

            return AcquireWithRealtimeAsync(client.Realtime, resolvedKey, ct);
        }

        public async Task<LibraryRealtimeChannel> AcquireWithRealtimeAsync(
            IRealtimeClient<RealtimeSocket, RealtimeChannel> realtimeClient,
            string? presenceKey = null,
            CancellationToken ct = default)
        {
            if (realtimeClient is null)
                throw new ArgumentNullException(nameof(realtimeClient));

            await _lifecycleLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                ct.ThrowIfCancellationRequested();

                if (Channel == null || Channel.IsClosed || !ReferenceEquals(_realtimeClient, realtimeClient))
                {
                    if (Channel != null)
                        CleanupChannelLocked();

                    string resolvedKey = !string.IsNullOrWhiteSpace(presenceKey)
                        ? presenceKey.Trim()
                        : Guid.NewGuid().ToString("N");

                    _realtimeClient = realtimeClient;
                    Channel = realtimeClient.Channel(ChannelName);
                    Broadcast = Channel.Register<BaseBroadcast<ChatBroadcastPayload>>(
                        broadcastSelf: true,
                        broadcastAck: false);
                    Presence = Channel.Register<SeatPresencePayload>(resolvedKey);

                    _hasJoinedOnce = false;
                    _wasDisconnectedAfterJoin = false;
                    _stateHandler = HandleChannelStateChanged;
                    Channel.AddStateChangedHandler(_stateHandler);

                    await Channel.Subscribe().ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    _hasJoinedOnce = true;

                    Debug.Log($"[LibraryRealtimeChannel] Subscribed shared channel '{ChannelName}' (presenceKey={resolvedKey}).");
                }
                else if (!Channel.IsJoined && !Channel.IsJoining)
                {
                    await Channel.Subscribe().ConfigureAwait(false);
                    ct.ThrowIfCancellationRequested();
                    _hasJoinedOnce = true;
                }

                lock (_refLock)
                {
                    _refCount++;
                }
                return this;
            }
            catch
            {
                CleanupIfUnreferencedLocked();
                throw;
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        /// <summary>
        /// Trả lại một tham chiếu mượn channel (không block main thread nếu AcquireAsync đang chạy).
        /// Chỉ <c>Unsubscribe()</c> khi không còn bên nào giữ.
        /// </summary>
        public void Release()
        {
            bool shouldCleanup;
            lock (_refLock)
            {
                if (_refCount > 0)
                    _refCount--;
                shouldCleanup = _refCount == 0;
            }

            if (!shouldCleanup)
                return;

            // Never block caller thread (e.g. Unity main thread) waiting for an in-flight Subscribe().
            if (_lifecycleLock.Wait(0))
            {
                try
                {
                    CleanupIfUnreferencedLocked();
                }
                finally
                {
                    _lifecycleLock.Release();
                }
            }
            else
            {
                _ = ReleaseDeferredAsync();
            }
        }

        /// <summary>
        /// Trả lại một tham chiếu mượn channel bất đồng bộ.
        /// </summary>
        public async Task ReleaseAsync()
        {
            bool shouldCleanup;
            lock (_refLock)
            {
                if (_refCount > 0)
                    _refCount--;
                shouldCleanup = _refCount == 0;
            }

            if (!shouldCleanup)
                return;

            await _lifecycleLock.WaitAsync().ConfigureAwait(false);
            try
            {
                CleanupIfUnreferencedLocked();
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        private async Task ReleaseDeferredAsync()
        {
            try
            {
                await _lifecycleLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    CleanupIfUnreferencedLocked();
                }
                finally
                {
                    _lifecycleLock.Release();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LibraryRealtimeChannel] Deferred release warning '{ChannelName}': {ex.Message}");
            }
        }

        private void ReleaseAllOnReset()
        {
            lock (_refLock)
            {
                _refCount = 0;
            }

            if (_lifecycleLock.Wait(0))
            {
                try
                {
                    CleanupChannelLocked();
                }
                finally
                {
                    _lifecycleLock.Release();
                }
            }
            else
            {
                _ = ReleaseDeferredAsync();
            }
        }

        private void CleanupIfUnreferencedLocked()
        {
            bool unreferenced;
            lock (_refLock)
            {
                unreferenced = _refCount == 0;
            }

            if (unreferenced)
                CleanupChannelLocked();
        }

        private void HandleChannelStateChanged(IRealtimeChannel sender, Constants.ChannelState state)
        {
            if (state == Constants.ChannelState.Closed || state == Constants.ChannelState.Errored)
            {
                if (_hasJoinedOnce && !_wasDisconnectedAfterJoin)
                {
                    _wasDisconnectedAfterJoin = true;
                    OnDisconnected?.Invoke();
                }
            }
            else if (state == Constants.ChannelState.Joined)
            {
                if (_wasDisconnectedAfterJoin)
                {
                    _wasDisconnectedAfterJoin = false;
                    Debug.Log($"[LibraryRealtimeChannel] Reconnected to '{ChannelName}', notifying listeners to re-track.");
                    OnResubscribed?.Invoke();
                }
                _hasJoinedOnce = true;
            }
        }

        private void CleanupChannelLocked()
        {
            RealtimeChannel? oldChannel = Channel;
            IRealtimeClient<RealtimeSocket, RealtimeChannel>? oldRealtimeClient = _realtimeClient;
            IRealtimeChannel.StateChangedHandler? oldHandler = _stateHandler;

            try
            {
                if (oldChannel != null && oldHandler != null)
                    oldChannel.RemoveStateChangedHandler(oldHandler);

                if (oldChannel != null)
                {
                    try
                    {
                        oldChannel.Unsubscribe();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[LibraryRealtimeChannel] Error during Unsubscribe '{ChannelName}': {ex.Message}");
                    }

                    if (oldRealtimeClient != null)
                    {
                        try
                        {
                            oldRealtimeClient.Remove(oldChannel);
                        }
                        catch (Exception ex)
                        {
                            Debug.LogWarning($"[LibraryRealtimeChannel] Error during Remove '{ChannelName}': {ex.Message}");
                        }
                    }
                }
            }
            finally
            {
                _stateHandler = null;
                Broadcast = null;
                Presence = null;
                Channel = null;
                _realtimeClient = null;
                _hasJoinedOnce = false;
                _wasDisconnectedAfterJoin = false;
            }
        }
    }
}
