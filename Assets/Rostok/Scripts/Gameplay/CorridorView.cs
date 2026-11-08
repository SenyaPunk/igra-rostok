using System.Collections.Generic;
using Rostok.Core;
using UnityEngine;

namespace Rostok.Gameplay
{
    /// <summary>
    /// Показывает маршрут полёта: пунктир средней линии (как на концептах) и мягкие границы коридора.
    /// Точки и границы — простые объекты из префабов, назначенных сценой.
    /// </summary>
    public sealed class CorridorView : MonoBehaviour
    {
        public GameObject DotPrefab;
        public LineRenderer TopEdge;
        public LineRenderer BottomEdge;
        public float DotSpacing = 0.45f;
        public float Depth = 0f;

        readonly List<GameObject> _dots = new List<GameObject>();

        public void Hide()
        {
            foreach (var d in _dots) if (d) Destroy(d);
            _dots.Clear();
            if (TopEdge) TopEdge.enabled = false;
            if (BottomEdge) BottomEdge.enabled = false;
        }

        public void Show(FlightRoute route, float halfHeight, Vector3 origin)
        {
            Hide();
            int steps = Mathf.Max(2, Mathf.CeilToInt(route.Length / 0.25f));
            var top = new Vector3[steps + 1];
            var bottom = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float x = route.Length * i / steps;
                float c = route.CenterAt(x);
                top[i] = origin + new Vector3(x, c + halfHeight, Depth);
                bottom[i] = origin + new Vector3(x, c - halfHeight, Depth);
            }
            if (TopEdge) { TopEdge.enabled = true; TopEdge.positionCount = top.Length; TopEdge.SetPositions(top); }
            if (BottomEdge) { BottomEdge.enabled = true; BottomEdge.positionCount = bottom.Length; BottomEdge.SetPositions(bottom); }
            if (DotPrefab)
                for (float x = 0.8f; x < route.Length; x += DotSpacing)
                    _dots.Add(Instantiate(DotPrefab, origin + new Vector3(x, route.CenterAt(x), Depth), Quaternion.identity, transform));
        }
    }
}
