namespace CozyFocus.Audio
{
    /// <summary>
    /// Persistence abstraction for audio mute and channel volume settings.
    /// </summary>
    public interface IAudioSettingsStorage
    {
        bool LoadIsMuted(bool defaultValue = false);
        void SaveIsMuted(bool isMuted);

        float LoadBgmVolume(float defaultValue = 0.6f);
        void SaveBgmVolume(float volume);

        float LoadSfxVolume(float defaultValue = 0.85f);
        void SaveSfxVolume(float volume);
    }

    /// <summary>
    /// In-memory <see cref="IAudioSettingsStorage"/> implementation for pure C# EditMode tests.
    /// </summary>
    public class InMemoryAudioSettingsStorage : IAudioSettingsStorage
    {
        private bool? _isMuted;
        private float? _bgmVolume;
        private float? _sfxVolume;

        public InMemoryAudioSettingsStorage()
        {
        }

        public InMemoryAudioSettingsStorage(bool isMuted, float bgmVolume, float sfxVolume)
        {
            _isMuted = isMuted;
            _bgmVolume = bgmVolume;
            _sfxVolume = sfxVolume;
        }

        public bool LoadIsMuted(bool defaultValue = false)
        {
            return _isMuted ?? defaultValue;
        }

        public void SaveIsMuted(bool isMuted)
        {
            _isMuted = isMuted;
        }

        public float LoadBgmVolume(float defaultValue = 0.6f)
        {
            return _bgmVolume ?? defaultValue;
        }

        public void SaveBgmVolume(float volume)
        {
            _bgmVolume = volume;
        }

        public float LoadSfxVolume(float defaultValue = 0.85f)
        {
            return _sfxVolume ?? defaultValue;
        }

        public void SaveSfxVolume(float volume)
        {
            _sfxVolume = volume;
        }
    }
}
