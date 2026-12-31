using System;
using System.IO;
using System.Reflection;
using CozyFocus.Audio;
using CozyFocus.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace CozyFocus.Tests.EditMode
{
    public class AudioAndSceneAssetRegressionTests
    {
        private readonly System.Collections.Generic.List<GameObject> _createdObjects =
            new System.Collections.Generic.List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdObjects.Count; i++)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }

            _createdObjects.Clear();
            SetStaticAutoProperty(typeof(AudioManager), "Instance", null);
        }

        // ── S4A-04: AudioManager SubsystemRegistration reset & storage round-trip ─

        [Test]
        public void AudioManager_HasSubsystemRegistrationReset_ThatClearsInstance()
        {
            MethodInfo resetMethod = null;
            foreach (MethodInfo method in typeof(AudioManager).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var attrs = method.GetCustomAttributes(typeof(RuntimeInitializeOnLoadMethodAttribute), false);
                foreach (RuntimeInitializeOnLoadMethodAttribute attr in attrs)
                {
                    if (attr.loadType == RuntimeInitializeLoadType.SubsystemRegistration)
                    {
                        resetMethod = method;
                        break;
                    }
                }

                if (resetMethod != null) break;
            }

            Assert.NotNull(resetMethod, "AudioManager must declare a SubsystemRegistration reset method for Domain Reload disabled mode.");

            var go = new GameObject("AudioManager_Test");
            _createdObjects.Add(go);
            var mgr = go.AddComponent<AudioManager>();
            SetStaticAutoProperty(typeof(AudioManager), "Instance", mgr);
            Assert.AreSame(mgr, AudioManager.Instance);

            resetMethod.Invoke(null, null);
            Assert.IsNull(AudioManager.Instance);
        }

        [Test]
        public void PlayerPrefsAudioSettingsStorage_RoundTripsSettings_AndRestoresPriorValues()
        {
            bool hadMuted = PlayerPrefs.HasKey(PlayerPrefsAudioSettingsStorage.IsMutedKey);
            int prevMuted = PlayerPrefs.GetInt(PlayerPrefsAudioSettingsStorage.IsMutedKey, 0);
            bool hadBgm = PlayerPrefs.HasKey(PlayerPrefsAudioSettingsStorage.BgmVolumeKey);
            float prevBgm = PlayerPrefs.GetFloat(PlayerPrefsAudioSettingsStorage.BgmVolumeKey, 0.6f);
            bool hadSfx = PlayerPrefs.HasKey(PlayerPrefsAudioSettingsStorage.SfxVolumeKey);
            float prevSfx = PlayerPrefs.GetFloat(PlayerPrefsAudioSettingsStorage.SfxVolumeKey, 0.85f);

            try
            {
                var storage = new PlayerPrefsAudioSettingsStorage();
                storage.SaveIsMuted(true);
                storage.SaveBgmVolume(0.35f);
                storage.SaveSfxVolume(0.72f);

                Assert.IsTrue(storage.LoadIsMuted(false));
                Assert.AreEqual(0.35f, storage.LoadBgmVolume(), 0.0001f);
                Assert.AreEqual(0.72f, storage.LoadSfxVolume(), 0.0001f);
            }
            finally
            {
                RestoreOrDeleteInt(PlayerPrefsAudioSettingsStorage.IsMutedKey, hadMuted, prevMuted);
                RestoreOrDeleteFloat(PlayerPrefsAudioSettingsStorage.BgmVolumeKey, hadBgm, prevBgm);
                RestoreOrDeleteFloat(PlayerPrefsAudioSettingsStorage.SfxVolumeKey, hadSfx, prevSfx);
                PlayerPrefs.Save();
            }
        }

        // ── S4A-06 & S4B-12: SystemMenu.prefab PanelSettings & clean asset name ──

        [Test]
        public void SystemMenuPrefab_HasNonNullPanelSettings_AtCleanAssetPath()
        {
            Assert.IsFalse(File.Exists(GetRepoPath("Assets/UI/SystemMenuMainPanelSetting .asset")),
                "Trailing-space SystemMenuMainPanelSetting .asset should have been renamed.");

            var panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/SystemMenuMainPanelSetting.asset");
            Assert.NotNull(panelSettings, "Expected Assets/UI/SystemMenuMainPanelSetting.asset to exist.");
            Assert.AreEqual("a66e8ddbf5fb96f41ac03ee5eba1bf69",
                AssetDatabase.AssetPathToGUID("Assets/UI/SystemMenuMainPanelSetting.asset"));

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/SystemMenu.prefab");
            Assert.NotNull(prefab);

            var uiDoc = prefab.GetComponent<UIDocument>();
            Assert.NotNull(uiDoc);
            Assert.NotNull(uiDoc.panelSettings, "SystemMenu.prefab UIDocument.panelSettings must not be null.");
            Assert.AreSame(panelSettings, uiDoc.panelSettings);
        }

        // ── S4A-02 / S1-10: LoginScene [Services] has no missing script GUIDs ──

        [Test]
        public void LoginScene_ServicesObject_HasNoMissingScriptGuids()
        {
            string loginSceneText = File.ReadAllText(GetRepoPath("Assets/Scenes/LoginScene.unity"));
            Assert.IsFalse(loginSceneText.Contains("63358b6a8f7b4db45af0b4dbd5e677ea"),
                "LoginScene.unity still references missing SupabaseSessionConnector GUID.");
            Assert.IsFalse(loginSceneText.Contains("b680417f8a490344eaf457b699283264"),
                "LoginScene.unity still references stale FocusSessionManager GUID.");
            Assert.IsTrue(loginSceneText.Contains("1fbd372fd10cdc249a32788bb29b7c78"),
                "LoginScene.unity should retain valid SupabaseManager GUID.");
        }

        // ── S4A-03: runInBackground enabled ────────────────────────────────────

        [Test]
        public void ProjectSettings_EnablesRunInBackground()
        {
            string settingsText = File.ReadAllText(GetRepoPath("ProjectSettings/ProjectSettings.asset"));
            Assert.IsTrue(settingsText.Contains("runInBackground: 1"),
                "ProjectSettings.asset must set runInBackground: 1 so Pomodoro timers & Realtime continue when unfocused.");
            Assert.IsTrue(PlayerSettings.runInBackground);
        }

        // ── S4A-07: LibraryRoom3D materials retain _EMISSION keyword ────────────

        [TestCase("Assets/Art/Materials/LibraryRoom3D/M_Lib3D_SeatRing.mat")]
        [TestCase("Assets/Art/Materials/LibraryRoom3D/M_Lib3D_BankerGreen.mat")]
        [TestCase("Assets/Art/Materials/LibraryRoom3D/M_Lib3D_NameplateCream.mat")]
        public void LibraryEmissiveMaterials_RetainEmissionKeyword(string materialAssetPath)
        {
            string matYaml = File.ReadAllText(GetRepoPath(materialAssetPath));
            Assert.IsTrue(matYaml.Contains("- _EMISSION"),
                $"{materialAssetPath} YAML must include _EMISSION in m_ValidKeywords.");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(materialAssetPath);
            Assert.NotNull(mat, $"Could not load {materialAssetPath}");
            Assert.IsTrue(mat.IsKeywordEnabled("_EMISSION"), $"{materialAssetPath} must have _EMISSION enabled.");
            Assert.AreEqual(MaterialGlobalIlluminationFlags.None,
                mat.globalIlluminationFlags & MaterialGlobalIlluminationFlags.EmissiveIsBlack,
                $"{materialAssetPath} must not have EmissiveIsBlack flag set.");
        }

        // ── S4A-01 & S4A-08: .gitignore, FBX assets, and dead asset cleanup ────

        [Test]
        public void GitIgnore_AnchorsObjDirectory_AndDeadCozyCampProfileIsRemoved()
        {
            string gitignore = File.ReadAllText(GetRepoPath(".gitignore"));
            Assert.IsTrue(gitignore.Contains("/[Oo]bj/"),
                ".gitignore must anchor /[Oo]bj/ so Assets/.../OBJ/ is not ignored.");

            Assert.IsFalse(File.Exists(GetRepoPath("Assets/Settings/CozyCampVolumeProfile.asset")),
                "Broken unreferenced CozyCampVolumeProfile.asset should be deleted.");

            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Ultimate House Interior Pack - June 2020/FBX/NightStand_1.fbx"));
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Ultimate House Interior Pack - June 2020/FBX/Door_1.fbx"));
        }

        // ── Bước 1: Build safety (link.xml, FPS limiter, 16:9 window, .gitignore) ──

        [Test]
        public void LinkXml_ExistsAndPreservesSupabaseAndModels()
        {
            string path = GetRepoPath("Assets/link.xml");
            Assert.IsTrue(File.Exists(path), "Assets/link.xml must exist to protect reflection types during IL2CPP stripping.");

            string xml = File.ReadAllText(path);
            var doc = new System.Xml.XmlDocument();
            Assert.DoesNotThrow(() => doc.LoadXml(xml), "Assets/link.xml must be well-formed XML.");

            Assert.IsTrue(xml.Contains("CozyFocus.Models"), "link.xml must preserve CozyFocus.Models.");
            Assert.IsTrue(xml.Contains("Supabase.Realtime"), "link.xml must preserve Supabase.Realtime.");
            Assert.IsTrue(xml.Contains("Supabase.Postgrest"), "link.xml must preserve Supabase.Postgrest.");
            Assert.IsTrue(xml.Contains("Newtonsoft.Json"), "link.xml must preserve Newtonsoft.Json.");
        }

        [Test]
        public void FrameRateLimiter_ResolvesExpectedFocusedAndBackgroundFps()
        {
            Assert.AreEqual(60, FrameRateLimiter.ResolveTargetFrameRate(isFocused: true, isPaused: false));
            Assert.AreEqual(24, FrameRateLimiter.ResolveTargetFrameRate(isFocused: false, isPaused: false));
            Assert.AreEqual(24, FrameRateLimiter.ResolveTargetFrameRate(isFocused: true, isPaused: true));
        }

        [Test]
        public void BuildSettings_ConfigureWidescreenWindowAndPcVsync_AndIgnoreRecovery()
        {
            string gitignore = File.ReadAllText(GetRepoPath(".gitignore"));
            Assert.IsTrue(gitignore.Contains("Assets/_Recovery/"), ".gitignore must ignore Assets/_Recovery/.");

            string projectSettings = File.ReadAllText(GetRepoPath("ProjectSettings/ProjectSettings.asset"));
            Assert.IsTrue(projectSettings.Contains("companyName: VNU_Focus_Team"), "companyName must not remain DefaultCompany.");
            Assert.IsTrue(projectSettings.Contains("defaultScreenWidth: 1280"), "defaultScreenWidth should be 1280.");
            Assert.IsTrue(projectSettings.Contains("defaultScreenHeight: 720"), "defaultScreenHeight should be 720.");
            Assert.IsTrue(projectSettings.Contains("resizableWindow: 1"), "resizableWindow should be enabled.");

            string qualitySettings = File.ReadAllText(GetRepoPath("ProjectSettings/QualitySettings.asset"));
            Assert.IsTrue(qualitySettings.Contains("vSyncCount: 1"), "PC quality preset should default to vSyncCount: 1.");
        }

        // ── Bước 6: AudioImporter 2D streaming BGM & preloaded 2D SFX ──

        [Test]
        public void AudioImporters_Use2dStreamingVorbisForBgm_AndPreloaded2dForSfx()
        {
            string bgmMeta = File.ReadAllText(GetRepoPath("Assets/Resources/Audio/BGM/localloffi1.mp3.meta"));
            Assert.IsTrue(bgmMeta.Contains("loadType: 2"), "BGM should stream from disk.");
            Assert.IsTrue(bgmMeta.Contains("quality: 0.25"), "BGM Vorbis quality should be tuned to 0.25.");
            Assert.IsTrue(bgmMeta.Contains("loadInBackground: 1"), "BGM should load in background.");
            Assert.IsTrue(bgmMeta.Contains("3D: 0"), "BGM must be imported as 2D.");

            string[] sfxMetas =
            {
                "Assets/Resources/Audio/SFX/sfx_chat_pop.mp3.meta",
                "Assets/Resources/Audio/SFX/sfx_click.mp3.meta",
                "Assets/Resources/Audio/SFX/sfx_complete_ding.mp3.meta",
                "Assets/Resources/Audio/SFX/sfx_popup_open.mp3.meta",
                "Assets/Resources/Audio/SFX/sfx_session_start.mp3.meta"
            };

            foreach (string relPath in sfxMetas)
            {
                string meta = File.ReadAllText(GetRepoPath(relPath));
                Assert.IsTrue(meta.Contains("preloadAudioData: 1"), $"{relPath} should preload audio data.");
                Assert.IsTrue(meta.Contains("3D: 0"), $"{relPath} must be imported as 2D.");
            }
        }

        [Test]
        public void AudioManager_ShouldTreatAsSuspended_AllowsBackgroundPlaybackWhenRunInBackgroundIsTrue()
        {
            Assert.IsFalse(AudioManager.ShouldTreatAsSuspended(isPaused: false, hasFocus: false, runInBackground: true));
            Assert.IsTrue(AudioManager.ShouldTreatAsSuspended(isPaused: false, hasFocus: false, runInBackground: false));
            Assert.IsTrue(AudioManager.ShouldTreatAsSuspended(isPaused: true, hasFocus: true, runInBackground: true));
            Assert.IsFalse(AudioManager.ShouldTreatAsSuspended(isPaused: false, hasFocus: true, runInBackground: false));
        }

        [Test]
        public void UiStylesheets_UseUnifiedSageDesignTokens_AndAvoidTopPillOverlap()
        {
            string focusUss = File.ReadAllText(GetRepoPath("Assets/UI/FocusSession.uss"));
            Assert.IsFalse(focusUss.Contains("#42A5F5"), "FocusSession.uss should not retain legacy Material blue #42A5F5.");
            Assert.IsFalse(focusUss.Contains("#E3F2FD"), "FocusSession.uss should not retain legacy Material blue #E3F2FD.");
            Assert.IsTrue(focusUss.Contains("top: 78px;"), "ErrorBanner must sit below the top-center weather pill.");

            string campusUss = File.ReadAllText(GetRepoPath("Assets/UI/CampusMapHUD.uss"));
            Assert.IsTrue(campusUss.Contains("#6D987C"), "CampusMapHUD.uss should use unified Sage Green #6D987C.");

            string sysMenuUss = File.ReadAllText(GetRepoPath("Assets/UI/SystemMenu.uss"));
            Assert.IsTrue(sysMenuUss.Contains("#6D987C"), "SystemMenu.uss should use unified Sage Green #6D987C.");
        }

        private static string GetRepoPath(string relativePath)
        {
            DirectoryInfo projectRoot = Directory.GetParent(Application.dataPath);
            Assert.NotNull(projectRoot);
            return Path.Combine(projectRoot.FullName, relativePath);
        }

        private static void RestoreOrDeleteInt(string key, bool existed, int value)
        {
            if (existed) PlayerPrefs.SetInt(key, value);
            else PlayerPrefs.DeleteKey(key);
        }

        private static void RestoreOrDeleteFloat(string key, bool existed, float value)
        {
            if (existed) PlayerPrefs.SetFloat(key, value);
            else PlayerPrefs.DeleteKey(key);
        }

        private static void SetStaticAutoProperty(Type type, string propertyName, object value)
        {
            PropertyInfo prop = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (prop != null && prop.SetMethod != null)
            {
                prop.SetValue(null, value);
                return;
            }

            FieldInfo field = type.GetField($"<{propertyName}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(field, $"Could not find static property or backing field for {type.Name}.{propertyName}.");
            field.SetValue(null, value);
        }
    }
}
