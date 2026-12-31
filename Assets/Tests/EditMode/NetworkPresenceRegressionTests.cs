using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Core;
using CozyFocus.Models;
using CozyFocus.Network;
using NUnit.Framework;
using Supabase.Realtime;
using Supabase.Realtime.Models;
using UnityEditor;
using UnityEngine;

namespace CozyFocus.Tests.EditMode
{
    public sealed class NetworkPresenceRegressionTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                GameObject go = _createdObjects[i];
                if (go == null) continue;

                LibraryPresenceManager mgr = go.GetComponent<LibraryPresenceManager>();
                if (mgr != null)
                {
                    typeof(LibraryPresenceManager)
                        .GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.Invoke(mgr, null);
                    typeof(LibraryPresenceManager)
                        .GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                        ?.Invoke(mgr, null);
                }

                UnityEngine.Object.DestroyImmediate(go);
            }
            _createdObjects.Clear();
            ResetRealtimeChannelStaticRegistry();
            AuthService.ClearSavedSessionStatic();
        }

        // =====================================================================
        // S2-01, S2-02, S2-03, S2-07: LibraryRealtimeChannel
        // =====================================================================

        [Test]
        public void LibraryRealtimeChannel_ReleaseDuringInFlightLock_DoesNotDeadlockOnSingleThreadSyncContext()
        {
            string channelName = "room:test_sync_" + Guid.NewGuid().ToString("N");
            LibraryRealtimeChannel ch = LibraryRealtimeChannel.GetOrCreate(channelName);

            FieldInfo lockField = typeof(LibraryRealtimeChannel).GetField(
                "_lifecycleLock",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo refField = typeof(LibraryRealtimeChannel).GetField(
                "_refCount",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(lockField);
            Assert.NotNull(refField);

            var lifecycleLock = (SemaphoreSlim)lockField.GetValue(ch);
            // Simulate an in-flight AcquireAsync holding _lifecycleLock and 1 active ref
            lifecycleLock.Wait();
            refField.SetValue(ch, 1);

            var syncCtx = new SingleThreadPumpSyncContext();
            SynchronizationContext prevCtx = SynchronizationContext.Current;
            bool releaseReturned = false;

            try
            {
                SynchronizationContext.SetSynchronizationContext(syncCtx);

                // Run Release() on the single-threaded SynchronizationContext while _lifecycleLock is held.
                // Previously this called _lifecycleLock.Wait() and deadlocked forever.
                Task releaseCall = Task.Run(() =>
                {
                    // Marshal onto the single-threaded sync context
                    var done = new ManualResetEventSlim(false);
                    syncCtx.Post(_ =>
                    {
                        ch.Release();
                        releaseReturned = true;
                        done.Set();
                    }, null);
                    Assert.IsTrue(done.Wait(TimeSpan.FromSeconds(2)),
                        "Release() blocked/deadlocked on the single-threaded SynchronizationContext.");
                });

                // Pump the sync context on the test thread so Post executes here
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!releaseCall.IsCompleted && sw.ElapsedMilliseconds < 2000)
                {
                    syncCtx.PumpPending();
                    Thread.Sleep(5);
                }

                Assert.IsTrue(releaseCall.IsCompleted, "Release() task did not finish within timeout.");
                Assert.IsTrue(releaseReturned, "Release() must return immediately without blocking on _lifecycleLock.");
                Assert.AreEqual(0, (int)refField.GetValue(ch));
            }
            finally
            {
                lifecycleLock.Release();
                SynchronizationContext.SetSynchronizationContext(prevCtx);
                // Give deferred cleanup a moment to observe the released lock
                Thread.Sleep(30);
            }
        }

        [Test]
        public void LibraryRealtimeChannel_CancelledAcquire_DoesNotLeakRefCountOrChannel()
        {
            string channelName = "room:test_cancel_" + Guid.NewGuid().ToString("N");
            LibraryRealtimeChannel ch = LibraryRealtimeChannel.GetOrCreate(channelName);
            var realtimeClient = new Supabase.Realtime.Client("wss://invalid.localhost/realtime/v1");
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.CatchAsync<OperationCanceledException>(async () =>
                await ch.AcquireWithRealtimeAsync(realtimeClient, "user-cancel", cts.Token));

            Assert.IsNull(ch.Channel);
            Assert.IsNull(ch.Broadcast);
            Assert.IsNull(ch.Presence);
            Assert.IsFalse(ch.IsSubscribed);
        }

        [Test]
        public void LibraryRealtimeChannel_ReacquireAfterClosedChannel_RemovesOldChannelBeforeRegister()
        {
            string channelName = "room:test_reacquire_" + Guid.NewGuid().ToString("N");
            LibraryRealtimeChannel ch = LibraryRealtimeChannel.GetOrCreate(channelName);
            var realtimeClient = new Supabase.Realtime.Client("wss://invalid.localhost/realtime/v1");
            var socket = new RealtimeSocket("wss://invalid.localhost/realtime/v1", new ClientOptions());
            typeof(Supabase.Realtime.Client)
                .GetProperty("Socket", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(realtimeClient, socket);

            // Create and register a channel directly on realtimeClient, then mark it Closed without removing it
            RealtimeChannel stale = realtimeClient.Channel(channelName);
            stale.Register<BaseBroadcast<ChatBroadcastPayload>>(broadcastSelf: true, broadcastAck: false);
            PropertyInfo stateProp = typeof(RealtimeChannel).GetProperty("State", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo setState = stateProp?.GetSetMethod(nonPublic: true);
            if (setState != null)
                setState.Invoke(stale, new object[] { Constants.ChannelState.Closed });
            else
                stale.Unsubscribe();

            FieldInfo channelBacking = typeof(LibraryRealtimeChannel).GetField("<Channel>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo rtField = typeof(LibraryRealtimeChannel).GetField("_realtimeClient", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(channelBacking);
            Assert.NotNull(rtField);

            channelBacking.SetValue(ch, stale);
            rtField.SetValue(ch, realtimeClient);

            MethodInfo cleanupMethod = typeof(LibraryRealtimeChannel).GetMethod("CleanupChannelLocked", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(cleanupMethod);
            cleanupMethod.Invoke(ch, null);

            // Now creating a fresh channel on the same realtimeClient and registering Broadcast must NOT throw
            // InvalidOperationException("Register can only be called with broadcast options for a channel once.")
            RealtimeChannel fresh = realtimeClient.Channel(channelName);
            Assert.AreNotSame(stale, fresh);
            Assert.DoesNotThrow(() =>
                fresh.Register<BaseBroadcast<ChatBroadcastPayload>>(broadcastSelf: true, broadcastAck: false));
        }

        [Test]
        public void LibraryRealtimeChannel_ResetStaticRegistry_ClearsCachedInstances()
        {
            string channelName = "room:test_reset_" + Guid.NewGuid().ToString("N");
            LibraryRealtimeChannel first = LibraryRealtimeChannel.GetOrCreate(channelName);
            LibraryRealtimeChannel same = LibraryRealtimeChannel.GetOrCreate(channelName);
            Assert.AreSame(first, same);

            ResetRealtimeChannelStaticRegistry();

            LibraryRealtimeChannel afterReset = LibraryRealtimeChannel.GetOrCreate(channelName);
            Assert.AreNotSame(first, afterReset);
        }

        // =====================================================================
        // S2-02, S2-08: Transports lifecycle guards
        // =====================================================================

        [Test]
        public void Transports_CancelledOrDisposed_NeverReportConnected()
        {
            var chatTransport = new SupabaseBroadcastChatTransport(() => null);
            var presenceTransport = new SupabaseSeatPresenceTransport(() => null);

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await chatTransport.ConnectAsync("room:library_1", cts.Token));
            Assert.IsFalse(chatTransport.IsConnected);

            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await presenceTransport.JoinAsync("room:library_1", "u-1", cts.Token));
            Assert.IsFalse(presenceTransport.IsJoined);

            chatTransport.Dispose();
            presenceTransport.Dispose();

            Assert.ThrowsAsync<ObjectDisposedException>(async () =>
                await chatTransport.ConnectAsync("room:library_1"));
            Assert.ThrowsAsync<ObjectDisposedException>(async () =>
                await presenceTransport.JoinAsync("room:library_1", "u-1"));
        }

        // =====================================================================
        // S2-04, S2-06, S2-07, S2-08: LibraryPresenceManager
        // =====================================================================

        [Test]
        public void LibraryPresenceManager_EmptyPreSyncSnapshot_DoesNotBypass20CcuRoomFullCheck()
        {
            LibraryPresenceManager manager = CreateManagerWithStubTransport(out StubSeatPresenceTransport stub);
            int roomFullCount = 0;
            manager.OnRoomFull += () => roomFullCount++;

            // 1) Empty pre-sync snapshot (e.g. before presence_state arrives)
            InvokeApplySnapshot(manager, Array.Empty<SeatPresencePayload>());
            Assert.AreEqual(0, roomFullCount);
            Assert.IsFalse(manager.IsRoomFullBlocked);

            // 2) Local-only snapshot before server presence_state arrives
            InvokeApplySnapshot(manager, new[]
            {
                SeatPresencePayload.CreateIdle(manager.LocalUserId, manager.LocalStudentName)
            });
            Assert.AreEqual(0, roomFullCount);
            Assert.IsFalse(manager.IsRoomFullBlocked);

            // 3) Full 20-peer server presence_state arrives
            var fullPeers = new List<SeatPresencePayload>(20);
            for (int i = 1; i <= 20; i++)
                fullPeers.Add(SeatPresencePayload.CreateSeated($"peer-{i:00}", $"SV {i}", i, 1000L + i));

            InvokeApplySnapshot(manager, fullPeers);

            Assert.AreEqual(1, roomFullCount, "OnRoomFull must still fire when 20-peer snapshot arrives after empty/local snapshots.");
            Assert.IsTrue(manager.IsRoomFullBlocked);
            Assert.IsFalse(manager.CanClaimSeat(1));
            Assert.AreEqual(20, manager.Registry.TotalOnlineUsers, "Registry must keep 20/20 count instead of wiping to fake 0/20.");
            Assert.IsFalse(manager.IsJoined, "Network transport should be released when room is full.");
        }

        [Test]
        public void LibraryPresenceManager_VacateSeat_FiresForceVacateOnceWithoutReentrantDuplicateTrack()
        {
            LibraryPresenceManager manager = CreateManagerWithStubTransport(out StubSeatPresenceTransport stub);

            manager.ClaimSeat(5);
            Assert.AreEqual(1, stub.TrackedPayloads.Count);
            Assert.AreEqual(5, stub.TrackedPayloads[0].SeatId);

            int forceVacateCount = 0;
            manager.OnLocalSeatForceVacated += () =>
            {
                forceVacateCount++;
                // Simulate LibraryPresencePlayerBridge -> ClickToMoveController.StandUp() -> OnSeatVacated -> VacateSeat()
                manager.VacateSeat();
            };

            manager.VacateSeat();

            Assert.AreEqual(1, forceVacateCount);
            Assert.AreEqual(2, stub.TrackedPayloads.Count, "Re-entrant VacateSeat() must not emit a duplicate idle Track call.");
            Assert.IsNull(stub.TrackedPayloads[1].SeatId);
            Assert.AreEqual(PresenceStatus.Idle, stub.TrackedPayloads[1].Status);
        }

        [Test]
        public void LibraryPresenceManager_ClaimSeat_WhenAlreadyMine_SkipsRedundantRetrack()
        {
            LibraryPresenceManager manager = CreateManagerWithStubTransport(out StubSeatPresenceTransport stub);

            manager.ClaimSeat(3);
            Assert.AreEqual(1, stub.TrackedPayloads.Count);

            // Confirm seat 3 in Registry
            InvokeApplySnapshot(manager, new[]
            {
                SeatPresencePayload.CreateSeated(manager.LocalUserId, manager.LocalStudentName, 3, 5000L)
            });
            Assert.IsTrue(manager.Registry.IsSeatMine(3));

            // Clicking the same seat again while already holding it must not re-track with a newer sat_at
            manager.ClaimSeat(3);
            Assert.AreEqual(1, stub.TrackedPayloads.Count);

            // After vacating locally (even before server diff updates Registry.MySeatId), re-claiming MUST track
            manager.VacateSeat();
            Assert.AreEqual(2, stub.TrackedPayloads.Count);

            manager.ClaimSeat(3);
            Assert.AreEqual(3, stub.TrackedPayloads.Count);
            Assert.AreEqual(3, stub.TrackedPayloads[2].SeatId);
        }

        [Test]
        public void LibraryPresenceManager_CleanupTransportSync_DrainsPendingSnapshots()
        {
            LibraryPresenceManager manager = CreateManagerWithStubTransport(out _);

            MethodInfo enqueueMethod = typeof(LibraryPresenceManager).GetMethod(
                "HandlePresenceSyncFromWorker",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo cleanupMethod = typeof(LibraryPresenceManager).GetMethod(
                "CleanupTransportSync",
                BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo queueField = typeof(LibraryPresenceManager).GetField(
                "_pendingSnapshots",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(enqueueMethod);
            Assert.NotNull(cleanupMethod);
            Assert.NotNull(queueField);

            enqueueMethod.Invoke(manager, new object[] { Array.Empty<SeatPresencePayload>() });
            enqueueMethod.Invoke(manager, new object[] { Array.Empty<SeatPresencePayload>() });

            var queue = (ConcurrentQueue<IReadOnlyList<SeatPresencePayload>>)queueField.GetValue(manager);
            Assert.AreEqual(2, queue.Count);

            cleanupMethod.Invoke(manager, null);
            Assert.AreEqual(0, queue.Count);
        }

        [Test]
        public void LibraryPresenceManager_DisplayNameChange_RetracksSeatedPresencePreservingSeatIdAndSatAt()
        {
            LibraryPresenceManager manager = CreateManagerWithStubTransport(out StubSeatPresenceTransport stub);
            InvokePrivateMethod(manager, "OnEnable");
            // Restore stub transport since OnEnable starts async mock connection
            FieldInfo transportField = typeof(LibraryPresenceManager).GetField("_transport", BindingFlags.Instance | BindingFlags.NonPublic);
            transportField.SetValue(manager, stub);

            manager.ClaimSeat(7);
            Assert.AreEqual(1, stub.TrackedPayloads.Count);
            long? originalSatAt = stub.TrackedPayloads[0].SatAt;
            Assert.AreEqual(7, stub.TrackedPayloads[0].SeatId);
            Assert.IsNotNull(originalSatAt);

            StudentDisplayNameService.SetLocalCachedDisplayName("Noer UIT");

            Assert.AreEqual("Noer UIT", manager.LocalStudentName);
            Assert.AreEqual(2, stub.TrackedPayloads.Count, "Renaming while seated in LibraryRoom must immediately re-track presence.");
            Assert.AreEqual("Noer UIT", stub.TrackedPayloads[1].StudentName);
            Assert.AreEqual(7, stub.TrackedPayloads[1].SeatId);
            Assert.AreEqual(originalSatAt, stub.TrackedPayloads[1].SatAt);
        }

        private static void InvokePrivateMethod(object target, string methodName)
        {
            MethodInfo m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(m);
            m.Invoke(target, null);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private LibraryPresenceManager CreateManagerWithStubTransport(out StubSeatPresenceTransport stub)
        {
            var go = new GameObject("PresenceRegressionTest");
            go.SetActive(false);
            _createdObjects.Add(go);

            var manager = go.AddComponent<LibraryPresenceManager>();
            var so = new SerializedObject(manager);
            so.FindProperty("forceMockTransport").boolValue = true;
            so.FindProperty("fallbackToMockWhenOffline").boolValue = false;
            so.FindProperty("syncDebounceSeconds").floatValue = 0f;
            so.FindProperty("seatClaimCooldownSeconds").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();

            go.SetActive(true);

            // EditMode does not automatically invoke Awake() on non-[ExecuteAlways] MonoBehaviours.
            MethodInfo awakeMethod = typeof(LibraryPresenceManager).GetMethod(
                "Awake",
                BindingFlags.Instance | BindingFlags.NonPublic);
            awakeMethod.Invoke(manager, null);

            stub = new StubSeatPresenceTransport();
            stub.JoinAsync(manager.CurrentChannelName, manager.LocalUserId).GetAwaiter().GetResult();

            FieldInfo transportField = typeof(LibraryPresenceManager).GetField(
                "_transport",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo attachMethod = typeof(LibraryPresenceManager).GetMethod(
                "AttachTransportEvents",
                BindingFlags.Instance | BindingFlags.NonPublic);
            transportField.SetValue(manager, stub);
            attachMethod.Invoke(manager, new object[] { stub });

            return manager;
        }

        private static void InvokeApplySnapshot(LibraryPresenceManager manager, IReadOnlyList<SeatPresencePayload> snapshot)
        {
            MethodInfo applyMethod = typeof(LibraryPresenceManager).GetMethod(
                "ApplySnapshotOnMainThread",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(applyMethod);
            applyMethod.Invoke(manager, new object[] { snapshot });
        }

        private static void ResetRealtimeChannelStaticRegistry()
        {
            MethodInfo resetMethod = typeof(LibraryRealtimeChannel).GetMethod(
                "ResetStaticRegistry",
                BindingFlags.Static | BindingFlags.NonPublic);
            resetMethod?.Invoke(null, null);
        }

        private sealed class StubSeatPresenceTransport : ISeatPresenceTransport
        {
            public bool IsJoined { get; private set; }
            public string CurrentChannelName { get; private set; }
            public readonly List<SeatPresencePayload> TrackedPayloads = new List<SeatPresencePayload>();

            public event Action<IReadOnlyList<SeatPresencePayload>> OnPresenceSync;
            public event Action OnReconnected;
            public event Action<string> OnTransportError;

            public Task JoinAsync(string roomChannelName, string presenceKey, CancellationToken ct = default)
            {
                IsJoined = true;
                CurrentChannelName = roomChannelName;
                return Task.CompletedTask;
            }

            public Task TrackAsync(SeatPresencePayload payload, CancellationToken ct = default)
            {
                TrackedPayloads.Add(payload);
                return Task.CompletedTask;
            }

            public Task UntrackAsync(CancellationToken ct = default) => Task.CompletedTask;

            public Task LeaveAsync()
            {
                IsJoined = false;
                CurrentChannelName = null;
                return Task.CompletedTask;
            }

            public void Dispose()
            {
                IsJoined = false;
                CurrentChannelName = null;
                OnPresenceSync = null;
                OnReconnected = null;
                OnTransportError = null;
            }
        }

        private sealed class SingleThreadPumpSyncContext : SynchronizationContext
        {
            private readonly ConcurrentQueue<(SendOrPostCallback Callback, object State)> _queue =
                new ConcurrentQueue<(SendOrPostCallback, object)>();

            public override void Post(SendOrPostCallback d, object state)
            {
                _queue.Enqueue((d, state));
            }

            public void PumpPending()
            {
                while (_queue.TryDequeue(out var item))
                    item.Callback(item.State);
            }
        }

        [Test]
        public void LibrarySeat_EnabledBeforePresenceManager_AutoBindsWhenManagerAwakes()
        {
            typeof(LibraryPresenceManager)
                .GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic)
                ?.Invoke(null, null);

            var seatGo = new GameObject("LibrarySeat_InitOrderTest");
            _createdObjects.Add(seatGo);
            var hotspot = seatGo.AddComponent<CozyFocus.Gameplay.SeatHotspot>();
            typeof(CozyFocus.Gameplay.SeatHotspot)
                .GetField("seatId", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(hotspot, 3);
            var seat = seatGo.AddComponent<CozyFocus.Gameplay.LibrarySeat>();

            typeof(CozyFocus.Gameplay.LibrarySeat).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(seat, null);
            typeof(CozyFocus.Gameplay.LibrarySeat).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(seat, null);
            typeof(CozyFocus.Gameplay.LibrarySeat).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(seat, null);

            LibraryPresenceManager manager = CreateManagerWithStubTransport(out _);

            FieldInfo mgrField = typeof(CozyFocus.Gameplay.LibrarySeat).GetField("_manager", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(mgrField);
            Assert.AreSame(manager, mgrField.GetValue(seat), "LibrarySeat must auto-bind via OnInstanceReady when enabled before LibraryPresenceManager.");

            InvokeApplySnapshot(manager, new List<SeatPresencePayload>
            {
                SeatPresencePayload.CreateSeated("peer-3", "Minh Khoa", 3, 1000L)
            });

            Assert.AreEqual(CozyFocus.Gameplay.LibrarySeat.SeatVisualState.OccupiedByOther, seat.State);
            Assert.AreEqual("Minh Khoa", seat.OccupantName);

            typeof(CozyFocus.Gameplay.LibrarySeat).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(seat, null);
        }

        [Test]
        public void LibraryPresenceManager_IsSnapshotAtCapacity_CountsUniqueOtherUsersAccurately()
        {
            var peers = new List<SeatPresencePayload>();
            for (int i = 1; i <= 19; i++)
                peers.Add(SeatPresencePayload.CreateSeated($"peer-{i:00}", $"SV {i}", i, 1000L + i));

            // Duplicate entry for peer-01 and local user must NOT push count to 20
            peers.Add(SeatPresencePayload.CreateSeated("peer-01", "SV 1", 1, 2000L));
            peers.Add(SeatPresencePayload.CreateIdle("local-me", "Me"));

            Assert.IsFalse(LibraryPresenceManager.IsSnapshotAtCapacity(peers, "local-me", 20));

            peers.Add(SeatPresencePayload.CreateSeated("peer-20", "SV 20", 20, 3000L));
            Assert.IsTrue(LibraryPresenceManager.IsSnapshotAtCapacity(peers, "local-me", 20));
        }

        [Test]
        public void LibraryPresenceManager_PreTrackRoomFull_SkipsTrackIdleAndBlocksEntry()
        {
            var go = new GameObject("PresencePreTrackFullTest");
            go.SetActive(false);
            _createdObjects.Add(go);

            var manager = go.AddComponent<LibraryPresenceManager>();
            var so = new SerializedObject(manager);
            so.FindProperty("forceMockTransport").boolValue = true;
            so.FindProperty("fallbackToMockWhenOffline").boolValue = false;
            so.FindProperty("syncDebounceSeconds").floatValue = 0f;
            so.FindProperty("seatClaimCooldownSeconds").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();

            go.SetActive(true);
            InvokePrivateMethod(manager, "Awake");

            var stub = new StubSeatPresenceTransport();
            var fullPeers = new List<SeatPresencePayload>(20);
            for (int i = 1; i <= 20; i++)
                fullPeers.Add(SeatPresencePayload.CreateSeated($"peer-{i:00}", $"SV {i}", i, 1000L + i));

            int roomFullCount = 0;
            manager.OnRoomFull += () => roomFullCount++;

            // Simulate pre-track capacity check directly via ConnectAndTrackIdleAsync flow helpers:
            var tcs = new TaskCompletionSource<IReadOnlyList<SeatPresencePayload>>(TaskCreationOptions.RunContinuationsAsynchronously);
            typeof(LibraryPresenceManager)
                .GetField("_initialSyncTcs", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(manager, tcs);
            typeof(LibraryPresenceManager)
                .GetField("_transport", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(manager, stub);

            InvokePrivateMethodWithArgs(manager, "HandlePresenceSyncFromWorker", new object[] { fullPeers });

            Assert.IsTrue(tcs.Task.IsCompleted);
            Assert.IsTrue(LibraryPresenceManager.IsSnapshotAtCapacity(tcs.Task.Result, manager.LocalUserId, manager.Registry.MaxCapacity));

            InvokeApplySnapshot(manager, tcs.Task.Result);
            Assert.AreEqual(0, stub.TrackedPayloads.Count, "Local client must not Track(idle) when initial snapshot is already full.");
            Assert.IsTrue(manager.IsRoomFullBlocked);
            Assert.AreEqual(1, roomFullCount);
        }

        [Test]
        public void SupabaseBroadcastChatTransport_HandleBroadcast_ParsesEnvelopeAndSkipsEmptyContent()
        {
            var received = new List<ChatMessage>();
            var transport = new SupabaseBroadcastChatTransport(() => null);
            transport.OnMessageReceived += msg => received.Add(msg);

            var realtimeClient = new Supabase.Realtime.Client("wss://invalid.localhost/realtime/v1");
            var socket = new RealtimeSocket("wss://invalid.localhost/realtime/v1", new ClientOptions());
            typeof(Supabase.Realtime.Client)
                .GetProperty("Socket", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(realtimeClient, socket);
            RealtimeChannel channel = realtimeClient.Channel("room:test_" + Guid.NewGuid().ToString("N"));
            RealtimeBroadcast<BaseBroadcast<ChatBroadcastPayload>> dummyBroadcast =
                channel.Register<BaseBroadcast<ChatBroadcastPayload>>(broadcastSelf: true, broadcastAck: false);
            typeof(SupabaseBroadcastChatTransport)
                .GetField("_broadcast", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(transport, dummyBroadcast);

            MethodInfo handleMethod = typeof(SupabaseBroadcastChatTransport).GetMethod(
                "HandleBroadcast",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(handleMethod);

            var validEnvelope = new BaseBroadcast<ChatBroadcastPayload>
            {
                Event = "new_chat_message",
                Payload = new ChatBroadcastPayload
                {
                    MessageId = "msg-1",
                    SenderId = "u-1",
                    StudentName = "Minh Khoa",
                    Content = "Chào cả phòng!",
                    SentAtUtc = 1700000000L
                }
            };
            handleMethod.Invoke(transport, new object[] { dummyBroadcast, validEnvelope });

            var emptyEnvelope = new BaseBroadcast<ChatBroadcastPayload>
            {
                Event = "new_chat_message",
                Payload = new ChatBroadcastPayload
                {
                    MessageId = "msg-2",
                    SenderId = "u-2",
                    StudentName = "Ai đó",
                    Content = "   ",
                    SentAtUtc = 1700000001L
                }
            };
            handleMethod.Invoke(transport, new object[] { dummyBroadcast, emptyEnvelope });

            Assert.AreEqual(1, received.Count);
            Assert.AreEqual("msg-1", received[0].MessageId);
            Assert.AreEqual("Minh Khoa", received[0].StudentName);
            Assert.AreEqual("Chào cả phòng!", received[0].Content);

            transport.Dispose();
        }

        private static void InvokePrivateMethodWithArgs(object target, string methodName, object[] args)
        {
            MethodInfo m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(m);
            m.Invoke(target, args);
        }
    }
}
