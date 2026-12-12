using System;

namespace CozyFocus.Audio
{
    /// <summary>
    /// Pure C# audio state controller managing mute, clamped channel volumes,
    /// persistence, and cyclic BGM playlist track indexing.
    /// </summary>
    public class AudioStateController
    {
        private const bool DefaultIsMuted = false;
        private const float DefaultBgmVolume = 0.6f;
        private const float DefaultSfxVolume = 0.85f;
        private const float VolumeEpsilon = 1e-6f;

        private readonly IAudioSettingsStorage _storage;

        public bool IsMuted { get; private set; }
        public float BgmVolume { get; private set; }
        public float SfxVolume { get; private set; }
        public int CurrentTrackIndex { get; private set; } = -1;

        public event Action<bool> OnMuteChanged;
        public event Action<float, float> OnVolumeChanged;

        public AudioStateController(IAudioSettingsStorage storage = null)
        {
            _storage = storage ?? new InMemoryAudioSettingsStorage();
            IsMuted = _storage.LoadIsMuted(DefaultIsMuted);
            BgmVolume = ClampOrFallback(_storage.LoadBgmVolume(DefaultBgmVolume), DefaultBgmVolume);
            SfxVolume = ClampOrFallback(_storage.LoadSfxVolume(DefaultSfxVolume), DefaultSfxVolume);
        }

        public bool ToggleMute()
        {
            SetMuted(!IsMuted);
            return IsMuted;
        }

        public void SetMuted(bool muted)
        {
            if (IsMuted == muted)
            {
                return;
            }

            IsMuted = muted;
            _storage.SaveIsMuted(IsMuted);
            OnMuteChanged?.Invoke(IsMuted);
        }

        public void SetBgmVolume(float volume)
        {
            if (!TryGetChangedVolume(BgmVolume, volume, out float clamped))
            {
                return;
            }

            BgmVolume = clamped;
            _storage.SaveBgmVolume(BgmVolume);
            OnVolumeChanged?.Invoke(BgmVolume, SfxVolume);
        }

        public void SetSfxVolume(float volume)
        {
            if (!TryGetChangedVolume(SfxVolume, volume, out float clamped))
            {
                return;
            }

            SfxVolume = clamped;
            _storage.SaveSfxVolume(SfxVolume);
            OnVolumeChanged?.Invoke(BgmVolume, SfxVolume);
        }

        public int GetNextTrackIndex(int trackCount)
        {
            if (trackCount <= 0)
            {
                CurrentTrackIndex = -1;
                return -1;
            }

            if (trackCount == 1)
            {
                CurrentTrackIndex = 0;
                return 0;
            }

            CurrentTrackIndex = (CurrentTrackIndex < 0 || CurrentTrackIndex >= trackCount - 1)
                ? 0
                : CurrentTrackIndex + 1;
            return CurrentTrackIndex;
        }

        private static bool TryGetChangedVolume(float current, float incoming, out float clamped)
        {
            if (float.IsNaN(incoming))
            {
                clamped = current;
                return false;
            }

            clamped = Clamp01(incoming);
            return Math.Abs(clamped - current) > VolumeEpsilon;
        }

        private static float ClampOrFallback(float value, float fallback)
        {
            return float.IsNaN(value) ? fallback : Clamp01(value);
        }

        private static float Clamp01(float value)
        {
            if (value < 0f)
            {
                return 0f;
            }

            if (value > 1f)
            {
                return 1f;
            }

            return value;
        }
    }
}
