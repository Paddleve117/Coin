using UnityEngine;
using UnityEngine.UI;

namespace Coin.Menu
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LobbyIcon : MaskableGraphic
    {
        internal enum Shape { Search, Refresh, Lock, Chevron, Dot }

        private Shape shape;

        internal static void Draw(RectTransform rect, Shape icon, Color tint)
        {
            var graphic = rect.gameObject.AddComponent<LobbyIcon>();
            graphic.shape = icon;
            graphic.color = tint;
            graphic.raycastTarget = false;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            switch (shape)
            {
                case Shape.Search:
                    Arc(mesh, new Vector2(10, 13), 7.3f, 0, 360, 24, 2);
                    Line(mesh, new Vector2(15.3f, 7.7f), new Vector2(21, 2), 2);
                    break;
                case Shape.Refresh:
                    Arc(mesh, new Vector2(12, 12), 8.3f, 28, 147, 10, 2.3f);
                    Arc(mesh, new Vector2(12, 12), 8.3f, 208, 147, 10, 2.3f);
                    Line(mesh, new Vector2(19.5f, 15), new Vector2(19.5f, 21), 2.2f);
                    Line(mesh, new Vector2(19.5f, 15), new Vector2(14, 15), 2.2f);
                    Line(mesh, new Vector2(4.5f, 9), new Vector2(4.5f, 3), 2.2f);
                    Line(mesh, new Vector2(4.5f, 9), new Vector2(10, 9), 2.2f);
                    break;
                case Shape.Lock:
                    Arc(mesh, new Vector2(12, 14), 5.5f, 0, 180, 12, 2.2f);
                    Line(mesh, new Vector2(3, 14), new Vector2(21, 14), 2.2f);
                    Line(mesh, new Vector2(3, 14), new Vector2(3, 2), 2.2f);
                    Line(mesh, new Vector2(21, 14), new Vector2(21, 2), 2.2f);
                    Line(mesh, new Vector2(2, 2), new Vector2(22, 2), 2.2f);
                    break;
                case Shape.Chevron:
                    Line(mesh, new Vector2(10, 21), new Vector2(18, 12), 3);
                    Line(mesh, new Vector2(18, 12), new Vector2(10, 3), 3);
                    break;
                case Shape.Dot:
                    Arc(mesh, new Vector2(12, 12), 5.5f, 0, 360, 20, 11);
                    break;
            }
        }

        private void Arc(VertexHelper mesh, Vector2 center, float radius, float start, float sweep, int steps, float width)
        {
            float innerRadius = radius - width * 0.5f;
            float outerRadius = radius + width * 0.5f;
            int first = mesh.currentVertCount;
            for (int i = 0; i <= steps; i++)
            {
                float angle = (start + i * sweep / steps) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                AddVertex(mesh, center + direction * innerRadius);
                AddVertex(mesh, center + direction * outerRadius);
                if (i > 0)
                    AddQuad(mesh, first + (i - 1) * 2);
            }
        }

        private void Line(VertexHelper mesh, Vector2 from, Vector2 to, float width)
        {
            Vector2 edge = to - from;
            Vector2 normal = new Vector2(-edge.y, edge.x).normalized * (width * 0.5f);
            int first = mesh.currentVertCount;
            AddVertex(mesh, from + normal);
            AddVertex(mesh, from - normal);
            AddVertex(mesh, to + normal);
            AddVertex(mesh, to - normal);
            AddQuad(mesh, first);
        }

        private void AddVertex(VertexHelper mesh, Vector2 point)
        {
            Rect rect = rectTransform.rect;
            mesh.AddVert(rect.min + Vector2.Scale(rect.size, point / 24f), color, Vector2.zero);
        }

        private static void AddQuad(VertexHelper mesh, int first)
        {
            mesh.AddTriangle(first, first + 2, first + 1);
            mesh.AddTriangle(first + 1, first + 2, first + 3);
        }
    }
}
