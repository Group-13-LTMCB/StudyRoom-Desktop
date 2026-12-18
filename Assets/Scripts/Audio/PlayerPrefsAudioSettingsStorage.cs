using UnityEngine;

namespace CozyFocus.Audio
{
    /// <summary>
    /// Persists audio mute and volume settings via <see cref="PlayerPrefs"/>.
    /// </summary>
    public class PlayerPrefsAudioSettingsStorage : IAudioSettingsStorage
    {
        public const string IsMutedKey = "VnuFocus.Audio.IsMuted";
        public const string BgmVolumeKey = "VnuFocus.Audio.BgmVolume";
        public const string SfxVolumeKey = "VnuFocus.Audio.SfxVolume";

        public bool LoadIsMuted(bool defaultValue = false)
        {
            return PlayerPrefs.GetInt(IsMutedKey, defaultValue ? 1 : 0) != 0;
        }

        public void SaveIsMuted(bool isMuted)
        {
            PlayerPrefs.SetInt(IsMutedKey, isMuted ? 1 : 0);
            PlayerPrefs.Save();
        }

        public float LoadBgmVolume(float defaultValue = 0.6f)
        {
            return PlayerPrefs.GetFloat(BgmVolumeKey, defaultValue);
        }

        public void SaveBgmVolume(float volume)
        {
            PlayerPrefs.SetFloat(BgmVolumeKey, volume);
            PlayerPrefs.Save();
        }

        public float LoadSfxVolume(float defaultValue = 0.85f)
        {
            return PlayerPrefs.GetFloat(SfxVolumeKey, defaultValue);
        }

        public void SaveSfxVolume(float volume)
        {
            PlayerPrefs.SetFloat(SfxVolumeKey, volume);
            PlayerPrefs.Save();
        }
    }
}
