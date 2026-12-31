using System;
using System.Collections.Generic;
using System.Reflection;
using CozyFocus.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

namespace CozyFocus.Tests.EditMode
{
    public class GameplayNavigationRegressionTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();
        private UnityEngine.Rendering.AmbientMode _savedAmbientMode;
        private Color _savedAmbientSky;
        private Color _savedAmbientEquator;
        private Color _savedAmbientGround;
        private bool _savedRenderSettings;

        [SetUp]
        public void SetUp()
        {
            _savedAmbientMode = RenderSettings.ambientMode;
            _savedAmbientSky = RenderSettings.ambientSkyColor;
            _savedAmbientEquator = RenderSettings.ambientEquatorColor;
            _savedAmbientGround = RenderSettings.ambientGroundColor;
            _savedRenderSettings = true;
        }

        [TearDown]
        public void TearDown()
        {
            SpawnPoint.ClearPendingSpawn();
            InvokeStaticReset(typeof(CampusMapDoorHotspot));
            InvokeStaticReset(typeof(DoorTeleporter));

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();

            if (_savedRenderSettings)
            {
                RenderSettings.ambientMode = _savedAmbientMode;
                RenderSettings.ambientSkyColor = _savedAmbientSky;
                RenderSettings.ambientEquatorColor = _savedAmbientEquator;
                RenderSettings.ambientGroundColor = _savedAmbientGround;
                _savedRenderSettings = false;
            }
        }

        private GameObject TrackGo(string name)
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go;
        }

        private T TrackAsset<T>(T asset) where T : UnityEngine.Object
        {
            _createdObjects.Add(asset);
            return asset;
        }

        private static void InvokePrivate(object target, string methodName, params object[] args)
        {
            MethodInfo mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(mi, Is.Not.Null, $"Expected private method '{methodName}' on {target.GetType().Name}.");
            mi.Invoke(target, args);
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(fi, Is.Not.Null, $"Expected private field '{fieldName}' on {target.GetType().Name}.");
            fi.SetValue(target, value);
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(fi, Is.Not.Null, $"Expected private field '{fieldName}' on {target.GetType().Name}.");
            return (T)fi.GetValue(target);
        }

        private static void InvokeStaticReset(Type type)
        {
            MethodInfo mi = type.GetMethod("ResetStaticState", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(mi, Is.Not.Null, $"Expected ResetStaticState on {type.Name}.");
            var attr = mi.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
            Assert.That(attr, Is.Not.Null, $"Expected RuntimeInitializeOnLoadMethod on {type.Name}.ResetStaticState.");
            Assert.That(attr.loadType, Is.EqualTo(RuntimeInitializeLoadType.SubsystemRegistration));
            mi.Invoke(null, null);
        }

        // ── S3-01 & S3-04: ClickToMoveController Lock Owners & Same-Frame Suppression ──

        [Test]
        public void ClickToMoveController_OwnerScopedInputLocks_DoNotClobberEachOther()
        {
            GameObject go = TrackGo("Player");
            go.AddComponent<NavMeshAgent>();
            var controller = go.AddComponent<ClickToMoveController>();

            var modalA = new object();
            var modalB = new object();

            Assert.That(controller.IsInputLocked, Is.False);

            controller.SetInputLocked(modalA, true);
            controller.SetInputLocked(modalB, true);
            Assert.That(controller.IsInputLocked, Is.True);

            // Releasing modalB must NOT release modalA's lock
            controller.SetInputLocked(modalB, false);
            Assert.That(controller.IsInputLocked, Is.True);

            // Legacy bool API uses default sentinel without clobbering modalA
            controller.SetInputLocked(false);
            Assert.That(controller.IsInputLocked, Is.True);

            controller.SetInputLocked(modalA, false);
            Assert.That(controller.IsInputLocked, Is.False);

            // Legacy bool API still works independently
            controller.SetInputLocked(true);
            Assert.That(controller.IsInputLocked, Is.True);
            controller.SetInputLocked(false);
            Assert.That(controller.IsInputLocked, Is.False);
        }

        [Test]
        public void ClickToMoveController_SuppressPointerClickThisFrame_RecordsCurrentFrame()
        {
            GameObject go = TrackGo("Player");
            go.AddComponent<NavMeshAgent>();
            var controller = go.AddComponent<ClickToMoveController>();

            Assert.That(GetPrivateField<int>(controller, "_suppressedClickFrame"), Is.EqualTo(-1));

            controller.SuppressPointerClickThisFrame();
            Assert.That(GetPrivateField<int>(controller, "_suppressedClickFrame"), Is.EqualTo(Time.frameCount));
        }

        [Test]
        public void ClickToMoveController_WarpToSpawn_ClearsSeatIds()
        {
            GameObject go = TrackGo("Player");
            go.AddComponent<NavMeshAgent>();
            var controller = go.AddComponent<ClickToMoveController>();
            InvokePrivate(controller, "Awake");

            // Simulate pending seat that finished sitting
            SetPrivateField(controller, "_pendingSeatId", 7);
            InvokePrivate(controller, "ApplySeatedState", true);
            Assert.That(controller.CurrentSeatId, Is.EqualTo(7));
            Assert.That(controller.IsSeated, Is.True);

            controller.WarpToSpawn(new Vector3(1f, 0f, 2f), 90f);
            Assert.That(controller.IsSeated, Is.False);
            Assert.That(controller.CurrentSeatId, Is.Null);
            Assert.That(GetPrivateField<int?>(controller, "_pendingSeatId"), Is.Null);
        }

        [Test]
        public void ClickToMoveController_StandUp_MovesToStandPositionBeforeSeatedEventFires()
        {
            GameObject go = TrackGo("Player");
            go.AddComponent<NavMeshAgent>();
            var controller = go.AddComponent<ClickToMoveController>();
            InvokePrivate(controller, "Awake");

            Vector3 sitPos = new Vector3(5f, 0f, 5f);
            Vector3 standPos = new Vector3(3f, 0f, 2f);
            SetPrivateField(controller, "seatedPosition", sitPos);
            SetPrivateField(controller, "standUpPosition", standPos);
            SetPrivateField(controller, "_pendingSeatId", 4);
            InvokePrivate(controller, "ApplySeatedState", true);

            Vector3 posAtEvent = Vector3.zero;
            var seatedEvt = GetPrivateField<UnityEngine.Events.UnityEvent<bool>>(controller, "onSeatedStateChanged");
            if (seatedEvt == null)
            {
                seatedEvt = new UnityEngine.Events.UnityEvent<bool>();
                SetPrivateField(controller, "onSeatedStateChanged", seatedEvt);
            }
            seatedEvt.AddListener(seated =>
            {
                if (!seated)
                    posAtEvent = controller.transform.position;
            });

            bool vacatedFired = false;
            controller.OnSeatVacated += () => vacatedFired = true;

            controller.StandUp();

            Assert.That(controller.IsSeated, Is.False);
            Assert.That(controller.CurrentSeatId, Is.Null);
            Assert.That(vacatedFired, Is.True);
            Assert.That(Vector3.Distance(posAtEvent, standPos), Is.LessThan(0.01f));
        }

        // ── S3-05: Static Resets under Disabled Domain Reload ──

        [Test]
        public void StaticResets_ClearSpawnPendingId_AndDoorEvents()
        {
            SpawnPoint.SetPendingSpawn("from_dorm");
            Assert.That(SpawnPoint.HasPendingSpawn, Is.True);
            InvokeStaticReset(typeof(SpawnPoint));
            Assert.That(SpawnPoint.HasPendingSpawn, Is.False);
            Assert.That(SpawnPoint.PendingSpawnId, Is.Null);

            bool mapRequested = false;
            CampusMapDoorHotspot.OnCampusMapRequested += () => mapRequested = true;
            InvokeStaticReset(typeof(CampusMapDoorHotspot));
            GameObject hotspotGo = TrackGo("DoorHotspot");
            hotspotGo.AddComponent<CampusMapDoorHotspot>().TriggerOpenMap();
            Assert.That(mapRequested, Is.False);

            bool doorBlocked = false;
            DoorTeleporter.OnDoorBlocked += _ => doorBlocked = true;
            InvokeStaticReset(typeof(DoorTeleporter));
            var evtField = typeof(DoorTeleporter).GetField("OnDoorBlocked", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(evtField?.GetValue(null), Is.Null);
            Assert.That(doorBlocked, Is.False);
        }

        // ── S3-07: Execution Order & DormFocusCameraController OnDisable / Null Camera ──

        [Test]
        public void ExecutionOrder_ClickToMoveRunsBeforeCameraFollow()
        {
            var clickOrder = typeof(ClickToMoveController).GetCustomAttribute<DefaultExecutionOrder>();
            var camOrder = typeof(CameraFollow).GetCustomAttribute<DefaultExecutionOrder>();

            Assert.That(clickOrder, Is.Not.Null);
            Assert.That(camOrder, Is.Not.Null);
            Assert.That(clickOrder.order, Is.LessThan(camOrder.order));
        }

        [Test]
        public void DormFocusCameraController_OnDisable_ReEnablesCameraFollowAndResetsFocusState()
        {
            GameObject camGo = TrackGo("Cam");
            var cam = camGo.AddComponent<Camera>();
            var camFollow = camGo.AddComponent<CameraFollow>();

            GameObject focusGo = TrackGo("FocusCamCtrl");
            var focusCtrl = focusGo.AddComponent<DormFocusCameraController>();
            SetPrivateField(focusCtrl, "targetCamera", cam);
            SetPrivateField(focusCtrl, "cameraFollow", camFollow);

            focusCtrl.SetFocusMode(true);
            Assert.That(focusCtrl.IsFocusMode, Is.True);
            Assert.That(camFollow.FollowEnabled, Is.False);

            InvokePrivate(focusCtrl, "OnDisable");
            Assert.That(focusCtrl.IsFocusMode, Is.False);
            Assert.That(GetPrivateField<bool>(focusCtrl, "_returningToRoam"), Is.False);
            Assert.That(camFollow.FollowEnabled, Is.True);
        }

        [Test]
        public void DormFocusCameraController_SetFocusMode_WithNullCamera_DoesNotStrandCameraFollow()
        {
            GameObject camGo = TrackGo("Cam");
            var camFollow = camGo.AddComponent<CameraFollow>();

            GameObject focusGo = TrackGo("FocusCamCtrl");
            var focusCtrl = focusGo.AddComponent<DormFocusCameraController>();
            SetPrivateField(focusCtrl, "targetCamera", null);
            SetPrivateField(focusCtrl, "cameraFollow", camFollow);

            focusCtrl.SetFocusMode(true);
            Assert.That(focusCtrl.IsFocusMode, Is.True);
            Assert.That(camFollow.FollowEnabled, Is.False);
            Assert.That(GetPrivateField<bool>(focusCtrl, "_returningToRoam"), Is.False);

            focusCtrl.SetFocusMode(false);
            Assert.That(focusCtrl.IsFocusMode, Is.False);
            Assert.That(GetPrivateField<bool>(focusCtrl, "_returningToRoam"), Is.False);
            Assert.That(camFollow.FollowEnabled, Is.True);
        }

        // ── S3-09: ClickMarkerEffect Zero/Negative Duration Safety ──

        [Test]
        public void ClickMarkerEffect_NonPositiveDuration_HidesWithoutNaNScale()
        {
            FieldInfo durationField = typeof(ClickMarkerEffect).GetField("duration", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(durationField?.GetCustomAttribute<MinAttribute>(), Is.Not.Null);

            GameObject go = TrackGo("ClickMarker");
            var marker = go.AddComponent<ClickMarkerEffect>();

            foreach (float badDuration in new[] { 0f, -0.5f })
            {
                SetPrivateField(marker, "duration", badDuration);
                marker.ShowAt(Vector3.zero);
                Assert.That(go.activeSelf, Is.True);

                InvokePrivate(marker, "Update");
                Assert.That(go.activeSelf, Is.False);
                Assert.That(float.IsNaN(go.transform.localScale.x), Is.False);
                Assert.That(float.IsNaN(go.transform.localScale.y), Is.False);
                Assert.That(float.IsNaN(go.transform.localScale.z), Is.False);
            }
        }

        // ── S3-10: DormAtmosphereController Null Bulb[0] & Missing Shader Properties ──

        [Test]
        public void DormAtmosphereController_NullFirstBulbAndMinimalShader_DoesNotThrow()
        {
            Shader minimalShader = Shader.Find("Unlit/Color") ?? Shader.Find("Hidden/InternalErrorShader");
            Assert.That(minimalShader, Is.Not.Null);

            Material windowMat = TrackAsset(new Material(minimalShader));
            Material bulbMat = TrackAsset(new Material(minimalShader));

            GameObject winGo = TrackGo("WindowGlass");
            var winRenderer = winGo.AddComponent<MeshRenderer>();
            winRenderer.sharedMaterial = windowMat;

            GameObject bulbGo = TrackGo("FairyBulb1");
            var bulbRenderer = bulbGo.AddComponent<MeshRenderer>();
            bulbRenderer.sharedMaterial = bulbMat;

            GameObject atmoGo = TrackGo("DormAtmo");
            var atmo = atmoGo.AddComponent<DormAtmosphereController>();
            SetPrivateField(atmo, "windowGlassRenderer", winRenderer);
            SetPrivateField(atmo, "fairyBulbRenderers", new List<Renderer> { null, bulbRenderer });

            Assert.DoesNotThrow(() =>
            {
                InvokePrivate(atmo, "Awake");
                InvokePrivate(atmo, "Start");
                atmo.SetMood(DormMood.NightRain);
                InvokePrivate(atmo, "Update");
            });

            // Bulb at index 1 received the instanced material even though index 0 was null
            Assert.That(bulbRenderer.sharedMaterial, Is.Not.Null);
            Assert.That(bulbRenderer.sharedMaterial, Is.Not.SameAs(bulbMat));
        }

        // ── S3-08: SeatedPoseController Does Not Compound Rotations Without Active Animator ──

        [Test]
        public void SeatedPoseController_WithoutActiveControllerAnimator_DoesNotCompoundBoneRotations()
        {
            GameObject root = TrackGo("RemoteOccupant");
            var pose = root.AddComponent<SeatedPoseController>();

            GameObject childAnimGo = TrackGo("Avatar");
            childAnimGo.transform.SetParent(root.transform, false);
            var animator = childAnimGo.AddComponent<Animator>(); // no RuntimeAnimatorController

            GameObject spine = TrackGo("Spine");
            spine.transform.SetParent(childAnimGo.transform, false);
            Quaternion initialRot = Quaternion.Euler(10f, 20f, 30f);
            spine.transform.rotation = initialRot;

            SetPrivateField(pose, "targetAnimator", animator);
            SetPrivateField(pose, "alwaysSeated", true);
            SetPrivateField(pose, "_spine", spine.transform);
            SetPrivateField(pose, "_bonesResolved", true);

            for (int i = 0; i < 10; i++)
                InvokePrivate(pose, "LateUpdate");

            Assert.That(Quaternion.Angle(spine.transform.rotation, initialRot), Is.LessThan(0.001f));

            // Also safe when targetAnimator is null
            SetPrivateField(pose, "targetAnimator", null);
            Assert.DoesNotThrow(() => InvokePrivate(pose, "LateUpdate"));
            Assert.That(Quaternion.Angle(spine.transform.rotation, initialRot), Is.LessThan(0.001f));
        }

        // ── Bước 2: Declarative .ui-blocks-click class & UXML tagging ──

        [Test]
        public void ClickToMoveController_UiBlocksClickClass_BlocksWorldRaycast_AndAllModalsTaggedInUxml()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            var blockingContainer = new UnityEngine.UIElements.VisualElement();
            blockingContainer.AddToClassList(ClickToMoveController.UiBlocksClickClass);
            var blockingChild = new UnityEngine.UIElements.Label("Modal text");
            blockingContainer.Add(blockingChild);
            root.Add(blockingContainer);

            var plainContainer = new UnityEngine.UIElements.VisualElement();
            var plainChild = new UnityEngine.UIElements.Label("Background hint");
            plainContainer.Add(plainChild);
            root.Add(plainContainer);

            Assert.That(ClickToMoveController.IsBlockingUiElement(blockingChild, root), Is.True);
            Assert.That(ClickToMoveController.IsBlockingUiElement(plainChild, root), Is.False);

            string projectRoot = System.IO.Directory.GetParent(Application.dataPath).FullName;
            var expectedTagged = new Dictionary<string, string[]>
            {
                { "Assets/UI/FocusSessionHUD.uxml", new[] { "TimerWidget", "SessionSetupModal", "CancelSessionModal", "CompletionModal", "RenameProfileModal", "ErrorBanner" } },
                { "Assets/UI/CampusMapHUD.uxml", new[] { "CampusMapBackdrop" } },
                { "Assets/UI/LibraryOccupancyHUD.uxml", new[] { "TabRosterBackdrop", "TabRosterCard" } },
                { "Assets/UI/SystemMenu.uxml", new[] { "ExitMenuBackdrop" } },
                { "Assets/UI/LibraryChat.uxml", new[] { "chat-body", "chat-header" } },
                { "Assets/UI/DormAtmosphereHUD.uxml", new[] { "dorm-control-bar" } }
            };

            foreach (var pair in expectedTagged)
            {
                string xml = System.IO.File.ReadAllText(System.IO.Path.Combine(projectRoot, pair.Key));
                var doc = new System.Xml.XmlDocument();
                Assert.DoesNotThrow(() => doc.LoadXml(xml), $"{pair.Key} must remain valid XML.");

                foreach (string elementName in pair.Value)
                {
                    var node = doc.SelectSingleNode($"//*[@name='{elementName}']");
                    Assert.That(node, Is.Not.Null, $"Element '{elementName}' not found in {pair.Key}.");
                    string classAttr = node.Attributes?["class"]?.Value ?? string.Empty;
                    Assert.That(
                        classAttr.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries),
                        Does.Contain(ClickToMoveController.UiBlocksClickClass),
                        $"Element '{elementName}' in {pair.Key} must carry class '{ClickToMoveController.UiBlocksClickClass}'.");
                }
            }
        }

        // ── Bước 3: Mid-walk seat claim conflict & active Pomodoro stand-up guard ──

        [Test]
        public void ClickToMoveController_MidWalkSeatTaken_RejectsAndDoesNotSitOrFireSeatClicked()
        {
            GameObject go = TrackGo("Player_MidWalkConflict");
            go.AddComponent<NavMeshAgent>();
            var controller = go.AddComponent<ClickToMoveController>();
            InvokePrivate(controller, "Awake");
            InvokePrivate(controller, "ApplySeatedState", false);

            bool seatClicked = false;
            int rejectedSeatId = -1;
            controller.OnSeatClicked += () => seatClicked = true;
            controller.OnSeatRejected += id => rejectedSeatId = id;
            controller.SeatCanClaimGuard = _ => false;

            SetPrivateField(controller, "_pendingSeatId", 5);
            SetPrivateField(controller, "_returningToSit", true);
            SetPrivateField(controller, "_onSeatedCallback", (Action)(() => seatClicked = true));

            InvokePrivate(controller, "TryCommitSeatedArrival");

            Assert.That(controller.IsSeated, Is.False);
            Assert.That(seatClicked, Is.False, "Must not open SessionSetupModal when seat was taken mid-walk.");
            Assert.That(rejectedSeatId, Is.EqualTo(5));
            Assert.That(GetPrivateField<int?>(controller, "_pendingSeatId"), Is.Null);
        }

        [Test]
        public void ClickToMoveController_ToggleSitOrStand_WhenBlockedByGuard_StaysSeatedAndFiresBlockedEvent()
        {
            GameObject go = TrackGo("Player_StandUpGuard");
            go.AddComponent<NavMeshAgent>();
            var controller = go.AddComponent<ClickToMoveController>();
            InvokePrivate(controller, "Awake");
            InvokePrivate(controller, "ApplySeatedState", true);

            bool blockedFired = false;
            controller.CanStandUpGuard = () => false;
            controller.OnStandUpBlocked += () => blockedFired = true;

            controller.ToggleSitOrStand();
            Assert.That(controller.IsSeated, Is.True, "Player must stay seated when CanStandUpGuard blocks stand-up.");
            Assert.That(blockedFired, Is.True);

            // Force-vacate / cancel-session calling StandUp() directly must still succeed unconditionally.
            controller.StandUp();
            Assert.That(controller.IsSeated, Is.False);
        }

        // ── Bước 5: Idle CPU stop & Dorm camera rapid re-sit fix ──

        [Test]
        public void DormAtmosphereController_TransitionConvergesAndStopsUpdating()
        {
            GameObject atmoGo = TrackGo("DormAtmo_Converge");
            var atmo = atmoGo.AddComponent<DormAtmosphereController>();
            SetPrivateField(atmo, "transitionSpeed", 5000f);

            InvokePrivate(atmo, "Start");
            Assert.That(atmo.IsTransitioning, Is.False);

            atmo.SetMood(DormMood.NightRain);
            Assert.That(atmo.IsTransitioning, Is.True);

            for (int i = 0; i < 40 && atmo.IsTransitioning; i++)
                InvokePrivate(atmo, "Update");

            Assert.That(atmo.IsTransitioning, Is.False, "DormAtmosphereController should stop updating once converged.");
        }

        [Test]
        public void DormFocusCameraController_RapidReSitDuringReturnBlend_PreservesOriginalRoamPose()
        {
            GameObject camGo = TrackGo("Cam_ReSit");
            var cam = camGo.AddComponent<Camera>();
            var camFollow = camGo.AddComponent<CameraFollow>();
            Vector3 originalRoamPos = new Vector3(0f, 10f, -8f);
            camGo.transform.position = originalRoamPos;
            camGo.transform.rotation = Quaternion.Euler(45f, 0f, 0f);

            GameObject focusGo = TrackGo("FocusCam_ReSit");
            var focusCtrl = focusGo.AddComponent<DormFocusCameraController>();
            SetPrivateField(focusCtrl, "targetCamera", cam);
            SetPrivateField(focusCtrl, "cameraFollow", camFollow);

            focusCtrl.SetFocusMode(true);
            focusCtrl.SetFocusMode(false);
            Assert.That(GetPrivateField<bool>(focusCtrl, "_returningToRoam"), Is.True);

            // Simulate user sitting back down while camera is halfway through returning to roam
            camGo.transform.position = new Vector3(1f, 5f, -2f);
            focusCtrl.SetFocusMode(true);

            Assert.That(GetPrivateField<Vector3>(focusCtrl, "_savedRoamPos"), Is.EqualTo(originalRoamPos));
        }

        [Test]
        public void CameraFollow_CachesFixedRotation_AcrossLateUpdates()
        {
            GameObject camGo = TrackGo("Cam_Cache");
            var camFollow = camGo.AddComponent<CameraFollow>();
            InvokePrivate(camFollow, "Start");

            Quaternion expected = CameraFollow.ComputeFixedRotation(50f, 0f);
            Assert.That(Quaternion.Angle(camGo.transform.rotation, expected), Is.LessThan(0.001f));
            Assert.That(GetPrivateField<float>(camFollow, "_cachedPitch"), Is.EqualTo(50f));
            Assert.That(GetPrivateField<float>(camFollow, "_cachedYaw"), Is.EqualTo(0f));
        }

        // ── Bước 6: URP shadow tuning & no 6-pass point-light shadow on Dorm lamp ──

        [Test]
        public void DormAtmosphereController_Awake_DisablesPointLightShadow_AndUrpShadowsAreTuned()
        {
            GameObject lampGo = TrackGo("DeskLamp_PointShadowTest");
            var lampLight = lampGo.AddComponent<Light>();
            lampLight.type = LightType.Point;
            lampLight.shadows = LightShadows.Soft;

            GameObject atmoGo = TrackGo("DormAtmo_ShadowTest");
            var atmo = atmoGo.AddComponent<DormAtmosphereController>();
            SetPrivateField(atmo, "deskLampLight", lampLight);

            InvokePrivate(atmo, "Awake");
            Assert.That(lampLight.shadows, Is.EqualTo(LightShadows.None),
                "Dorm desk lamp point light must disable shadows to avoid 6 cubemap passes per frame.");

            string projectRoot = System.IO.Directory.GetParent(Application.dataPath).FullName;
            string urpAsset = System.IO.File.ReadAllText(System.IO.Path.Combine(projectRoot, "Assets/Settings/PC_RPAsset.asset"));
            Assert.That(urpAsset, Does.Contain("m_ShadowDistance: 24"));
            Assert.That(urpAsset, Does.Contain("m_ShadowCascadeCount: 2"));
            Assert.That(urpAsset, Does.Contain("m_SoftShadowQuality: 2"));
            Assert.That(urpAsset, Does.Contain("m_AdditionalLightsShadowmapResolution: 1024"));
        }

        [Test]
        public void SceneVolumeProfiles_HaveSerializedComponentsWithoutNullSlots()
        {
            string projectRoot = System.IO.Directory.GetParent(Application.dataPath).FullName;

            string dormProfile = System.IO.File.ReadAllText(System.IO.Path.Combine(projectRoot, "Assets/Art/Materials/DormRoom3D/DormRoom3D_VolumeProfile.asset"));
            Assert.That(dormProfile, Does.Not.Contain("- {fileID: 0}"), "DormRoom3D_VolumeProfile.asset must not contain null component slots.");
            Assert.That(dormProfile, Does.Contain("m_Name: Tonemapping"));
            Assert.That(dormProfile, Does.Contain("m_Name: Bloom"));
            Assert.That(dormProfile, Does.Contain("m_Name: ColorAdjustments"));
            Assert.That(dormProfile, Does.Contain("m_Name: Vignette"));

            string libProfile = System.IO.File.ReadAllText(System.IO.Path.Combine(projectRoot, "Assets/Art/Materials/LibraryRoom3D/Library3D_PostFX.asset"));
            Assert.That(libProfile, Does.Not.Contain("- {fileID: 0}"), "Library3D_PostFX.asset must not contain null component slots.");
            Assert.That(libProfile, Does.Contain("m_Name: Tonemapping"));
            Assert.That(libProfile, Does.Contain("m_Name: Bloom"));
            Assert.That(libProfile, Does.Contain("m_Name: Vignette"));
        }

        [Test]
        public void RemoteSeatOccupant_StyleHashAndNameplateWidth_AreDeterministicAndBounded()
        {
            int idxA1 = RemoteSeatOccupant.ComputeDeterministicStyleIndex("user-123:shirt", 7);
            int idxA2 = RemoteSeatOccupant.ComputeDeterministicStyleIndex("user-123:shirt", 7);
            Assert.That(idxA1, Is.EqualTo(idxA2));
            Assert.That(idxA1, Is.InRange(0, 6));

            Assert.That(RemoteSeatOccupant.ComputeNameplateWidth("An"), Is.EqualTo(0.68f).Within(0.001f));
            Assert.That(RemoteSeatOccupant.ComputeNameplateWidth("Một cái tên rất dài hơn 18 ký tự"), Is.EqualTo(1.52f).Within(0.001f));
            Assert.That(RemoteSeatOccupant.ComputeNameplateWidth("Minh Khoa"), Is.InRange(0.68f, 1.52f));
        }
    }
}
