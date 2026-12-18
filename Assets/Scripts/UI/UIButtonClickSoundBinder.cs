#nullable enable
using System;
using System.Collections.Generic;
using CozyFocus.Core;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Lightweight helper that binds UI Toolkit <see cref="Button"/> click events
    /// to <see cref="AudioManager.PlayClickSfx"/> with clean bind/unbind lifecycle support.
    /// </summary>
    public sealed class UIButtonClickSoundBinder
    {
        private readonly List<Button> _boundButtons = new();
        private readonly HashSet<Button> _boundButtonSet = new();
        private readonly Action _clickHandler;

        public UIButtonClickSoundBinder()
        {
            _clickHandler = HandleButtonClicked;
        }

        /// <summary>
        /// Binds click SFX to all <see cref="Button"/> descendants in <paramref name="uiDocument"/>,
        /// skipping any buttons whose <see cref="VisualElement.name"/> matches <paramref name="excludedButtonNames"/>.
        /// Existing bindings managed by this instance are cleared first.
        /// </summary>
        public void Bind(UIDocument? uiDocument, params string[] excludedButtonNames)
        {
            VisualElement? root = uiDocument != null ? uiDocument.rootVisualElement : null;
            Bind(root, excludedButtonNames);
        }

        /// <summary>
        /// Binds click SFX to all <see cref="Button"/> elements under <paramref name="root"/>,
        /// skipping any buttons whose <see cref="VisualElement.name"/> matches <paramref name="excludedButtonNames"/>.
        /// Existing bindings managed by this instance are cleared first.
        /// </summary>
        public void Bind(VisualElement? root, params string[] excludedButtonNames)
        {
            Unbind();
            BindAdditional(root, excludedButtonNames);
        }

        /// <summary>
        /// Appends click SFX bindings for <see cref="Button"/> elements under <paramref name="root"/>
        /// without clearing existing bindings managed by this instance.
        /// </summary>
        public void BindAdditional(VisualElement? root, params string[] excludedButtonNames)
        {
            if (root == null)
            {
                return;
            }

            HashSet<string>? excluded = BuildExcludedSet(excludedButtonNames);

            root.Query<Button>().ForEach(button =>
            {
                if (button == null || _boundButtonSet.Contains(button))
                {
                    return;
                }

                if (excluded != null && !string.IsNullOrEmpty(button.name) && excluded.Contains(button.name))
                {
                    return;
                }

                button.clicked -= _clickHandler;
                button.clicked += _clickHandler;
                _boundButtons.Add(button);
                _boundButtonSet.Add(button);
            });
        }

        /// <summary>
        /// Detaches all click SFX callbacks previously registered by this binder.
        /// </summary>
        public void Unbind()
        {
            for (int i = 0; i < _boundButtons.Count; i++)
            {
                Button button = _boundButtons[i];
                if (button != null)
                {
                    button.clicked -= _clickHandler;
                }
            }

            _boundButtons.Clear();
            _boundButtonSet.Clear();
        }

        private static HashSet<string>? BuildExcludedSet(string[]? excludedButtonNames)
        {
            if (excludedButtonNames == null || excludedButtonNames.Length == 0)
            {
                return null;
            }

            HashSet<string>? set = null;
            for (int i = 0; i < excludedButtonNames.Length; i++)
            {
                string candidate = excludedButtonNames[i];
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                set ??= new HashSet<string>(StringComparer.Ordinal);
                string normalized = candidate.StartsWith("#", StringComparison.Ordinal)
                    ? candidate.Substring(1)
                    : candidate;
                if (!string.IsNullOrEmpty(normalized))
                {
                    set.Add(normalized);
                }
            }

            return set;
        }

        private void HandleButtonClicked()
        {
            AudioManager.Instance?.PlayClickSfx();
        }
    }
}
