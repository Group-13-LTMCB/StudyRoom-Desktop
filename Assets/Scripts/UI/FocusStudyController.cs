using System;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CozyFocus.UI
{
    /// <summary>
    /// Drives the Focus Study Pomodoro session flow (Setup -> Countdown -> Summary -> Break)
    /// with study camera framing, twilight ambiance, desk notebook/laptop prop swap, and typing state.
    /// </summary>
    public class FocusStudyController : MonoBehaviour
    {
        public enum StudyPhase
        {
            None,
            Setup,
            SplashIntro,
            Running,
            Summary,
            Break
        }

        [Header("Scene References")]
        [SerializeField] private ClickToMoveController playerController;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Light directionalLight;
        [SerializeField] private Light studyDeskLight;
        [SerializeField] private GameObject deskLaptopVisual;
        [SerializeField] private GameObject[] campHudElements;

        [Header("Study Camera & Ambiance")]
        [SerializeField] private Vector3 studyCamPosition = new Vector3(-1.55f, 1.24f, -1.98f);
        [SerializeField] private Vector3 studyCamLookTarget = new Vector3(0.02f, 0.62f, -1.98f);
        [SerializeField] private float studyCamFov = 35f;
        [SerializeField] private float transitionSpeed = 3.2f;
        [SerializeField] private Color twilightLightColor = new Color(0.75f, 0.78f, 0.96f, 1f);
        [SerializeField] private float twilightLightIntensity = 0.42f;
        [SerializeField] private Color twilightAmbientSky = new Color(0.35f, 0.37f, 0.56f, 1f);
        [SerializeField] private Color twilightAmbientEquator = new Color(0.22f, 0.24f, 0.38f, 1f);
        [SerializeField] private float studyDeskLightIntensity = 0.90f;

        [Header("Study UI Panels")]
        [SerializeField] private GameObject studyUIRoot;
        [SerializeField] private GameObject setupCard;
        [SerializeField] private GameObject runningBar;
        [SerializeField] private GameObject miniBar;
        [SerializeField] private GameObject summaryCard;
        [SerializeField] private GameObject breakCard;
        [SerializeField] private CanvasGroup splashGroup;
        [SerializeField] private TMP_Text splashTimerText;

        [Header("Setup UI")]
        [SerializeField] private TMP_Text setupDurationText;
        [SerializeField] private Slider durationSlider;
        [SerializeField] private Button tagCycleButton;
        [SerializeField] private TMP_Text setupTagText;
        [SerializeField] private TMP_Text rewardBeansText;
        [SerializeField] private TMP_Text rewardCoinsText;
        [SerializeField] private Button startSessionButton;
        [SerializeField] private Button closeSetupButton;

        [Header("Running UI")]
        [SerializeField] private Image progressFill;
        [SerializeField] private TMP_Text runningTimerText;
        [SerializeField] private TMP_Text runningTagText;
        [SerializeField] private Button pauseButton;
        [SerializeField] private TMP_Text pauseBtnLabel;
        [SerializeField] private Button endEarlyButton;
        [SerializeField] private Button minimizeButton;
        [SerializeField] private TMP_Text miniTimerText;
        [SerializeField] private TMP_Text miniTagText;
        [SerializeField] private Button expandButton;

        [Header("Summary UI")]
        [SerializeField] private TMP_Text summaryTitleText;
        [SerializeField] private TMP_Text summaryTagText;
        [SerializeField] private TMP_Text summarySessionMinText;
        [SerializeField] private TMP_Text summaryTotalMinText;
        [SerializeField] private TMP_Text summaryBeansText;
        [SerializeField] private TMP_Text summaryCoinsText;
        [SerializeField] private TMP_Text summaryNoteText;
        [SerializeField] private Button continueButton;

        [Header("Break UI")]
        [SerializeField] private TMP_Text breakTimerText;
        [SerializeField] private Slider breakSlider;
        [SerializeField] private Button startBreakButton;
        [SerializeField] private TMP_Text startBreakBtnLabel;
        [SerializeField] private Button anotherSessionButton;
        [SerializeField] private Button finishBreakButton;

        [Header("Camp HUD Counters")]
        [SerializeField] private TMP_Text hudBeansText;
        [SerializeField] private TMP_Text hudCoinsText;

        private static readonly string[] StudyTags = { "Học tập", "Đọc sách", "Ôn thi", "Lập trình" };

        private StudyPhase _phase = StudyPhase.None;
        private int _tagIndex;
        private int _selectedMinutes = 25;
        private float _sessionTotalSeconds;
        private float _sessionRemainingSeconds;
        private float _splashTimer;
        private bool _isPaused;
        private bool _isMinimized;

        private int _breakMinutes = 5;
        private float _breakRemainingSeconds;
        private bool _breakRunning;

        private int _todayTotalMinutes;
        private int _currentBeans = 871;
        private int _currentCoins = 0;

        // Baseline camp values captured on Awake
        private Vector3 _campCamPos;
        private Quaternion _campCamRot;
        private float _campCamFov;
        private Color _campLightColor;
        private float _campLightIntensity;
        private Color _campAmbientSky;
        private Color _campAmbientEquator;
        private float _ambianceBlend;
        private Animator _chibiAnimator;

        public StudyPhase CurrentPhase => _phase;
        public int SelectedMinutes => _selectedMinutes;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera != null)
            {
                _campCamPos = targetCamera.transform.position;
                _campCamRot = targetCamera.transform.rotation;
                _campCamFov = targetCamera.fieldOfView;
            }
            if (directionalLight != null)
            {
                _campLightColor = directionalLight.color;
                _campLightIntensity = directionalLight.intensity;
            }
            _campAmbientSky = RenderSettings.ambientSkyColor;
            _campAmbientEquator = RenderSettings.ambientEquatorColor;

            if (playerController != null)
                _chibiAnimator = playerController.GetComponentInChildren<Animator>(true);

            BindUIListeners();
            SetInitialIdleState();
        }

        private void BindUIListeners()
        {
            if (durationSlider != null)
            {
                durationSlider.minValue = 5;
                durationSlider.maxValue = 120;
                durationSlider.wholeNumbers = true;
                durationSlider.value = _selectedMinutes;
                durationSlider.onValueChanged.AddListener(v =>
                {
                    _selectedMinutes = Mathf.Clamp(Mathf.RoundToInt(v), 5, 120);
                    RefreshSetupCard();
                });
            }
            if (tagCycleButton != null) tagCycleButton.onClick.AddListener(CycleTag);
            if (startSessionButton != null) startSessionButton.onClick.AddListener(StartSession);
            if (closeSetupButton != null) closeSetupButton.onClick.AddListener(ExitStudyMode);

            if (pauseButton != null) pauseButton.onClick.AddListener(TogglePause);
            if (endEarlyButton != null) endEarlyButton.onClick.AddListener(HandleEndEarlyClicked);
            if (minimizeButton != null) minimizeButton.onClick.AddListener(() => SetMinimized(true));
            if (expandButton != null) expandButton.onClick.AddListener(() => SetMinimized(false));

            if (continueButton != null) continueButton.onClick.AddListener(OpenBreakPhase);

            if (breakSlider != null)
            {
                breakSlider.minValue = 1;
                breakSlider.maxValue = 15;
                breakSlider.wholeNumbers = true;
                breakSlider.value = _breakMinutes;
                breakSlider.onValueChanged.AddListener(v =>
                {
                    if (_breakRunning) return;
                    _breakMinutes = Mathf.Clamp(Mathf.RoundToInt(v), 1, 15);
                    _breakRemainingSeconds = _breakMinutes * 60f;
                    RefreshBreakText();
                });
            }
            if (startBreakButton != null) startBreakButton.onClick.AddListener(ToggleBreakCountdown);
            if (anotherSessionButton != null) anotherSessionButton.onClick.AddListener(OpenSetupPhaseImmediate);
            if (finishBreakButton != null) finishBreakButton.onClick.AddListener(ExitStudyMode);
        }

        private void SetInitialIdleState()
        {
            _phase = StudyPhase.None;
            _ambianceBlend = 0f;
            if (deskLaptopVisual != null) deskLaptopVisual.SetActive(false);
            if (studyDeskLight != null) studyDeskLight.intensity = 0f;
            if (studyUIRoot != null) studyUIRoot.SetActive(false);

            if (hudBeansText != null && int.TryParse(hudBeansText.text, out int b)) _currentBeans = b;
            if (hudCoinsText != null && int.TryParse(hudCoinsText.text, out int c)) _currentCoins = c;
            RefreshSetupCard();
        }

        /// <summary>
        /// Called by the BottomNavBar "Bắt đầu" (Start Timer) button.
        /// Walks the character back to the desk if standing, then opens the Study Timer flow.
        /// </summary>
        public void OnStartTimerButtonClicked()
        {
            if (_phase != StudyPhase.None) return;

            if (playerController != null && !playerController.IsSeated)
            {
                playerController.WalkBackAndSitThen(OpenSetupPhaseImmediate);
            }
            else
            {
                OpenSetupPhaseImmediate();
            }
        }

        public void OpenSetupPhaseImmediate()
        {
            _phase = StudyPhase.Setup;
            _isPaused = false;
            _isMinimized = false;
            _breakRunning = false;

            SetCampHudVisible(false);
            if (playerController != null)
            {
                playerController.SetInputLocked(true);
                playerController.SetFocusStudyMode(false);
            }
            if (deskLaptopVisual != null) deskLaptopVisual.SetActive(false);
            if (_chibiAnimator != null) _chibiAnimator.speed = 1f;

            ShowOnlyStudyPanel(setupCard);
            RefreshSetupCard();
            AudioManager.Instance?.PlayPopupOpenSfx();
        }

        public void StartSession()
        {
            _sessionTotalSeconds = _selectedMinutes * 60f;
            _sessionRemainingSeconds = _sessionTotalSeconds;
            _isPaused = false;
            _isMinimized = false;
            _splashTimer = 1.15f;
            _phase = StudyPhase.SplashIntro;

            if (deskLaptopVisual != null) deskLaptopVisual.SetActive(true);
            if (playerController != null) playerController.SetFocusStudyMode(true);
            if (_chibiAnimator != null) _chibiAnimator.speed = 1f;

            ShowOnlyStudyPanel(null);
            if (splashGroup != null)
            {
                splashGroup.gameObject.SetActive(true);
                splashGroup.alpha = 1f;
                splashGroup.transform.localScale = Vector3.one * 0.85f;
            }
            if (splashTimerText != null) splashTimerText.text = FormatMMSS(_sessionRemainingSeconds);
            RefreshRunningUI();
            AudioManager.Instance?.PlaySessionStartSfx();
        }

        public void TogglePause()
        {
            if (_phase != StudyPhase.Running) return;
            AudioManager.Instance?.PlayClickSfx();
            _isPaused = !_isPaused;
            if (_chibiAnimator != null) _chibiAnimator.speed = _isPaused ? 0.15f : 1f;
            if (pauseBtnLabel != null) pauseBtnLabel.text = _isPaused ? ">" : "||";
        }

        public void FinishSession(bool completedNaturally)
        {
            float studiedSec = Mathf.Max(0f, _sessionTotalSeconds - _sessionRemainingSeconds);
            int studiedMins = completedNaturally ? _selectedMinutes : Mathf.FloorToInt(studiedSec / 60f);
            bool qualifiesReward = completedNaturally || (studiedSec >= _sessionTotalSeconds * 0.5f);

            int maxBeans = ComputeRewardBeans(_selectedMinutes);
            int maxCoins = ComputeRewardCoins(_selectedMinutes);
            int earnedBeans = qualifiesReward ? Mathf.Max(1, Mathf.RoundToInt(maxBeans * (studiedSec / Mathf.Max(1f, _sessionTotalSeconds)))) : 0;
            int earnedCoins = qualifiesReward ? Mathf.Max(1, Mathf.RoundToInt(maxCoins * (studiedSec / Mathf.Max(1f, _sessionTotalSeconds)))) : 0;

            _todayTotalMinutes += studiedMins;
            _currentBeans += earnedBeans;
            _currentCoins += earnedCoins;
            if (hudBeansText != null) hudBeansText.text = _currentBeans.ToString();
            if (hudCoinsText != null) hudCoinsText.text = _currentCoins.ToString();

            _phase = StudyPhase.Summary;
            _isPaused = false;
            if (_chibiAnimator != null) _chibiAnimator.speed = 1f;
            if (deskLaptopVisual != null) deskLaptopVisual.SetActive(false);
            if (playerController != null) playerController.SetFocusStudyMode(false);

            ShowOnlyStudyPanel(summaryCard);
            if (summaryTitleText != null)
                summaryTitleText.text = completedNaturally ? "Hoàn thành phiên học!" : "Phiên học kết thúc sớm";
            if (summaryTagText != null)
                summaryTagText.text = "• " + StudyTags[_tagIndex];
            if (summarySessionMinText != null)
                summarySessionMinText.text = $"{studiedMins} phút";
            if (summaryTotalMinText != null)
                summaryTotalMinText.text = $"{_todayTotalMinutes} phút";
            if (summaryBeansText != null)
                summaryBeansText.text = earnedBeans.ToString();
            if (summaryCoinsText != null)
                summaryCoinsText.text = earnedCoins.ToString();
            if (summaryNoteText != null)
                summaryNoteText.text = qualifiesReward
                    ? "Tuyệt vời! Bạn đã nhận được hạt cà phê và xu thưởng."
                    : "Hãy tập trung ít nhất nửa phiên để nhận hạt cà phê nhé.";

            if (completedNaturally)
                AudioManager.Instance?.PlayCompleteDingSfx();
        }

        public void OpenBreakPhase()
        {
            AudioManager.Instance?.PlayClickSfx();
            _phase = StudyPhase.Break;
            _breakRunning = false;
            _breakRemainingSeconds = _breakMinutes * 60f;
            if (breakSlider != null) breakSlider.value = _breakMinutes;
            if (startBreakBtnLabel != null) startBreakBtnLabel.text = "Bắt đầu nghỉ";
            RefreshBreakText();
            ShowOnlyStudyPanel(breakCard);
        }

        public void ExitStudyMode()
        {
            AudioManager.Instance?.PlayClickSfx();
            _phase = StudyPhase.None;
            _isPaused = false;
            _breakRunning = false;

            if (_chibiAnimator != null) _chibiAnimator.speed = 1f;
            if (deskLaptopVisual != null) deskLaptopVisual.SetActive(false);
            if (playerController != null)
            {
                playerController.SetFocusStudyMode(false);
                playerController.SetInputLocked(false);
            }
            if (studyUIRoot != null) studyUIRoot.SetActive(false);
            SetCampHudVisible(true);
        }

        private void Update()
        {
            UpdateCameraAndAmbiance();
            UpdateTimers();
        }

        private void UpdateCameraAndAmbiance()
        {
            float targetBlend = _phase == StudyPhase.None ? 0f : 1f;
            if (Mathf.Approximately(_ambianceBlend, targetBlend)) return;

            _ambianceBlend = Mathf.MoveTowards(_ambianceBlend, targetBlend, Time.deltaTime * transitionSpeed);
            float t = Mathf.SmoothStep(0f, 1f, _ambianceBlend);

            if (targetCamera != null)
            {
                Quaternion studyRot = Quaternion.LookRotation((studyCamLookTarget - studyCamPosition).normalized, Vector3.up);
                targetCamera.transform.position = Vector3.Lerp(_campCamPos, studyCamPosition, t);
                targetCamera.transform.rotation = Quaternion.Slerp(_campCamRot, studyRot, t);
                targetCamera.fieldOfView = Mathf.Lerp(_campCamFov, studyCamFov, t);
            }

            if (directionalLight != null)
            {
                directionalLight.color = Color.Lerp(_campLightColor, twilightLightColor, t);
                directionalLight.intensity = Mathf.Lerp(_campLightIntensity, twilightLightIntensity, t);
            }

            RenderSettings.ambientSkyColor = Color.Lerp(_campAmbientSky, twilightAmbientSky, t);
            RenderSettings.ambientEquatorColor = Color.Lerp(_campAmbientEquator, twilightAmbientEquator, t);

            if (studyDeskLight != null)
                studyDeskLight.intensity = Mathf.Lerp(0f, studyDeskLightIntensity, t);
        }

        private void UpdateTimers()
        {
            if (_phase == StudyPhase.SplashIntro)
            {
                _splashTimer -= Time.deltaTime;
                if (splashGroup != null)
                {
                    float norm = 1f - Mathf.Clamp01(_splashTimer / 1.15f);
                    float scale = norm < 0.25f ? Mathf.Lerp(0.85f, 1.06f, norm / 0.25f) : 1.0f;
                    splashGroup.transform.localScale = Vector3.one * scale;
                    splashGroup.alpha = norm > 0.72f ? 1f - ((norm - 0.72f) / 0.28f) : 1f;
                }
                if (_splashTimer <= 0f)
                {
                    if (splashGroup != null) splashGroup.gameObject.SetActive(false);
                    _phase = StudyPhase.Running;
                    ShowOnlyStudyPanel(_isMinimized ? miniBar : runningBar);
                    RefreshRunningUI();
                }
                return;
            }

            if (_phase == StudyPhase.Running && !_isPaused)
            {
                _sessionRemainingSeconds = Mathf.Max(0f, _sessionRemainingSeconds - Time.deltaTime);
                RefreshRunningUI();
                if (_sessionRemainingSeconds <= 0f)
                    FinishSession(true);
                return;
            }

            if (_phase == StudyPhase.Break && _breakRunning)
            {
                _breakRemainingSeconds = Mathf.Max(0f, _breakRemainingSeconds - Time.deltaTime);
                RefreshBreakText();
                if (_breakRemainingSeconds <= 0f)
                {
                    _breakRunning = false;
                    OpenSetupPhaseImmediate();
                }
            }
        }

        private void CycleTag()
        {
            AudioManager.Instance?.PlayClickSfx();
            _tagIndex = (_tagIndex + 1) % StudyTags.Length;
            RefreshSetupCard();
        }

        private void HandleEndEarlyClicked()
        {
            AudioManager.Instance?.PlayClickSfx();
            FinishSession(false);
        }

        private void ToggleBreakCountdown()
        {
            AudioManager.Instance?.PlayClickSfx();
            _breakRunning = !_breakRunning;
            if (startBreakBtnLabel != null)
                startBreakBtnLabel.text = _breakRunning ? "Tạm dừng nghỉ" : "Tiếp tục nghỉ";
        }

        private void SetMinimized(bool minimized)
        {
            AudioManager.Instance?.PlayClickSfx();
            _isMinimized = minimized;
            if (_phase == StudyPhase.Running)
                ShowOnlyStudyPanel(_isMinimized ? miniBar : runningBar);
        }

        private void ShowOnlyStudyPanel(GameObject activePanel)
        {
            if (studyUIRoot != null) studyUIRoot.SetActive(true);
            if (setupCard != null) setupCard.SetActive(activePanel == setupCard);
            if (runningBar != null) runningBar.SetActive(activePanel == runningBar);
            if (miniBar != null) miniBar.SetActive(activePanel == miniBar);
            if (summaryCard != null) summaryCard.SetActive(activePanel == summaryCard);
            if (breakCard != null) breakCard.SetActive(activePanel == breakCard);
            if (splashGroup != null && activePanel != null) splashGroup.gameObject.SetActive(false);
        }

        private void SetCampHudVisible(bool visible)
        {
            if (campHudElements == null) return;
            foreach (var go in campHudElements)
            {
                if (go != null) go.SetActive(visible);
            }
        }

        private void RefreshSetupCard()
        {
            if (setupDurationText != null)
            {
                if (_selectedMinutes >= 60)
                {
                    int hrs = _selectedMinutes / 60;
                    int mins = _selectedMinutes % 60;
                    setupDurationText.text = mins == 0 ? $"{hrs} giờ" : $"{hrs} giờ {mins} phút";
                }
                else
                {
                    setupDurationText.text = $"{_selectedMinutes} phút";
                }
            }
            if (setupTagText != null) setupTagText.text = StudyTags[_tagIndex];
            if (rewardBeansText != null) rewardBeansText.text = ComputeRewardBeans(_selectedMinutes).ToString();
            if (rewardCoinsText != null) rewardCoinsText.text = ComputeRewardCoins(_selectedMinutes).ToString();
        }

        private void RefreshRunningUI()
        {
            string mmss = FormatMMSS(_sessionRemainingSeconds);
            string tagLabel = "• " + StudyTags[_tagIndex];
            if (runningTimerText != null) runningTimerText.text = mmss;
            if (runningTagText != null) runningTagText.text = tagLabel;
            if (miniTimerText != null) miniTimerText.text = mmss;
            if (miniTagText != null) miniTagText.text = tagLabel;
            if (pauseBtnLabel != null) pauseBtnLabel.text = _isPaused ? ">" : "||";

            if (progressFill != null && _sessionTotalSeconds > 0.01f)
                progressFill.fillAmount = Mathf.Clamp01(1f - (_sessionRemainingSeconds / _sessionTotalSeconds));
        }

        private void RefreshBreakText()
        {
            if (breakTimerText != null) breakTimerText.text = FormatMMSS(_breakRemainingSeconds);
        }

        private static int ComputeRewardBeans(int minutes) => Mathf.Max(1, Mathf.RoundToInt(minutes * 0.6f));
        private static int ComputeRewardCoins(int minutes) => Mathf.Max(1, minutes / 10);

        private static string FormatMMSS(float totalSeconds)
        {
            int sec = Mathf.Max(0, Mathf.CeilToInt(totalSeconds));
            int m = sec / 60;
            int s = sec % 60;
            return $"{m:00}:{s:00}";
        }
    }
}
