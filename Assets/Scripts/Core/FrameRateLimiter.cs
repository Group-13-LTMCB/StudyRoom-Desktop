using UnityEngine;

namespace CozyFocus.Core
{
    /// <summary>
    /// Caps runtime FPS to keep laptop thermals and battery usage low during long Pomodoro sessions.
    /// Applies 60 FPS while focused and drops to 24 FPS in the background while keeping network/timers alive.
    /// </summary>
    public sealed class FrameRateLimiter : MonoBehaviour
    {
        public const int FocusedTargetFps = 60;
        public const int UnfocusedTargetFps = 24;

        public static FrameRateLimiter Instance { get; private set; }

        private bool _isFocused = true;
        private bool _isPaused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null || Application.isBatchMode)
                return;

            new GameObject("[FrameRateLimiter]").AddComponent<FrameRateLimiter>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            if (Application.isPlaying)
                DontDestroyOnLoad(gameObject);

            _isFocused = Application.isFocused;
            _isPaused = false;
            ApplyFrameRate(_isFocused, _isPaused);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _isFocused = hasFocus;
            ApplyFrameRate(_isFocused, _isPaused);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            _isPaused = pauseStatus;
            ApplyFrameRate(_isFocused, _isPaused);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// Computes the target FPS for the current focus/pause state.
        /// </summary>
        public static int ResolveTargetFrameRate(bool isFocused, bool isPaused)
        {
            return (isFocused && !isPaused) ? FocusedTargetFps : UnfocusedTargetFps;
        }

        private static void ApplyFrameRate(bool isFocused, bool isPaused)
        {
            if (!Application.isPlaying || Application.isBatchMode)
                return;

            // Setting vSyncCount = 0 with explicit targetFrameRate guarantees a hard 60 FPS cap even on 120Hz/144Hz/165Hz displays.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = ResolveTargetFrameRate(isFocused, isPaused);
        }
    }
}
