#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;

namespace CozyFocus.Network
{
    /// <summary>
    /// Abstraction layer for sending/receiving chat messages over any transport.
    /// Implementations: MockChatTransport (offline), SupabaseBroadcastChatTransport (online).
    /// </summary>
    public interface IChatTransport : IDisposable
    {
        // ─────────────────────────── State ───────────────────────────

        /// <summary>True when the transport is connected and ready to exchange messages.</summary>
        bool IsConnected { get; }

        /// <summary>The channel name that was passed to ConnectAsync, or null if not connected.</summary>
        string? CurrentChannelName { get; }

        // ─────────────────────────── Events ──────────────────────────

        /// <summary>
        /// Raised on the calling thread (or thread-pool) whenever a valid message arrives.
        /// Consumers must marshal to the Unity main thread when needed.
        /// </summary>
        event Action<ChatMessage>? OnMessageReceived;

        /// <summary>
        /// Raised when a non-fatal transport error occurs (parse failure, dropped packet, etc.).
        /// The string carries a human-readable description.
        /// </summary>
        event Action<string>? OnTransportError;

        // ────────────────────────── Operations ───────────────────────

        /// <summary>
        /// Connect to (or join) the given Realtime channel and start listening for messages.
        /// Calling this while already connected is a no-op (returns immediately).
        /// </summary>
        /// <param name="roomChannelName">Channel name, e.g. "room:library_1".</param>
        /// <param name="ct">Token to cancel the connection attempt.</param>
        Task ConnectAsync(string roomChannelName, CancellationToken ct = default);

        /// <summary>
        /// Broadcast <paramref name="message"/> to all subscribers on the current channel.
        /// Throws <see cref="InvalidOperationException"/> if not connected.
        /// </summary>
        Task SendMessageAsync(ChatMessage message, CancellationToken ct = default);

        /// <summary>
        /// Leave the channel and clean up realtime subscriptions.
        /// Safe to call multiple times (idempotent).
        /// </summary>
        Task DisconnectAsync();
    }
}
