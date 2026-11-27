using System;
using CozyFocus.Models;
using UnityEngine;

namespace CozyFocus.Core
{
    // shortcut: compatibility stub for missing FocusSessionService/FocusSessionManager from origin/dev_VNU_Focus; delete when teammate pushes the real files.
    public static class FocusSessionService
    {
        public static Supabase.Client GetRegisteredClient()
            => global::SupabaseManager.Instance != null ? global::SupabaseManager.Instance.Client : null;
    }

    public class FocusSessionManager : MonoBehaviour
    {
        public static FocusSessionManager Instance { get; private set; }

        public bool IsSessionActive { get; private set; }
        public int DurationMinutes { get; private set; } = 25;
        public float RemainingSeconds { get; private set; }
        public bool CanRetryClaim => false;

#pragma warning disable CS0067
        public event Action OnSessionStartPending;
        public event Action<string, int, DateTime, DateTime> OnSessionStarted;
        public event Action<float> OnTimerTick;
        public event Action<string> OnSessionError;
        public event Action<ClaimRewardResult> OnRewardClaimed;
        public event Action OnSessionCancelled;
        public event Action<int> OnInitialPointsLoaded;
#pragma warning restore CS0067

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public void StartSession(int durationMinutes, string roomType)
        {
            DurationMinutes = durationMinutes;
            OnSessionError?.Invoke("FocusSessionManager chưa được đẩy lên nhánh dev_VNU_Focus.");
        }

        public void CancelLocalSession()
        {
            IsSessionActive = false;
            RemainingSeconds = 0f;
            OnSessionCancelled?.Invoke();
        }

        public void RetryClaimReward() { }

        public void LoadInitialTrainingPoints()
        {
            OnInitialPointsLoaded?.Invoke(0);
        }
    }
}
