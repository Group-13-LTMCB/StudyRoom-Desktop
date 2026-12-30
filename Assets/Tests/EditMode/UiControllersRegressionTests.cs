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

            var cozyAudioHost = GameObject.Find("[CozyUiAudio]");
            if (cozyAudioHost != null)
                UnityEngine.Object.DestroyImmediate(cozyAudioHost);

            AudioListener.volume = _savedListenerVolume;
            SystemMenuController.ExternalEscapeInterceptor = _savedEscInterceptor;
            CozyUiAudio.SetMuted(false);
            CozyFocus.Core.AuthService.ClearSavedSessionStatic();
        }

        [Test]
        public void CozyUiAudio_SetMuted_DoesNotMutateAudioListenerVolume_AndSubsystemResetClearsMute()
        {
            AudioListener.volume = 0.65f;

            CozyUiAudio.SetMuted(true);
            Assert.IsTrue(CozyUiAudio.IsMuted);
            Assert.AreEqual(0.65f, AudioListener.volume, 0.0001f);

            MethodInfo reset = typeof(CozyUiAudio).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(reset, "CozyUiAudio must define SubsystemRegistration ResetStatics.");
            reset.Invoke(null, null);

            Assert.IsFalse(CozyUiAudio.IsMuted);
            Assert.AreEqual(0.65f, AudioListener.volume, 0.0001f);
        }

        [Test]
        public void SystemMenuController_SubsystemReset_ClearsStaticInstanceAndEscapeInterceptor()
        {
            SystemMenuController.ExternalEscapeInterceptor = () => true;

            MethodInfo reset = typeof(SystemMenuController).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(reset, "SystemMenuController must define SubsystemRegistration ResetStatics.");
            reset.Invoke(null, null);

            Assert.IsNull(SystemMenuController.Instance);
            Assert.IsNull(SystemMenuController.ExternalEscapeInterceptor);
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

            // Another modal registers on top -> disabling LoginUIController must NOT clear it
            Func<bool> otherModal = () => true;
            SystemMenuController.ExternalEscapeInterceptor = otherModal;
            InvokePrivateMethod(loginUi, "OnDisable");
            Assert.AreSame(otherModal, SystemMenuController.ExternalEscapeInterceptor);

            // Re-enable on top of priorInterceptor -> disabling must restore priorInterceptor
            SystemMenuController.ExternalEscapeInterceptor = priorInterceptor;
            InvokePrivateMethod(loginUi, "OnEnable");
            Assert.AreNotSame(priorInterceptor, SystemMenuController.ExternalEscapeInterceptor);
            InvokePrivateMethod(loginUi, "OnDisable");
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

            Assert.IsNotNull(SystemMenuController.ExternalEscapeInterceptor);
            Assert.IsTrue(SystemMenuController.ExternalEscapeInterceptor.Invoke(), "ESC should close the rename modal.");
            Assert.IsFalse(hud.IsRenameModalOpen);

            CozyFocus.Core.StudentDisplayNameService.SetLocalCachedDisplayName("Noer");
            Assert.AreEqual("Noer", usernameLabel.text);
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
