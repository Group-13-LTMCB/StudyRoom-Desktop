#nullable enable
using CozyFocus.Core;
using CozyFocus.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Cozy UI Toolkit HUD for DormRoom 3D:
    /// Top-center weather pill + bottom-right 3 circular icon buttons matching the concept art:
    /// 1) Angled Desk Lamp (toggle lamp), 2) Rain Cloud (cycle mood), 3) Music Note (AudioManager BGM mute/unmute).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class DormAtmosphereHudController : MonoBehaviour
    {
        [SerializeField] private DormAtmosphereController? atmosphere;
        [SerializeField] private DormFocusCameraController? focusCamera;
        [SerializeField] private ClickToMoveController? playerController;

        private UIDocument? _uiDocument;
        private AudioManager? _audioManager;
        private VisualElement? _controlBar;
        private VisualElement? _moodIcon;
        private VisualElement? _lampIcon;
        private VisualElement? _weatherIcon;
        private VisualElement? _musicIcon;
        private Label? _statusLabel;
        private Button? _lampButton;
        private Button? _moodButton;
        private Button? _musicButton;
        private bool _isMusicMuted;
        private readonly CozyRuntimeTooltipBinder _tooltipBinder = new();

        private static readonly Color IconBrown = new Color(1.0f, 0.976f, 0.945f, 0.96f);
        private static readonly Color IconMutedBrown = new Color(1.0f, 0.97f, 0.93f, 0.48f);
        private static readonly Color IconSlashRed = new Color(1.0f, 0.56f, 0.52f, 1f);
        private static readonly Color IconWarmSun = new Color(1.0f, 0.87f, 0.48f, 1f);

        private void OnEnable()
        {
            if (atmosphere == null) atmosphere = FindFirstObjectByType<DormAtmosphereController>();
            if (focusCamera == null) focusCamera = FindFirstObjectByType<DormFocusCameraController>();

            _audioManager = AudioManager.EnsureInstance();

            BindUi();
            Subscribe();
            RefreshAll();
        }

        private void OnDisable()
        {
            Unsubscribe();
            UnbindUi();
        }

        private void BindUi()
        {
            _uiDocument = GetComponent<UIDocument>();
            if (_uiDocument == null || _uiDocument.rootVisualElement == null)
                return;

            VisualElement root = _uiDocument.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;

            _controlBar = root.Q<VisualElement>("dorm-control-bar");
            _moodIcon = root.Q<VisualElement>("dorm-mood-icon");
            _lampIcon = root.Q<VisualElement>("icon-lamp");
            _weatherIcon = root.Q<VisualElement>("icon-weather");
            _musicIcon = root.Q<VisualElement>("icon-music");
            _statusLabel = root.Q<Label>("dorm-status-label");

            _lampButton = root.Q<Button>("btn-toggle-lamp");
            _moodButton = root.Q<Button>("btn-cycle-mood");
            _musicButton = root.Q<Button>("btn-toggle-music");

            if (_lampButton != null) _lampButton.clicked += OnLampButtonClicked;
            if (_moodButton != null) _moodButton.clicked += OnMoodButtonClicked;
            if (_musicButton != null) _musicButton.clicked += OnMusicButtonClicked;

            if (_moodIcon != null) _moodIcon.generateVisualContent += DrawMoodBadgeIcon;
            if (_lampIcon != null) _lampIcon.generateVisualContent += DrawAngledDeskLampIcon;
            if (_weatherIcon != null) _weatherIcon.generateVisualContent += DrawRainCloudIcon;
            if (_musicIcon != null) _musicIcon.generateVisualContent += DrawMusicNoteIcon;

            _tooltipBinder.Bind(_uiDocument);
        }

        private void UnbindUi()
        {
            _tooltipBinder.Unbind();
            if (_lampButton != null) _lampButton.clicked -= OnLampButtonClicked;
            if (_moodButton != null) _moodButton.clicked -= OnMoodButtonClicked;
            if (_musicButton != null) _musicButton.clicked -= OnMusicButtonClicked;

            if (_moodIcon != null) _moodIcon.generateVisualContent -= DrawMoodBadgeIcon;
            if (_lampIcon != null) _lampIcon.generateVisualContent -= DrawAngledDeskLampIcon;
            if (_weatherIcon != null) _weatherIcon.generateVisualContent -= DrawRainCloudIcon;
            if (_musicIcon != null) _musicIcon.generateVisualContent -= DrawMusicNoteIcon;
        }

        private void Subscribe()
        {
            if (atmosphere != null)
            {
                atmosphere.OnMoodChanged -= HandleMoodChanged;
                atmosphere.OnMoodChanged += HandleMoodChanged;
                atmosphere.OnLampChanged -= HandleLampChanged;
                atmosphere.OnLampChanged += HandleLampChanged;
            }

            if (_audioManager != null)
            {
                _audioManager.OnMuteChanged -= HandleMuteChanged;
                _audioManager.OnMuteChanged += HandleMuteChanged;
            }

            FocusTimerController.OnZenModeChanged -= HandleZenModeChanged;
            FocusTimerController.OnZenModeChanged += HandleZenModeChanged;
        }

        private void Unsubscribe()
        {
            if (atmosphere != null)
            {
                atmosphere.OnMoodChanged -= HandleMoodChanged;
                atmosphere.OnLampChanged -= HandleLampChanged;
            }

            if (_audioManager != null)
            {
                _audioManager.OnMuteChanged -= HandleMuteChanged;
            }

            FocusTimerController.OnZenModeChanged -= HandleZenModeChanged;
            SetZenHidden(false);
        }

        private void HandleZenModeChanged(bool zenEnabled)
        {
            SetZenHidden(zenEnabled);
        }

        private void SetZenHidden(bool hidden)
        {
            VisualElement? root = _uiDocument != null ? _uiDocument.rootVisualElement : null;
            if (root == null) return;
            root.style.display = hidden ? DisplayStyle.None : StyleKeyword.Null;
        }

        private void OnLampButtonClicked()
        {
            _audioManager?.PlayClickSfx();
            atmosphere?.ToggleLamp();
        }

        private void OnMoodButtonClicked()
        {
            _audioManager?.PlayClickSfx();
            atmosphere?.CycleMood();
        }

        private void OnMusicButtonClicked()
        {
            if (_audioManager == null)
                _audioManager = AudioManager.EnsureInstance();

            if (_audioManager == null) return;
            bool muted = _audioManager.ToggleMute();
            if (!muted)
                _audioManager.PlayClickSfx();
            HandleMuteChanged(muted);
        }

        private void RefreshAll()
        {
            if (atmosphere != null)
            {
                HandleMoodChanged(atmosphere.CurrentMood);
                HandleLampChanged(atmosphere.IsLampOn);
            }

            HandleMuteChanged(_audioManager != null && _audioManager.IsMuted);
        }

        private void HandleMoodChanged(DormMood mood)
        {
            if (_statusLabel != null)
                _statusLabel.text = DormAtmosphereController.GetMoodDisplayName(mood);

            if (_moodButton != null)
                _moodButton.tooltip = $"Thời tiết: {DormAtmosphereController.GetMoodDisplayName(mood)} (bấm để đổi)";

            _moodIcon?.MarkDirtyRepaint();
            _weatherIcon?.MarkDirtyRepaint();
        }

        private void HandleLampChanged(bool isOn)
        {
            if (_lampButton != null)
            {
                _lampButton.EnableInClassList("dorm-circle-btn--active", isOn);
                _lampButton.EnableInClassList("dorm-circle-btn--off", !isOn);
                _lampButton.tooltip = isOn ? "Tắt đèn bàn" : "Bật đèn bàn";
            }

            _lampIcon?.MarkDirtyRepaint();
        }

        private void HandleMuteChanged(bool isMuted)
        {
            _isMusicMuted = isMuted;
            if (_musicButton != null)
            {
                _musicButton.EnableInClassList("dorm-circle-btn--active", !isMuted);
                _musicButton.EnableInClassList("dorm-circle-btn--off", isMuted);
                _musicButton.tooltip = isMuted ? "Bật nhạc Lofi" : "Tắt nhạc Lofi";
            }

            _musicIcon?.MarkDirtyRepaint();
        }

        // =====================================================================
        // Concept-Matched Solid Vector Icons via Painter2D
        // =====================================================================

        private void DrawMoodBadgeIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            DormMood mood = atmosphere != null ? atmosphere.CurrentMood : DormMood.NightRain;

            if (mood == DormMood.NightRain)
            {
                p.fillColor = IconBrown;
                p.BeginPath();
                p.Arc(new Vector2(9.5f, 9f), 6.2f, 40f, 320f);
                p.Arc(new Vector2(12.2f, 8.2f), 4.8f, 300f, 60f, ArcDirection.CounterClockwise);
                p.ClosePath();
                p.Fill();
            }
            else
            {
                p.fillColor = mood == DormMood.Sunset ? new Color(0.88f, 0.44f, 0.22f, 1f) : IconWarmSun;
                p.BeginPath();
                p.Arc(new Vector2(9f, 9f), 4.8f, 0f, 360f);
                p.Fill();
            }
        }

        /// <summary>Logo 1: Modern angled architect desk lamp silhouette (matches concept art).</summary>
        private void DrawAngledDeskLampIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            bool isOn = atmosphere == null || atmosphere.IsLampOn;
            Color c = isOn ? IconBrown : IconMutedBrown;

            p.fillColor = c;
            p.strokeColor = c;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            // Angled lampshade pointing down-right
            p.BeginPath();
            p.MoveTo(new Vector2(9.2f, 4.8f));
            p.LineTo(new Vector2(13.8f, 4.2f));
            p.LineTo(new Vector2(19.2f, 10.6f));
            p.LineTo(new Vector2(13.2f, 13.0f));
            p.ClosePath();
            p.Fill();

            // Hinged arm going back-left then down to base
            p.lineWidth = 2.4f;
            p.BeginPath();
            p.MoveTo(new Vector2(10.8f, 7.2f));
            p.LineTo(new Vector2(7.0f, 11.4f));
            p.LineTo(new Vector2(11.2f, 20.0f));
            p.Stroke();

            // Solid rounded base
            p.BeginPath();
            p.MoveTo(new Vector2(7.2f, 20.6f));
            p.LineTo(new Vector2(17.8f, 20.6f));
            p.LineTo(new Vector2(17.0f, 18.6f));
            p.LineTo(new Vector2(8.0f, 18.6f));
            p.ClosePath();
            p.Fill();
        }

        /// <summary>Logo 2: Solid fluffy rain cloud with 4 slanted raindrop dashes (matches concept art).</summary>
        private void DrawRainCloudIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            DormMood mood = atmosphere != null ? atmosphere.CurrentMood : DormMood.NightRain;

            if (mood == DormMood.NightRain)
            {
                p.fillColor = IconBrown;
                p.BeginPath();
                p.Arc(new Vector2(8.6f, 11.6f), 3.9f, 0f, 360f);
                p.Arc(new Vector2(13.4f, 9.8f), 4.9f, 0f, 360f);
                p.Arc(new Vector2(18.0f, 12.0f), 3.4f, 0f, 360f);
                p.Fill();

                // Flat cloud bottom fill
                p.BeginPath();
                p.MoveTo(new Vector2(8.6f, 12.0f));
                p.LineTo(new Vector2(18.0f, 12.0f));
                p.LineTo(new Vector2(18.0f, 15.4f));
                p.LineTo(new Vector2(8.6f, 15.4f));
                p.ClosePath();
                p.Fill();

                // 4 crisp slanted raindrop dashes
                p.strokeColor = IconBrown;
                p.lineWidth = 1.7f;
                p.lineCap = LineCap.Round;
                p.BeginPath();
                p.MoveTo(new Vector2(8.2f, 17.6f)); p.LineTo(new Vector2(7.2f, 20.2f));
                p.MoveTo(new Vector2(11.6f, 17.6f)); p.LineTo(new Vector2(10.6f, 20.2f));
                p.MoveTo(new Vector2(15.0f, 17.6f)); p.LineTo(new Vector2(14.0f, 20.2f));
                p.MoveTo(new Vector2(18.4f, 17.6f)); p.LineTo(new Vector2(17.4f, 20.2f));
                p.Stroke();
            }
            else
            {
                Color c = mood == DormMood.Sunset ? new Color(0.86f, 0.42f, 0.20f, 1f) : IconWarmSun;
                p.fillColor = c;
                p.strokeColor = c;
                p.lineWidth = 1.9f;
                p.lineCap = LineCap.Round;

                p.BeginPath();
                p.Arc(new Vector2(13f, 13f), 4.6f, 0f, 360f);
                p.Fill();

                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI * 0.25f;
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    p.BeginPath();
                    p.MoveTo(new Vector2(13f, 13f) + dir * 6.8f);
                    p.LineTo(new Vector2(13f, 13f) + dir * 9.4f);
                    p.Stroke();
                }
            }
        }

        /// <summary>Logo 3: Beamed double eighth-note (matches concept art), with slash when muted.</summary>
        private void DrawMusicNoteIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            Color c = _isMusicMuted ? IconMutedBrown : IconBrown;

            p.fillColor = c;
            p.strokeColor = c;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;

            // Left & right note heads
            p.BeginPath();
            p.Arc(new Vector2(8.5f, 18.8f), 2.7f, 0f, 360f);
            p.Arc(new Vector2(17.5f, 17.2f), 2.7f, 0f, 360f);
            p.Fill();

            // Vertical stems
            p.lineWidth = 2.2f;
            p.BeginPath();
            p.MoveTo(new Vector2(10.8f, 18.5f));
            p.LineTo(new Vector2(10.8f, 7.6f));
            p.MoveTo(new Vector2(19.8f, 16.9f));
            p.LineTo(new Vector2(19.8f, 6.0f));
            p.Stroke();

            // Thick tilted top beam connecting both stems
            p.BeginPath();
            p.MoveTo(new Vector2(9.8f, 7.6f));
            p.LineTo(new Vector2(20.8f, 5.6f));
            p.LineTo(new Vector2(20.8f, 8.6f));
            p.LineTo(new Vector2(9.8f, 10.6f));
            p.ClosePath();
            p.Fill();

            // Clean diagonal mute slash when AudioManager is muted
            if (_isMusicMuted)
            {
                p.strokeColor = IconSlashRed;
                p.lineWidth = 2.4f;
                p.BeginPath();
                p.MoveTo(new Vector2(5.2f, 5.2f));
                p.LineTo(new Vector2(21.2f, 21.2f));
                p.Stroke();
            }
        }
    }
}
