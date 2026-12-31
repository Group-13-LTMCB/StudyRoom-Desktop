using CozyFocus.Core;
using CozyFocus.Models;
using UnityEngine;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class TrainingPointsHudController : MonoBehaviour
{
    [SerializeField] private int initialPoints = 0;

    private UIDocument _uiDocument;
    private VisualElement _trainingPointsHud;
    private Label _trainingPointsLabel;
    private VisualElement _todayStatsPopover;
    private Label _todayStatsSummaryLabel;
    private Label _todaySessionsCountLabel;
    private VisualElement _todayStatsProgressFill;
    private bool _isPopoverOpen;

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();
    }

    private void Start()
    {
        VisualElement root = _uiDocument.rootVisualElement;
        if (root == null) return;

        _trainingPointsHud = root.Q<VisualElement>("TrainingPointsHUD");
        _trainingPointsLabel = root.Q<Label>("TrainingPointsLabel");
        _todayStatsPopover = root.Q<VisualElement>("TodayStatsPopover");
        _todayStatsSummaryLabel = root.Q<Label>("TodayStatsSummaryLabel");
        _todaySessionsCountLabel = root.Q<Label>("TodaySessionsCountLabel");
        _todayStatsProgressFill = root.Q<VisualElement>("TodayStatsProgressFill");

        CozyIconBinder.Bind(
            root.Q<VisualElement>("MedalIcon"),
            CozyIconType.Medal,
            new Color(1f, 0.835f, 0.310f, 1f),
            new Color(0.937f, 0.325f, 0.314f, 1f));

        SetPointsDisplay(initialPoints, playPunchAnimation: false);

        if (_trainingPointsHud != null)
            _trainingPointsHud.RegisterCallback<ClickEvent>(HandlePointsClicked);

        FocusTimerController.OnZenModeChanged += HandleZenModeChanged;

        if (FocusSessionManager.Instance != null)
        {
            FocusSessionManager.Instance.OnInitialPointsLoaded += HandleInitialPointsLoaded;
            FocusSessionManager.Instance.OnRewardClaimed += HandleRewardClaimed;
            FocusSessionManager.Instance.OnTodayStatsLoaded += HandleTodayStatsLoaded;
            RefreshTodayStats(FocusSessionManager.Instance.TodayFocusMinutes, FocusSessionManager.Instance.TodayCompletedSessions);
            FocusSessionManager.Instance.LoadInitialTrainingPoints();
        }
        else
        {
            RefreshTodayStats(0, 0);
        }
    }

    private void OnDestroy()
    {
        if (_trainingPointsHud != null)
            _trainingPointsHud.UnregisterCallback<ClickEvent>(HandlePointsClicked);

        FocusTimerController.OnZenModeChanged -= HandleZenModeChanged;

        if (FocusSessionManager.Instance != null)
        {
            FocusSessionManager.Instance.OnInitialPointsLoaded -= HandleInitialPointsLoaded;
            FocusSessionManager.Instance.OnRewardClaimed -= HandleRewardClaimed;
            FocusSessionManager.Instance.OnTodayStatsLoaded -= HandleTodayStatsLoaded;
        }
    }

    /// <summary>
    /// Nạp tổng điểm ban đầu từ profile server (không chạy hiệu ứng nảy).
    /// </summary>
    public void SetInitialPoints(int serverTotalPoints)
    {
        initialPoints = serverTotalPoints;
        SetPointsDisplay(serverTotalPoints, playPunchAnimation: false);
    }

    private void HandleInitialPointsLoaded(int points)
    {
        SetInitialPoints(points);
    }

    private void HandleRewardClaimed(ClaimRewardResult result)
    {
        if (result == null) return;

        SetPointsDisplay(result.NewTotalPoints, playPunchAnimation: true);
    }

    private void HandleTodayStatsLoaded(int totalMinutes, int sessionCount)
    {
        RefreshTodayStats(totalMinutes, sessionCount);
    }

    private void HandlePointsClicked(ClickEvent evt)
    {
        evt.StopPropagation();
        AudioManager.Instance?.PlayClickSfx();
        _isPopoverOpen = !_isPopoverOpen;
        _todayStatsPopover?.EnableInClassList("hidden", !_isPopoverOpen);
    }

    private void HandleZenModeChanged(bool zenEnabled)
    {
        if (zenEnabled && _isPopoverOpen)
        {
            _isPopoverOpen = false;
            _todayStatsPopover?.AddToClassList("hidden");
        }
    }

    private void RefreshTodayStats(int totalMinutes, int sessionCount)
    {
        int goal = FocusSessionManager.DefaultDailyGoalMinutes;
        if (_todayStatsSummaryLabel != null)
            _todayStatsSummaryLabel.text = $"Hôm nay: {totalMinutes} / {goal} phút";

        if (_todaySessionsCountLabel != null)
            _todaySessionsCountLabel.text = $"{sessionCount} phiên hoàn thành";

        if (_todayStatsProgressFill != null)
        {
            float pct = goal > 0 ? Mathf.Clamp01((float)totalMinutes / goal) * 100f : 0f;
            _todayStatsProgressFill.style.width = Length.Percent(pct);
        }
    }

    private void SetPointsDisplay(int totalPoints, bool playPunchAnimation)
    {
        if (_trainingPointsLabel != null)
            _trainingPointsLabel.text = totalPoints.ToString();

        if (playPunchAnimation && _trainingPointsHud != null)
        {
            _trainingPointsHud.AddToClassList("wood-badge--punch");
            _trainingPointsHud.schedule.Execute(() =>
            {
                _trainingPointsHud.RemoveFromClassList("wood-badge--punch");
            }).ExecuteLater(180);
        }
    }
}
