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

        public string ChannelName { get; }
        public RealtimeChannel? Channel { get; private set; }
        public RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? Broadcast { get; private set; }
        public RealtimePresence<SeatPresencePayload>? Presence { get; private set; }
        public bool IsSubscribed => Channel != null && Channel.IsJoined;

        /// <summary>Phát khi channel tự kết nối lại thành công sau khi từng bị ngắt.</summary>
        public event Action? OnResubscribed;

        private int _refCount;
        private bool _hasJoinedOnce;
        private bool _wasDisconnectedAfterJoin;
        private IRealtimeChannel.StateChangedHandler? _stateHandler;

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
        public async Task<LibraryRealtimeChannel> AcquireAsync(
            Supabase.Client client,
            string? presenceKey = null,
            CancellationToken ct = default)
        {
            if (client is null)
                throw new ArgumentNullException(nameof(client));

            await _lifecycleLock.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();

                if (Channel == null || Channel.IsClosed)
                {
                    string resolvedKey = !string.IsNullOrWhiteSpace(presenceKey)
                        ? presenceKey.Trim()
                        : client.Auth?.CurrentUser?.Id ?? Guid.NewGuid().ToString("N");

                    Channel = client.Realtime.Channel(ChannelName);
                    Broadcast = Channel.Register<BaseBroadcast<ChatBroadcastPayload>>(
                        broadcastSelf: true,
                        broadcastAck: false);
                    Presence = Channel.Register<SeatPresencePayload>(resolvedKey);

                    _hasJoinedOnce = false;
                    _wasDisconnectedAfterJoin = false;
                    _stateHandler = HandleChannelStateChanged;
                    Channel.AddStateChangedHandler(_stateHandler);

                    await Channel.Subscribe();
                    _hasJoinedOnce = true;

                    Debug.Log($"[LibraryRealtimeChannel] Subscribed shared channel '{ChannelName}' (presenceKey={resolvedKey}).");
                }
                else if (!Channel.IsJoined && !Channel.IsJoining)
                {
                    await Channel.Subscribe();
                    _hasJoinedOnce = true;
                }

                _refCount++;
                return this;
            }
            catch
            {
                if (_refCount == 0)
                    CleanupChannelLocked();
                throw;
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        /// <summary>
        /// Trả lại một tham chiếu mượn channel. Chỉ <c>Unsubscribe()</c> khi không còn bên nào giữ.
        /// </summary>
        public void Release()
        {
            _lifecycleLock.Wait();
            try
            {
                if (_refCount > 0)
                    _refCount--;

                if (_refCount == 0)
                {
                    CleanupChannelLocked();
                    lock (RegistryLock)
                    {
                        Channels.Remove(ChannelName);
                    }
                }
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }

        private void HandleChannelStateChanged(IRealtimeChannel sender, Constants.ChannelState state)
        {
            if (state == Constants.ChannelState.Closed || state == Constants.ChannelState.Errored)
            {
                if (_hasJoinedOnce)
                    _wasDisconnectedAfterJoin = true;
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
            try
            {
                if (Channel != null && _stateHandler != null)
                    Channel.RemoveStateChangedHandler(_stateHandler);

                Channel?.Unsubscribe();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LibraryRealtimeChannel] Error during Unsubscribe '{ChannelName}': {ex.Message}");
            }
            finally
            {
                _stateHandler = null;
                Broadcast = null;
                Presence = null;
                Channel = null;
                _hasJoinedOnce = false;
                _wasDisconnectedAfterJoin = false;
            }
        }
    }
}
