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

        public bool    IsConnected        { get; private set; }
        public string? CurrentChannelName { get; private set; }

        private LibraryRealtimeChannel? _sharedChannel;
        private RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>>? _broadcast;
        private bool _disposed;

        // ─────────────────────────── Events ──────────────────────────

        public event Action<ChatMessage>? OnMessageReceived;
        public event Action<string>?      OnTransportError;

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
            if (IsConnected) return;

            if (string.IsNullOrWhiteSpace(roomChannelName))
                throw new ArgumentException("Channel name must not be empty.", nameof(roomChannelName));

            var client = _clientProvider();
            if (client is null)
                throw new InvalidOperationException("[SupabaseBroadcastChatTransport] Supabase client is not initialised.");

            ct.ThrowIfCancellationRequested();

            // ── Acquire shared Realtime channel (registers both Broadcast & Presence before Subscribe) ──
            _sharedChannel = await LibraryRealtimeChannel
                .GetOrCreate(roomChannelName)
                .AcquireAsync(client, ct: ct);

            _broadcast = _sharedChannel.Broadcast
                ?? throw new InvalidOperationException("[SupabaseBroadcastChatTransport] Broadcast was not registered on shared channel.");
            _broadcast.AddBroadcastEventHandler(HandleBroadcast);

            CurrentChannelName = roomChannelName;
            IsConnected        = true;

            Debug.Log($"[SupabaseBroadcastChatTransport] Joined shared channel: {roomChannelName}");
        }

        public async Task SendMessageAsync(ChatMessage message, CancellationToken ct = default)
        {
            if (!IsConnected || _sharedChannel is null || _broadcast is null)
                throw new InvalidOperationException("[SupabaseBroadcastChatTransport] Not connected. Call ConnectAsync first.");

            if (message is null) throw new ArgumentNullException(nameof(message));

            ct.ThrowIfCancellationRequested();

            var payload = ChatBroadcastPayload.FromChatMessage(message);
            await _broadcast.Send(BroadcastEvent, payload);

            Debug.Log($"[SupabaseBroadcastChatTransport] Broadcast sent → {message.FormatDisplayLine()}");
        }

        public Task DisconnectAsync()
        {
            if (!IsConnected || _sharedChannel is null) return Task.CompletedTask;

            try
            {
                _broadcast?.RemoveBroadcastEventHandler(HandleBroadcast);
                _sharedChannel.Release();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupabaseBroadcastChatTransport] Error during channel release: {ex.Message}");
            }
            finally
            {
                _broadcast          = null;
                _sharedChannel      = null;
                IsConnected        = false;
                CurrentChannelName = null;
                Debug.Log("[SupabaseBroadcastChatTransport] Disconnected.");
            }

            return Task.CompletedTask;
        }

        // ─────────────────────────── IDisposable ─────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (IsConnected)
            {
                // Best-effort synchronous cleanup; can't await in Dispose.
                try
                {
                    _broadcast?.RemoveBroadcastEventHandler(HandleBroadcast);
                    _sharedChannel?.Release();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SupabaseBroadcastChatTransport] Dispose cleanup error: {ex.Message}");
                }
            }

            _broadcast          = null;
            _sharedChannel      = null;
            IsConnected        = false;
            CurrentChannelName = null;
            OnMessageReceived  = null;
            OnTransportError   = null;
        }

        // ─────────────────────────── Broadcast handler ───────────────

        private void HandleBroadcast(IRealtimeBroadcast sender, BaseBroadcast? broadcast)
        {
            try
            {
                BaseBroadcast<ChatBroadcastPayload>? currentTyped = _broadcast?.Current();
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
