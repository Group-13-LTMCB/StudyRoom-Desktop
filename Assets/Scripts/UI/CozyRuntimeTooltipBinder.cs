#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace CozyFocus.UI
{
    /// <summary>
    /// Renders a lightweight frosted-glass tooltip inside a UIDocument at runtime
    /// (Unity UI Toolkit does not display VisualElement.tooltip natively in player builds).
    /// </summary>
    public sealed class CozyRuntimeTooltipBinder
    {
        private VisualElement? _root;
        private VisualElement? _tooltipBox;
        private Label? _tooltipLabel;

        private readonly List<(VisualElement Target, EventCallback<PointerEnterEvent> Enter, EventCallback<PointerLeaveEvent> Leave, EventCallback<PointerDownEvent> Down)> _bindings = new();

        public void Bind(UIDocument? document)
        {
            Bind(document != null ? document.rootVisualElement : null);
        }

        public void Bind(VisualElement? root)
        {
            Unbind();
            if (root == null) return;

            _root = root;
            EnsureTooltipElement(root);

            root.Query<VisualElement>().ForEach(el =>
            {
                if (el == null || el == _tooltipBox || el == _tooltipLabel)
                    return;

                if (string.IsNullOrWhiteSpace(el.tooltip))
                    return;

                EventCallback<PointerEnterEvent> onEnter = _ => ShowFor(el);
                EventCallback<PointerLeaveEvent> onLeave = _ => Hide();
                EventCallback<PointerDownEvent> onDown = _ => Hide();

                el.RegisterCallback(onEnter);
                el.RegisterCallback(onLeave);
                el.RegisterCallback(onDown);
                _bindings.Add((el, onEnter, onLeave, onDown));
            });
        }

        public void Unbind()
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                var entry = _bindings[i];
                if (entry.Target != null)
                {
                    entry.Target.UnregisterCallback(entry.Enter);
                    entry.Target.UnregisterCallback(entry.Leave);
                    entry.Target.UnregisterCallback(entry.Down);
                }
            }
            _bindings.Clear();

            if (_tooltipBox != null)
            {
                _tooltipBox.RemoveFromHierarchy();
                _tooltipBox = null;
                _tooltipLabel = null;
            }

            _root = null;
        }

        private void EnsureTooltipElement(VisualElement root)
        {
            var box = new VisualElement
            {
                name = "cozy-runtime-tooltip",
                pickingMode = PickingMode.Ignore
            };

            box.style.position = Position.Absolute;
            box.style.backgroundColor = new Color(0.173f, 0.118f, 0.086f, 0.90f);
            box.style.borderTopWidth = 1f;
            box.style.borderRightWidth = 1f;
            box.style.borderBottomWidth = 1f;
            box.style.borderLeftWidth = 1f;
            Color borderColor = new Color(1f, 0.98f, 0.95f, 0.36f);
            box.style.borderTopColor = borderColor;
            box.style.borderRightColor = borderColor;
            box.style.borderBottomColor = borderColor;
            box.style.borderLeftColor = borderColor;
            box.style.borderTopLeftRadius = 10f;
            box.style.borderTopRightRadius = 10f;
            box.style.borderBottomLeftRadius = 10f;
            box.style.borderBottomRightRadius = 10f;
            box.style.paddingLeft = 11f;
            box.style.paddingRight = 11f;
            box.style.paddingTop = 5f;
            box.style.paddingBottom = 5f;
            box.style.display = DisplayStyle.None;

            var label = new Label
            {
                pickingMode = PickingMode.Ignore
            };
            label.style.color = new Color(1f, 0.976f, 0.949f, 0.96f);
            label.style.fontSize = 12f;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginLeft = 0f;
            label.style.marginRight = 0f;
            label.style.marginTop = 0f;
            label.style.marginBottom = 0f;
            label.style.paddingLeft = 0f;
            label.style.paddingRight = 0f;
            label.style.paddingTop = 0f;
            label.style.paddingBottom = 0f;

            box.Add(label);
            root.Add(box);

            _tooltipBox = box;
            _tooltipLabel = label;
        }

        private void ShowFor(VisualElement target)
        {
            if (_root == null || _tooltipBox == null || _tooltipLabel == null)
                return;

            string text = target.tooltip;
            if (string.IsNullOrWhiteSpace(text))
            {
                Hide();
                return;
            }

            _tooltipLabel.text = text;
            _tooltipBox.style.display = DisplayStyle.Flex;

            PositionTooltip(target);
            _tooltipBox.schedule.Execute(() =>
            {
                if (_tooltipBox != null && _tooltipBox.style.display == DisplayStyle.Flex)
                    PositionTooltip(target);
            });
        }

        private void PositionTooltip(VisualElement target)
        {
            if (_root == null || _tooltipBox == null)
                return;

            Rect rootRect = _root.layout;
            float rootW = (!float.IsNaN(rootRect.width) && rootRect.width > 0f) ? rootRect.width : Screen.width;
            float rootH = (!float.IsNaN(rootRect.height) && rootRect.height > 0f) ? rootRect.height : Screen.height;

            Rect targetWorld = target.worldBound;
            Vector2 topLeft = _root.WorldToLocal(new Vector2(targetWorld.xMin, targetWorld.yMin));
            Vector2 bottomRight = _root.WorldToLocal(new Vector2(targetWorld.xMax, targetWorld.yMax));

            float estW = _tooltipBox.layout.width;
            float estH = _tooltipBox.layout.height;
            if (float.IsNaN(estW) || estW <= 4f)
                estW = Mathf.Clamp((_tooltipLabel?.text?.Length ?? 8) * 7.2f + 22f, 64f, 320f);
            if (float.IsNaN(estH) || estH <= 4f)
                estH = 28f;

            float centerX = (topLeft.x + bottomRight.x) * 0.5f;
            float x = Mathf.Clamp(centerX - estW * 0.5f, 10f, Mathf.Max(10f, rootW - estW - 10f));

            bool placeBelow = topLeft.y < 48f;
            float y = placeBelow ? bottomRight.y + 8f : topLeft.y - estH - 8f;
            y = Mathf.Clamp(y, 10f, Mathf.Max(10f, rootH - estH - 10f));

            _tooltipBox.style.left = x;
            _tooltipBox.style.top = y;
        }

        private void Hide()
        {
            if (_tooltipBox != null)
                _tooltipBox.style.display = DisplayStyle.None;
        }
    }
}
