using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoinFlick.Map
{
    internal static class CoinZoneOutlineMesh
    {
        internal static void Fill(Mesh mesh, IReadOnlyList<ZoneContourLoop> loops, Color red, Color deployment,
            float inset, float width, float lift, float rise, float opacity)
        {
            var positions = new List<Vector3>();
            var colors = new List<Color>();
            var indices = new List<int>();
            foreach (var loop in loops)
            {
                Color color = loop.Zone == TileZone.Red ? red : deployment;
                for (int i = 0; i < loop.Corners.Count; i++)
                {
                    int n = (i + 1) % loop.Corners.Count;
                    Vector3 a = Point(loop, i, inset, lift), b = Point(loop, n, inset, lift);
                    Vector3 c = Point(loop, n, inset + width, lift), d = Point(loop, i, inset + width, lift);
                    Quad(a, b, c, d, color, color);
                    if (rise <= 0f || opacity <= 0f) continue;
                    // Split opacity so the two curtains don't double the peak alpha when they overlap in view.
                    float edgeAlpha = 1f - Mathf.Sqrt(1f - Mathf.Clamp01(color.a * opacity));
                    Color bottom = new Color(color.r, color.g, color.b, edgeAlpha);
                    Color top = new Color(color.r, color.g, color.b, 0f);
                    Vector3 up = Vector3.up * rise;
                    Quad(a, b, b + up, a + up, bottom, top);
                    Quad(d, c, c + up, d + up, bottom, top);
                }
            }
            mesh.Clear();
            mesh.indexFormat = positions.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(positions);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color bottom, Color top)
            {
                int i = positions.Count;
                positions.Add(a); positions.Add(b); positions.Add(c); positions.Add(d);
                colors.Add(bottom); colors.Add(bottom); colors.Add(top); colors.Add(top);
                indices.Add(i); indices.Add(i + 2); indices.Add(i + 1);
                indices.Add(i); indices.Add(i + 3); indices.Add(i + 2);
            }
        }

        private static Vector3 Point(ZoneContourLoop loop, int i, float inset, float lift)
        {
            var corners = loop.Corners;
            var here = corners[i];
            var previous = corners[(i + corners.Count - 1) % corners.Count];
            var next = corners[(i + 1) % corners.Count];
            var incoming = new Vector2(here.X - previous.X, here.Z - previous.Z).normalized;
            var outgoing = new Vector2(next.X - here.X, next.Z - here.Z).normalized;
            Vector2 bisector = new Vector2(-incoming.y - outgoing.y, incoming.x + outgoing.x).normalized;
            float spread = Mathf.Clamp(Vector2.Dot(bisector, new Vector2(-incoming.y, incoming.x)), .33f, 1f);
            Vector2 offset = bisector * (inset / spread);
            const float step = CoinGridMath.CellSizeMeters * .5f;
            return new Vector3(here.X * step + offset.x, lift, here.Z * step + offset.y);
        }
    }
}
