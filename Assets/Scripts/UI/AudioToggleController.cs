#nullable enable
using CozyFocus.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Controls the CozyCampScene UI Toolkit audio mute/unmute toggle button
    /// and synchronizes its visual state with <see cref="AudioManager"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class AudioToggleController : MonoBehaviour
    {
        private const string NameScreenRoot = "audio-screen-root";
        private const string NameToggleButton = "audio-toggle-btn";
        private const string NameToggleIcon = "audio-toggle-icon";

        private const string ClassToggleOn = "audio-toggle--on";
        private const string ClassToggleMuted = "audio-toggle--muted";

        private const string TooltipMute = "Tắt âm thanh";
        private const string TooltipUnmute = "Bật âm thanh";

        private UIDocument? _uiDocument;
        private VisualElement? _screenRoot;
        private Button? _toggleButton;
        private VisualElement? _toggleIcon;
        private AudioManager? _audioManager;
        private bool _isMuted;

        private void OnEnable()
        {
            if (!BindUI())
            {
                return;
            }

            _audioManager = AudioManager.EnsureInstance();
            if (_audioManager != null)
            {
                _audioManager.OnMuteChanged -= HandleMuteChanged;
                _audioManager.OnMuteChanged += HandleMuteChanged;
                ApplyMuteState(_audioManager.IsMuted);
            }
            else
            {
                ApplyMuteState(false);
            }
        }

        private void OnDisable()
        {
            UnbindUI();
        }

        private bool BindUI()
        {
            _uiDocument = GetComponent<UIDocument>();
            if (_uiDocument == null || _uiDocument.rootVisualElement == null)
            {
                Debug.LogError("[AudioToggleController] UIDocument hoặc rootVisualElement là null.");
                return false;
            }

            VisualElement root = _uiDocument.rootVisualElement;
            ForceFullscreenOverlay(root);

            _screenRoot = root.Q<VisualElement>(NameScreenRoot);
            if (_screenRoot != null)
            {
                ForceFullscreenOverlay(_screenRoot);
            }

            _toggleButton = root.Q<Button>(NameToggleButton);
            _toggleIcon = root.Q<VisualElement>(NameToggleIcon);

            if (_toggleButton == null || _toggleIcon == null)
            {
                Debug.LogError("[AudioToggleController] Không tìm thấy #audio-toggle-btn hoặc #audio-toggle-icon trong AudioToggle.uxml.");
                _toggleButton = null;
                _toggleIcon = null;
                return false;
            }

            _toggleButton.pickingMode = PickingMode.Position;
            _toggleIcon.pickingMode = PickingMode.Ignore;

            _toggleIcon.generateVisualContent -= OnGenerateToggleIcon;
            _toggleIcon.generateVisualContent += OnGenerateToggleIcon;

            _toggleButton.clicked -= OnToggleButtonClicked;
            _toggleButton.clicked += OnToggleButtonClicked;

            return true;
        }

        private void UnbindUI()
        {
            if (_toggleButton != null)
            {
                _toggleButton.clicked -= OnToggleButtonClicked;
                _toggleButton = null;
            }

            if (_toggleIcon != null)
            {
                _toggleIcon.generateVisualContent -= OnGenerateToggleIcon;
                _toggleIcon = null;
            }

            if (_audioManager != null)
            {
                _audioManager.OnMuteChanged -= HandleMuteChanged;
                _audioManager = null;
            }

            _screenRoot = null;
            _uiDocument = null;
        }

        private static void ForceFullscreenOverlay(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = 0f;
            element.style.right = 0f;
            element.style.top = 0f;
            element.style.bottom = 0f;
            element.pickingMode = PickingMode.Ignore;
        }

        private void OnToggleButtonClicked()
        {
            AudioManager manager = _audioManager != null ? _audioManager : AudioManager.EnsureInstance();
            if (manager == null)
            {
                return;
            }

            if (_audioManager == null)
            {
                _audioManager = manager;
                _audioManager.OnMuteChanged -= HandleMuteChanged;
                _audioManager.OnMuteChanged += HandleMuteChanged;
            }

            bool isMuted = manager.ToggleMute();
            ApplyMuteState(isMuted);

            if (!isMuted)
            {
                manager.PlayClickSfx();
            }
        }

        private void HandleMuteChanged(bool isMuted)
        {
            ApplyMuteState(isMuted);
        }

        private void ApplyMuteState(bool isMuted)
        {
            _isMuted = isMuted;

            if (_toggleButton != null)
            {
                _toggleButton.EnableInClassList(ClassToggleOn, !isMuted);
                _toggleButton.EnableInClassList(ClassToggleMuted, isMuted);
                _toggleButton.tooltip = isMuted ? TooltipUnmute : TooltipMute;
            }

            _toggleIcon?.MarkDirtyRepaint();
        }

        private void OnGenerateToggleIcon(MeshGenerationContext mgc)
        {
            Rect rect = mgc.visualElement.contentRect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            float size = Mathf.Min(rect.width, rect.height);
            float ox = rect.x + (rect.width - size) * 0.5f;
            float oy = rect.y + (rect.height - size) * 0.5f;

            Painter2D painter = mgc.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            Color speakerColor = _isMuted
                ? new Color(0.84f, 0.80f, 0.76f, 0.90f)
                : new Color(1f, 0.98f, 0.94f, 1f);
            float strokeWidth = Mathf.Clamp(size * 0.08f, 1.5f, 2.2f);

            DrawSpeakerBody(painter, ox, oy, size, speakerColor, strokeWidth);

            if (!_isMuted)
            {
                DrawSoundWaves(painter, ox, oy, size, speakerColor, strokeWidth);
            }
            else
            {
                DrawMuteSlash(painter, ox, oy, size);
            }
        }

        private static void DrawSpeakerBody(
            Painter2D painter,
            float ox,
            float oy,
            float size,
            Color color,
            float strokeWidth)
        {
            painter.fillColor = color;
            painter.strokeColor = color;
            painter.lineWidth = strokeWidth;

            painter.BeginPath();
            painter.MoveTo(new Vector2(ox + size * 0.17f, oy + size * 0.38f));
            painter.LineTo(new Vector2(ox + size * 0.32f, oy + size * 0.38f));
            painter.LineTo(new Vector2(ox + size * 0.51f, oy + size * 0.22f));
            painter.LineTo(new Vector2(ox + size * 0.51f, oy + size * 0.78f));
            painter.LineTo(new Vector2(ox + size * 0.32f, oy + size * 0.62f));
            painter.LineTo(new Vector2(ox + size * 0.17f, oy + size * 0.62f));
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();
        }

        private static void DrawSoundWaves(
            Painter2D painter,
            float ox,
            float oy,
            float size,
            Color color,
            float strokeWidth)
        {
            Vector2 waveCenter = new Vector2(ox + size * 0.46f, oy + size * 0.50f);
            painter.strokeColor = color;
            painter.lineWidth = strokeWidth;

            painter.BeginPath();
            painter.Arc(waveCenter, size * 0.21f, Angle.Degrees(-45f), Angle.Degrees(45f), ArcDirection.Clockwise);
            painter.Stroke();

            painter.BeginPath();
            painter.Arc(waveCenter, size * 0.37f, Angle.Degrees(-45f), Angle.Degrees(45f), ArcDirection.Clockwise);
            painter.Stroke();
        }

        private static void DrawMuteSlash(Painter2D painter, float ox, float oy, float size)
        {
            painter.strokeColor = new Color(1f, 0.42f, 0.42f, 1f);
            painter.lineWidth = Mathf.Clamp(size * 0.105f, 2.0f, 2.6f);

            painter.BeginPath();
            painter.MoveTo(new Vector2(ox + size * 0.16f, oy + size * 0.16f));
            painter.LineTo(new Vector2(ox + size * 0.84f, oy + size * 0.84f));
            painter.Stroke();
        }
    }
}
