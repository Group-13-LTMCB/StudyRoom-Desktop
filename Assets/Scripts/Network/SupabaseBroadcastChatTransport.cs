#nullable enable
using System;
using System.Text.Json;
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
    /// Production transport: uses Supabase Realtime Broadcast to send/receive
    /// chat messages on a named channel (default "room:library_1").
    ///
    /// Broadcast event name: "new_chat_message"
    /// Payload type:         <see cref="ChatBroadcastPayload"/>
    ///
    /// IMPORTANT:
    /// • Never calls the Postgres database or any RPC.
    /// • Thread-safe: events are raised from the Realtime WebSocket thread;
    ///   Unity consumers must marshal back to the main thread themselves.
    /// </summary>
    public sealed class SupabaseBroadcastChatTransport : IChatTransport
    {
        // ─────────────────────────── Constants ───────────────────────

        private const string BroadcastEvent = "new_chat_message";

        // ─────────────────────────── Dependencies ────────────────────

        /// <summary>
        /// Provides the initialised <see cref="Supabase.Client"/> on demand.
        /// Injected via constructor — no singleton or hard-coded dependency.
        /// </summary>
        private readonly Func<Supabase.Client?> _clientProvider;

        // ─────────────────────────── State ───────────────────────────

        private readonly object _stateLock = new();

        public bool    IsConnected        { get; private set; }
        public string? CurrentChannelName { get; private set; }

        private LibraryRealtimeChannel? _sharedChannel;
        private RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? _broadcast;
        private bool _isConnecting;
        private int  _connectionEpoch;
        private bool _disposed;

        // ─────────────────────────── Events ──────────────────────────

        public event Action<ChatMessage>? OnMessageReceived;
        public event Action<string>?      OnTransportError;
        public event Action<bool>?        OnConnectionStateChanged;

        // ─────────────────────────── ctor ────────────────────────────

        /// <param name="clientProvider">
        /// Factory/accessor that returns the live <see cref="Supabase.Client"/>.
        /// Typical usage:  <c>() => SupabaseManager.Instance?.Client</c>
        /// </param>
        public SupabaseBroadcastChatTransport(Func<Supabase.Client?> clientProvider)
        {
            _clientProvider = clientProvider ?? throw new ArgumentNullException(nameof(clientProvider));
        }

        // ─────────────────────────── IChatTransport ──────────────────

        public async Task ConnectAsync(string roomChannelName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(roomChannelName))
                throw new ArgumentException("Channel name must not be empty.", nameof(roomChannelName));

            int epoch;
            lock (_stateLock)
            {
                if (_disposed)
                    throw new ObjectDisposedException(nameof(SupabaseBroadcastChatTransport));
                if (IsConnected)
                    return;
                if (_isConnecting)
                    throw new InvalidOperationException("[SupabaseBroadcastChatTransport] ConnectAsync is already in progress.");

                _isConnecting = true;
                epoch = _connectionEpoch;
            }

            LibraryRealtimeChannel? acquired = null;
            try
            {
                var client = _clientProvider();
                if (client is null)
                    throw new InvalidOperationException("[SupabaseBroadcastChatTransport] Supabase client is not initialised.");

                ct.ThrowIfCancellationRequested();

                // ── Acquire shared Realtime channel (registers both Broadcast & Presence before Subscribe) ──
                acquired = await LibraryRealtimeChannel
                    .GetOrCreate(roomChannelName)
                    .AcquireAsync(client, ct: ct)
                    .ConfigureAwait(false);

                bool aborted;
                lock (_stateLock)
                {
                    aborted = _disposed || ct.IsCancellationRequested || epoch != _connectionEpoch;
                    if (aborted)
                        _isConnecting = false;
                }

                if (aborted)
                {
                    await acquired.ReleaseAsync().ConfigureAwait(false);
                    acquired = null;
                    ct.ThrowIfCancellationRequested();
                    return;
                }

                RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? broadcast = acquired.Broadcast;
                if (broadcast == null)
                    throw new InvalidOperationException("[SupabaseBroadcastChatTransport] Broadcast was not registered on shared channel.");

                broadcast.AddBroadcastEventHandler(HandleBroadcast);
                acquired.OnResubscribed += HandleChannelResubscribed;
                acquired.OnDisconnected += HandleChannelDisconnected;

                lock (_stateLock)
                {
                    if (_disposed || epoch != _connectionEpoch)
                    {
                        _isConnecting = false;
                        aborted = true;
                    }
                    else
                    {
                        _sharedChannel = acquired;
                        _broadcast = broadcast;
                        CurrentChannelName = roomChannelName;
                        IsConnected = true;
                        _isConnecting = false;
                    }
                }

                if (aborted)
                {
                    broadcast.RemoveBroadcastEventHandler(HandleBroadcast);
                    acquired.OnResubscribed -= HandleChannelResubscribed;
                    acquired.OnDisconnected -= HandleChannelDisconnected;
                    await acquired.ReleaseAsync().ConfigureAwait(false);
                    acquired = null;
                    return;
                }

                acquired = null;
                Debug.Log($"[SupabaseBroadcastChatTransport] Joined shared channel: {roomChannelName}");
            }
            catch
            {
                lock (_stateLock)
                {
                    _isConnecting = false;
                }

                if (acquired != null)
                {
                    try
                    {
                        await acquired.ReleaseAsync().ConfigureAwait(false);
                    }
                    catch (Exception releaseEx)
                    {
                        Debug.LogWarning($"[SupabaseBroadcastChatTransport] Release after failed ConnectAsync: {releaseEx.Message}");
                    }
                }

                throw;
            }
        }

        public async Task SendMessageAsync(ChatMessage message, CancellationToken ct = default)
        {
            RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? broadcast;
            lock (_stateLock)
            {
                if (!IsConnected || _sharedChannel is null || _broadcast is null || _disposed)
                    throw new InvalidOperationException("[SupabaseBroadcastChatTransport] Not connected. Call ConnectAsync first.");
                broadcast = _broadcast;
            }

            if (message is null) throw new ArgumentNullException(nameof(message));

            ct.ThrowIfCancellationRequested();

            var payload = ChatBroadcastPayload.FromChatMessage(message);
            var envelope = new BaseBroadcast<ChatBroadcastPayload>
            {
                Event = BroadcastEvent,
                Payload = payload
            };

            bool sent = await broadcast.Send(BroadcastEvent, envelope).ConfigureAwait(false);
            if (!sent)
            {
                string err = $"[SupabaseBroadcastChatTransport] Broadcast send returned false for message {message.MessageId}.";
                Debug.LogWarning(err);
                OnTransportError?.Invoke(err);
                throw new InvalidOperationException(err);
            }

            Debug.Log($"[SupabaseBroadcastChatTransport] Broadcast sent → {message.FormatDisplayLine()}");
        }

        public async Task DisconnectAsync()
        {
            RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? broadcast;
            LibraryRealtimeChannel? shared;

            lock (_stateLock)
            {
                _connectionEpoch++;
                broadcast = _broadcast;
                shared = _sharedChannel;
                _broadcast = null;
                _sharedChannel = null;
                IsConnected = false;
                CurrentChannelName = null;
            }

            if (broadcast == null && shared == null)
                return;

            try
            {
                broadcast?.RemoveBroadcastEventHandler(HandleBroadcast);
                if (shared != null)
                {
                    shared.OnResubscribed -= HandleChannelResubscribed;
                    shared.OnDisconnected -= HandleChannelDisconnected;
                    await shared.ReleaseAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseBroadcastChatTransport] Error during channel release: {ex.Message}");
            }
            finally
            {
                Debug.Log("[SupabaseBroadcastChatTransport] Disconnected.");
            }
        }

        // ─────────────────────────── IDisposable ─────────────────────

        public void Dispose()
        {
            RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? broadcast;
            LibraryRealtimeChannel? shared;

            lock (_stateLock)
            {
                if (_disposed) return;
                _disposed = true;
                _connectionEpoch++;

                broadcast = _broadcast;
                shared = _sharedChannel;
                _broadcast = null;
                _sharedChannel = null;
                IsConnected = false;
                CurrentChannelName = null;
            }

            try
            {
                broadcast?.RemoveBroadcastEventHandler(HandleBroadcast);
                if (shared != null)
                {
                    shared.OnResubscribed -= HandleChannelResubscribed;
                    shared.OnDisconnected -= HandleChannelDisconnected;
                    shared.Release();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseBroadcastChatTransport] Dispose cleanup error: {ex.Message}");
            }

            OnMessageReceived = null;
            OnTransportError  = null;
            OnConnectionStateChanged = null;
        }

        private void HandleChannelResubscribed()
        {
            if (!_disposed)
                OnConnectionStateChanged?.Invoke(true);
        }

        private void HandleChannelDisconnected()
        {
            if (!_disposed)
                OnConnectionStateChanged?.Invoke(false);
        }

        // ─────────────────────────── Broadcast handler ───────────────

        private void HandleBroadcast(IRealtimeBroadcast sender, BaseBroadcast? broadcast)
        {
            RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? localBroadcast = _broadcast;
            if (_disposed || localBroadcast == null)
                return;

            try
            {
                BaseBroadcast<ChatBroadcastPayload>? currentTyped = localBroadcast.Current();
                BaseBroadcast? effective = broadcast ?? currentTyped;
                if (effective is null) return;

                string? ev = !string.IsNullOrEmpty(effective.Event) ? effective.Event : currentTyped?.Event;
                if (!string.IsNullOrEmpty(ev)
                    && !string.Equals(ev, BroadcastEvent, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(ev, "broadcast", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                ChatBroadcastPayload? payload = null;

                if (effective is BaseBroadcast<ChatBroadcastPayload> typed && typed.Payload != null)
                {
                    payload = typed.Payload;
                }
                else if (currentTyped?.Payload != null)
                {
                    payload = currentTyped.Payload;
                }
                else if (effective.Payload != null)
                {
                    string json = JsonSerializer.Serialize(effective.Payload);
                    using JsonDocument doc = JsonDocument.Parse(json);
                    JsonElement root = doc.RootElement;

                    if (root.ValueKind == JsonValueKind.Object
                        && root.TryGetProperty("payload", out JsonElement nestedPayload)
                        && nestedPayload.ValueKind == JsonValueKind.Object)
                    {
                        if (root.TryGetProperty("event", out JsonElement nestedEv)
                            && nestedEv.ValueKind == JsonValueKind.String
                            && !string.Equals(nestedEv.GetString(), BroadcastEvent, StringComparison.OrdinalIgnoreCase))
                        {
                            return;
                        }
                        payload = JsonSerializer.Deserialize<ChatBroadcastPayload>(nestedPayload.GetRawText());
                    }
                    else
                    {
                        payload = JsonSerializer.Deserialize<ChatBroadcastPayload>(json);
                    }
                }

                if (payload is null || string.IsNullOrWhiteSpace(payload.Content))
                    return;

                long nowUtc  = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var  message = payload.ToChatMessage(fallbackUtcSeconds: nowUtc);

                OnMessageReceived?.Invoke(message);
            }
            catch (JsonException jsonEx)
            {
                string err = $"[SupabaseBroadcastChatTransport] Malformed broadcast payload (skipped): {jsonEx.Message}";
                Debug.LogWarning(err);
                OnTransportError?.Invoke(err);
            }
            catch (Exception ex)
            {
                string err = $"[SupabaseBroadcastChatTransport] Unexpected error in broadcast handler: {ex.Message}";
                Debug.LogError(err);
                OnTransportError?.Invoke(err);
            }
        }
    }
}
