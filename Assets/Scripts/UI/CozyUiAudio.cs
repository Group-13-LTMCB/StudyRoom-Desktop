using CozyFocus.Core;
using UnityEngine;

/// <summary>
/// Tạo hiệu ứng âm thanh UI nhẹ nhàng (tạo PCM cục bộ 0đ, không phụ thuộc asset ngoài)
/// và tôn trọng cấu hình âm thanh chung từ <see cref="AudioManager"/>.
/// </summary>
public static class CozyUiAudio
{
    private static AudioSource _audioSource;
    private static AudioClip _clickClip;
    private static AudioClip _startClip;
    private static AudioClip _completeClip;

    public static bool IsMuted { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        IsMuted = false;
        _audioSource = null;
        _clickClip = null;
        _startClip = null;
        _completeClip = null;
    }

    public static void SetMuted(bool muted)
    {
        IsMuted = muted;
    }

    public static void PlayClick()
    {
        if (IsMuted) return;
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayClickSfx();
            return;
        }
        EnsureClips();
        PlayClip(_clickClip, 0.32f);
    }

    public static void PlaySessionStart()
    {
        if (IsMuted) return;
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySessionStartSfx();
            return;
        }
        EnsureClips();
        PlayClip(_startClip, 0.45f);
    }

    public static void PlaySessionComplete()
    {
        if (IsMuted) return;
        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlayCompleteDingSfx();
            return;
        }
        EnsureClips();
        PlayClip(_completeClip, 0.55f);
    }

    private static void PlayClip(AudioClip clip, float volume)
    {
        if (clip == null) return;
        EnsureAudioSource();
        if (_audioSource != null)
        {
            _audioSource.PlayOneShot(clip, volume);
        }
    }

    private static void EnsureAudioSource()
    {
        if (_audioSource != null) return;

        var host = new GameObject("[CozyUiAudio]");
        if (Application.isPlaying)
            Object.DontDestroyOnLoad(host);
        _audioSource = host.AddComponent<AudioSource>();
        _audioSource.playOnAwake = false;
        _audioSource.spatialBlend = 0f;
    }

    private static void EnsureClips()
    {
        if (_clickClip == null)
            _clickClip = CreateSoftToneClip("CozyClick", 0.055f, 520f, 680f);

        if (_startClip == null)
            _startClip = CreateChimeClip("CozyStart", new[] { 523.25f, 659.25f }, 0.28f);

        if (_completeClip == null)
            _completeClip = CreateChimeClip("CozyComplete", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.68f);
    }

    private static AudioClip CreateSoftToneClip(string clipName, float durationSeconds, float startHz, float endHz)
    {
        const int sampleRate = 22050;
        int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * durationSeconds));
        float[] data = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            float t = (float)i / sampleCount;
            float freq = Mathf.Lerp(startHz, endHz, t);
            float env = Mathf.Sin(t * Mathf.PI) * (1f - t);
            data[i] = Mathf.Sin(2f * Mathf.PI * freq * ((float)i / sampleRate)) * env * 0.5f;
        }

        var clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip CreateChimeClip(string clipName, float[] notesHz, float totalDuration)
    {
        const int sampleRate = 22050;
        int sampleCount = Mathf.Max(1, Mathf.RoundToInt(sampleRate * totalDuration));
        float[] data = new float[sampleCount];
        float noteStep = totalDuration / Mathf.Max(1, notesHz.Length);

        for (int i = 0; i < sampleCount; i++)
        {
            float time = (float)i / sampleRate;
            float sum = 0f;

            for (int n = 0; n < notesHz.Length; n++)
            {
                float start = n * noteStep * 0.65f;
                if (time < start) continue;

                float localT = time - start;
                float env = Mathf.Exp(-localT * 6.5f) * Mathf.Min(1f, localT * 80f);
                sum += Mathf.Sin(2f * Mathf.PI * notesHz[n] * localT) * env;
            }

            data[i] = Mathf.Clamp(sum * 0.25f, -0.95f, 0.95f);
        }

        var clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
