#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;
using CozyFocus.Network;
using UnityEngine;

namespace CozyFocus.Core
{
    /// <summary>
    /// Quản lý đồng bộ ghế ngồi trong phòng Thư viện (<c>room:library_1</c>, tối đa 20 CCU)
    /// qua Supabase Realtime Presence (Task 4.1).
    ///
    /// - Chạy trên main thread: gom các sự kiện Presence từ WebSocket thread trong 150ms rồi áp dụng 1 lần.
    /// - Chỉ Track/Untrack ở đúng 4 thời điểm: Vào phòng, Ngồi ghế, Rời ghế, Thoát phòng.
    /// - Không gửi timer, không ghi Postgres (0đ).
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public sealed class LibraryPresenceManager : MonoBehaviour
    {
        public static LibraryPresenceManager? Instance { get; private set; }

        /// <summary>Phát ngay khi Instance hoàn tất Awake (tránh race khởi tạo với LibrarySeat).</summary>
        public static event Action<LibraryPresenceManager>? OnInstanceReady;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            OnInstanceReady = null;
        }

        [Header("Realtime Channel")]
        [SerializeField] private string roomChannelName = "room:library_1";
        [SerializeField] private int maxCapacity = SeatRegistry.DefaultMaxCapacity;
        [SerializeField] private float seatClaimCooldownSeconds = 1.2f;

        [Header("Offline / Editor Testing")]
        [Tooltip("Dùng MockSeatPresenceTransport (giả lập 4 bạn học ảo) khi chưa đăng nhập Supabase hoặc bật thủ công.")]
        [SerializeField] private bool forceMockTransport;
        [SerializeField] private bool fallbackToMockWhenOffline = true;
        [SerializeField] private float syncDebounceSeconds = 0.15f;

        public SeatRegistry Registry { get; private set; } = null!;
        public string CurrentChannelName => roomChannelName;
        public bool IsJoined => _transport != null && _transport.IsJoined;
        public bool IsUsingMockTransport { get; private set; }
        public bool IsRoomFullBlocked => _isRoomFullBlocked;
        public string LocalUserId { get; private set; } = string.Empty;
        public string LocalStudentName { get; private set; } = "Sinh viên";

        /// <summary>Phát khi bản đồ ghế hoặc số người online trong phòng thay đổi.</summary>
        public event Action? OnPresenceUpdated;

        /// <summary>Phát khi cần hiển thị thông báo ngắn (ghế bận, thua tranh chấp, phòng đầy).</summary>
        public event Action<string>? OnToastMessage;

        /// <summary>Phát khi người chơi bị thua tranh chấp ghế và cần tự đứng dậy.</summary>
        public event Action? OnLocalSeatForceVacated;

        /// <summary>Phát khi phòng đã đạt 20/20 lúc mới bước vào.</summary>
        public event Action? OnRoomFull;

        private const int InitialPresenceSyncWaitMs = 450;

        private ISeatPresenceTransport? _transport;
        private readonly ConcurrentQueue<IReadOnlyList<SeatPresencePayload>> _pendingSnapshots = new();
        private CancellationTokenSource? _cts;
        private TaskCompletionSource<IReadOnlyList<SeatPresencePayload>>? _initialSyncTcs;

        private bool _hasPendingSnapshot;
        private float _nextApplyTime;
        private bool _checkedInitialCapacity;
        private bool _isRoomFullBlocked;
        private float _initialCapacityCheckDeadline;
        private int _retrackRequested;
        private bool _isLeaving;
        private bool _useMockForSession;
        private bool _isVacatingSeat;
        private int? _localClaimedSeatId;
        private float _lastSeatClaimUnscaledTime = -99f;
        private string? _lastRejectionToastOverride;
        private SeatPresencePayload? _lastTrackedPayload;
        private IReadOnlyList<SeatPresencePayload>? _latestBufferedSnapshot;
        private FocusSessionManager? _subscribedSessionManager;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                if (Application.isPlaying)
                    Destroy(gameObject);
                else
                    DestroyImmediate(gameObject);
                return;
            }

            Instance = this;
            if (string.IsNullOrWhiteSpace(roomChannelName))
                roomChannelName = "room:library_1";

            ResolveLocalIdentity();
            Registry = new SeatRegistry(LocalUserId, maxCapacity);
            Registry.OnSeatsChanged += HandleRegistryChanged;
            OnInstanceReady?.Invoke(this);
        }

        private void OnEnable()
        {
            _isLeaving = false;
            _useMockForSession = false;
            _isRoomFullBlocked = false;
            _checkedInitialCapacity = false;
            _initialCapacityCheckDeadline = 0f;
            StudentDisplayNameService.OnDisplayNameChanged -= HandleDisplayNameChanged;
            StudentDisplayNameService.OnDisplayNameChanged += HandleDisplayNameChanged;
            StudentDisplayNameService.EnsureServerSyncStarted();
            SubscribeFocusSession();
            _cts = new CancellationTokenSource();
            _ = ConnectAndTrackIdleAsync(_cts.Token);
        }

        private void OnDisable()
        {
            _isLeaving = true;
            StudentDisplayNameService.OnDisplayNameChanged -= HandleDisplayNameChanged;
            UnsubscribeFocusSession();
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            CleanupTransportSync();
        }

        private void OnDestroy()
        {
            if (Registry != null)
                Registry.OnSeatsChanged -= HandleRegistryChanged;

            if (Instance == this)
                Instance = null;
        }

        private void OnApplicationQuit()
        {
            _isLeaving = true;
            CleanupTransportSync();
        }

        private void Update()
        {
            if (Interlocked.Exchange(ref _retrackRequested, 0) == 1)
            {
                _ = RetrackLastPayloadAsync();
            }

            IReadOnlyList<SeatPresencePayload>? latest = null;
            while (_pendingSnapshots.TryDequeue(out IReadOnlyList<SeatPresencePayload>? snap))
                latest = snap;

            if (latest != null)
            {
                _latestBufferedSnapshot = latest;
                if (!_hasPendingSnapshot)
                {
                    _hasPendingSnapshot = true;
                    _nextApplyTime = Time.unscaledTime + Mathf.Max(0f, syncDebounceSeconds);
                }
            }

            if (_hasPendingSnapshot && Time.unscaledTime >= _nextApplyTime)
            {
                _hasPendingSnapshot = false;
                IReadOnlyList<SeatPresencePayload>? toApply = _latestBufferedSnapshot;
                _latestBufferedSnapshot = null;

                if (toApply != null)
                    ApplySnapshotOnMainThread(toApply);
            }
        }

        // =====================================================================
        // Public API (4 lifecycle transitions)
        // =====================================================================

        /// <summary>Kiểm tra nhanh ghế có trống (và qua cooldown chống spam) hoặc đang là ghế của chính mình không.</summary>
        public bool CanClaimSeat(int seatId)
        {
            _lastRejectionToastOverride = null;
            if (seatId <= 0) return false;
            if (_isRoomFullBlocked)
            {
                _lastRejectionToastOverride = $"Thư viện đã đủ {Registry.MaxCapacity} người đang học.";
                return false;
            }
            if (Registry.IsSeatMine(seatId)) return true;
            if (!Registry.IsSeatFree(seatId)) return false;

            if (Time.unscaledTime - _lastSeatClaimUnscaledTime < seatClaimCooldownSeconds)
            {
                _lastRejectionToastOverride = "Bạn đổi ghế hơi nhanh, chờ một nhịp nhé!";
                return false;
            }

            return true;
        }

        /// <summary>Thông báo người chơi click vào ghế đã có người ngồi (hoặc đang cooldown).</summary>
        public void NotifySeatOccupied(int seatId)
        {
            if (!string.IsNullOrEmpty(_lastRejectionToastOverride))
            {
                string msg = _lastRejectionToastOverride!;
                _lastRejectionToastOverride = null;
                OnToastMessage?.Invoke(msg);
                return;
            }

            if (Registry.TryGetOccupant(seatId, out SeatOccupancy occ) && !occ.IsMine)
                OnToastMessage?.Invoke($"Ghế #{seatId} đang có {occ.StudentName} ngồi học.");
            else
                OnToastMessage?.Invoke("Ghế này đã có người ngồi.");
        }

        /// <summary>Sự kiện #2: Ngồi vào ghế (gửi Track với seat_id, status="studying", sat_at).</summary>
        public void ClaimSeat(int seatId)
        {
            if (seatId <= 0) return;

            if (_isRoomFullBlocked)
            {
                _lastRejectionToastOverride = $"Thư viện đã đủ {Registry.MaxCapacity} người đang học.";
                NotifySeatOccupied(seatId);
                OnLocalSeatForceVacated?.Invoke();
                return;
            }

            if (!Registry.IsSeatFree(seatId) && !Registry.IsSeatMine(seatId))
            {
                NotifySeatOccupied(seatId);
                OnLocalSeatForceVacated?.Invoke();
                return;
            }

            if (Registry.IsSeatMine(seatId)
                && _localClaimedSeatId == seatId
                && _lastTrackedPayload != null
                && _lastTrackedPayload.SeatId == seatId)
            {
                return;
            }

            _lastSeatClaimUnscaledTime = Time.unscaledTime;
            _localClaimedSeatId = seatId;
            long satAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            SeatPresencePayload payload = SeatPresencePayload.CreateSeated(LocalUserId, LocalStudentName, seatId, satAtMs);
            _lastTrackedPayload = payload;
            _ = TrackPayloadAsync(payload);
        }

        /// <summary>Sự kiện #3: Rời ghế (gửi Track với seat_id=null, status="idle", sat_at=null).</summary>
        public void VacateSeat()
        {
            if (_isVacatingSeat) return;

            bool hadLocalClaim = _localClaimedSeatId.HasValue;
            bool wasSeated = hadLocalClaim || Registry.MySeatId.HasValue;

            _isVacatingSeat = true;
            try
            {
                _localClaimedSeatId = null;

                SeatPresencePayload payload = SeatPresencePayload.CreateIdle(LocalUserId, LocalStudentName);
                _lastTrackedPayload = payload;

                if (wasSeated && IsJoined)
                    _ = TrackPayloadAsync(payload);

                if (hadLocalClaim)
                    OnLocalSeatForceVacated?.Invoke();
            }
            finally
            {
                _isVacatingSeat = false;
            }
        }

        /// <summary>Sự kiện #4: Gọi từ LogoutHudController trước khi SignOutAsync để nhả ghế ngay lập tức.</summary>
        public static async Task LeaveActiveRoomAsync()
        {
            if (Instance == null) return;
            await Instance.LeaveAsync();
        }

        public async Task LeaveAsync()
        {
            _isLeaving = true;
            IsUsingMockTransport = false;
            _localClaimedSeatId = null;
            _lastTrackedPayload = null;
            Interlocked.Exchange(ref _retrackRequested, 0);
            Interlocked.Exchange(ref _initialSyncTcs, null)?.TrySetCanceled();
            DrainPendingSnapshots();

            ISeatPresenceTransport? transport = _transport;
            _transport = null;
            if (transport != null)
            {
                DetachTransportEvents(transport);
                try
                {
                    await transport.LeaveAsync();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LibraryPresenceManager] LeaveAsync warning: {ex.Message}");
                }
                transport.Dispose();
            }

            Registry?.Clear();
        }

        // =====================================================================
        // Connection & Presence Sync
        // =====================================================================

        private async Task ConnectAndTrackIdleAsync(CancellationToken ct)
        {
            try
            {
                if (!forceMockTransport && !_useMockForSession)
                {
                    float waited = 0f;
                    while (SupabaseManager.Instance != null
                        && !SupabaseManager.Instance.IsInitialized
                        && waited < 5f)
                    {
                        ct.ThrowIfCancellationRequested();
                        await Task.Delay(100, ct);
                        waited += 0.1f;
                    }
                }

                if (ct.IsCancellationRequested || this == null || !isActiveAndEnabled || _isLeaving)
                    return;

                ResolveLocalIdentity();
                Registry.SetLocalUserId(LocalUserId);

                ISeatPresenceTransport transport = CreateTransport();
                _transport = transport;
                AttachTransportEvents(transport);

                try
                {
                    var initialSyncTcs = new TaskCompletionSource<IReadOnlyList<SeatPresencePayload>>(
                        TaskCreationOptions.RunContinuationsAsynchronously);
                    Volatile.Write(ref _initialSyncTcs, initialSyncTcs);

                    await transport.JoinAsync(roomChannelName, LocalUserId, ct);
                    if (ct.IsCancellationRequested || this == null || !isActiveAndEnabled || _isLeaving)
                    {
                        Interlocked.CompareExchange(ref _initialSyncTcs, null, initialSyncTcs);
                        await CleanupSpecificTransportAsync(transport);
                        return;
                    }

                    // Kiểm tra sĩ số từ snapshot presence_state ban đầu trước khi Track(idle) để không đẩy phòng lên 21/20
                    Task completed = await Task.WhenAny(initialSyncTcs.Task, Task.Delay(InitialPresenceSyncWaitMs, ct));
                    Interlocked.CompareExchange(ref _initialSyncTcs, null, initialSyncTcs);

                    if (ct.IsCancellationRequested || this == null || !isActiveAndEnabled || _isLeaving)
                    {
                        await CleanupSpecificTransportAsync(transport);
                        return;
                    }

                    if (completed == initialSyncTcs.Task && initialSyncTcs.Task.Status == TaskStatus.RanToCompletion)
                    {
                        IReadOnlyList<SeatPresencePayload> initialSnap = initialSyncTcs.Task.Result;
                        if (IsSnapshotAtCapacity(initialSnap, LocalUserId, Registry.MaxCapacity))
                        {
                            ApplySnapshotOnMainThread(initialSnap);
                            return;
                        }
                    }

                    _initialCapacityCheckDeadline = Time.unscaledTime + 3f;

                    // Sự kiện #1: Vào phòng → Track trạng thái "idle" (chưa ngồi ghế)
                    SeatPresencePayload idlePayload = SeatPresencePayload.CreateIdle(LocalUserId, LocalStudentName);
                    _lastTrackedPayload = idlePayload;
                    await transport.TrackAsync(idlePayload, ct);

                    if (ct.IsCancellationRequested || this == null || !isActiveAndEnabled || _isLeaving)
                    {
                        await CleanupSpecificTransportAsync(transport);
                    }
                }
                catch (OperationCanceledException)
                {
                    await CleanupSpecificTransportAsync(transport);
                }
                catch (Exception ex)
                {
                    await CleanupSpecificTransportAsync(transport);
                    Debug.LogWarning($"[LibraryPresenceManager] Không thể kết nối Presence: {ex.Message}");
                    if (!ct.IsCancellationRequested
                        && this != null
                        && isActiveAndEnabled
                        && !_isLeaving
                        && fallbackToMockWhenOffline
                        && !IsUsingMockTransport
                        && !_useMockForSession)
                    {
                        Debug.Log("[LibraryPresenceManager] Chuyển sang MockSeatPresenceTransport để xem offline.");
                        CleanupTransportSync();
                        _useMockForSession = true;
                        await ConnectAndTrackIdleAsync(ct);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Cancelled while waiting for Supabase initialization
            }
        }

        private ISeatPresenceTransport CreateTransport()
        {
            bool useMock = forceMockTransport || _useMockForSession;
            bool hasLiveSupabase = !useMock
                && SupabaseManager.Instance != null
                && SupabaseManager.Instance.IsInitialized
                && SupabaseManager.Instance.Client?.Auth?.CurrentUser != null;

            if (hasLiveSupabase)
            {
                IsUsingMockTransport = false;
                return new SupabaseSeatPresenceTransport(() => SupabaseManager.Instance != null ? SupabaseManager.Instance.Client : null);
            }

            if (fallbackToMockWhenOffline || useMock)
            {
                IsUsingMockTransport = true;
                return new MockSeatPresenceTransport(seedSimulatedPeers: true);
            }

            IsUsingMockTransport = false;
            return new SupabaseSeatPresenceTransport(() => SupabaseManager.Instance != null ? SupabaseManager.Instance.Client : null);
        }

        private async Task CleanupSpecificTransportAsync(ISeatPresenceTransport transport)
        {
            if (_transport == transport)
                _transport = null;

            DetachTransportEvents(transport);
            try
            {
                await transport.LeaveAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LibraryPresenceManager] Cleanup transport warning: {ex.Message}");
            }
            transport.Dispose();
        }

        private async Task ReleaseTransportOnlyOnRoomFullAsync()
        {
            ISeatPresenceTransport? transport = _transport;
            _transport = null;
            _lastTrackedPayload = null;
            Interlocked.Exchange(ref _retrackRequested, 0);
            DrainPendingSnapshots();

            if (transport == null) return;

            DetachTransportEvents(transport);
            try
            {
                await transport.LeaveAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LibraryPresenceManager] Room-full leave warning: {ex.Message}");
            }
            transport.Dispose();
        }

        private async Task TrackPayloadAsync(SeatPresencePayload payload)
        {
            ISeatPresenceTransport? transport = _transport;
            if (transport == null || !transport.IsJoined) return;

            try
            {
                CancellationToken ct = _cts != null ? _cts.Token : CancellationToken.None;
                await transport.TrackAsync(payload, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LibraryPresenceManager] TrackAsync error: {ex.Message}");
            }
        }

        private async Task RetrackLastPayloadAsync()
        {
            if (_lastTrackedPayload == null || _transport == null || !_transport.IsJoined)
                return;

            await TrackPayloadAsync(_lastTrackedPayload);
        }

        private void ApplySnapshotOnMainThread(IReadOnlyList<SeatPresencePayload> snapshot)
        {
            IReadOnlyList<SeatPresencePayload> effectiveSnapshot = EnsureLocalPresenceIncluded(snapshot);
            Registry.ApplyPresenceSnapshot(effectiveSnapshot, _localClaimedSeatId, out bool lostConflict);

            if (!_checkedInitialCapacity && !_isRoomFullBlocked && snapshot.Count > 0)
            {
                if (Registry.IsOverCapacityForLocalUser())
                {
                    _checkedInitialCapacity = true;
                    _isRoomFullBlocked = true;

                    if (_localClaimedSeatId.HasValue)
                    {
                        _localClaimedSeatId = null;
                        OnLocalSeatForceVacated?.Invoke();
                    }

                    OnToastMessage?.Invoke($"Thư viện đã đủ {Registry.MaxCapacity} người đang học.");
                    OnRoomFull?.Invoke();
                    _ = ReleaseTransportOnlyOnRoomFullAsync();
                    return;
                }

                if (Registry.OtherUsersCount > 0
                    || IsUsingMockTransport
                    || (_initialCapacityCheckDeadline > 0f && Time.unscaledTime >= _initialCapacityCheckDeadline))
                {
                    _checkedInitialCapacity = true;
                }
            }

            if (lostConflict)
            {
                int? lostSeat = _localClaimedSeatId;
                _localClaimedSeatId = null;

                string winnerName = lostSeat.HasValue && Registry.TryGetOccupant(lostSeat.Value, out SeatOccupancy occ)
                    ? occ.StudentName
                    : "một bạn khác";

                OnToastMessage?.Invoke($"Ghế này vừa có {winnerName} ngồi trước rồi!");
                OnLocalSeatForceVacated?.Invoke();

                SeatPresencePayload idle = SeatPresencePayload.CreateIdle(LocalUserId, LocalStudentName);
                _lastTrackedPayload = idle;
                _ = TrackPayloadAsync(idle);
            }
        }

        /// <summary>
        /// Đảm bảo trong lúc đang ở trong phòng và chuyển trạng thái Track (idle ↔ studying),
        /// snapshot trung gian từ Phoenix diff không bao giờ làm hụt mất chính local player về 0/20.
        /// </summary>
        private IReadOnlyList<SeatPresencePayload> EnsureLocalPresenceIncluded(IReadOnlyList<SeatPresencePayload> snapshot)
        {
            if (_isLeaving || _isRoomFullBlocked || !IsJoined || _lastTrackedPayload == null || string.IsNullOrWhiteSpace(LocalUserId))
                return snapshot;

            for (int i = 0; i < snapshot.Count; i++)
            {
                SeatPresencePayload? p = snapshot[i];
                if (p != null && string.Equals(p.UserId, LocalUserId, StringComparison.Ordinal))
                    return snapshot;
            }

            var merged = new List<SeatPresencePayload>(snapshot.Count + 1);
            for (int i = 0; i < snapshot.Count; i++)
                merged.Add(snapshot[i]);
            merged.Add(_lastTrackedPayload);
            return merged;
        }

        /// <summary>Kiểm tra snapshot ban đầu đã đạt sức chứa tối đa (không tính chính localUserId) hay chưa.</summary>
        public static bool IsSnapshotAtCapacity(
            IReadOnlyList<SeatPresencePayload>? snapshot,
            string localUserId,
            int maxCapacity)
        {
            if (snapshot == null || snapshot.Count == 0)
                return false;

            int cap = maxCapacity > 0 ? maxCapacity : SeatRegistry.DefaultMaxCapacity;
            var otherUsers = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < snapshot.Count; i++)
            {
                SeatPresencePayload? p = snapshot[i];
                if (p == null || string.IsNullOrWhiteSpace(p.UserId))
                    continue;

                string uid = p.UserId.Trim();
                if (!string.IsNullOrEmpty(localUserId) && string.Equals(uid, localUserId, StringComparison.Ordinal))
                    continue;

                otherUsers.Add(uid);
                if (otherUsers.Count >= cap)
                    return true;
            }

            return false;
        }

        private void HandlePresenceSyncFromWorker(IReadOnlyList<SeatPresencePayload> snapshot)
        {
            TaskCompletionSource<IReadOnlyList<SeatPresencePayload>>? syncTcs =
                Interlocked.Exchange(ref _initialSyncTcs, null);
            syncTcs?.TrySetResult(snapshot);

            _pendingSnapshots.Enqueue(snapshot);
        }

        private void HandleTransportReconnected()
        {
            Interlocked.Exchange(ref _retrackRequested, 1);
        }

        private void HandleTransportError(string message)
        {
            Debug.LogWarning(message);
        }

        private void HandleRegistryChanged()
        {
            OnPresenceUpdated?.Invoke();
        }

        private void AttachTransportEvents(ISeatPresenceTransport transport)
        {
            transport.OnPresenceSync += HandlePresenceSyncFromWorker;
            transport.OnReconnected += HandleTransportReconnected;
            transport.OnTransportError += HandleTransportError;
        }

        private void DetachTransportEvents(ISeatPresenceTransport transport)
        {
            transport.OnPresenceSync -= HandlePresenceSyncFromWorker;
            transport.OnReconnected -= HandleTransportReconnected;
            transport.OnTransportError -= HandleTransportError;
        }

        private void CleanupTransportSync()
        {
            ISeatPresenceTransport? transport = _transport;
            _transport = null;
            if (transport != null)
            {
                DetachTransportEvents(transport);
                transport.Dispose();
            }

            DrainPendingSnapshots();
            Interlocked.Exchange(ref _retrackRequested, 0);
            Interlocked.Exchange(ref _initialSyncTcs, null)?.TrySetCanceled();
            IsUsingMockTransport = false;
            _checkedInitialCapacity = false;
            _isRoomFullBlocked = false;
            _initialCapacityCheckDeadline = 0f;
            _hasPendingSnapshot = false;
            _latestBufferedSnapshot = null;
            _localClaimedSeatId = null;
            _lastTrackedPayload = null;
        }

        private void DrainPendingSnapshots()
        {
            while (_pendingSnapshots.TryDequeue(out _)) { }
        }

        // =====================================================================
        // FocusSessionManager & Identity Helpers
        // =====================================================================

        private void SubscribeFocusSession()
        {
            FocusSessionManager? fsm = FocusSessionManager.Instance;
            if (fsm == null || _subscribedSessionManager == fsm) return;

            UnsubscribeFocusSession();
            _subscribedSessionManager = fsm;
            _subscribedSessionManager.OnRewardClaimed += HandleSessionEnded;
            _subscribedSessionManager.OnSessionCancelled += HandleSessionCancelled;
        }

        private void UnsubscribeFocusSession()
        {
            if (_subscribedSessionManager == null) return;
            _subscribedSessionManager.OnRewardClaimed -= HandleSessionEnded;
            _subscribedSessionManager.OnSessionCancelled -= HandleSessionCancelled;
            _subscribedSessionManager = null;
        }

        private void HandleSessionEnded(ClaimRewardResult _) => VacateSeat();
        private void HandleSessionCancelled() => VacateSeat();

        private void HandleDisplayNameChanged(string newName)
        {
            string resolved = !StudentDisplayNameService.IsDefaultPlaceholderName(newName)
                ? newName.Trim()
                : StudentDisplayNameService.ResolveCurrentDisplayName("Sinh viên");

            if (string.Equals(LocalStudentName, resolved, StringComparison.Ordinal))
                return;

            LocalStudentName = resolved;

            if (_isLeaving || _isRoomFullBlocked || !IsJoined || _lastTrackedPayload == null)
                return;

            SeatPresencePayload updatedPayload = _lastTrackedPayload.SeatId.HasValue
                ? SeatPresencePayload.CreateSeated(
                    LocalUserId,
                    LocalStudentName,
                    _lastTrackedPayload.SeatId.Value,
                    _lastTrackedPayload.SatAt ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                : SeatPresencePayload.CreateIdle(LocalUserId, LocalStudentName);

            _lastTrackedPayload = updatedPayload;
            _ = TrackPayloadAsync(updatedPayload);
        }

        private void ResolveLocalIdentity()
        {
            string? authUid = SupabaseManager.Instance != null
                ? SupabaseManager.Instance.Client?.Auth?.CurrentUser?.Id
                : null;

            if (!string.IsNullOrWhiteSpace(authUid))
            {
                LocalUserId = authUid;
            }
            else if (string.IsNullOrWhiteSpace(LocalUserId))
            {
                LocalUserId = "local-" + SystemInfo.deviceUniqueIdentifier;
            }

            LocalStudentName = StudentDisplayNameService.ResolveCurrentDisplayName("Sinh viên");
        }
    }
}
