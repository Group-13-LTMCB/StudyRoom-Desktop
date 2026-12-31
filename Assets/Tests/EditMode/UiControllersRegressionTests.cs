using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CozyFocus.Models;
using CozyFocus.Network;
using CozyFocus.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CozyFocus.Tests.EditMode
{
    public class UiControllersRegressionTests
    {
        private readonly List<UnityEngine.Object> _createdObjects = new List<UnityEngine.Object>();
        private float _savedListenerVolume;
        private Func<bool> _savedEscInterceptor;

        [SetUp]
        public void SetUp()
        {
            _savedListenerVolume = AudioListener.volume;
            _savedEscInterceptor = SystemMenuController.ExternalEscapeInterceptor;
            SystemMenuController.ExternalEscapeInterceptor = null;
            SystemMenuController.ClearEscapeHandlers();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();

            AudioListener.volume = _savedListenerVolume;
            SystemMenuController.ExternalEscapeInterceptor = _savedEscInterceptor;
            SystemMenuController.ClearEscapeHandlers();
            CozyFocus.Core.AuthService.ClearSavedSessionStatic();
        }

        [Test]
        public void SystemMenuController_SubsystemReset_ClearsStaticInstanceAndEscapeInterceptor()
        {
            SystemMenuController.ExternalEscapeInterceptor = () => true;
            SystemMenuController.PushEscapeHandler(new object(), () => true);

            MethodInfo reset = typeof(SystemMenuController).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(reset, "SystemMenuController must define SubsystemRegistration ResetStatics.");
            reset.Invoke(null, null);

            Assert.IsNull(SystemMenuController.Instance);
            Assert.IsNull(SystemMenuController.ExternalEscapeInterceptor);
            Assert.AreEqual(0, SystemMenuController.ActiveEscapeHandlerCount);
        }

        [Test]
        public void LoginUIController_ReEnable_DoesNotDoubleSubscribeOrClobberOtherEscapeInterceptor()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var loginUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LoginScreen.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(loginUxml);

            Func<bool> priorInterceptor = () => false;
            SystemMenuController.ExternalEscapeInterceptor = priorInterceptor;

            var go = new GameObject("LoginUI_TestHost");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = loginUxml;

            var loginUi = go.AddComponent<LoginUIController>();
            go.SetActive(true);
            InvokePrivateMethod(loginUi, "Awake");
            InvokePrivateMethod(loginUi, "OnEnable");

            // Simulate SystemMenuController logout toggle on LoginScene (OnDisable -> OnEnable)
            InvokePrivateMethod(loginUi, "OnDisable");
            InvokePrivateMethod(loginUi, "OnEnable");
            InvokePrivateMethod(loginUi, "OnDisable");
            InvokePrivateMethod(loginUi, "OnEnable");

            FieldInfo rememberCheckedField = typeof(LoginUIController).GetField("_isRememberMeChecked", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo rememberBtnField = typeof(LoginUIController).GetField("_rememberMeBoxButton", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo pwdVisibleField = typeof(LoginUIController).GetField("_isPasswordVisible", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo pwdBtnField = typeof(LoginUIController).GetField("_togglePasswordVisibilityButton", BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.IsNotNull(rememberCheckedField);
            Assert.IsNotNull(rememberBtnField);
            Assert.IsNotNull(pwdVisibleField);
            Assert.IsNotNull(pwdBtnField);

            bool beforeRemember = (bool)rememberCheckedField.GetValue(loginUi);
            InvokeButtonClicked((Button)rememberBtnField.GetValue(loginUi));
            Assert.AreEqual(!beforeRemember, (bool)rememberCheckedField.GetValue(loginUi), "RememberMe should toggle exactly once per click after re-enable.");

            bool beforePwdVisible = (bool)pwdVisibleField.GetValue(loginUi);
            InvokeButtonClicked((Button)pwdBtnField.GetValue(loginUi));
            Assert.AreEqual(!beforePwdVisible, (bool)pwdVisibleField.GetValue(loginUi), "Password visibility should toggle exactly once per click after re-enable.");

            // Another modal registers on top -> disabling LoginUIController must remove ONLY itself and keep otherModal active
            var otherOwner = new object();
            bool otherCalled = false;
            SystemMenuController.PushEscapeHandler(otherOwner, () =>
            {
                otherCalled = true;
                return true;
            });
            InvokePrivateMethod(loginUi, "OnDisable");
            Assert.IsTrue(SystemMenuController.TryInvokeEscapeHandlers());
            Assert.IsTrue(otherCalled, "Other modal on top of ESC stack must remain active after LoginUIController disables.");

            // Re-enable on top of priorInterceptor fallback -> disabling restores priorInterceptor fallback cleanly
            SystemMenuController.RemoveEscapeHandler(otherOwner);
            SystemMenuController.ExternalEscapeInterceptor = priorInterceptor;
            InvokePrivateMethod(loginUi, "OnEnable");
            Assert.AreEqual(1, SystemMenuController.ActiveEscapeHandlerCount);
            InvokePrivateMethod(loginUi, "OnDisable");
            Assert.AreEqual(0, SystemMenuController.ActiveEscapeHandlerCount);
            Assert.AreSame(priorInterceptor, SystemMenuController.ExternalEscapeInterceptor);
        }

        [Test]
        public void LibraryChatController_ConcurrentConnectTransportAsync_DisposesSupersededAndKeepsLatest()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var chatUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LibraryChat.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(chatUxml);

            var go = new GameObject("LibraryChat_TestHost");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = chatUxml;

            var chat = go.AddComponent<LibraryChatController>();
            SetPrivateField(chat, "_standaloneTestMode", true);
            SetPrivateField(chat, "_useMockTransport", true);

            var t1 = new ControlledChatTransport(waitForManualConnect: true);
            var t2 = new ControlledChatTransport(waitForManualConnect: false);
            int callIndex = 0;
            Func<bool, IChatTransport> factory = _ =>
            {
                callIndex++;
                return callIndex == 1 ? t1 : t2;
            };
            SetPrivateField(chat, "_transportFactory", factory);

            go.SetActive(true);
            InvokePrivateMethod(chat, "OnEnable");

            // OnEnable already triggered ConnectTransportAsync #1 (pending on t1.ConnectAsync)
            Assert.AreEqual(1, callIndex);
            Assert.IsFalse(t1.IsDisposed);

            // Trigger concurrent ReconnectToCurrentRoomChannel -> cancels #1, starts #2
            chat.ReconnectToCurrentRoomChannel();
            t1.CompleteConnect();

            Assert.AreEqual(2, callIndex);
            Assert.IsTrue(t1.IsDisposed, "Superseded transport #1 must be disposed.");
            Assert.IsTrue(t2.IsConnected, "Latest transport #2 must remain connected.");
            Assert.IsFalse(t2.IsDisposed);

            FieldInfo transportField = typeof(LibraryChatController).GetField("_transport", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreSame(t2, transportField.GetValue(chat));

            chat.enabled = false;
            InvokePrivateMethod(chat, "OnDisable");
            Assert.IsTrue(t2.IsDisposed, "Disabling controller must dispose active transport.");
            Assert.IsNull(transportField.GetValue(chat));
        }

        [Test]
        public void CampusMapHudController_UpdatesBadgeClassesAndPreservesLibraryHereLabel()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var campusUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/CampusMapHUD.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(campusUxml);

            var go = new GameObject("CampusMap_TestHost");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = campusUxml;

            var hud = go.AddComponent<CampusMapHudController>();
            go.SetActive(true);
            InvokePrivateMethod(hud, "OnEnable");

            VisualElement root = doc.rootVisualElement;
            VisualElement badgeDorm = root.Q<VisualElement>("BadgeDorm");
            Label labelDorm = root.Q<Label>("LabelDormStatus");
            VisualElement badgeLibrary = root.Q<VisualElement>("BadgeLibrary");
            Label labelLibrary = root.Q<Label>("LabelLibraryStatus");
            VisualElement badgeCamp = root.Q<VisualElement>("BadgeCamp");

            string activeSceneName = SceneManager.GetActiveScene().name;

            // Case 1: Player is in Dorm
            SetPrivateField(hud, "dormSceneName", activeSceneName);
            SetPrivateField(hud, "librarySceneName", "__OtherLibraryScene__");
            InvokePrivateMethod(hud, "RefreshCardStates");
            hud.SetLibraryOccupancy(7, 20);

            Assert.IsTrue(badgeDorm.ClassListContains("campus-status-badge--here"));
            Assert.IsFalse(badgeDorm.ClassListContains("campus-status-badge--live"));
            Assert.IsTrue(labelDorm.ClassListContains("campus-badge-text--here"));
            Assert.AreEqual("Đang ở đây", labelDorm.text);

            Assert.IsTrue(badgeLibrary.ClassListContains("campus-status-badge--live"));
            Assert.IsFalse(badgeLibrary.ClassListContains("campus-status-badge--here"));
            Assert.IsTrue(labelLibrary.ClassListContains("campus-badge-text--live"));
            Assert.AreEqual("7/20 đang học", labelLibrary.text);

            Assert.IsTrue(badgeCamp.ClassListContains("campus-status-badge--locked"));

            // Case 2: Player is in Library -> SetLibraryOccupancy must NOT overwrite "Đang ở đây"
            SetPrivateField(hud, "dormSceneName", "__OtherDormScene__");
            SetPrivateField(hud, "librarySceneName", activeSceneName);
            InvokePrivateMethod(hud, "RefreshCardStates");
            hud.SetLibraryOccupancy(14, 20);

            Assert.IsTrue(badgeDorm.ClassListContains("campus-status-badge--live"));
            Assert.IsTrue(labelDorm.ClassListContains("campus-badge-text--live"));
            Assert.AreEqual("Phòng riêng", labelDorm.text);

            Assert.IsTrue(badgeLibrary.ClassListContains("campus-status-badge--here"));
            Assert.IsFalse(badgeLibrary.ClassListContains("campus-status-badge--live"));
            Assert.IsTrue(labelLibrary.ClassListContains("campus-badge-text--here"));
            Assert.AreEqual("Đang ở đây", labelLibrary.text);
        }

        [Test]
        public void SystemMenuUxml_ContainsVectorIconElementsWithoutMissingGlyphEmojis()
        {
            var sysUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/SystemMenu.uxml");
            Assert.IsNotNull(sysUxml);

            VisualElement tree = sysUxml.Instantiate();
            string[] forbiddenGlyphs = { "🍃", "↩", "⇄", "⏻" };
            tree.Query<Label>().ForEach(label =>
            {
                foreach (string glyph in forbiddenGlyphs)
                {
                    Assert.IsFalse(
                        label.text != null && label.text.Contains(glyph),
                        $"SystemMenu.uxml label '{label.name}' still contains unsupported glyph '{glyph}'.");
                }
            });

            string[] expectedIcons =
            {
                "SysBrandLeafIcon",
                "SysDividerLeafIcon",
                "SysFooterLeafIcon",
                "SysResumeIcon",
                "SysLogoutIcon",
                "SysQuitIcon"
            };

            foreach (string iconName in expectedIcons)
            {
                VisualElement icon = tree.Q<VisualElement>(iconName);
                Assert.IsNotNull(icon, $"Missing vector icon placeholder '{iconName}' in SystemMenu.uxml.");
            }

            CozyIconBinder.Bind(tree.Q<VisualElement>("SysBrandLeafIcon"), CozyIconType.Leaf, Color.green);
            CozyIconBinder.Bind(tree.Q<VisualElement>("SysResumeIcon"), CozyIconType.ReturnArrow, Color.white);
            CozyIconBinder.Bind(tree.Q<VisualElement>("SysLogoutIcon"), CozyIconType.Logout, Color.black);
            CozyIconBinder.Bind(tree.Q<VisualElement>("SysQuitIcon"), CozyIconType.Power, Color.white);
        }

        [Test]
        public void LogoutHudController_RenameModal_TogglesAndSyncsDisplayNameLabel()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var focusUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/FocusSessionHUD.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(focusUxml);

            CozyFocus.Core.StudentDisplayNameService.SetLocalCachedDisplayName("Minh Khoa");

            var go = new GameObject("FocusHud_RenameTestHost");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = focusUxml;

            var hud = go.AddComponent<LogoutHudController>();
            go.SetActive(true);
            InvokePrivateMethod(hud, "Awake");
            InvokePrivateMethod(hud, "OnEnable");

            VisualElement root = doc.rootVisualElement;
            Label usernameLabel = root.Q<Label>("ProfileUsernameLabel");
            Button editBtn = root.Q<Button>("UsernameEditButton");
            VisualElement renameModal = root.Q<VisualElement>("RenameProfileModal");
            TextField renameInput = root.Q<TextField>("RenameDisplayNameInput");

            Assert.IsNotNull(usernameLabel);
            Assert.IsNotNull(editBtn);
            Assert.IsNotNull(renameModal);
            Assert.IsNotNull(renameInput);
            Assert.AreEqual("Minh Khoa", usernameLabel.text);
            Assert.IsFalse(hud.IsRenameModalOpen);

            InvokeButtonClicked(editBtn);
            Assert.IsTrue(hud.IsRenameModalOpen);
            Assert.AreEqual("Minh Khoa", renameInput.value);

            Assert.IsTrue(SystemMenuController.TryInvokeEscapeHandlers(), "ESC should close the rename modal.");
            Assert.IsFalse(hud.IsRenameModalOpen);

            CozyFocus.Core.StudentDisplayNameService.SetLocalCachedDisplayName("Noer");
            Assert.AreEqual("Noer", usernameLabel.text);
        }

        [Test]
        public void SystemMenuController_EscapeStack_HandlesOutOfOrderCloseAndDeadUnityObjects()
        {
            var ownerA = new object();
            var ownerB = new object();
            var calls = new List<string>();

            SystemMenuController.PushEscapeHandler(ownerA, () =>
            {
                calls.Add("A");
                return true;
            });
            SystemMenuController.PushEscapeHandler(ownerB, () =>
            {
                calls.Add("B");
                return true;
            });

            // Close A out-of-order while B stays on top -> B must still handle ESC
            SystemMenuController.RemoveEscapeHandler(ownerA);
            Assert.AreEqual(1, SystemMenuController.ActiveEscapeHandlerCount);
            Assert.IsTrue(SystemMenuController.TryInvokeEscapeHandlers());
            CollectionAssert.AreEqual(new[] { "B" }, calls);

            SystemMenuController.RemoveEscapeHandler(ownerB);
            Assert.AreEqual(0, SystemMenuController.ActiveEscapeHandlerCount);
            Assert.IsFalse(SystemMenuController.TryInvokeEscapeHandlers());

            // Dead Unity Object owner is auto-pruned cleanly without throwing
            var deadGo = new GameObject("DeadModalOwner");
            SystemMenuController.PushEscapeHandler(deadGo, () => true);
            UnityEngine.Object.DestroyImmediate(deadGo);
            Assert.IsFalse(SystemMenuController.TryInvokeEscapeHandlers());
            Assert.AreEqual(0, SystemMenuController.ActiveEscapeHandlerCount);
        }

        [Test]
        public void SystemMenuController_OpenAndCloseMenu_TogglesPlayerInputLock()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var sysUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/SystemMenu.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(sysUxml);

            var playerGo = new GameObject("Player_LockTest");
            _createdObjects.Add(playerGo);
            playerGo.AddComponent<UnityEngine.AI.NavMeshAgent>();
            var player = playerGo.AddComponent<CozyFocus.Gameplay.ClickToMoveController>();

            var menuGo = new GameObject("SystemMenu_LockTest");
            _createdObjects.Add(menuGo);
            menuGo.SetActive(false);
            var doc = menuGo.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = sysUxml;
            var menu = menuGo.AddComponent<SystemMenuController>();
            SetPrivateField(menu, "persistAcrossScenes", false);
            menuGo.SetActive(true);
            InvokePrivateMethod(menu, "Awake");
            InvokePrivateMethod(menu, "OnEnable");

            Assert.IsFalse(player.IsInputLocked);
            menu.OpenMenu();
            Assert.IsTrue(player.IsInputLocked, "Opening SystemMenu must lock ClickToMoveController input.");
            menu.CloseMenu();
            Assert.IsFalse(player.IsInputLocked, "Closing SystemMenu must release ClickToMoveController input.");
        }

        [Test]
        public void CampusMapHudController_MandatoryRoomFullModal_CannotBeClosedByButtonOrEsc()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var campusUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/CampusMapHUD.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(campusUxml);

            var go = new GameObject("CampusMap_MandatoryTest");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = campusUxml;

            var hud = go.AddComponent<CampusMapHudController>();
            go.SetActive(true);
            InvokePrivateMethod(hud, "OnEnable");

            hud.ShowNotice("Thư viện đã đủ 20/20 người.", openModalIfClosed: true, forceReturnOnly: true);

            VisualElement backdrop = doc.rootVisualElement.Q<VisualElement>("CampusMapBackdrop");
            Button closeBtn = doc.rootVisualElement.Q<Button>("BtnCloseCampusMap");

            Assert.IsTrue(hud.IsMandatoryExit);
            Assert.IsFalse(backdrop.ClassListContains("hidden"));
            Assert.IsTrue(closeBtn.ClassListContains("hidden"));

            hud.CloseModal();
            Assert.IsFalse(backdrop.ClassListContains("hidden"), "Mandatory room-full modal must ignore CloseModal().");
            Assert.IsFalse(SystemMenuController.TryInvokeEscapeHandlers(), "ESC must not dismiss mandatory room-full modal.");
            Assert.IsFalse(backdrop.ClassListContains("hidden"));
        }

        [Test]
        public void LibraryChatController_SendFailure_MarksMessageAsFailed_AndUpdatesCharCounter()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var chatUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LibraryChat.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(chatUxml);

            var go = new GameObject("LibraryChat_SendFailTest");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = chatUxml;

            var chat = go.AddComponent<LibraryChatController>();
            SetPrivateField(chat, "_standaloneTestMode", true);
            SetPrivateField(chat, "_useMockTransport", true);

            var failingTransport = new FailingSendChatTransport();
            Func<bool, IChatTransport> factory = _ => failingTransport;
            SetPrivateField(chat, "_transportFactory", factory);

            go.SetActive(true);
            InvokePrivateMethod(chat, "OnEnable");

            TextField input = doc.rootVisualElement.Q<TextField>("chat-input-field");
            Label counter = doc.rootVisualElement.Q<Label>("chat-char-count");
            ScrollView list = doc.rootVisualElement.Q<ScrollView>("chat-message-list");
            Assert.IsNotNull(input);
            Assert.IsNotNull(counter);
            Assert.IsNotNull(list);

            input.value = "Xin chào cả phòng!";
            InvokePrivateMethod(chat, "TrySendMessage");
            InvokePrivateMethod(chat, "Update");

            Assert.AreEqual("0/200", counter.text);
            Assert.AreEqual(1, list.contentContainer.childCount);
            Label msgLabel = list.contentContainer.ElementAt(0).Q<Label>(className: "chat-message-label");
            Assert.IsNotNull(msgLabel);
            Assert.IsTrue(msgLabel.ClassListContains("chat-message-label--failed"));
            StringAssert.Contains("(gửi lỗi)", msgLabel.text);

            InvokePrivateMethod(chat, "OnDisable");
        }

        [Test]
        public void LibraryChatController_RoomFull_DisconnectsTransportAndDisablesInput()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var chatUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LibraryChat.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(chatUxml);

            var go = new GameObject("LibraryChat_RoomFullTest");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = chatUxml;

            var chat = go.AddComponent<LibraryChatController>();
            SetPrivateField(chat, "_standaloneTestMode", true);
            SetPrivateField(chat, "_useMockTransport", true);

            var transport = new ControlledChatTransport(waitForManualConnect: false);
            Func<bool, IChatTransport> factory = _ => transport;
            SetPrivateField(chat, "_transportFactory", factory);

            go.SetActive(true);
            InvokePrivateMethod(chat, "OnEnable");
            Assert.IsTrue(transport.IsConnected);

            InvokePrivateMethod(chat, "HandleRoomFull");

            FieldInfo transportField = typeof(LibraryChatController).GetField("_transport", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNull(transportField.GetValue(chat));
            Assert.IsTrue(transport.IsDisposed);

            TextField input = doc.rootVisualElement.Q<TextField>("chat-input-field");
            Button sendBtn = doc.rootVisualElement.Q<Button>("chat-send-btn");
            Label statusLabel = doc.rootVisualElement.Q<Label>("chat-status-label");
            Assert.IsFalse(input.enabledSelf);
            Assert.IsFalse(sendBtn.enabledSelf);
            Assert.AreEqual("Phòng đã đầy (20/20)", statusLabel.text);

            InvokePrivateMethod(chat, "OnDisable");
        }

        [Test]
        public void FocusTimerController_HandleTimerTick_ThrottlesTextAndProgressRingUpdates()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var focusUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/FocusSessionHUD.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(focusUxml);

            var go = new GameObject("FocusTimer_ThrottleTest");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = focusUxml;

            var timer = go.AddComponent<FocusTimerController>();
            go.SetActive(true);
            InvokePrivateMethod(timer, "Awake");
            InvokePrivateMethod(timer, "Start");

            SetPrivateField(timer, "_totalDurationSeconds", 1500f);
            Label timerLabel = doc.rootVisualElement.Q<Label>("TimerLabel");
            Assert.IsNotNull(timerLabel);

            MethodInfo tickMethod = typeof(FocusTimerController).GetMethod("HandleTimerTick", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo lastSecField = typeof(FocusTimerController).GetField("_lastDisplayedTotalSeconds", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo lastProgField = typeof(FocusTimerController).GetField("_lastPaintedProgress", BindingFlags.Instance | BindingFlags.NonPublic);

            tickMethod.Invoke(timer, new object[] { 1500f });
            Assert.AreEqual("25:00", timerLabel.text);
            Assert.AreEqual(1500, (int)lastSecField.GetValue(timer));
            Assert.AreEqual(1f, (float)lastProgField.GetValue(timer), 0.0001f);

            // Sub-second tick with < 0.002 progress delta must skip redundant text & ring repaint
            tickMethod.Invoke(timer, new object[] { 1499.9f });
            Assert.AreEqual(1500, (int)lastSecField.GetValue(timer));
            Assert.AreEqual(1f, (float)lastProgField.GetValue(timer), 0.0001f);

            // Tick crossing both 1-second boundary and >= 0.002 progress threshold updates both
            tickMethod.Invoke(timer, new object[] { 1496.5f });
            Assert.AreEqual("24:57", timerLabel.text);
            Assert.AreEqual(1497, (int)lastSecField.GetValue(timer));
            Assert.AreEqual(1496.5f / 1500f, (float)lastProgField.GetValue(timer), 0.0001f);
        }

        [Test]
        public void FocusTimerController_ZenMode_NotifiesSubscribersAndResetsOnDisable()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var focusUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/FocusSessionHUD.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(focusUxml);

            var events = new List<bool>();
            Action<bool> handler = val => events.Add(val);
            FocusTimerController.OnZenModeChanged += handler;

            try
            {
                var go = new GameObject("FocusTimer_ZenTest");
                _createdObjects.Add(go);
                go.SetActive(false);

                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = panelSettings;
                doc.visualTreeAsset = focusUxml;

                var timer = go.AddComponent<FocusTimerController>();
                go.SetActive(true);
                InvokePrivateMethod(timer, "Awake");
                InvokePrivateMethod(timer, "Start");

                MethodInfo setZen = typeof(FocusTimerController).GetMethod("SetZenMode", BindingFlags.Instance | BindingFlags.NonPublic);
                setZen.Invoke(timer, new object[] { true });
                InvokePrivateMethod(timer, "OnDisable");

                CollectionAssert.AreEqual(new[] { true, false }, events);
            }
            finally
            {
                FocusTimerController.OnZenModeChanged -= handler;
            }
        }

        [Test]
        public void SystemMenuController_AudioSliders_SyncWithAudioManagerVolumeAndMute()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var sysUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/SystemMenu.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(sysUxml);

            bool hadMuted = PlayerPrefs.HasKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey);
            int prevMuted = PlayerPrefs.GetInt(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey, 0);
            bool hadBgm = PlayerPrefs.HasKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey);
            float prevBgm = PlayerPrefs.GetFloat(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey, 0.6f);
            bool hadSfx = PlayerPrefs.HasKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.SfxVolumeKey);
            float prevSfx = PlayerPrefs.GetFloat(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.SfxVolumeKey, 0.85f);

            try
            {
                var audioGo = new GameObject("AudioManager_MenuTest");
                _createdObjects.Add(audioGo);
                var audioMgr = audioGo.AddComponent<CozyFocus.Core.AudioManager>();
                audioMgr.SetMuted(false);
                audioMgr.SetBgmVolume(0.5f);
                audioMgr.SetSfxVolume(0.8f);

                var menuGo = new GameObject("SystemMenu_AudioTest");
                _createdObjects.Add(menuGo);
                menuGo.SetActive(false);

                var doc = menuGo.AddComponent<UIDocument>();
                doc.panelSettings = panelSettings;
                doc.visualTreeAsset = sysUxml;

                var menu = menuGo.AddComponent<SystemMenuController>();
                SetPrivateField(menu, "persistAcrossScenes", false);
                menuGo.SetActive(true);
                InvokePrivateMethod(menu, "Awake");
                InvokePrivateMethod(menu, "OnEnable");

                Slider bgmSlider = doc.rootVisualElement.Q<Slider>("SysBgmVolumeSlider");
                Slider sfxSlider = doc.rootVisualElement.Q<Slider>("SysSfxVolumeSlider");
                Button muteBtn = doc.rootVisualElement.Q<Button>("SysMuteToggleButton");
                Assert.IsNotNull(bgmSlider);
                Assert.IsNotNull(sfxSlider);
                Assert.IsNotNull(muteBtn);

                Assert.AreEqual(50f, bgmSlider.value, 0.5f);
                Assert.AreEqual(80f, sfxSlider.value, 0.5f);

                bgmSlider.value = 30f;
                sfxSlider.value = 40f;
                Assert.AreEqual(0.30f, audioMgr.BgmVolume, 0.01f);
                Assert.AreEqual(0.40f, audioMgr.SfxVolume, 0.01f);

                InvokeButtonClicked(muteBtn);
                Assert.IsTrue(audioMgr.IsMuted);
                Assert.AreEqual("Đang tắt tiếng", muteBtn.text);

                InvokePrivateMethod(menu, "OnDisable");
            }
            finally
            {
                if (hadMuted) PlayerPrefs.SetInt(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey, prevMuted);
                else PlayerPrefs.DeleteKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey);
                if (hadBgm) PlayerPrefs.SetFloat(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey, prevBgm);
                else PlayerPrefs.DeleteKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey);
                if (hadSfx) PlayerPrefs.SetFloat(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.SfxVolumeKey, prevSfx);
                else PlayerPrefs.DeleteKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.SfxVolumeKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void LoginUIController_OtpResendCooldown_ComputesRemainingSecondsCorrectly()
        {
            Assert.AreEqual(60, LoginUIController.ComputeRemainingCooldownSeconds(100f, 40f));
            Assert.AreEqual(1, LoginUIController.ComputeRemainingCooldownSeconds(100f, 99.1f));
            Assert.AreEqual(0, LoginUIController.ComputeRemainingCooldownSeconds(100f, 100f));
            Assert.AreEqual(0, LoginUIController.ComputeRemainingCooldownSeconds(100f, 120f));
        }

        [Test]
        public void SystemMenuController_ConsumeEscapeThisFrame_MarksCurrentFrameConsumedAndResetsOnClear()
        {
            SystemMenuController.ClearEscapeHandlers();
            Assert.IsFalse(SystemMenuController.IsEscapeConsumedThisFrame);

            SystemMenuController.ConsumeEscapeThisFrame();
            Assert.IsTrue(SystemMenuController.IsEscapeConsumedThisFrame);

            SystemMenuController.ClearEscapeHandlers();
            Assert.IsFalse(SystemMenuController.IsEscapeConsumedThisFrame);
        }

        [Test]
        public void LibraryChatController_EscapeHandler_CollapsesPanelAndShowsReconnectOnConnectFailure()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var chatUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LibraryChat.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(chatUxml);

            var go = new GameObject("LibraryChat_EscReconnectTest");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = chatUxml;

            var chat = go.AddComponent<LibraryChatController>();
            SetPrivateField(chat, "_standaloneTestMode", true);
            SetPrivateField(chat, "_useMockTransport", true);
            Func<bool, IChatTransport> factory = _ => new ControlledChatTransport(waitForManualConnect: false);
            SetPrivateField(chat, "_transportFactory", factory);

            go.SetActive(true);
            InvokePrivateMethod(chat, "OnEnable");

            MethodInfo setCollapsed = typeof(LibraryChatController).GetMethod("SetPanelCollapsed", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(setCollapsed);
            setCollapsed.Invoke(chat, new object[] { false });
            Assert.AreEqual(1, SystemMenuController.ActiveEscapeHandlerCount);

            Assert.IsTrue(SystemMenuController.TryInvokeEscapeHandlers());
            Assert.AreEqual(0, SystemMenuController.ActiveEscapeHandlerCount);

            // Simulate error status -> reconnect button must become visible
            MethodInfo setStatus = typeof(LibraryChatController).GetMethod("SetConnectionStatus", BindingFlags.Instance | BindingFlags.NonPublic);
            Type statusKindEnum = typeof(LibraryChatController).GetNestedType("StatusKind", BindingFlags.NonPublic);
            object errorKind = Enum.Parse(statusKindEnum, "Error");
            setStatus.Invoke(chat, new object[] { "Mất kết nối chat", errorKind });

            Button reconnectBtn = doc.rootVisualElement.Q<Button>("chat-reconnect-btn");
            Assert.IsNotNull(reconnectBtn);
            Assert.IsFalse(reconnectBtn.ClassListContains("chat-reconnect-btn--hidden"));

            InvokePrivateMethod(chat, "OnDisable");
        }

        [Test]
        public void SystemMenuController_SliderDragAboveZero_AutoUnmutesAudio_AndFooterTextReflectsRewardPolicy()
        {
            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var sysUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/SystemMenu.uxml");
            Assert.IsNotNull(panelSettings);
            Assert.IsNotNull(sysUxml);

            bool hadMuted = PlayerPrefs.HasKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey);
            int prevMuted = PlayerPrefs.GetInt(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey, 0);
            bool hadBgm = PlayerPrefs.HasKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey);
            float prevBgm = PlayerPrefs.GetFloat(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey, 0.6f);

            try
            {
                var audioGo = new GameObject("AudioManager_AutoUnmuteTest");
                _createdObjects.Add(audioGo);
                var audioMgr = audioGo.AddComponent<CozyFocus.Core.AudioManager>();
                audioMgr.SetMuted(true);

                var menuGo = new GameObject("SystemMenu_AutoUnmuteTest");
                _createdObjects.Add(menuGo);
                menuGo.SetActive(false);

                var doc = menuGo.AddComponent<UIDocument>();
                doc.panelSettings = panelSettings;
                doc.visualTreeAsset = sysUxml;

                var menu = menuGo.AddComponent<SystemMenuController>();
                SetPrivateField(menu, "persistAcrossScenes", false);
                menuGo.SetActive(true);
                InvokePrivateMethod(menu, "Awake");
                InvokePrivateMethod(menu, "OnEnable");

                Slider bgmSlider = doc.rootVisualElement.Q<Slider>("SysBgmVolumeSlider");
                Assert.IsNotNull(bgmSlider);
                bgmSlider.value = 45f;
                Assert.IsFalse(audioMgr.IsMuted, "Dragging BGM slider above 0 should automatically unmute.");
                Assert.AreEqual(0.45f, audioMgr.BgmVolume, 0.01f);

                bool hasUpdatedFooter = false;
                doc.rootVisualElement.Query<Label>().ForEach(lbl =>
                {
                    Assert.IsFalse(lbl.text == "Phiên học được tự động lưu");
                    if (lbl.text == "ĐRL được cộng khi hoàn thành phiên học")
                        hasUpdatedFooter = true;
                });
                Assert.IsTrue(hasUpdatedFooter);

                InvokePrivateMethod(menu, "OnDisable");
            }
            finally
            {
                if (hadMuted) PlayerPrefs.SetInt(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey, prevMuted);
                else PlayerPrefs.DeleteKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.IsMutedKey);
                if (hadBgm) PlayerPrefs.SetFloat(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey, prevBgm);
                else PlayerPrefs.DeleteKey(CozyFocus.Audio.PlayerPrefsAudioSettingsStorage.BgmVolumeKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void LibraryChatController_FormatUnreadBadgeText_AndQuickCheer_WorkAsExpected()
        {
            Assert.AreEqual(string.Empty, LibraryChatController.FormatUnreadBadgeText(0));
            Assert.AreEqual("3", LibraryChatController.FormatUnreadBadgeText(3));
            Assert.AreEqual("9", LibraryChatController.FormatUnreadBadgeText(9));
            Assert.AreEqual("9+", LibraryChatController.FormatUnreadBadgeText(12));

            string ts = LibraryChatController.FormatLocalTimestamp(1700000000L);
            Assert.AreEqual(5, ts.Length);
            Assert.AreEqual(':', ts[2]);

            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            var chatUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LibraryChat.uxml");
            var go = new GameObject("LibraryChat_QuickCheerTest");
            _createdObjects.Add(go);
            go.SetActive(false);

            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = chatUxml;

            var chat = go.AddComponent<LibraryChatController>();
            SetPrivateField(chat, "_standaloneTestMode", true);
            SetPrivateField(chat, "_useMockTransport", true);
            Func<bool, IChatTransport> factory = _ => new ControlledChatTransport(waitForManualConnect: false);
            SetPrivateField(chat, "_transportFactory", factory);

            go.SetActive(true);
            InvokePrivateMethod(chat, "OnEnable");

            Button cheerBtn = doc.rootVisualElement.Q<Button>("chat-cheer-1");
            ScrollView list = doc.rootVisualElement.Q<ScrollView>("chat-message-list");
            Assert.IsNotNull(cheerBtn);
            Assert.IsNotNull(list);

            InvokeButtonClicked(cheerBtn);
            InvokePrivateMethod(chat, "Update");

            Assert.AreEqual(1, list.contentContainer.childCount);
            Label msgLabel = list.contentContainer.ElementAt(0).Q<Label>(className: "chat-message-label");
            Assert.AreEqual("Cố lên nhé!", msgLabel.text);
            Assert.IsTrue(list.contentContainer.ElementAt(0).ClassListContains("chat-message-row--self"));

            InvokePrivateMethod(chat, "OnDisable");
        }

        [Test]
        public void SceneTransitionOverlay_GetTransitionLabel_ReturnsLocalizedSceneMessages()
        {
            Assert.AreEqual("Đang đến Thư viện VNU...", SceneTransitionOverlay.GetTransitionLabel("LibraryRoom"));
            Assert.AreEqual("Đang về Phòng KTX...", SceneTransitionOverlay.GetTransitionLabel("DormRoom"));
            Assert.AreEqual("Đang trở về màn hình chính...", SceneTransitionOverlay.GetTransitionLabel("LoginScene"));
            Assert.AreEqual("Đang chuyển không gian...", SceneTransitionOverlay.GetTransitionLabel("OtherScene"));
        }

        private sealed class FailingSendChatTransport : IChatTransport
        {
            public bool IsConnected { get; private set; }
            public string CurrentChannelName { get; private set; }

            public event Action<ChatMessage> OnMessageReceived
            {
                add { }
                remove { }
            }

            public event Action<string> OnTransportError
            {
                add { }
                remove { }
            }

            public Task ConnectAsync(string channelName, CancellationToken cancellationToken)
            {
                CurrentChannelName = channelName;
                IsConnected = true;
                return Task.CompletedTask;
            }

            public Task SendMessageAsync(ChatMessage message, CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("Simulated network drop");
            }

            public Task DisconnectAsync()
            {
                IsConnected = false;
                CurrentChannelName = null;
                return Task.CompletedTask;
            }

            public void Dispose()
            {
                IsConnected = false;
                CurrentChannelName = null;
            }
        }

        private static void InvokeButtonClicked(Button button)
        {
            Assert.IsNotNull(button);
            FieldInfo clickedField = typeof(Clickable).GetField("clicked", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(clickedField, "Could not locate Clickable.clicked backing field.");
            var action = clickedField.GetValue(button.clickable) as Action;
            Assert.IsNotNull(action, $"Button '{button.name}' has no clicked subscribers.");
            action.Invoke();
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Field '{fieldName}' not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }

        private static void InvokePrivateMethod(object target, string methodName)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method, $"Method '{methodName}' not found on {target.GetType().Name}");
            method.Invoke(target, null);
        }

        private sealed class ControlledChatTransport : IChatTransport
        {
            private readonly TaskCompletionSource<bool> _connectTcs;

            public ControlledChatTransport(bool waitForManualConnect)
            {
                if (waitForManualConnect)
                    _connectTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            public bool IsConnected { get; private set; }
            public bool IsDisposed { get; private set; }
            public string CurrentChannelName { get; private set; }

            public event Action<ChatMessage> OnMessageReceived;
            public event Action<string> OnTransportError
            {
                add { }
                remove { }
            }

            public async Task ConnectAsync(string channelName, CancellationToken cancellationToken)
            {
                if (_connectTcs != null)
                {
                    using (cancellationToken.Register(() => _connectTcs.TrySetCanceled(cancellationToken)))
                    {
                        await _connectTcs.Task;
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                CurrentChannelName = channelName;
                IsConnected = true;
            }

            public Task SendMessageAsync(ChatMessage message, CancellationToken cancellationToken)
            {
                OnMessageReceived?.Invoke(message);
                return Task.CompletedTask;
            }

            public Task DisconnectAsync()
            {
                IsConnected = false;
                CurrentChannelName = null;
                return Task.CompletedTask;
            }

            public void CompleteConnect()
            {
                _connectTcs?.TrySetResult(true);
            }

            public void Dispose()
            {
                IsConnected = false;
                CurrentChannelName = null;
                IsDisposed = true;
            }
        }
    }
}
