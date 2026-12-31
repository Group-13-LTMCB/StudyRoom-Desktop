#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Core;
using CozyFocus.Models;
using CozyFocus.Network;
using UnityEngine;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    // ══════════════════════════════════════════════════════════════════════════
    //  LibraryChatController
    //  MonoBehaviour nối EphemeralChatStore + IChatTransport + UI Toolkit.
    //
    //  Luồng chính:
    //    OnEnable  → Khởi tạo Store / Transport → ConnectAsync → đăng ký sự kiện UI
    //    Update()  → Rút ConcurrentQueue → TryAddMessage → tạo Label → auto-scroll
    //               → Mỗi 1 giây: PurgeExpiredMessages → RemoveFromHierarchy
    //    OnDisable → Huỷ event, DisconnectAsync, Clear RAM
    //    OnDestroy → Dispose transport, Dispose CancellationTokenSource
    // ══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Controller kết nối <see cref="EphemeralChatStore"/>, <see cref="IChatTransport"/>,
    /// và UI Toolkit (LibraryChat.uxml) thành một widget chat hoàn chỉnh.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class LibraryChatController : MonoBehaviour
    {
        // ── Inspector Fields ────────────────────────────────────────────────

        [Header("Mode")]
        [Tooltip("Bật để chạy độc lập không cần Library Scene hay FocusSessionManager.")]
        [SerializeField] private bool _standaloneTestMode = false;

        [Tooltip("Dùng MockChatTransport (offline) thay vì Supabase Broadcast.")]
        [SerializeField] private bool _useMockTransport = false;

        [Header("Chat Config")]
        [Tooltip("Tên kênh Realtime mặc định.")]
        [SerializeField] private string _defaultRoomChannel = "room:library_1";

        [Tooltip("TTL tin nhắn tính bằng giây (mặc định 600 = 10 phút).")]
        [SerializeField] private int _messageTtlSeconds = 600;

        [Tooltip("Thời gian cooldown tối thiểu giữa hai lần gửi (giây).")]
        [SerializeField] private float _sendCooldownSeconds = 0.8f;

        [Header("Standalone Test")]
        [Tooltip("Tên hiển thị khi chạy Standalone Test Mode.")]
        [SerializeField] private string _standaloneStudentName = "SV Test";

        // ── UXML name constants ─────────────────────────────────────────────

        private const string NameChatScreenRoot  = "chat-screen-root";
        private const string NameChatPanel       = "chat-panel";
        private const string NameChatBody        = "chat-body";
        private const string NameChatToggleBtn   = "chat-toggle-btn";
        private const string NameChatRosterBtn   = "chat-roster-btn";
        private const string NameChatIcon        = "chat-icon";
        private const string NameChatChevron     = "chat-chevron";
        private const string NameUnreadBadge     = "chat-unread-badge";
        private const string NameMessageList     = "chat-message-list";
        private const string NameInputField      = "chat-input-field";
        private const string NameSendBtn         = "chat-send-btn";
        private const string NameStatusDot       = "chat-status-dot";
        private const string NameStatusLabel     = "chat-status-label";
        private const string NameCharCount       = "chat-char-count";

        private const string ClassBodyOpen       = "chat-body--open";
        private const string ClassBodyClosed     = "chat-body--closed";
        private const string ClassUnreadHidden   = "chat-unread-badge--hidden";
        private const string ClassMsgRow         = "chat-message-row";
        private const string ClassMsgLabel       = "chat-message-label";
        private const string ClassMsgRowFailed   = "chat-message-row--failed";
        private const string ClassMsgLabelFailed = "chat-message-label--failed";
        private const string ClassStatusLive     = "chat-status-dot--live";
        private const string ClassStatusMock     = "chat-status-dot--mock";
        private const string ClassStatusError    = "chat-status-dot--error";
        private const string ClassCharWarn       = "chat-char-count--warn";

        private const int    MaxMessageLength    = 200;
        private const string InputPlaceholderText = "Hãy chia sẻ những câu chuyện thú vị của bạn";
        private const long   CloseHideDelayMs     = 230;

        private enum StatusKind
        {
            Live,
            Mock,
            Error
        }

        // ── Runtime State ───────────────────────────────────────────────────

        private ILibraryChatContextProvider? _context;
        private EphemeralChatStore?          _store;
        private IChatTransport?              _transport;

        // Thread-safe incoming message queue (producer: WebSocket thread, consumer: Update)
        private readonly ConcurrentQueue<ChatMessage> _incomingQueue = new();
        private readonly ConcurrentQueue<string> _failedSendMessageIds = new();

        // Map MessageId → VisualElement row để xóa đúng phần tử khi purge
        private readonly Dictionary<string, VisualElement> _messageElements = new();

        private CancellationTokenSource? _cts;
        private int _connectGeneration;
        private Func<bool, IChatTransport>? _transportFactory;
        private LibraryPresenceManager? _subscribedPresenceManager;
        private bool _isRoomFullLocked;

        // ── UI references ───────────────────────────────────────────────────

        private VisualElement? _chatScreenRoot;
        private VisualElement? _chatPanel;
        private VisualElement? _chatBody;
        private Button?        _toggleBtn;
        private Button?        _rosterBtn;
        private VisualElement? _chatIcon;
        private VisualElement? _chatChevron;
        private Label?         _unreadBadge;
        private ScrollView?    _messageList;
        private TextField?     _inputField;
        private Button?        _sendBtn;
        private VisualElement? _statusDot;
        private Label?         _statusLabel;
        private Label?         _charCountLabel;

        private IVisualElementScheduledItem? _openBodySchedule;
        private IVisualElementScheduledItem? _hideBodySchedule;
        private readonly UIButtonClickSoundBinder _clickSoundBinder = new();

        private bool  _isPanelExpanded   = false;   // mặc định thu gọn khi Start
        private int   _unreadCount        = 0;
        private float _lastSendTime       = -999f;
        private float _nextPurgeTime      = 0f;

        public bool IsStandaloneTestMode => _standaloneTestMode;

        // ── Unity Lifecycle ─────────────────────────────────────────────────

        private void OnEnable()
        {
            InitContext();

            if (!ShouldActivate())
            {
                SetRootVisible(false);
                enabled = false;
                return;
            }

            _isRoomFullLocked = false;
            SetRootVisible(true);
            InitStore();
            _nextPurgeTime = Time.unscaledTime + 1f;
            BindUI();

            LibraryPresenceManager.OnInstanceReady -= HandlePresenceManagerReady;
            LibraryPresenceManager.OnInstanceReady += HandlePresenceManagerReady;
            BindPresenceManager(LibraryPresenceManager.Instance);
            FocusTimerController.OnZenModeChanged -= HandleZenModeChanged;
            FocusTimerController.OnZenModeChanged += HandleZenModeChanged;

            if (_subscribedPresenceManager != null && _subscribedPresenceManager.IsRoomFullBlocked)
                HandleRoomFull();
            else
                _ = ConnectTransportAsync();
        }

        private void Update()
        {
            DrainIncomingQueue();
            DrainFailedSends();

            // Mỗi 1 giây: dọn tin hết hạn
            if (Time.unscaledTime >= _nextPurgeTime)
            {
                _nextPurgeTime = Time.unscaledTime + 1f;
                PurgeExpiredFromUI();
            }
        }

        private void OnDisable()
        {
            FocusTimerController.OnZenModeChanged -= HandleZenModeChanged;
            LibraryPresenceManager.OnInstanceReady -= HandlePresenceManagerReady;
            UnbindPresenceManager();

            ++_connectGeneration;
            SetRootVisible(false);
            UnbindUI();

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            IChatTransport? transportToClose = _transport;
            _transport = null;
            _ = DisconnectAndDisposeTransportAsync(transportToClose);

            _store?.Clear();
            _messageElements.Clear();
            _messageList?.Clear();
            while (_incomingQueue.TryDequeue(out _)) { }
            while (_failedSendMessageIds.TryDequeue(out _)) { }
        }

        private void HandlePresenceManagerReady(LibraryPresenceManager manager)
        {
            BindPresenceManager(manager);
            if (_subscribedPresenceManager != null && _subscribedPresenceManager.IsRoomFullBlocked)
                HandleRoomFull();
        }

        private void BindPresenceManager(LibraryPresenceManager? manager)
        {
            if (manager == null || _subscribedPresenceManager == manager)
                return;

            UnbindPresenceManager();
            _subscribedPresenceManager = manager;
            _subscribedPresenceManager.OnRoomFull += HandleRoomFull;
        }

        private void UnbindPresenceManager()
        {
            if (_subscribedPresenceManager == null)
                return;

            _subscribedPresenceManager.OnRoomFull -= HandleRoomFull;
            _subscribedPresenceManager = null;
        }

        private void HandleRoomFull()
        {
            _isRoomFullLocked = true;
            ++_connectGeneration;
            _cts?.Cancel();

            IChatTransport? transportToClose = _transport;
            _transport = null;
            _ = DisconnectAndDisposeTransportAsync(transportToClose);

            SetPanelCollapsed(true);
            _inputField?.SetEnabled(false);
            _sendBtn?.SetEnabled(false);
            SetConnectionStatus("Phòng đã đầy (20/20)", StatusKind.Error);
        }

        private void HandleZenModeChanged(bool zenEnabled)
        {
            if (zenEnabled)
            {
                SetPanelCollapsed(true);
                SetRootVisible(false);
            }
            else if (ShouldActivate())
            {
                SetRootVisible(true);
            }
        }

        private void OnDestroy()
        {
            ++_connectGeneration;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            if (_transport != null)
            {
                _transport.OnMessageReceived -= OnMessageReceived;
                _transport.OnTransportError  -= OnTransportError;
                _transport.Dispose();
                _transport = null;
            }
        }

        // ── Context / Activation ────────────────────────────────────────────

        private void InitContext()
        {
            if (_standaloneTestMode)
            {
                // Tìm StandaloneLibraryChatContextProvider trên cùng GameObject hoặc tạo mới
                var existing = GetComponent<StandaloneLibraryChatContextProvider>();
                if (existing == null)
                {
                    existing = gameObject.AddComponent<StandaloneLibraryChatContextProvider>();
                    existing.Configure(_defaultRoomChannel, _standaloneStudentName);
                }
                _context = existing;
            }
            else
            {
                _context = GetComponent<RuntimeLibraryChatContextProvider>()
                        ?? gameObject.AddComponent<RuntimeLibraryChatContextProvider>();
            }
        }

        private bool ShouldActivate()
        {
            if (_context == null) return false;
            return _standaloneTestMode || _context.IsInLibraryScene;
        }

        // ── Store ────────────────────────────────────────────────────────────

        /// <summary>
        /// Gọi khi sinh viên chuyển sang Tầng/Phòng học nhóm khác ngay trong LibraryRoom:
        /// Xóa lịch sử chat phòng cũ trên RAM và kết nối lại sang kênh phòng mới.
        /// </summary>
        public void ReconnectToCurrentRoomChannel()
        {
            if (!isActiveAndEnabled) return;

            _store?.Clear();
            _messageElements.Clear();
            _messageList?.Clear();
            while (_incomingQueue.TryDequeue(out _)) { }
            _unreadCount = 0;
            if (_unreadBadge != null)
                _unreadBadge.AddToClassList(ClassUnreadHidden);

            _ = ConnectTransportAsync();
        }

        private void InitStore()
        {
            _store = new EphemeralChatStore(
                clock:            SystemClock.Instance,
                ttlSeconds:       Mathf.Max(1, _messageTtlSeconds),
                maxMessages:      100,
                maxContentLength: 200);
        }

        // ── Transport ────────────────────────────────────────────────────────

        private async Task ConnectTransportAsync()
        {
            if (_isRoomFullLocked)
                return;

            SetConnectionStatus("Đang kết nối...", StatusKind.Mock);

            int gen = ++_connectGeneration;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;

            IChatTransport? previous = _transport;
            _transport = null;
            if (previous != null)
                await DisconnectAndDisposeTransportAsync(previous);

            if (ct.IsCancellationRequested || gen != _connectGeneration || this == null || !isActiveAndEnabled)
                return;

            string channel = _context?.RoomChannelName ?? _defaultRoomChannel;
            if (string.IsNullOrWhiteSpace(channel)) channel = _defaultRoomChannel;

            IChatTransport? transport = null;
            try
            {
                bool useMock = _useMockTransport;
                if (!useMock)
                {
                    float waited = 0f;
                    while (SupabaseManager.Instance != null
                        && !SupabaseManager.Instance.IsInitialized
                        && waited < 5f)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (gen != _connectGeneration || this == null || !isActiveAndEnabled)
                            return;
                        await Task.Delay(100, ct);
                        waited += 0.1f;
                    }

                    if (ct.IsCancellationRequested || gen != _connectGeneration || this == null || !isActiveAndEnabled)
                        return;

                    if (SupabaseManager.Instance == null
                        || !SupabaseManager.Instance.IsInitialized
                        || SupabaseManager.Instance.Client == null)
                    {
                        Debug.Log("[LibraryChatController] Chưa có phiên Supabase live — dùng MockChatTransport để test offline.");
                        useMock = true;
                    }
                }

                transport = _transportFactory != null
                    ? _transportFactory(useMock)
                    : (useMock
                        ? new MockChatTransport(simulateSelfEcho: true)
                        : new SupabaseBroadcastChatTransport(
                            () => SupabaseManager.Instance?.Client));

                transport.OnMessageReceived += OnMessageReceived;
                transport.OnTransportError  += OnTransportError;
                _transport = transport;

                await transport.ConnectAsync(channel, ct);

                if (ct.IsCancellationRequested || gen != _connectGeneration || this == null || !isActiveAndEnabled || _isRoomFullLocked)
                {
                    if (_transport == transport) _transport = null;
                    await DisconnectAndDisposeTransportAsync(transport);
                    transport = null;
                    return;
                }

                _inputField?.SetEnabled(true);
                _sendBtn?.SetEnabled(true);
                SetConnectionStatus(useMock ? "Offline (Mock)" : "Trực tuyến", useMock ? StatusKind.Mock : StatusKind.Live);
                Debug.Log($"[LibraryChatController] Connected → {channel}");
            }
            catch (OperationCanceledException)
            {
                if (transport != null)
                {
                    if (_transport == transport) _transport = null;
                    await DisconnectAndDisposeTransportAsync(transport);
                }
                Debug.Log("[LibraryChatController] ConnectAsync cancelled.");
            }
            catch (Exception ex)
            {
                if (transport != null)
                {
                    if (_transport == transport) _transport = null;
                    await DisconnectAndDisposeTransportAsync(transport);
                }
                if (!_isRoomFullLocked)
                    SetConnectionStatus("Mất kết nối chat", StatusKind.Error);
                Debug.LogError($"[LibraryChatController] ConnectAsync failed: {ex.Message}");
            }
        }

        private async Task DisconnectAndDisposeTransportAsync(IChatTransport? transport)
        {
            if (transport == null) return;

            transport.OnMessageReceived -= OnMessageReceived;
            transport.OnTransportError  -= OnTransportError;

            try
            {
                await transport.DisconnectAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LibraryChatController] DisconnectAsync error: {ex.Message}");
            }
            finally
            {
                transport.Dispose();
            }
        }

        // ── Incoming message callback (called on thread-pool thread) ─────────

        /// <summary>
        /// Thread-safe: chỉ đẩy vào ConcurrentQueue — không chạm UI.
        /// Drain thực sự diễn ra trong <see cref="Update"/> trên Main Thread.
        /// </summary>
        private void OnMessageReceived(ChatMessage message)
        {
            _incomingQueue.Enqueue(message);
        }

        private void OnTransportError(string description)
        {
            // Chỉ log — không throw. UI không bị vỡ.
            Debug.LogWarning($"[LibraryChatController] Transport error: {description}");
        }

        // ── Main-thread message drain ────────────────────────────────────────

        private void DrainIncomingQueue()
        {
            if (_store == null || _messageList == null) return;

            bool addedAny = false;

            while (_incomingQueue.TryDequeue(out ChatMessage? raw))
            {
                if (raw == null) continue;

                bool added = _store.TryAddMessage(
                    rawMessage:        raw,
                    sanitizedMessage:  out ChatMessage? sanitized,
                    evictedMessageIds: out List<string> evicted);

                // Xoá UI cho các tin bị evict do vượt maxMessages
                foreach (string evictedId in evicted)
                    RemoveMessageElement(evictedId);

                if (!added || sanitized == null) continue;

                // Tạo Label (enableRichText = false để tránh lỗi UI Toolkit)
                var label = new Label(sanitized.FormatDisplayLine())
                {
                    enableRichText = false
                };
                label.AddToClassList(ClassMsgLabel);

                var row = new VisualElement();
                row.AddToClassList(ClassMsgRow);
                row.Add(label);

                _messageList.contentContainer.Add(row);
                _messageElements[sanitized.MessageId] = row;
                addedAny = true;

                // Hiển thị unread badge nếu panel đang thu gọn
                if (!_isPanelExpanded)
                {
                    _unreadCount++;
                    ShowUnreadBadge(true);
                }
            }

            if (addedAny)
            {
                ScrollToBottom();
                if (IsChatWidgetVisible())
                    AudioManager.Instance?.PlayChatPopSfx();
            }
        }

        private void DrainFailedSends()
        {
            while (_failedSendMessageIds.TryDequeue(out string? messageId))
            {
                if (string.IsNullOrEmpty(messageId)) continue;
                if (!_messageElements.TryGetValue(messageId, out VisualElement? row)) continue;

                row.AddToClassList(ClassMsgRowFailed);
                Label? label = row.Q<Label>();
                if (label != null)
                {
                    label.AddToClassList(ClassMsgLabelFailed);
                    if (label.text != null && !label.text.EndsWith(" (gửi lỗi)", StringComparison.Ordinal))
                        label.text += " (gửi lỗi)";
                }
            }
        }

        private void SetConnectionStatus(string text, StatusKind kind)
        {
            if (_statusLabel != null)
                _statusLabel.text = text;

            if (_statusDot != null)
            {
                _statusDot.EnableInClassList(ClassStatusLive, kind == StatusKind.Live);
                _statusDot.EnableInClassList(ClassStatusMock, kind == StatusKind.Mock);
                _statusDot.EnableInClassList(ClassStatusError, kind == StatusKind.Error);
            }
        }

        private void OnInputValueChanged(ChangeEvent<string> evt)
        {
            UpdateCharCounter(evt.newValue?.Length ?? 0);
        }

        private void UpdateCharCounter(int length)
        {
            if (_charCountLabel == null) return;
            _charCountLabel.text = $"{length}/{MaxMessageLength}";
            _charCountLabel.EnableInClassList(ClassCharWarn, length >= 180);
        }

        private bool IsChatWidgetVisible()
        {
            if (!isActiveAndEnabled) return false;

            var doc = GetComponent<UIDocument>();
            VisualElement? root = doc != null ? doc.rootVisualElement : null;
            if (root == null
                || root.style.display == DisplayStyle.None
                || root.resolvedStyle.display == DisplayStyle.None
                || root.resolvedStyle.visibility != Visibility.Visible)
                return false;

            if (_chatScreenRoot != null
                && (_chatScreenRoot.resolvedStyle.display == DisplayStyle.None
                    || _chatScreenRoot.resolvedStyle.visibility != Visibility.Visible))
                return false;

            return _chatPanel != null
                && _chatPanel.resolvedStyle.display != DisplayStyle.None
                && _chatPanel.resolvedStyle.visibility == Visibility.Visible;
        }

        // ── Purge expired messages ───────────────────────────────────────────

        private void PurgeExpiredFromUI()
        {
            if (_store == null) return;

            IReadOnlyList<string> expired = _store.PurgeExpiredMessages();
            foreach (string id in expired)
                RemoveMessageElement(id);
        }

        private void RemoveMessageElement(string messageId)
        {
            if (_messageElements.TryGetValue(messageId, out VisualElement? el))
            {
                el.RemoveFromHierarchy();
                _messageElements.Remove(messageId);
            }
        }

        // ── UI Binding ───────────────────────────────────────────────────────

        private void SetRootVisible(bool visible)
        {
            var doc = GetComponent<UIDocument>();
            if (doc?.rootVisualElement == null) return;
            doc.rootVisualElement.style.display = visible
                ? StyleKeyword.Null
                : DisplayStyle.None;
        }

        private void BindUI()
        {
            var doc = GetComponent<UIDocument>();
            if (doc?.rootVisualElement == null)
            {
                Debug.LogError("[LibraryChatController] UIDocument hoặc rootVisualElement là null.");
                return;
            }

            VisualElement root = doc.rootVisualElement;
            ForceFullscreenOverlay(root);

            _chatScreenRoot = root.Q<VisualElement>(NameChatScreenRoot);
            if (_chatScreenRoot != null)
                ForceFullscreenOverlay(_chatScreenRoot);

            _chatPanel   = root.Q<VisualElement>(NameChatPanel);
            _chatBody    = root.Q<VisualElement>(NameChatBody);
            _toggleBtn   = root.Q<Button>(NameChatToggleBtn);
            _rosterBtn   = root.Q<Button>(NameChatRosterBtn);
            _chatIcon    = root.Q<VisualElement>(NameChatIcon);
            _chatChevron = root.Q<VisualElement>(NameChatChevron);
            _unreadBadge = root.Q<Label>(NameUnreadBadge);
            _messageList    = root.Q<ScrollView>(NameMessageList);
            _inputField     = root.Q<TextField>(NameInputField);
            _sendBtn        = root.Q<Button>(NameSendBtn);
            _statusDot      = root.Q<VisualElement>(NameStatusDot);
            _statusLabel    = root.Q<Label>(NameStatusLabel);
            _charCountLabel = root.Q<Label>(NameCharCount);

            if (_chatPanel == null || _chatBody == null || _toggleBtn == null
                || _messageList == null || _inputField == null || _sendBtn == null)
            {
                Debug.LogError("[LibraryChatController] Không tìm thấy đủ các phần tử UXML. " +
                               "Hãy kiểm tra name trong LibraryChat.uxml.");
                return;
            }

            // Vẽ icon vector nét mảnh bằng Painter2D (chat bubble & chevron)
            if (_chatIcon != null)
            {
                _chatIcon.generateVisualContent -= OnGenerateChatIcon;
                _chatIcon.generateVisualContent += OnGenerateChatIcon;
                _chatIcon.MarkDirtyRepaint();
            }

            if (_chatChevron != null)
            {
                _chatChevron.generateVisualContent -= OnGenerateChatChevron;
                _chatChevron.generateVisualContent += OnGenerateChatChevron;
            }

            // Placeholder chuẩn Unity 6 cho TextField
            _inputField.maxLength = MaxMessageLength;
            _inputField.textEdition.placeholder = InputPlaceholderText;
            _inputField.textEdition.hidePlaceholderOnFocus = true;
            _inputField.SetValueWithoutNotify(string.Empty);
            UpdateCharCounter(0);
            SetConnectionStatus("Đang kết nối...", StatusKind.Mock);

            // Xoá các tin nhắn mẫu trong LibraryChat.uxml trước khi hiển thị dữ liệu thật
            _messageList.Clear();

            // Mặc định: khởi tạo ở trạng thái đóng sẵn (không chớp khung khi mới vào cảnh)
            _unreadCount = 0;
            ShowUnreadBadge(false);
            InitializeClosedBodyState();

            // Toggle button
            _toggleBtn.clicked -= OnToggleClicked;
            _toggleBtn.clicked += OnToggleClicked;

            if (_rosterBtn != null)
            {
                _rosterBtn.clicked -= OnRosterClicked;
                _rosterBtn.clicked += OnRosterClicked;
            }

            // Gửi bằng nút
            _sendBtn.clicked -= OnSendClicked;
            _sendBtn.clicked += OnSendClicked;

            // Gửi bằng Enter (TrickleDown để bắt sự kiện trước các phần tử con)
            _inputField.UnregisterValueChangedCallback(OnInputValueChanged);
            _inputField.RegisterValueChangedCallback(OnInputValueChanged);
            _inputField.UnregisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);
            _inputField.RegisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);

            _clickSoundBinder.Bind(doc, NameChatRosterBtn);
        }

        private void UnbindUI()
        {
            _clickSoundBinder.Unbind();
            CancelBodyAnimationSchedules();
            if (_toggleBtn != null)   _toggleBtn.clicked                 -= OnToggleClicked;
            if (_rosterBtn != null)   _rosterBtn.clicked                 -= OnRosterClicked;
            if (_chatIcon != null)    _chatIcon.generateVisualContent    -= OnGenerateChatIcon;
            if (_chatChevron != null) _chatChevron.generateVisualContent -= OnGenerateChatChevron;
            if (_sendBtn != null)     _sendBtn.clicked                   -= OnSendClicked;
            if (_inputField != null)
            {
                _inputField.UnregisterValueChangedCallback(OnInputValueChanged);
                _inputField.UnregisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);
            }
        }

        private static void ForceFullscreenOverlay(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left     = 0f;
            element.style.right    = 0f;
            element.style.top      = 0f;
            element.style.bottom   = 0f;
            element.pickingMode    = PickingMode.Ignore;
        }

        // ── Toggle Panel ─────────────────────────────────────────────────────

        private void OnToggleClicked()
        {
            SetPanelCollapsed(_isPanelExpanded);  // flip
        }

        private static void OnRosterClicked()
        {
            LibraryOccupancyHudController.Instance?.TogglePinnedRoster();
        }

        private void InitializeClosedBodyState()
        {
            CancelBodyAnimationSchedules();
            _isPanelExpanded = false;

            if (_chatBody != null)
            {
                _chatBody.RemoveFromClassList(ClassBodyOpen);
                _chatBody.AddToClassList(ClassBodyClosed);
                _chatBody.pickingMode   = PickingMode.Ignore;
                _chatBody.style.display = DisplayStyle.None;
            }

            _chatChevron?.MarkDirtyRepaint();
        }

        private void CancelBodyAnimationSchedules()
        {
            _openBodySchedule?.Pause();
            _openBodySchedule = null;
            _hideBodySchedule?.Pause();
            _hideBodySchedule = null;
        }

        private void SetPanelCollapsed(bool collapsed)
        {
            if (_chatBody == null || _toggleBtn == null) return;

            _isPanelExpanded = !collapsed;
            CancelBodyAnimationSchedules();

            if (collapsed)
            {
                _chatBody.RemoveFromClassList(ClassBodyOpen);
                _chatBody.AddToClassList(ClassBodyClosed);
                _chatBody.pickingMode = PickingMode.Ignore;
                _inputField?.Blur();

                if (_chatBody.resolvedStyle.display == DisplayStyle.None)
                {
                    _chatBody.style.display = DisplayStyle.None;
                }
                else
                {
                    _hideBodySchedule = _chatBody.schedule.Execute(() =>
                    {
                        _hideBodySchedule = null;
                        if (_isPanelExpanded || _chatBody == null) return;
                        _chatBody.style.display = DisplayStyle.None;
                    }).StartingIn(CloseHideDelayMs);
                }
            }
            else
            {
                if (_chatBody.resolvedStyle.display == DisplayStyle.None)
                {
                    _chatBody.RemoveFromClassList(ClassBodyOpen);
                    _chatBody.AddToClassList(ClassBodyClosed);
                }

                _chatBody.style.display = DisplayStyle.Flex;
                _chatBody.pickingMode   = PickingMode.Position;

                // Reset unread badge khi mở panel
                _unreadCount = 0;
                ShowUnreadBadge(false);
                ScrollToBottom();

                // Đợi layout/style tick kế tiếp rồi mới chuyển class để CSS transition scale+opacity chạy mượt
                _openBodySchedule = _chatBody.schedule.Execute(() =>
                {
                    if (!_isPanelExpanded || _chatBody == null) return;
                    _openBodySchedule = _chatBody.schedule.Execute(() =>
                    {
                        _openBodySchedule = null;
                        if (!_isPanelExpanded || _chatBody == null) return;
                        _chatBody.RemoveFromClassList(ClassBodyClosed);
                        _chatBody.AddToClassList(ClassBodyOpen);
                        ScrollToBottom();
                    });
                });
            }

            _chatChevron?.MarkDirtyRepaint();
        }

        // ── Vector Icon Drawing (Painter2D) ──────────────────────────────────

        /// <summary>
        /// Vẽ biểu tượng khung hội thoại nét mảnh màu trắng (hình chữ nhật bo góc có đuôi nhỏ góc dưới trái).
        /// </summary>
        private static void OnGenerateChatIcon(MeshGenerationContext mgc)
        {
            Rect rect = mgc.visualElement.contentRect;
            if (rect.width <= 0f || rect.height <= 0f) return;

            float w = rect.width;
            float h = rect.height;

            float left = rect.x + w * 0.115f;
            float right = rect.x + w * 0.885f;
            float top = rect.y + h * 0.135f;
            float bottom = rect.y + h * 0.725f;
            float tailBottom = rect.y + h * 0.885f;
            float tailJoinX = left + w * 0.21f;
            float rad = Mathf.Min(w, h) * 0.12f;

            Painter2D painter = mgc.painter2D;
            painter.strokeColor = Color.white;
            painter.lineWidth = Mathf.Clamp(Mathf.Min(w, h) * 0.08f, 1.5f, 2.2f);
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            painter.BeginPath();
            painter.MoveTo(new Vector2(left, top + rad));
            painter.QuadraticCurveTo(new Vector2(left, top), new Vector2(left + rad, top));
            painter.LineTo(new Vector2(right - rad, top));
            painter.QuadraticCurveTo(new Vector2(right, top), new Vector2(right, top + rad));
            painter.LineTo(new Vector2(right, bottom - rad));
            painter.QuadraticCurveTo(new Vector2(right, bottom), new Vector2(right - rad, bottom));
            painter.LineTo(new Vector2(tailJoinX, bottom));
            painter.LineTo(new Vector2(left, tailBottom));
            painter.ClosePath();
            painter.Stroke();
        }

        /// <summary>
        /// Vẽ mũi tên chữ V mảnh màu trắng: mở rộng quay xuống (v), thu gọn quay lên (^).
        /// </summary>
        private void OnGenerateChatChevron(MeshGenerationContext mgc)
        {
            Rect rect = mgc.visualElement.contentRect;
            if (rect.width <= 0f || rect.height <= 0f) return;

            float cx = rect.x + rect.width * 0.5f;
            float cy = rect.y + rect.height * 0.5f;
            float dx = rect.width * 0.30f;
            float dy = rect.height * 0.15f;

            float edgeY = _isPanelExpanded ? cy - dy : cy + dy;
            float tipY = _isPanelExpanded ? cy + dy : cy - dy;

            Painter2D painter = mgc.painter2D;
            painter.strokeColor = Color.white;
            painter.lineWidth = Mathf.Clamp(Mathf.Min(rect.width, rect.height) * 0.125f, 1.5f, 2.2f);
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            painter.BeginPath();
            painter.MoveTo(new Vector2(cx - dx, edgeY));
            painter.LineTo(new Vector2(cx, tipY));
            painter.LineTo(new Vector2(cx + dx, edgeY));
            painter.Stroke();
        }

        private void ShowUnreadBadge(bool show)
        {
            if (_unreadBadge == null) return;

            if (show)
                _unreadBadge.RemoveFromClassList(ClassUnreadHidden);
            else
                _unreadBadge.AddToClassList(ClassUnreadHidden);
        }

        // ── Send Message ─────────────────────────────────────────────────────

        private void OnSendClicked() => TrySendMessage();

        private void OnInputKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                TrySendMessage();
                evt.StopPropagation();
            }
            else if (evt.keyCode == KeyCode.Escape)
            {
                _inputField?.Blur();
                evt.StopPropagation();
            }
        }

        private void TrySendMessage()
        {
            if (_isRoomFullLocked) return;
            if (_transport == null || !_transport.IsConnected) return;
            if (_inputField == null) return;

            // Cooldown
            if (Time.unscaledTime - _lastSendTime < _sendCooldownSeconds) return;

            string text = _inputField.value?.Trim() ?? string.Empty;
            if (text.Length == 0) return;

            _lastSendTime = Time.unscaledTime;

            // Xóa ô nhập ngay lập tức (trên Main Thread)
            _inputField.SetValueWithoutNotify(string.Empty);
            UpdateCharCounter(0);
            _inputField.Focus();

            string userId = _context?.CurrentUserId ?? Guid.NewGuid().ToString("N");
            string studentName = _standaloneTestMode && !string.IsNullOrWhiteSpace(_standaloneStudentName)
                ? _standaloneStudentName
                : (!string.IsNullOrWhiteSpace(_context?.CurrentStudentName) ? _context!.CurrentStudentName : "Sinh viên");

            var message = new ChatMessage(
                messageId:           Guid.NewGuid().ToString("N"),
                senderId:            userId,
                studentName:         studentName,
                content:             text,
                createdAtUtcSeconds: DateTimeOffset.UtcNow.ToUnixTimeSeconds());

            // Hiển thị ngay tin nhắn của chính mình (EphemeralChatStore tự chống trùng theo MessageId khi server echo về)
            _incomingQueue.Enqueue(message);

            _ = SendAsync(message);
        }

        private async Task SendAsync(ChatMessage message)
        {
            if (_transport == null) return;
            try
            {
                await _transport.SendMessageAsync(message,
                    _cts?.Token ?? CancellationToken.None);
            }
            catch (OperationCanceledException) { /* đã huỷ — bỏ qua */ }
            catch (Exception ex)
            {
                _failedSendMessageIds.Enqueue(message.MessageId);
                Debug.LogWarning($"[LibraryChatController] SendMessageAsync failed: {ex.Message}");
            }
        }

        // ── Auto-scroll ──────────────────────────────────────────────────────

        private void ScrollToBottom()
        {
            // Dùng schedule để đảm bảo layout đã xong trước khi scroll
            _messageList?.schedule.Execute(() =>
            {
                if (_messageList == null || _messageList.contentContainer.childCount == 0) return;
                _messageList.ScrollTo(_messageList.contentContainer.ElementAt(
                    _messageList.contentContainer.childCount - 1));
            });
        }

        // ── Context Menu (Editor debug) ──────────────────────────────────────

        [ContextMenu("Mock: Simulate Incoming Message")]
        private void SimulateIncomingMessage()
        {
            if (_transport is MockChatTransport mock)
            {
                mock.SimulateIncomingMessage("SV Debug", $"Test message @ {DateTime.Now:HH:mm:ss}");
            }
            else
            {
                // Inject thẳng vào queue để hoạt động với cả Supabase transport
                var msg = new ChatMessage(
                    messageId:           Guid.NewGuid().ToString("N"),
                    senderId:            "debug-sender",
                    studentName:         "SV Debug",
                    content:             $"[Debug] Tin giả @ {DateTime.Now:HH:mm:ss}",
                    createdAtUtcSeconds: DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                _incomingQueue.Enqueue(msg);
            }
        }
    }
}
