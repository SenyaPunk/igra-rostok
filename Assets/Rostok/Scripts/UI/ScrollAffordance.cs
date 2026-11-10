using UnityEngine;
using UnityEngine.UIElements;

namespace Rostok.UI
{
    /// <summary>Persistent overflow cues shared by notebook lists and documents.</summary>
    public sealed class ScrollAffordance : VisualElement
    {
        readonly ScrollView _scroll;
        readonly VisualElement _arrow;
        bool _dark;

        public static void Attach(ScrollView scroll)
        {
            scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.AddToClassList("scroll-affordance");
            scroll.contentContainer.style.paddingBottom = 36;
            var cue = new ScrollAffordance(scroll);
            // A sibling of the translated content: the cue stays at the viewport edge.
            scroll.contentViewport.hierarchy.Add(cue);
            scroll.verticalScroller.valueChanged += _ => cue.Refresh();
            scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => cue.Refresh());
            scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => cue.Refresh());
            cue.schedule.Execute(cue.Refresh).Every(80);
        }

        ScrollAffordance(ScrollView scroll)
        {
            _scroll = scroll;
            name = "scroll-more-below";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0; style.right = 0; style.bottom = 0; style.height = 38;
            generateVisualContent += Draw;
            var arrow = _arrow = new VisualElement { name = "scroll-more-arrow", pickingMode = PickingMode.Ignore };
            arrow.style.position = Position.Absolute;
            arrow.style.width = 28; arrow.style.height = 22; arrow.style.bottom = 1;
            arrow.style.borderTopLeftRadius = arrow.style.borderTopRightRadius = 6;
            arrow.style.borderBottomLeftRadius = arrow.style.borderBottomRightRadius = 6;
            arrow.style.left = Length.Percent(50); arrow.style.marginLeft = -14;
            arrow.generateVisualContent += context => {
                var p = context.painter2D;
                p.strokeColor = _dark ? new Color(.9f,.81f,.63f,.8f) : new Color(.09f,.22f,.18f,.7f);
                p.lineWidth = 3f;
                p.BeginPath(); p.MoveTo(new Vector2(8,7));
                p.LineTo(new Vector2(14,13)); p.LineTo(new Vector2(20,7)); p.Stroke();
            };
            Add(arrow);
        }

        void Refresh()
        {
            if (_scroll.panel == null) return;
            bool overflow = _scroll.verticalScroller.highValue > 1;
            float lastContentBottom = _scroll.contentViewport.worldBound.yMin;
            foreach (var child in _scroll.contentContainer.Children())
                if (child.resolvedStyle.display != DisplayStyle.None)
                    lastContentBottom = Mathf.Max(lastContentBottom, child.worldBound.yMax);
            bool below = overflow && lastContentBottom > _scroll.contentViewport.worldBound.yMax + 2;
            style.display = below ? DisplayStyle.Flex : DisplayStyle.None;
            _dark = false;
            for (var parent = _scroll.parent; parent != null; parent = parent.parent)
                if (parent.ClassListContains("results")) { _dark = true; break; }
            _arrow.style.backgroundColor = _dark ? new Color(14/255f,38/255f,31/255f,.96f) : new Color(238/255f,242/255f,226/255f,.96f);
            _arrow.MarkDirtyRepaint();
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w <= 0 || h <= 0) return;
            Color paper = _dark ? new Color(14/255f,38/255f,31/255f) : new Color(238/255f,242/255f,226/255f);
            var mesh = context.Allocate(4, 6);
            Color clear = paper; clear.a = 0;
            mesh.SetNextVertex(new Vertex { position = new Vector3(0,0,Vertex.nearZ), tint = clear });
            mesh.SetNextVertex(new Vertex { position = new Vector3(w,0,Vertex.nearZ), tint = clear });
            mesh.SetNextVertex(new Vertex { position = new Vector3(w,h,Vertex.nearZ), tint = paper });
            mesh.SetNextVertex(new Vertex { position = new Vector3(0,h,Vertex.nearZ), tint = paper });
            mesh.SetNextIndex(0); mesh.SetNextIndex(1); mesh.SetNextIndex(2);
            mesh.SetNextIndex(2); mesh.SetNextIndex(3); mesh.SetNextIndex(0);

        }
    }
}
