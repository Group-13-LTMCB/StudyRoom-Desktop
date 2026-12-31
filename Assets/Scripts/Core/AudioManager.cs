using System;
using System.Collections;
using System.Collections.Generic;
using CozyFocus.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CozyFocus.Core
{
    /// <summary>
    /// Persistent audio singleton managing 2D Lofi BGM playlist playback,
    /// UI/gameplay SFX, persistent mute/volume state, and BGM ducking.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        private const float DefaultSfxPitch = 1f;
        private const float ClickPitchMin = 0.97f;
        private const float ClickPitchMax = 1.03f;
        private const float ClickVolumeScale = 0.9f;
        private const float PopupOpenVolumeScale = 0.9f;
        private const float SessionStartVolumeScale = 0.95f;
        private const float ChatPopVolumeScale = 0.55f;
        private const float ChatPopCooldownSeconds = 0.15f;
        private const float CompleteDingVolumeScale = 1.0f;

        private const float DuckTargetMultiplier = 0.15f;
        private const float DuckFadeDownDuration = 0.15f;
        private const float DuckHoldMinDuration = 2.0f;
        private const float DuckHoldMaxDuration = 4.0f;
        private const float DuckFadeUpDuration = 0.8f;
        private const float ResumeCheckCooldownSeconds = 0.25f;

        public static AudioManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [Header("2D Audio Sources")]
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource sfxSource;

        [Header("Scene BGM Rules")]
        [SerializeField] private string[] bgmDisabledScenes = { "LoginScene" };

        private AudioStateController _stateController;
        private AudioClip[] _bgmPlaylist = Array.Empty<AudioClip>();
        private AudioClip _sfxClick;
        private AudioClip _sfxPopupOpen;
        private AudioClip _sfxSessionStart;
        private AudioClip _sfxCompleteDing;
        private AudioClip _sfxChatPop;

        private Coroutine _duckCoroutine;
        private float _bgmDuckMultiplier = 1f;
        private float _lastChatPopTime = float.NegativeInfinity;
        private float _resumeCheckCooldown;

        private bool _isInitialized;
        private bool _isSceneLoadedSubscribed;
        private bool _isBgmAllowedInCurrentScene;
        private bool _hasStartedBgm;
        private bool _awaitingTrackCompletion;
        private bool _isApplicationPaused;
        private bool _hasApplicationFocus = true;
        private bool _wasSuspended;

        public bool IsMuted
        {
            get
            {
                EnsureInitialized();
                return _stateController.IsMuted;
            }
        }

        public float BgmVolume
        {
            get
            {
                EnsureInitialized();
                return _stateController.BgmVolume;
            }
        }

        public float SfxVolume
        {
            get
            {
                EnsureInitialized();
                return _stateController.SfxVolume;
            }
        }

        public event Action<bool> OnMuteChanged;
        public event Action<float, float> OnVolumeChanged;

        /// <summary>
        /// Returns the active <see cref="AudioManager"/> singleton, finding an existing
        /// scene instance or creating a new persistent GameObject if none exists.
        /// </summary>
        public static AudioManager EnsureInstance()
        {
            if (Instance != null)
            {
                Instance.EnsureInitialized();
                return Instance;
            }

#if UNITY_2023_1_OR_NEWER
            AudioManager existing = FindFirstObjectByType<AudioManager>();
#else
            AudioManager existing = FindObjectOfType<AudioManager>();
#endif
            if (existing != null)
            {
                existing.InitializeSingletonInstance();
                return existing;
            }

            var managerObject = new GameObject("AudioManager");
            return managerObject.AddComponent<AudioManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                StopAttachedAudioSources();
                enabled = false;
                Destroy(gameObject);
                return;
            }

            InitializeSingletonInstance();
        }

        private void Start()
        {
            EnsureInitialized();
            ApplySceneBgmPolicy(SceneManager.GetActiveScene().name);
        }

        private void Update()
        {
            if (!_isInitialized || !_isBgmAllowedInCurrentScene || !_hasStartedBgm || IsApplicationSuspended() || AudioListener.pause)
            {
                return;
            }

            if (_resumeCheckCooldown > 0f)
            {
                _resumeCheckCooldown -= Time.unscaledDeltaTime;
                return;
            }

            if (bgmSource == null || _bgmPlaylist == null || _bgmPlaylist.Length == 0)
            {
                return;
            }

            if (_awaitingTrackCompletion && !bgmSource.isPlaying)
            {
                PlayNextBgmTrack();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            _isApplicationPaused = pauseStatus;
            UpdateSuspensionState();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _hasApplicationFocus = hasFocus;
            UpdateSuspensionState();
        }

        private void OnDisable()
        {
            ResetBgmDucking();
        }

        private void OnDestroy()
        {
            UnsubscribeSceneLoaded();

            if (_stateController != null)
            {
                _stateController.OnMuteChanged -= HandleMuteChanged;
                _stateController.OnVolumeChanged -= HandleVolumeChanged;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }

        public bool ToggleMute()
        {
            EnsureInitialized();
            return _stateController.ToggleMute();
        }

        public void SetMuted(bool muted)
        {
            EnsureInitialized();
            _stateController.SetMuted(muted);
        }

        public void SetBgmVolume(float volume)
        {
            EnsureInitialized();
            _stateController.SetBgmVolume(volume);
        }

        public void SetSfxVolume(float volume)
        {
            EnsureInitialized();
            _stateController.SetSfxVolume(volume);
        }

        public void StartBgm()
        {
            EnsureInitialized();

            if (!_isBgmAllowedInCurrentScene)
            {
                return;
            }

            if (bgmSource == null || _bgmPlaylist == null || _bgmPlaylist.Length == 0 || bgmSource.isPlaying)
            {
                return;
            }

            PlayNextBgmTrack();
        }

        public void StopBgm()
        {
            EnsureInitialized();

            _hasStartedBgm = false;
            _awaitingTrackCompletion = false;
            ResetBgmDucking();

            if (bgmSource != null)
            {
                bgmSource.Stop();
                if (bgmSource.clip != null && bgmSource.time > 0f)
                {
                    bgmSource.time = 0f;
                }
            }
        }

        public void PlayNextBgmTrack()
        {
            EnsureInitialized();

            if (!_isBgmAllowedInCurrentScene)
            {
                return;
            }

            if (bgmSource == null || _bgmPlaylist == null || _bgmPlaylist.Length == 0)
            {
                _stateController.GetNextTrackIndex(0);
                _awaitingTrackCompletion = false;
                return;
            }

            int nextIndex = _stateController.GetNextTrackIndex(_bgmPlaylist.Length);
            if (nextIndex < 0 || nextIndex >= _bgmPlaylist.Length)
            {
                _awaitingTrackCompletion = false;
                return;
            }

            AudioClip nextClip = _bgmPlaylist[nextIndex];
            if (nextClip == null)
            {
                _awaitingTrackCompletion = false;
                return;
            }

            _hasStartedBgm = true;
            bgmSource.clip = nextClip;
            bgmSource.time = 0f;
            ApplyMuteState();
            ApplyBgmVolume();
            bgmSource.Play();
            _awaitingTrackCompletion = bgmSource.isPlaying;
        }

        public void PlayClickSfx()
        {
            float pitch = UnityEngine.Random.Range(ClickPitchMin, ClickPitchMax);
            TryPlaySfx(_sfxClick, ClickVolumeScale, pitch);
        }

        public void PlayPopupOpenSfx()
        {
            TryPlaySfx(_sfxPopupOpen, PopupOpenVolumeScale, DefaultSfxPitch);
        }

        public void PlaySessionStartSfx()
        {
            TryPlaySfx(_sfxSessionStart, SessionStartVolumeScale, DefaultSfxPitch);
        }

        public void PlayChatPopSfx()
        {
            if (Time.unscaledTime - _lastChatPopTime < ChatPopCooldownSeconds)
            {
                return;
            }

            if (TryPlaySfx(_sfxChatPop, ChatPopVolumeScale, DefaultSfxPitch))
            {
                _lastChatPopTime = Time.unscaledTime;
            }
        }

        public void PlayCompleteDingSfx()
        {
            if (!TryPlaySfx(_sfxCompleteDing, CompleteDingVolumeScale, DefaultSfxPitch))
            {
                return;
            }

            StartBgmDucking(_sfxCompleteDing.length);
        }

        [ContextMenu("Audio Test/Toggle Mute")]
        private void ContextTestToggleMute()
        {
            if (!WarnIfNotPlaying())
            {
                return;
            }

            ToggleMute();
        }

        [ContextMenu("Audio Test/Play Click SFX")]
        private void ContextTestPlayClickSfx()
        {
            if (!WarnIfNotPlaying())
            {
                return;
            }

            PlayClickSfx();
        }

        [ContextMenu("Audio Test/Play Complete Ding (with Ducking)")]
        private void ContextTestPlayCompleteDingWithDucking()
        {
            if (!WarnIfNotPlaying())
            {
                return;
            }

            PlayCompleteDingSfx();
        }

        private void EnsureInitialized()
        {
            if (_isInitialized || (Instance != null && Instance != this))
            {
                return;
            }

            InitializeSingletonInstance();
        }

        private void InitializeSingletonInstance()
        {
            if (_isInitialized)
            {
                return;
            }

            Instance = this;
            if (Application.isPlaying)
            {
                if (transform.parent != null)
                {
                    transform.SetParent(null);
                }

                DontDestroyOnLoad(gameObject);
            }

            EnsureAudioSources();
            InitializeStateController();
            LoadAudioResources();
            ApplyMuteState();
            ApplyAllVolumes();

            _isInitialized = true;
            SubscribeSceneLoaded();

            string activeSceneName = SceneManager.GetActiveScene().name;
            _isBgmAllowedInCurrentScene = IsBgmAllowedForScene(activeSceneName);
            if (!_isBgmAllowedInCurrentScene)
            {
                StopBgm();
            }
        }

        private void SubscribeSceneLoaded()
        {
            if (!Application.isPlaying || _isSceneLoadedSubscribed)
            {
                return;
            }

            SceneManager.sceneLoaded += HandleSceneLoaded;
            _isSceneLoadedSubscribed = true;
        }

        private void UnsubscribeSceneLoaded()
        {
            if (!_isSceneLoadedSubscribed)
            {
                return;
            }

            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _isSceneLoadedSubscribed = false;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Additive || this == null)
            {
                return;
            }

            ApplySceneBgmPolicy(scene.name);
        }

        private void ApplySceneBgmPolicy(string sceneName)
        {
            if (IsBgmAllowedForScene(sceneName))
            {
                _isBgmAllowedInCurrentScene = true;
                StartBgm();
            }
            else
            {
                _isBgmAllowedInCurrentScene = false;
                StopBgm();
            }
        }

        private bool IsBgmAllowedForScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || bgmDisabledScenes == null || bgmDisabledScenes.Length == 0)
            {
                return true;
            }

            string normalizedSceneName = sceneName.Trim();
            for (int i = 0; i < bgmDisabledScenes.Length; i++)
            {
                string disabledScene = bgmDisabledScenes[i];
                if (!string.IsNullOrWhiteSpace(disabledScene) &&
                    string.Equals(normalizedSceneName, disabledScene.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        private void EnsureAudioSources()
        {
            AudioSource[] existingSources = GetComponents<AudioSource>();

            if (bgmSource == null)
            {
                bgmSource = FindUnassignedSource(existingSources, sfxSource)
                    ?? gameObject.AddComponent<AudioSource>();
            }

            if (sfxSource == null || sfxSource == bgmSource)
            {
                sfxSource = FindUnassignedSource(existingSources, bgmSource)
                    ?? gameObject.AddComponent<AudioSource>();
            }

            ConfigureAudioSource(bgmSource);
            ConfigureAudioSource(sfxSource);
        }

        private static AudioSource FindUnassignedSource(AudioSource[] candidates, AudioSource excluded)
        {
            for (int i = 0; i < candidates.Length; i++)
            {
                if (candidates[i] != null && candidates[i] != excluded)
                {
                    return candidates[i];
                }
            }

            return null;
        }

        private static void ConfigureAudioSource(AudioSource source)
        {
            if (source == null)
            {
                return;
            }

            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.loop = false;
        }

        private void StopAttachedAudioSources()
        {
            AudioSource[] attachedSources = GetComponents<AudioSource>();
            for (int i = 0; i < attachedSources.Length; i++)
            {
                if (attachedSources[i] != null && attachedSources[i].isPlaying)
                {
                    attachedSources[i].Stop();
                }
            }
        }

        private void InitializeStateController()
        {
            if (_stateController != null)
            {
                return;
            }

            _stateController = new AudioStateController(new PlayerPrefsAudioSettingsStorage());
            _stateController.OnMuteChanged += HandleMuteChanged;
            _stateController.OnVolumeChanged += HandleVolumeChanged;
        }

        private void LoadAudioResources()
        {
            AudioClip[] loadedBgm = Resources.LoadAll<AudioClip>(AudioResourcePaths.BgmFolder);
            if (loadedBgm == null || loadedBgm.Length == 0)
            {
                _bgmPlaylist = Array.Empty<AudioClip>();
                Debug.LogWarning($"[AudioManager] No BGM clips found at Resources/{AudioResourcePaths.BgmFolder}.");
            }
            else
            {
                var validClips = new List<AudioClip>(loadedBgm.Length);
                for (int i = 0; i < loadedBgm.Length; i++)
                {
                    if (loadedBgm[i] != null)
                    {
                        validClips.Add(loadedBgm[i]);
                    }
                }

                validClips.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.Ordinal));
                _bgmPlaylist = validClips.ToArray();

                if (_bgmPlaylist.Length == 0)
                {
                    Debug.LogWarning($"[AudioManager] No valid BGM clips found at Resources/{AudioResourcePaths.BgmFolder}.");
                }
            }

            _sfxClick = LoadSfxClip(AudioResourcePaths.SfxClick);
            _sfxPopupOpen = LoadSfxClip(AudioResourcePaths.SfxPopupOpen);
            _sfxSessionStart = LoadSfxClip(AudioResourcePaths.SfxSessionStart);
            _sfxCompleteDing = LoadSfxClip(AudioResourcePaths.SfxCompleteDing);
            _sfxChatPop = LoadSfxClip(AudioResourcePaths.SfxChatPop);
        }

        private static AudioClip LoadSfxClip(string resourcePath)
        {
            AudioClip clip = Resources.Load<AudioClip>(resourcePath);
            if (clip == null)
            {
                Debug.LogWarning($"[AudioManager] Missing SFX clip at Resources/{resourcePath}.");
            }

            return clip;
        }

        private void HandleMuteChanged(bool isMuted)
        {
            ApplyMuteState();

            if (!isMuted && _isBgmAllowedInCurrentScene && _hasStartedBgm && !IsApplicationSuspended())
            {
                ResumeOrStartBgmIfNeeded();
            }

            OnMuteChanged?.Invoke(isMuted);
        }

        private void HandleVolumeChanged(float bgmVolume, float sfxVolume)
        {
            ApplyAllVolumes();
            OnVolumeChanged?.Invoke(bgmVolume, sfxVolume);
        }

        private void ApplyMuteState()
        {
            if (_stateController == null)
            {
                return;
            }

            bool muted = _stateController.IsMuted;
            if (bgmSource != null)
            {
                bgmSource.mute = muted;
            }

            if (sfxSource != null)
            {
                sfxSource.mute = muted;
            }
        }

        private void ApplyAllVolumes()
        {
            ApplyBgmVolume();
            ApplySfxVolume();
        }

        private void ApplyBgmVolume()
        {
            if (_stateController == null || bgmSource == null)
            {
                return;
            }

            bgmSource.volume = _stateController.BgmVolume * _bgmDuckMultiplier;
        }

        private void ApplySfxVolume()
        {
            if (_stateController == null || sfxSource == null)
            {
                return;
            }

            sfxSource.volume = _stateController.SfxVolume;
        }

        private bool TryPlaySfx(AudioClip clip, float volumeScale, float pitch)
        {
            EnsureInitialized();

            if (_stateController.IsMuted || clip == null || sfxSource == null)
            {
                return false;
            }

            sfxSource.pitch = pitch;
            sfxSource.PlayOneShot(clip, volumeScale);
            return true;
        }

        public static bool ShouldTreatAsSuspended(bool isPaused, bool hasFocus, bool runInBackground)
        {
            return isPaused || (!runInBackground && !hasFocus);
        }

        private bool IsApplicationSuspended()
        {
            return ShouldTreatAsSuspended(_isApplicationPaused, _hasApplicationFocus, Application.runInBackground);
        }

        private void UpdateSuspensionState()
        {
            bool isSuspended = IsApplicationSuspended();
            if (isSuspended)
            {
                _wasSuspended = true;
                return;
            }

            if (!_wasSuspended)
            {
                return;
            }

            _wasSuspended = false;
            _resumeCheckCooldown = ResumeCheckCooldownSeconds;

            if (_isInitialized && _isBgmAllowedInCurrentScene && _hasStartedBgm)
            {
                ResumeBgmMidTrackIfPaused();
            }
        }

        private void ResumeBgmMidTrackIfPaused()
        {
            if (!_isBgmAllowedInCurrentScene || bgmSource == null || bgmSource.isPlaying || bgmSource.clip == null)
            {
                return;
            }

            // Resume interrupted mid-track playback on focus restore without advancing the playlist.
            if (bgmSource.time > 0f && bgmSource.time < bgmSource.clip.length)
            {
                bgmSource.UnPause();
                if (!bgmSource.isPlaying)
                {
                    float savedTime = bgmSource.time;
                    bgmSource.Play();
                    bgmSource.time = savedTime;
                }

                _awaitingTrackCompletion = bgmSource.isPlaying;
            }
        }

        private void ResumeOrStartBgmIfNeeded()
        {
            if (!_isBgmAllowedInCurrentScene || bgmSource == null || bgmSource.isPlaying || _bgmPlaylist == null || _bgmPlaylist.Length == 0)
            {
                return;
            }

            if (bgmSource.clip != null && bgmSource.time > 0f && bgmSource.time < bgmSource.clip.length)
            {
                ResumeBgmMidTrackIfPaused();
                return;
            }

            PlayNextBgmTrack();
        }

        private void ResetBgmDucking()
        {
            if (_duckCoroutine != null)
            {
                StopCoroutine(_duckCoroutine);
                _duckCoroutine = null;
            }

            _bgmDuckMultiplier = 1f;
            ApplyBgmVolume();
        }

        private void StartBgmDucking(float clipLength)
        {
            if (!isActiveAndEnabled || bgmSource == null)
            {
                return;
            }

            if (_duckCoroutine != null)
            {
                StopCoroutine(_duckCoroutine);
                _duckCoroutine = null;
            }

            _duckCoroutine = StartCoroutine(DuckBgmCoroutine(clipLength));
        }

        private IEnumerator DuckBgmCoroutine(float clipLength)
        {
            yield return LerpDuckMultiplier(_bgmDuckMultiplier, DuckTargetMultiplier, DuckFadeDownDuration);

            float holdDuration = Mathf.Clamp(clipLength, DuckHoldMinDuration, DuckHoldMaxDuration);
            float elapsed = 0f;
            while (elapsed < holdDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return LerpDuckMultiplier(_bgmDuckMultiplier, 1f, DuckFadeUpDuration);

            _bgmDuckMultiplier = 1f;
            ApplyBgmVolume();
            _duckCoroutine = null;
        }

        private IEnumerator LerpDuckMultiplier(float from, float to, float duration)
        {
            if (duration <= 0f)
            {
                _bgmDuckMultiplier = to;
                ApplyBgmVolume();
                yield break;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                _bgmDuckMultiplier = Mathf.Lerp(from, to, t);
                ApplyBgmVolume();
                yield return null;
            }

            _bgmDuckMultiplier = to;
            ApplyBgmVolume();
        }

        private static bool WarnIfNotPlaying()
        {
            if (Application.isPlaying)
            {
                return true;
            }

            Debug.LogWarning("[AudioManager] Audio Test context menu actions require Play Mode.");
            return false;
        }
    }
}
