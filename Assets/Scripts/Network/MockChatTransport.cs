#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;
using UnityEngine;

namespace CozyFocus.Network
{
    /// <summary>
    /// 100 % offline transport for Editor play-mode and unit tests.
    /// No network calls are ever made.
    /// </summary>
    public sealed class MockChatTransport : IChatTransport
    {
        // ─────────────────────────── Config ──────────────────────────

        /// <summary>
        /// When true, every message sent via SendMessageAsync is echoed back
        /// immediately through OnMessageReceived (simulates self-reception).
        /// </summary>
        public bool SimulateSelfEcho { get; set; }

        // ─────────────────────────── State ───────────────────────────

        public bool IsConnected { get; private set; }
        public string? CurrentChannelName { get; private set; }

        // ─────────────────────────── Events ──────────────────────────

        public event Action<ChatMessage>? OnMessageReceived;
        public event Action<string>?      OnTransportError;

        // ─────────────────────────── ctor ────────────────────────────

        /// <param name="simulateSelfEcho">Echo sent messages back as incoming (default true).</param>
        public MockChatTransport(bool simulateSelfEcho = true)
        {
            SimulateSelfEcho = simulateSelfEcho;
        }

        // ─────────────────────────── IChatTransport ──────────────────

        public Task ConnectAsync(string roomChannelName, CancellationToken ct = default)
        {
            if (IsConnected) return Task.CompletedTask;

            if (string.IsNullOrWhiteSpace(roomChannelName))
                throw new ArgumentException("Channel name must not be empty.", nameof(roomChannelName));

            CurrentChannelName = roomChannelName;
            IsConnected        = true;
            Debug.Log($"[MockChatTransport] Connected (offline) to channel: {roomChannelName}");
            return Task.CompletedTask;
        }

        public Task SendMessageAsync(ChatMessage message, CancellationToken ct = default)
        {
            if (!IsConnected)
                throw new InvalidOperationException("[MockChatTransport] Not connected. Call ConnectAsync first.");

            if (message is null) throw new ArgumentNullException(nameof(message));

            Debug.Log($"[MockChatTransport] Send → {message.FormatDisplayLine()}");

            if (SimulateSelfEcho)
                RaiseMessageReceived(message);

            return Task.CompletedTask;
        }

        public Task DisconnectAsync()
        {
            if (!IsConnected) return Task.CompletedTask;

            IsConnected        = false;
            CurrentChannelName = null;
            Debug.Log("[MockChatTransport] Disconnected.");
            return Task.CompletedTask;
        }

        // ─────────────────────────── Test helpers ────────────────────

        /// <summary>
        /// Inject a fake incoming message from another user.
        /// Useful from integration tests or Editor debug buttons.
        /// </summary>
        /// <param name="studentName">Display name of the simulated sender.</param>
        /// <param name="content">Message body.</param>
        public void SimulateIncomingMessage(string studentName, string content)
        {
            if (!IsConnected)
            {
                Debug.LogWarning("[MockChatTransport] SimulateIncomingMessage called while disconnected; ignoring.");
                return;
            }

            var msg = new ChatMessage(
                messageId:           Guid.NewGuid().ToString("N"),
                senderId:            Guid.NewGuid().ToString("N"),
                studentName:         studentName ?? "Sinh viên",
                content:             content     ?? string.Empty,
                createdAtUtcSeconds: DateTimeOffset.UtcNow.ToUnixTimeSeconds());

            Debug.Log($"[MockChatTransport] Simulated incoming → {msg.FormatDisplayLine()}");
            RaiseMessageReceived(msg);
        }

        // ─────────────────────────── IDisposable ─────────────────────

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            // Fire-and-forget disconnect on dispose
            if (IsConnected)
            {
                IsConnected        = false;
                CurrentChannelName = null;
            }

            OnMessageReceived = null;
            OnTransportError  = null;
        }

        // ─────────────────────────── Internals ───────────────────────

        private void RaiseMessageReceived(ChatMessage msg) => OnMessageReceived?.Invoke(msg);

        // Allow external callers (e.g. subclasses in tests) to surface errors
        internal void RaiseTransportError(string description) => OnTransportError?.Invoke(description);
    }
}
