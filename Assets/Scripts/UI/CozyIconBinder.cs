using System;
using UnityEngine;
using UnityEngine.UIElements;

public enum CozyIconType
{
    Medal,
    Flame,
    SoundOn,
    SoundOff,
    Close,
    Expand,
    Minimize,
    ChevronLeft,
    ChevronRight,
    Reset,
    Stop,
    Chair,
    Sparkle,
    Logout,
    Leaf,
    ReturnArrow,
    Power,
    EditPencil,
    ChatBubble,
    ChevronUp,
    ChevronDown,
    Pin,
    Book,
    Lock
}

/// <summary>
/// Vẽ các icon vector sắc nét bằng Painter2D cho UI Toolkit,
/// thay thế emoji để hiển thị đồng bộ trên mọi thiết bị.
/// </summary>
public static class CozyIconBinder
{
    private const string BoundKey = "CozyIconBound";

    public static void Bind(VisualElement target, CozyIconType iconType, Color primaryColor, Color accentColor = default)
    {
        if (target == null) return;

        target.userData = new IconState
        {
            Type = iconType,
            Primary = primaryColor,
            Accent = accentColor.a > 0f ? accentColor : primaryColor
        };

        if (!target.ClassListContains(BoundKey))
        {
            target.AddToClassList(BoundKey);
            target.generateVisualContent += OnGenerateIconContent;
        }

        target.MarkDirtyRepaint();
    }

    public static void UpdateType(VisualElement target, CozyIconType iconType)
    {
        if (target == null) return;
        if (target.userData is IconState state)
        {
            state.Type = iconType;
            target.userData = state;
            target.MarkDirtyRepaint();
        }
    }

    private struct IconState
    {
        public CozyIconType Type;
        public Color Primary;
        public Color Accent;
    }

    private static void OnGenerateIconContent(MeshGenerationContext mgc)
    {
        if (mgc.visualElement.userData is not IconState state) return;

        Rect r = mgc.visualElement.contentRect;
        if (r.width <= 2f || r.height <= 2f) return;

        float size = Mathf.Min(r.width, r.height);
        float ox = (r.width - size) * 0.5f;
        float oy = (r.height - size) * 0.5f;

        Vector2 P(float nx, float ny) => new Vector2(ox + nx * size, oy + ny * size);

        var p = mgc.painter2D;
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;

        switch (state.Type)
        {
            case CozyIconType.Medal:
                DrawMedal(p, P, size, state.Primary, state.Accent);
                break;
            case CozyIconType.Flame:
                DrawFlame(p, P, state.Primary, state.Accent);
                break;
            case CozyIconType.SoundOn:
                DrawSoundOn(p, P, size, state.Primary);
                break;
            case CozyIconType.SoundOff:
                DrawSoundOff(p, P, size, state.Primary, state.Accent);
                break;
            case CozyIconType.Close:
                DrawClose(p, P, size, state.Primary);
                break;
            case CozyIconType.Expand:
                DrawExpand(p, P, size, state.Primary);
                break;
            case CozyIconType.Minimize:
                DrawMinimize(p, P, size, state.Primary);
                break;
            case CozyIconType.ChevronLeft:
                DrawChevron(p, P, size, state.Primary, left: true);
                break;
            case CozyIconType.ChevronRight:
                DrawChevron(p, P, size, state.Primary, left: false);
                break;
            case CozyIconType.Reset:
                DrawReset(p, P, size, state.Primary);
                break;
            case CozyIconType.Stop:
                DrawStop(p, P, size, state.Primary);
                break;
            case CozyIconType.Chair:
                DrawChair(p, P, size, state.Primary);
                break;
            case CozyIconType.Sparkle:
                DrawSparkle(p, P, state.Primary);
                break;
            case CozyIconType.Logout:
                DrawLogout(p, P, size, state.Primary);
                break;
            case CozyIconType.Leaf:
                DrawLeaf(p, P, size, state.Primary);
                break;
            case CozyIconType.ReturnArrow:
                DrawReturnArrow(p, P, size, state.Primary);
                break;
            case CozyIconType.Power:
                DrawPower(p, P, size, state.Primary);
                break;
            case CozyIconType.EditPencil:
                DrawEditPencil(p, P, size, state.Primary);
                break;
            case CozyIconType.ChatBubble:
                DrawChatBubble(p, P, size, state.Primary);
                break;
            case CozyIconType.ChevronUp:
                DrawVerticalChevron(p, P, size, state.Primary, up: true);
                break;
            case CozyIconType.ChevronDown:
                DrawVerticalChevron(p, P, size, state.Primary, up: false);
                break;
            case CozyIconType.Pin:
                DrawPin(p, P, size, state.Primary);
                break;
            case CozyIconType.Book:
                DrawBook(p, P, size, state.Primary);
                break;
            case CozyIconType.Lock:
                DrawLock(p, P, size, state.Primary);
                break;
        }
    }

    private static void DrawMedal(Painter2D p, Func<float, float, Vector2> P, float size, Color gold, Color ribbon)
    {
        // Ruy-băng phía trên
        p.fillColor = ribbon;
        p.BeginPath();
        p.MoveTo(P(0.28f, 0.08f));
        p.LineTo(P(0.45f, 0.08f));
        p.LineTo(P(0.50f, 0.36f));
        p.LineTo(P(0.36f, 0.36f));
        p.ClosePath();
        p.Fill();

        p.BeginPath();
        p.MoveTo(P(0.72f, 0.08f));
        p.LineTo(P(0.55f, 0.08f));
        p.LineTo(P(0.50f, 0.36f));
        p.LineTo(P(0.64f, 0.36f));
        p.ClosePath();
        p.Fill();

        // Mặt huy chương tròn
        p.fillColor = gold;
        p.BeginPath();
        p.Arc(P(0.50f, 0.62f), size * 0.30f, Angle.Degrees(0f), Angle.Degrees(360f));
        p.Fill();

        // Ngôi sao nhỏ bên trong
        p.strokeColor = new Color(1f, 0.98f, 0.88f, 0.95f);
        p.lineWidth = Mathf.Max(1.5f, size * 0.08f);
        p.BeginPath();
        p.Arc(P(0.50f, 0.62f), size * 0.16f, Angle.Degrees(0f), Angle.Degrees(360f));
        p.Stroke();
    }

    private static void DrawFlame(Painter2D p, Func<float, float, Vector2> P, Color outer, Color inner)
    {
        p.fillColor = outer;
        p.BeginPath();
        p.MoveTo(P(0.52f, 0.08f));
        p.BezierCurveTo(P(0.78f, 0.32f), P(0.86f, 0.56f), P(0.74f, 0.78f));
        p.BezierCurveTo(P(0.65f, 0.92f), P(0.35f, 0.92f), P(0.26f, 0.76f));
        p.BezierCurveTo(P(0.16f, 0.58f), P(0.26f, 0.38f), P(0.36f, 0.28f));
        p.BezierCurveTo(P(0.35f, 0.42f), P(0.44f, 0.44f), P(0.46f, 0.30f));
        p.BezierCurveTo(P(0.47f, 0.20f), P(0.50f, 0.12f), P(0.52f, 0.08f));
        p.ClosePath();
        p.Fill();

        p.fillColor = inner;
        p.BeginPath();
        p.MoveTo(P(0.51f, 0.44f));
        p.BezierCurveTo(P(0.64f, 0.56f), P(0.64f, 0.76f), P(0.50f, 0.82f));
        p.BezierCurveTo(P(0.36f, 0.76f), P(0.37f, 0.56f), P(0.51f, 0.44f));
        p.ClosePath();
        p.Fill();
    }

    private static void DrawSoundOn(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.fillColor = color;
        p.BeginPath();
        p.MoveTo(P(0.16f, 0.38f));
        p.LineTo(P(0.33f, 0.38f));
        p.LineTo(P(0.54f, 0.20f));
        p.LineTo(P(0.54f, 0.80f));
        p.LineTo(P(0.33f, 0.62f));
        p.LineTo(P(0.16f, 0.62f));
        p.ClosePath();
        p.Fill();

        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.8f, size * 0.09f);
        p.BeginPath();
        p.Arc(P(0.54f, 0.50f), size * 0.18f, Angle.Degrees(-48f), Angle.Degrees(48f));
        p.Stroke();

        p.BeginPath();
        p.Arc(P(0.54f, 0.50f), size * 0.32f, Angle.Degrees(-52f), Angle.Degrees(52f));
        p.Stroke();
    }

    private static void DrawSoundOff(Painter2D p, Func<float, float, Vector2> P, float size, Color color, Color slashColor)
    {
        p.fillColor = color;
        p.BeginPath();
        p.MoveTo(P(0.16f, 0.38f));
        p.LineTo(P(0.33f, 0.38f));
        p.LineTo(P(0.54f, 0.20f));
        p.LineTo(P(0.54f, 0.80f));
        p.LineTo(P(0.33f, 0.62f));
        p.LineTo(P(0.16f, 0.62f));
        p.ClosePath();
        p.Fill();

        p.strokeColor = slashColor;
        p.lineWidth = Mathf.Max(1.8f, size * 0.10f);
        p.BeginPath();
        p.MoveTo(P(0.66f, 0.36f));
        p.LineTo(P(0.86f, 0.64f));
        p.MoveTo(P(0.86f, 0.36f));
        p.LineTo(P(0.66f, 0.64f));
        p.Stroke();
    }

    private static void DrawClose(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(2f, size * 0.12f);
        p.BeginPath();
        p.MoveTo(P(0.28f, 0.28f));
        p.LineTo(P(0.72f, 0.72f));
        p.MoveTo(P(0.72f, 0.28f));
        p.LineTo(P(0.28f, 0.72f));
        p.Stroke();
    }

    private static void DrawExpand(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.8f, size * 0.10f);
        p.BeginPath();
        // Góc trên phải
        p.MoveTo(P(0.58f, 0.22f));
        p.LineTo(P(0.78f, 0.22f));
        p.LineTo(P(0.78f, 0.42f));
        p.MoveTo(P(0.78f, 0.22f));
        p.LineTo(P(0.54f, 0.46f));
        // Góc dưới trái
        p.MoveTo(P(0.42f, 0.78f));
        p.LineTo(P(0.22f, 0.78f));
        p.LineTo(P(0.22f, 0.58f));
        p.MoveTo(P(0.22f, 0.78f));
        p.LineTo(P(0.46f, 0.54f));
        p.Stroke();
    }

    private static void DrawMinimize(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.8f, size * 0.10f);
        p.BeginPath();
        p.MoveTo(P(0.54f, 0.24f));
        p.LineTo(P(0.54f, 0.46f));
        p.LineTo(P(0.76f, 0.46f));
        p.MoveTo(P(0.46f, 0.76f));
        p.LineTo(P(0.46f, 0.54f));
        p.LineTo(P(0.24f, 0.54f));
        p.Stroke();
    }

    private static void DrawChevron(Painter2D p, Func<float, float, Vector2> P, float size, Color color, bool left)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(2f, size * 0.12f);
        p.BeginPath();
        if (left)
        {
            p.MoveTo(P(0.60f, 0.25f));
            p.LineTo(P(0.35f, 0.50f));
            p.LineTo(P(0.60f, 0.75f));
        }
        else
        {
            p.MoveTo(P(0.40f, 0.25f));
            p.LineTo(P(0.65f, 0.50f));
            p.LineTo(P(0.40f, 0.75f));
        }
        p.Stroke();
    }

    private static void DrawReset(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.8f, size * 0.10f);
        p.BeginPath();
        p.Arc(P(0.50f, 0.52f), size * 0.28f, Angle.Degrees(140f), Angle.Degrees(420f), ArcDirection.Clockwise);
        p.Stroke();

        p.BeginPath();
        p.MoveTo(P(0.22f, 0.28f));
        p.LineTo(P(0.24f, 0.46f));
        p.LineTo(P(0.41f, 0.42f));
        p.Stroke();
    }

    private static void DrawStop(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.fillColor = color;
        p.BeginPath();
        p.MoveTo(P(0.28f, 0.28f));
        p.LineTo(P(0.72f, 0.28f));
        p.LineTo(P(0.72f, 0.72f));
        p.LineTo(P(0.28f, 0.72f));
        p.ClosePath();
        p.Fill();
    }

    private static void DrawChair(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.8f, size * 0.10f);
        p.BeginPath();
        p.MoveTo(P(0.30f, 0.20f));
        p.LineTo(P(0.30f, 0.60f));
        p.LineTo(P(0.72f, 0.60f));
        p.MoveTo(P(0.32f, 0.60f));
        p.LineTo(P(0.32f, 0.84f));
        p.MoveTo(P(0.68f, 0.60f));
        p.LineTo(P(0.68f, 0.84f));
        p.Stroke();
    }

    private static void DrawSparkle(Painter2D p, Func<float, float, Vector2> P, Color color)
    {
        p.fillColor = color;
        p.BeginPath();
        p.MoveTo(P(0.50f, 0.12f));
        p.LineTo(P(0.60f, 0.40f));
        p.LineTo(P(0.88f, 0.50f));
        p.LineTo(P(0.60f, 0.60f));
        p.LineTo(P(0.50f, 0.88f));
        p.LineTo(P(0.40f, 0.60f));
        p.LineTo(P(0.12f, 0.50f));
        p.LineTo(P(0.40f, 0.40f));
        p.ClosePath();
        p.Fill();
    }

    private static void DrawLogout(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.8f, size * 0.09f);
        p.BeginPath();
        p.MoveTo(P(0.54f, 0.22f));
        p.LineTo(P(0.24f, 0.22f));
        p.LineTo(P(0.24f, 0.78f));
        p.LineTo(P(0.54f, 0.78f));

        p.MoveTo(P(0.44f, 0.50f));
        p.LineTo(P(0.80f, 0.50f));
        p.MoveTo(P(0.67f, 0.36f));
        p.LineTo(P(0.80f, 0.50f));
        p.LineTo(P(0.67f, 0.64f));
        p.Stroke();
    }

    private static void DrawLeaf(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.fillColor = color;
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.3f, size * 0.09f);

        p.BeginPath();
        p.MoveTo(P(0.22f, 0.78f));
        p.BezierCurveTo(P(0.16f, 0.42f), P(0.42f, 0.16f), P(0.84f, 0.16f));
        p.BezierCurveTo(P(0.82f, 0.58f), P(0.56f, 0.82f), P(0.22f, 0.78f));
        p.ClosePath();
        p.Fill();

        p.BeginPath();
        p.MoveTo(P(0.16f, 0.84f));
        p.LineTo(P(0.56f, 0.44f));
        p.Stroke();
    }

    private static void DrawReturnArrow(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.7f, size * 0.11f);
        p.BeginPath();
        p.MoveTo(P(0.22f, 0.42f));
        p.LineTo(P(0.64f, 0.42f));
        p.Arc(P(0.64f, 0.58f), size * 0.16f, Angle.Degrees(-90f), Angle.Degrees(90f), ArcDirection.Clockwise);
        p.LineTo(P(0.28f, 0.74f));

        p.MoveTo(P(0.38f, 0.25f));
        p.LineTo(P(0.20f, 0.42f));
        p.LineTo(P(0.38f, 0.59f));
        p.Stroke();
    }

    private static void DrawPower(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.7f, size * 0.11f);
        p.BeginPath();
        p.Arc(P(0.50f, 0.54f), size * 0.29f, Angle.Degrees(-50f), Angle.Degrees(230f), ArcDirection.Clockwise);
        p.Stroke();

        p.BeginPath();
        p.MoveTo(P(0.50f, 0.16f));
        p.LineTo(P(0.50f, 0.50f));
        p.Stroke();
    }

    private static void DrawEditPencil(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.4f, size * 0.105f);

        // Thân bút nghiêng 45 độ + đầu ngòi bút góc dưới trái
        p.BeginPath();
        p.MoveTo(P(0.18f, 0.82f));
        p.LineTo(P(0.24f, 0.60f));
        p.LineTo(P(0.68f, 0.16f));
        p.LineTo(P(0.84f, 0.32f));
        p.LineTo(P(0.40f, 0.76f));
        p.ClosePath();
        p.Stroke();

        // Vạch cổ bút gần đầu tẩy
        p.BeginPath();
        p.MoveTo(P(0.58f, 0.26f));
        p.LineTo(P(0.74f, 0.42f));
        p.Stroke();
    }

    private static void DrawChatBubble(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        float rad = 0.12f;
        p.strokeColor = color;
        p.lineWidth = Mathf.Clamp(size * 0.08f, 1.5f, 2.2f);

        p.BeginPath();
        p.MoveTo(P(0.115f, 0.135f + rad));
        p.QuadraticCurveTo(P(0.115f, 0.135f), P(0.115f + rad, 0.135f));
        p.LineTo(P(0.885f - rad, 0.135f));
        p.QuadraticCurveTo(P(0.885f, 0.135f), P(0.885f, 0.135f + rad));
        p.LineTo(P(0.885f, 0.725f - rad));
        p.QuadraticCurveTo(P(0.885f, 0.725f), P(0.885f - rad, 0.725f));
        p.LineTo(P(0.325f, 0.725f));
        p.LineTo(P(0.115f, 0.885f));
        p.ClosePath();
        p.Stroke();
    }

    private static void DrawVerticalChevron(Painter2D p, Func<float, float, Vector2> P, float size, Color color, bool up)
    {
        float edgeY = up ? 0.65f : 0.35f;
        float tipY = up ? 0.35f : 0.65f;

        p.strokeColor = color;
        p.lineWidth = Mathf.Clamp(size * 0.125f, 1.5f, 2.2f);
        p.BeginPath();
        p.MoveTo(P(0.20f, edgeY));
        p.LineTo(P(0.50f, tipY));
        p.LineTo(P(0.80f, edgeY));
        p.Stroke();
    }

    private static void DrawPin(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.fillColor = color;
        p.BeginPath();
        p.Arc(P(0.50f, 0.37f), size * 0.28f, 0f, 360f);
        p.Fill();
        p.BeginPath();
        p.MoveTo(P(0.25f, 0.48f));
        p.LineTo(P(0.75f, 0.48f));
        p.LineTo(P(0.50f, 0.92f));
        p.ClosePath();
        p.Fill();
    }

    private static void DrawBook(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.4f, size * 0.12f);
        p.BeginPath();
        p.MoveTo(P(0.14f, 0.23f));
        p.LineTo(P(0.50f, 0.32f));
        p.LineTo(P(0.86f, 0.23f));
        p.LineTo(P(0.86f, 0.82f));
        p.LineTo(P(0.50f, 0.89f));
        p.LineTo(P(0.14f, 0.82f));
        p.ClosePath();
        p.MoveTo(P(0.50f, 0.32f));
        p.LineTo(P(0.50f, 0.89f));
        p.Stroke();
    }

    private static void DrawLock(Painter2D p, Func<float, float, Vector2> P, float size, Color color)
    {
        p.fillColor = color;
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.4f, size * 0.12f);

        p.BeginPath();
        p.Arc(P(0.50f, 0.40f), size * 0.19f, 180f, 360f);
        p.Stroke();

        p.BeginPath();
        p.MoveTo(P(0.22f, 0.43f));
        p.LineTo(P(0.78f, 0.43f));
        p.LineTo(P(0.78f, 0.88f));
        p.LineTo(P(0.22f, 0.88f));
        p.ClosePath();
        p.Fill();
    }
}
