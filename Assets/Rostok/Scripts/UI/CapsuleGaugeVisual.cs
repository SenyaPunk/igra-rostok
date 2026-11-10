using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>Liquid keeps circular ends at every level; only its straight centre grows.</summary>
    public sealed class CapsuleGaugeVisual : VisualElement
    {
        public float Level { get; private set; }
        public float BandMin { get; private set; }
        public float BandMax { get; private set; }
        public bool IsBand { get; }
        public bool WideBand { get; set; } = true;
        Color _color = Color.white;
        float _highlight;
        public void SetHighlight(float value) { _highlight=Mathf.Clamp01(value);MarkDirtyRepaint(); }

        public CapsuleGaugeVisual(bool band = false)
        {
            IsBand = band;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void SetLevel(float value, Color color)
        { Level = Mathf.Clamp01(value); _color = color; MarkDirtyRepaint(); }
        public void SetBand(float min, float max)
        { BandMin = Mathf.Clamp01(min); BandMax = Mathf.Max(BandMin, Mathf.Clamp01(max)); MarkDirtyRepaint(); }

        public static Rect LiquidBounds(Vector2 size, float level)
        {
            float width = Mathf.Max(0f, Mathf.Min(size.x, size.y));
            float height = width + Mathf.Clamp01(level) * Mathf.Max(0f, size.y - width);
            return new Rect((size.x - width) * .5f, size.y - height, width, height);
        }
        public static Rect BandBounds(Vector2 size, float min, float max, bool wide = true)
        {
            float top = LiquidBounds(size, max).yMin, bottom = LiquidBounds(size, min).yMin;
            float height = Mathf.Max(size.y*.12f+2.2f, Mathf.Max(3f, bottom - top));
            top = Mathf.Clamp((top+bottom-height)*.5f,0f,Mathf.Max(0f,size.y-height));
            float width = Mathf.Max(0f, wide ? size.x - 12f : Mathf.Min(size.x - 12f, height));
            return new Rect((size.x - width) * .5f, top, width, height);
        }
        public static float LevelAtY(Vector2 size, float y)
        {
            float travel = size.y - Mathf.Min(size.x, size.y);
            return travel > .001f ? Mathf.Clamp01(1f - y / travel) : 0f;
        }

        void Draw(MeshGenerationContext context)
        {
            var rect = IsBand ? BandBounds(contentRect.size, BandMin, BandMax, WideBand) : LiquidBounds(contentRect.size, Level);
            if (rect.width < .1f || rect.height < .1f) return;
            var painter = context.painter2D;
            // Inset the band stroke so neither its circular caps nor its outline are clipped.
            if (IsBand) { rect.x += 1.1f; rect.y += 1.1f; rect.width -= 2.2f; rect.height -= 2.2f; }
            if (IsBand && WideBand)
            {
                painter.BeginPath();
                painter.MoveTo(new Vector2(rect.xMin,rect.yMin));
                painter.LineTo(new Vector2(rect.xMax,rect.yMin));
                painter.LineTo(new Vector2(rect.xMax,rect.yMax));
                painter.LineTo(new Vector2(rect.xMin,rect.yMax));
                painter.ClosePath();
                painter.fillColor=new Color(1f,1f,.9f,.40f+_highlight*.22f);painter.Fill();
                painter.strokeColor=new Color(1f,.99f,.92f,.96f);painter.lineWidth=2f;painter.Stroke();
                return;
            }
            float r = Mathf.Min(rect.width, rect.height) * .5f;
            float cx = rect.center.x, top = rect.yMin + r, bottom = rect.yMax - r;
            const int halfSteps = 40;
            painter.BeginPath();
            for (int i = 0; i <= halfSteps; i++)
            {
                float angle = (180f + 180f * i / halfSteps) * Mathf.Deg2Rad;
                var point = new Vector2(cx + Mathf.Cos(angle) * r, top + Mathf.Sin(angle) * r);
                if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
            }
            for (int i = 0; i <= halfSteps; i++)
            {
                float angle = 180f * i / halfSteps * Mathf.Deg2Rad;
                painter.LineTo(new Vector2(cx + Mathf.Cos(angle) * r, bottom + Mathf.Sin(angle) * r));
            }
            painter.ClosePath();
            painter.fillColor = IsBand ? new Color(1f, 1f, .9f, .28f+_highlight*.28f) : _color;
            painter.Fill();
            if (IsBand)
            {
                painter.strokeColor = new Color(1f, .99f, .92f, .96f);
                painter.lineWidth = 2f; painter.Stroke();
            }
        }
    }
}
