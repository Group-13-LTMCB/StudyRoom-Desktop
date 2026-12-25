using CozyFocus.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace CozyFocus.Tests.EditMode
{
    public class Phase3NavigationTests
    {
        [TearDown]
        public void TearDown()
        {
            SpawnPoint.ClearPendingSpawn();
        }

        // ── CameraFollow ─────────────────────────────────────────

        [Test]
        public void ComputeDesiredPosition_WithoutBounds_ReturnsTargetPlusOffset()
        {
            var target = new Vector3(3f, 0f, -2f);
            var offset = new Vector3(0f, 11.5f, -9.5f);

            Vector3 result = CameraFollow.ComputeDesiredPosition(
                target, offset, useBounds: false, Vector2.zero, Vector2.zero);

            Assert.That(result.x, Is.EqualTo(3f).Within(0.001f));
            Assert.That(result.y, Is.EqualTo(11.5f).Within(0.001f));
            Assert.That(result.z, Is.EqualTo(-11.5f).Within(0.001f));
        }

        [Test]
        public void ComputeDesiredPosition_WithBounds_ClampsXZOnly()
        {
            var target = new Vector3(20f, 1f, -30f);
            var offset = new Vector3(0f, 12f, -10f);

            Vector3 result = CameraFollow.ComputeDesiredPosition(
                target,
                offset,
                useBounds: true,
                boundsMinXZ: new Vector2(-5f, -15f),
                boundsMaxXZ: new Vector2(5f, -5f));

            Assert.That(result.x, Is.EqualTo(5f).Within(0.001f));
            Assert.That(result.y, Is.EqualTo(13f).Within(0.001f));
            Assert.That(result.z, Is.EqualTo(-15f).Within(0.001f));
        }

        [Test]
        public void ComputeFixedRotation_MaintainsPitchAndZeroRoll()
        {
            Quaternion rot = CameraFollow.ComputeFixedRotation(50f, 0f);
            Vector3 euler = rot.eulerAngles;

            Assert.That(euler.x, Is.EqualTo(50f).Within(0.01f));
            Assert.That(euler.y, Is.EqualTo(0f).Within(0.01f));
            Assert.That(euler.z, Is.EqualTo(0f).Within(0.01f));
        }

        // ── SpawnPoint ───────────────────────────────────────────

        [Test]
        public void ResolveSpawnIndex_MatchesCaseInsensitive()
        {
            string[] ids = { "default", "from_dorm", "from_library" };
            int idx = SpawnPoint.ResolveSpawnIndex(ids, "FROM_LIBRARY");
            Assert.That(idx, Is.EqualTo(2));
        }

        [Test]
        public void ResolveSpawnIndex_FallsBackToDefaultThenZero()
        {
            string[] withDefault = { "from_dorm", "default" };
            Assert.That(SpawnPoint.ResolveSpawnIndex(withDefault, "unknown"), Is.EqualTo(1));

            string[] withoutDefault = { "alpha", "beta" };
            Assert.That(SpawnPoint.ResolveSpawnIndex(withoutDefault, "unknown"), Is.EqualTo(0));

            Assert.That(SpawnPoint.ResolveSpawnIndex(new string[0], "default"), Is.EqualTo(-1));
        }

        [Test]
        public void PendingSpawn_SetAndConsume_ClearsAfterRead()
        {
            SpawnPoint.SetPendingSpawn("from_dorm");
            Assert.That(SpawnPoint.HasPendingSpawn, Is.True);
            Assert.That(SpawnPoint.ConsumePendingSpawn(), Is.EqualTo("from_dorm"));
            Assert.That(SpawnPoint.HasPendingSpawn, Is.False);
            Assert.That(SpawnPoint.ConsumePendingSpawn(), Is.Null);
        }

        // ── DoorTeleporter ───────────────────────────────────────

        [Test]
        public void CanTraverse_LibraryDoor_BlocksWhenNoActiveSession()
        {
            DoorTraverseResult result = DoorTeleporter.CanTraverse(
                targetScene: "LibraryRoom",
                requireActiveSession: true,
                isSessionActive: false,
                isTransitioning: false,
                timeSinceSceneLoad: 5f,
                cooldown: 1.2f);

            Assert.That(result, Is.EqualTo(DoorTraverseResult.BlockedNoSession));
        }

        [Test]
        public void CanTraverse_LibraryDoor_AllowsWhenSessionActive()
        {
            DoorTraverseResult result = DoorTeleporter.CanTraverse(
                targetScene: "LibraryRoom",
                requireActiveSession: true,
                isSessionActive: true,
                isTransitioning: false,
                timeSinceSceneLoad: 5f,
                cooldown: 1.2f);

            Assert.That(result, Is.EqualTo(DoorTraverseResult.Allowed));
        }

        [Test]
        public void CanTraverse_DormDoor_AllowsWithoutSession()
        {
            DoorTraverseResult result = DoorTeleporter.CanTraverse(
                targetScene: "DormRoom",
                requireActiveSession: false,
                isSessionActive: false,
                isTransitioning: false,
                timeSinceSceneLoad: 5f,
                cooldown: 1.2f);

            Assert.That(result, Is.EqualTo(DoorTraverseResult.Allowed));
        }

        [Test]
        public void CanTraverse_BlocksDuringCooldownOrTransition()
        {
            Assert.That(
                DoorTeleporter.CanTraverse("DormRoom", false, false, false, 0.5f, 1.2f),
                Is.EqualTo(DoorTraverseResult.BlockedCooldown));

            Assert.That(
                DoorTeleporter.CanTraverse("DormRoom", false, false, true, 5.0f, 1.2f),
                Is.EqualTo(DoorTraverseResult.BlockedTransitioning));

            Assert.That(
                DoorTeleporter.CanTraverse("  ", false, true, false, 5.0f, 1.2f),
                Is.EqualTo(DoorTraverseResult.BlockedInvalidTarget));
        }

        // ── Backdrop25DFitter ────────────────────────────────────

        [Test]
        public void ComputeFittedVerticalFov_PreservesBaseOn16x9OrWider_WidensOn16x10()
        {
            float baseFov = 20f;
            float refAspect = 16f / 9f;

            // 16:9 and 21:9 keep exact base vertical FOV
            Assert.That(
                Backdrop25DFitter.ComputeFittedVerticalFov(baseFov, refAspect, 16f / 9f),
                Is.EqualTo(20f).Within(0.001f));
            Assert.That(
                Backdrop25DFitter.ComputeFittedVerticalFov(baseFov, refAspect, 21f / 9f),
                Is.EqualTo(20f).Within(0.001f));

            // 16:10 widens vertical FOV slightly so horizontal 16:9 plate is never cropped
            float fov16x10 = Backdrop25DFitter.ComputeFittedVerticalFov(baseFov, refAspect, 16f / 10f);
            Assert.That(fov16x10, Is.GreaterThan(22.0f).And.LessThan(22.5f));
        }
    }
}
