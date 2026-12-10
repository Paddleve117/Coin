using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoinFlick.Map.Editor
{
    public static class CoinFloorCollisionMeshBuilder
    {
        private const double HalfCell = CoinGridMath.CellSizeMeters / 2d;

        private readonly struct Point : IEquatable<Point>
        {
            internal readonly long X, Z;
            internal Point(long x, long z) { X = x; Z = z; }
            internal Vector3 At(float y) => new((float)(X * HalfCell), y, (float)(Z * HalfCell));
            internal bool Before(Point b) => X < b.X || (X == b.X && Z < b.Z);
            public bool Equals(Point other) => X == other.X && Z == other.Z;
            public override bool Equals(object obj) => obj is Point other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(X, Z);
        }

        /// <summary>Builds an outward-wound closed mesh in floor-local coordinates. Caller owns the Mesh.</summary>
        /// <returns>Null when there is no bearing coverage.</returns>
        public static Mesh Build(IReadOnlyDictionary<Vector2Int, int> coverage, float thickness)
        {
            if (coverage == null) throw new ArgumentNullException(nameof(coverage));
            if (!float.IsFinite(thickness) || thickness <= 0f) throw new ArgumentOutOfRangeException(nameof(thickness));
            var points = new List<Point>();
            foreach (var entry in coverage.OrderBy(e => e.Key.x).ThenBy(e => e.Key.y))
            {
                if ((entry.Value & ~CoinTileFootprint.Full) != 0) throw new ArgumentException("Invalid sector mask.", nameof(coverage));
                var center = new Point(2L * entry.Key.x, 2L * entry.Key.y);
                Point Corner(int i)
                {
                    var c = CoinTileFootprint.Corner(i);
                    return new Point(center.X + c.x, center.Z + c.y);
                }
                for (int s = 0; s < 4; s++)
                {
                    if ((entry.Value & (1 << s)) == 0) continue;
                    points.Add(center);
                    points.Add(Corner(s));
                    points.Add(Corner(s + 1));
                }
            }
            if (points.Count == 0) return null;

            // Weld corners only across shared edges. A disconnected fan at the same integer
            // coordinate gets its own index, even if those sheets connect elsewhere on the floor.
            var parent = new int[points.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int i)
            {
                while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
                return i;
            }
            void Union(int a, int b)
            {
                a = Find(a); b = Find(b);
                if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
            }
            int Next(int i) => i % 3 == 2 ? i - 2 : i + 1;
            var edges = new Dictionary<(Point, Point), int>();
            var boundary = new bool[points.Count];
            for (int a = 0; a < points.Count; a++)
            {
                int b = Next(a);
                var edge = points[a].Before(points[b]) ? (points[a], points[b]) : (points[b], points[a]);
                if (edges.TryGetValue(edge, out int opposite))
                {
                    boundary[opposite] = false;
                    Union(a, Next(opposite));
                    Union(b, opposite);
                }
                else
                {
                    edges.Add(edge, a);
                    boundary[a] = true;
                }
            }

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var indices = new Dictionary<int, int>();
            // Detect distinct integer coordinates that collapse when converted to Unity floats.
            var floatPoints = new Dictionary<Vector3, Point>();
            int Vertex(int corner)
            {
                int root = Find(corner);
                if (indices.TryGetValue(root, out int index)) return index;
                var pt = points[root];
                var top = pt.At(0f);
                if (floatPoints.TryGetValue(top, out var existing) && !existing.Equals(pt))
                    throw new ArgumentException("Floor coordinates exceed mesh precision.", nameof(coverage));
                floatPoints[top] = pt;
                indices[root] = index = vertices.Count;
                vertices.Add(top);
                vertices.Add(pt.At(-thickness));
                return index;
            }
            void Triangle(int a, int b, int c) { triangles.Add(a); triangles.Add(b); triangles.Add(c); }
            for (int i = 0; i < points.Count; i += 3)
            {
                int a = Vertex(i), b = Vertex(i + 1), c = Vertex(i + 2);
                if (!(Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y > 0f))
                    throw new ArgumentException("Degenerate floor face at mesh precision.", nameof(coverage));
                Triangle(a, b, c);
                Triangle(c + 1, b + 1, a + 1);
            }
            for (int i = 0; i < boundary.Length; i++)
            {
                if (!boundary[i]) continue;
                int a = Vertex(i), b = Vertex(Next(i));
                Triangle(b, a, a + 1);
                Triangle(b, a + 1, b + 1);
            }

            var mesh = new Mesh { name = "Static Floor Collision", indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            try
            {
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                return mesh;
            }
            catch { UnityEngine.Object.DestroyImmediate(mesh); throw; }
        }
    }
}
