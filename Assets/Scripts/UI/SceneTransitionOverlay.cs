#nullable enable
using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Fullscreen dark-espresso fade overlay for smooth transitions between LoginScene, DormRoom, and LibraryRoom.
    /// Reuses an existing PanelSettings asset from the active scene so no extra scene setup is required.
    /// </summary>
    public sealed class SceneTransitionOverlay : MonoBehaviour
    {
        public static SceneTransitionOverlay? Instance { get; private set; }

        private UIDocument? _uiDocument;
        private VisualElement? _backdrop;
        private Label? _messageLabel;
        private bool _isTransitioning;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        public static string GetTransitionLabel(string targetSceneName)
        {
            if (string.Equals(targetSceneName, "LibraryRoom", StringComparison.OrdinalIgnoreCase))
                return "Đang đến Thư viện VNU...";
            if (string.Equals(targetSceneName, "DormRoom", StringComparison.OrdinalIgnoreCase))
                return "Đang về Phòng KTX...";
            if (string.Equals(targetSceneName, "LoginScene", StringComparison.OrdinalIgnoreCase))
                return "Đang trở về màn hình chính...";
            return "Đang chuyển không gian...";
        }

        public static async Task<bool> TransitionToSceneAsync(string sceneName, Func<Task>? beforeLoadAsync = null)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
                return false;

            string trimmed = sceneName.Trim();
            if (!Application.CanStreamedLevelBeLoaded(trimmed))
                return false;

            if (!Application.isPlaying)
            {
                if (beforeLoadAsync != null)
                    await beforeLoadAsync();
                return false;
            }

            SceneTransitionOverlay overlay = EnsureInstance();
            if (overlay._isTransitioning)
                return false;

            return await overlay.RunTransitionAsync(trimmed, beforeLoadAsync);
        }

        private static SceneTransitionOverlay EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            var go = new GameObject("[SceneTransitionOverlay]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SceneTransitionOverlay>();
            return Instance;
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
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private bool EnsureOverlayVisuals()
        {
            if (_uiDocument == null)
            {
                PanelSettings? panelSettings = FindActivePanelSettings();
                if (panelSettings == null)
                    return false;

                _uiDocument = gameObject.AddComponent<UIDocument>();
                _uiDocument.panelSettings = panelSettings;
                _uiDocument.sortingOrder = 900;
            }
            else if (_uiDocument.panelSettings == null)
            {
                PanelSettings? panelSettings = FindActivePanelSettings();
                if (panelSettings == null)
                    return false;
                _uiDocument.panelSettings = panelSettings;
            }

            VisualElement? root = _uiDocument.rootVisualElement;
            if (root == null)
                return false;

            if (_backdrop == null)
            {
                root.pickingMode = PickingMode.Ignore;

                var backdrop = new VisualElement
                {
                    name = "scene-transition-backdrop",
                    pickingMode = PickingMode.Position
                };
                backdrop.style.position = Position.Absolute;
                backdrop.style.left = 0f;
                backdrop.style.right = 0f;
                backdrop.style.top = 0f;
                backdrop.style.bottom = 0f;
                backdrop.style.alignItems = Align.Center;
                backdrop.style.justifyContent = Justify.Center;
                backdrop.style.backgroundColor = new Color(0.141f, 0.098f, 0.071f, 0.94f);
                backdrop.style.opacity = 0f;
                backdrop.style.display = DisplayStyle.None;

                var label = new Label
                {
                    name = "scene-transition-label",
                    pickingMode = PickingMode.Ignore,
                    text = string.Empty
                };
                label.style.color = new Color(1f, 0.976f, 0.949f, 0.96f);
                label.style.fontSize = 20f;
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;

                backdrop.Add(label);
                root.Add(backdrop);

                _backdrop = backdrop;
                _messageLabel = label;
            }

            return true;
        }

        private static PanelSettings? FindActivePanelSettings()
        {
            UIDocument[] docs = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude);
            for (int i = 0; i < docs.Length; i++)
            {
                if (docs[i] != null && docs[i].panelSettings != null)
                    return docs[i].panelSettings;
            }
            return null;
        }

        private async Task<bool> RunTransitionAsync(string sceneName, Func<Task>? beforeLoadAsync)
        {
            _isTransitioning = true;
            bool hasVisual = EnsureOverlayVisuals();

            try
            {
                if (hasVisual && _backdrop != null && _messageLabel != null)
                {
                    _messageLabel.text = GetTransitionLabel(sceneName);
                    _backdrop.style.display = DisplayStyle.Flex;
                    _backdrop.pickingMode = PickingMode.Position;
                    await FadeAsync(0f, 1f, 0.20f);
                }

                if (beforeLoadAsync != null)
                    await beforeLoadAsync();

                AsyncOperation? op = SceneManager.LoadSceneAsync(sceneName);
                if (op == null)
                {
                    if (hasVisual)
                        await FadeAsync(1f, 0f, 0.16f);
                    return false;
                }

                while (!op.isDone)
                    await Task.Yield();

                await Task.Yield();
                await Task.Yield();

                if (hasVisual && _backdrop != null)
                    await FadeAsync(1f, 0f, 0.26f);

                return true;
            }
            finally
            {
                if (_backdrop != null)
                {
                    _backdrop.style.opacity = 0f;
                    _backdrop.pickingMode = PickingMode.Ignore;
                    _backdrop.style.display = DisplayStyle.None;
                }
                _isTransitioning = false;
            }
        }

        private async Task FadeAsync(float from, float to, float durationSeconds)
        {
            if (_backdrop == null) return;
            if (durationSeconds <= 0.001f)
            {
                _backdrop.style.opacity = to;
                return;
            }

            float elapsed = 0f;
            _backdrop.style.opacity = from;
            while (elapsed < durationSeconds && this != null && _backdrop != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / durationSeconds);
                _backdrop.style.opacity = Mathf.Lerp(from, to, t);
                await Task.Yield();
            }

            if (_backdrop != null)
                _backdrop.style.opacity = to;
        }
    }
}
