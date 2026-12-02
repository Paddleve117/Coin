using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Coin.Playground.Fracture
{
    // Coordinates stay in the original mesh space, including on descendants, so object-space
    // materials and previous cut faces keep their mapping.
    internal sealed class FractureSolid
    {
        private readonly List<Triangle> triangles;
        internal Bounds Bounds { get; }
        internal Vector3 Centroid { get; }
        internal float Volume { get; }
        internal int MaterialCount { get; }

        private readonly struct Vertex
        {
            internal readonly Vector3 Position;
            internal readonly Vector3 Normal;
            internal readonly Vector2 UV;

            internal Vertex(Vector3 position, Vector3 normal, Vector2 uv)
            {
                Position = position;
                Normal = normal;
                UV = uv;
            }

            internal static Vertex Interpolate(Vertex a, Vertex b, float t)
            {
                return new Vertex(Vector3.LerpUnclamped(a.Position, b.Position, t),
                    Vector3.LerpUnclamped(a.Normal, b.Normal, t).normalized, Vector2.LerpUnclamped(a.UV, b.UV, t));
            }
        }

        private readonly struct Triangle
        {
            internal readonly Vertex A;
            internal readonly Vertex B;
            internal readonly Vertex C;
            internal readonly int Material;

            internal Triangle(Vertex a, Vertex b, Vertex c, int material)
            {
                A = a;
                B = b;
                C = c;
                Material = material;
            }
        }

        private FractureSolid(List<Triangle> triangles, int materialCount)
        {
            this.triangles = triangles;
            MaterialCount = materialCount;
            Vector3 origin = triangles[0].A.Position;
            var bounds = new Bounds(origin, Vector3.zero);
            double sixVolume = 0;
            Vector3 moment = Vector3.zero;
            foreach (Triangle triangle in triangles)
            {
                Vector3 a = triangle.A.Position - origin;
                Vector3 b = triangle.B.Position - origin;
                Vector3 c = triangle.C.Position - origin;
                float tetra = Vector3.Dot(a, Vector3.Cross(b, c));
                sixVolume += tetra;
                moment += (a + b + c) * tetra;
                bounds.Encapsulate(triangle.A.Position);
                bounds.Encapsulate(triangle.B.Position);
                bounds.Encapsulate(triangle.C.Position);
            }

            Volume = (float)(sixVolume / 6.0);
            Centroid = sixVolume > 0 ? origin + moment / (float)(4.0 * sixVolume) : bounds.center;
            Bounds = bounds;
        }

        internal static FractureSolid Read(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable)
                throw new ArgumentException("Assign a readable closed fracture mesh.");

            Vector3[] positions = mesh.vertices;
            var canonical = new PointIndex(mesh.bounds.size.magnitude * 0.00001f);
            for (int i = 0; i < positions.Length; i++)
                positions[i] = canonical.Positions[canonical.Get(positions[i])];
            Vector3[] normals = mesh.normals;
            Vector2[] uv = mesh.uv;
            var faces = new List<Triangle>();
            for (int slot = 0; slot < mesh.subMeshCount; slot++)
            {
                int[] indices = mesh.GetTriangles(slot);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i];
                    int b = indices[i + 1];
                    int c = indices[i + 2];
                    Vector3 face = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                    if (face.sqrMagnitude == 0)
                        continue;

                    Vertex ReadVertex(int index) => new Vertex(positions[index],
                        normals.Length == positions.Length ? normals[index] : face.normalized,
                        uv.Length == positions.Length ? uv[index] : Vector2.zero);
                    faces.Add(new Triangle(ReadVertex(a), ReadVertex(b), ReadVertex(c), slot));
                }
            }

            if (faces.Count == 0)
                throw new ArgumentException("The fracture mesh has no triangles.");

            var solid = new FractureSolid(faces, mesh.subMeshCount + 1);
            if (solid.Volume <= 0 || !solid.IsClosed())
                throw new ArgumentException("The fracture mesh must be one closed, consistently wound shell with positive volume.");
            return solid;
        }

        private bool IsClosed()
        {
            var pointIds = new Dictionary<Vector3, int>();
            var edges = new Dictionary<(int, int), (int face, int winding)>();
            var groups = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                groups[i] = i;
                Triangle triangle = triangles[i];
                int a = VertexId(triangle.A.Position);
                int b = VertexId(triangle.B.Position);
                int c = VertexId(triangle.C.Position);
                if (a == b || b == c || a == c ||
                    !CheckEdge(a, b, i) || !CheckEdge(b, c, i) || !CheckEdge(c, a, i))
                    return false;
            }

            foreach (var edge in edges.Values)
                if (edge.winding != 0)
                    return false;

            int component = Root(0);
            for (int i = 1; i < groups.Length; i++)
                if (Root(i) != component)
                    return false;

            return true;

            int VertexId(Vector3 point)
            {
                if (!pointIds.TryGetValue(point, out int id))
                {
                    id = pointIds.Count;
                    pointIds.Add(point, id);
                }
                return id;
            }

            bool CheckEdge(int start, int end, int face)
            {
                var key = start < end ? (start, end) : (end, start);
                int winding = start < end ? 1 : -1;
                if (!edges.TryGetValue(key, out var entry))
                {
                    edges.Add(key, (face, winding));
                    return true;
                }
                if (entry.winding != -winding)
                    return false;

                groups[Root(face)] = Root(entry.face);
                edges[key] = (face, 0);
                return true;
            }

            int Root(int face)
            {
                while (groups[face] != face)
                {
                    groups[face] = groups[groups[face]];
                    face = groups[face];
                }
                return face;
            }
        }

        internal bool Fits(Vector3[] sizeAxes, Vector3 cutNormal, float minimum)
        {
            if (!HasMinimumWidth(cutNormal, minimum))
                return false;
            foreach (Vector3 axis in sizeAxes)
                if (!HasMinimumWidth(axis, minimum))
                    return false;
            return true;
        }

        private bool HasMinimumWidth(Vector3 axis, float minimum)
        {
            float min = float.PositiveInfinity;
            float max = float.NegativeInfinity;
            // Repeated vertices do not change the extrema. Once the width reaches the
            // threshold it cannot shrink, so most axes need only part of the mesh.
            foreach (Triangle triangle in triangles)
            {
                float a = Vector3.Dot(axis, triangle.A.Position);
                float b = Vector3.Dot(axis, triangle.B.Position);
                float c = Vector3.Dot(axis, triangle.C.Position);
                min = Mathf.Min(min, Mathf.Min(a, Mathf.Min(b, c)));
                max = Mathf.Max(max, Mathf.Max(a, Mathf.Max(b, c)));
                if (max - min >= minimum)
                    return true;
            }
            return false;
        }

        internal bool TrySplit(Vector3 normal, Vector3 point, out FractureSolid positive, out FractureSolid negative)
        {
            positive = negative = null;
            float epsilon = Bounds.size.magnitude * 0.000002f;
            var plus = new List<Triangle>(triangles.Count / 2);
            var minus = new List<Triangle>(triangles.Count / 2);
            var section = new Section();
            Span<Vertex> vertices = stackalloc Vertex[3];
            Span<float> distances = stackalloc float[3];
            Span<Vertex> plusPolygon = stackalloc Vertex[4];
            Span<Vertex> minusPolygon = stackalloc Vertex[4];
            float distance = Vector3.Dot(point, normal);
            foreach (Triangle face in triangles)
            {
                vertices[0] = face.A;
                vertices[1] = face.B;
                vertices[2] = face.C;
                for (int i = 0; i < 3; i++)
                {
                    distances[i] = Vector3.Dot(vertices[i].Position, normal) - distance;
                    // Avoid cutting exactly through source edges. The caller retries a nearby plane.
                    if (Mathf.Abs(distances[i]) < epsilon)
                        return false;
                }

                if (distances[0] > 0 && distances[1] > 0 && distances[2] > 0)
                {
                    plus.Add(face);
                    continue;
                }
                if (distances[0] < 0 && distances[1] < 0 && distances[2] < 0)
                {
                    minus.Add(face);
                    continue;
                }

                int plusCount = 0;
                int minusCount = 0;
                int intersections = 0;
                Vector3 start = default;
                for (int i = 0; i < 3; i++)
                {
                    int next = (i + 1) % 3;
                    float a = distances[i];
                    float b = distances[next];
                    if (a > 0)
                        plusPolygon[plusCount++] = vertices[i];
                    else
                        minusPolygon[minusCount++] = vertices[i];

                    if ((a > 0) == (b > 0))
                        continue;
                    // Adjacent triangles can traverse the same edge in opposite directions.
                    // Interpolate from the positive endpoint to get the same cut vertex bit for bit.
                    Vertex edge = a > 0
                        ? Vertex.Interpolate(vertices[i], vertices[next], a / (a - b))
                        : Vertex.Interpolate(vertices[next], vertices[i], b / (b - a));
                    plusPolygon[plusCount++] = edge;
                    minusPolygon[minusCount++] = edge;
                    if (intersections++ == 0)
                        start = edge.Position;
                    else
                        section.Add(start, edge.Position);
                }

                TriangulateFan(plus, plusPolygon, plusCount, face.Material);
                TriangulateFan(minus, minusPolygon, minusCount, face.Material);
            }

            if (!section.TryCap(normal, epsilon, MaterialCount - 1, plus, minus))
                return false;

            var aSolid = new FractureSolid(plus, MaterialCount);
            var bSolid = new FractureSolid(minus, MaterialCount);
            if (aSolid.Volume <= 0 || bSolid.Volume <= 0 ||
                Mathf.Abs(aSolid.Volume + bSolid.Volume - Volume) > Volume * 0.001f)
                return false;

            positive = aSolid;
            negative = bSolid;
            return true;
        }

        private static void TriangulateFan(List<Triangle> output, Span<Vertex> polygon, int count, int material)
        {
            for (int i = 1; i < count - 1; i++)
                output.Add(new Triangle(polygon[0], polygon[i], polygon[i + 1], material));
        }

        internal Mesh CreateMesh(string name)
        {
            int count = triangles.Count * 3;
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            var slots = new List<int>[MaterialCount];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = new List<int>();

            int index = 0;
            foreach (Triangle face in triangles)
            {
                Write(face.A, face.Material);
                Write(face.B, face.Material);
                Write(face.C, face.Material);
            }

            var mesh = new Mesh { name = name, indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.subMeshCount = MaterialCount;
            for (int i = 0; i < slots.Length; i++)
                mesh.SetTriangles(slots[i], i, false);
            mesh.bounds = Bounds;
            return mesh;

            void Write(Vertex vertex, int slot)
            {
                positions[index] = vertex.Position;
                normals[index] = vertex.Normal;
                uv[index] = vertex.UV;
                slots[slot].Add(index++);
            }
        }

        private sealed class PointIndex
        {
            private readonly float cell;
            private readonly Dictionary<Vector3Int, int> bins = new Dictionary<Vector3Int, int>();
            private readonly List<int> nextInBin = new List<int>();
            internal readonly List<Vector3> Positions = new List<Vector3>();

            internal PointIndex(float cell)
            {
                this.cell = Mathf.Max(cell, 1e-12f);
            }

            internal int Get(Vector3 position)
            {
                var key = Vector3Int.FloorToInt(position / cell);
                int first = Find(key, position);
                if (first >= 0)
                    return first;

                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        for (int z = -1; z <= 1; z++)
                        {
                            if (x == 0 && y == 0 && z == 0)
                                continue;
                            int nearby = Find(key + new Vector3Int(x, y, z), position);
                            if (nearby >= 0)
                                return nearby;
                        }

                int index = Positions.Count;
                Positions.Add(position);
                nextInBin.Add(bins.TryGetValue(key, out int previous) ? previous : -1);
                bins[key] = index;
                return index;
            }

            private int Find(Vector3Int key, Vector3 position)
            {
                if (!bins.TryGetValue(key, out int index))
                    return -1;
                for (; index >= 0; index = nextInBin[index])
                    if ((Positions[index] - position).sqrMagnitude < cell * cell)
                        return index;
                return -1;
            }
        }

        private sealed class Section
        {
            private readonly Dictionary<Vector3, int> pointIds = new Dictionary<Vector3, int>();
            private readonly List<Vector3> positions = new List<Vector3>();
            private readonly List<(int first, int second)> links = new List<(int, int)>();
            private bool invalid;

            internal void Add(Vector3 a, Vector3 b)
            {
                int start = VertexId(a);
                int end = VertexId(b);
                if (start == end)
                    return;
                Connect(start, end);
                Connect(end, start);
            }

            private int VertexId(Vector3 point)
            {
                if (!pointIds.TryGetValue(point, out int index))
                {
                    index = positions.Count;
                    pointIds.Add(point, index);
                    positions.Add(point);
                }
                return index;
            }

            private void Connect(int a, int b)
            {
                while (links.Count <= a)
                    links.Add((-1, -1));
                var pair = links[a];
                if (pair.first == b || pair.second == b || pair.second >= 0)
                    invalid = true;
                else
                    links[a] = pair.first < 0 ? (b, -1) : (pair.first, b);
            }

            internal bool TryCap(Vector3 normal, float epsilon, int material, List<Triangle> plus, List<Triangle> minus)
            {
                if (invalid || links.Count < 3)
                    return false;

                var ring = new List<int>(links.Count);
                int current = 0;
                int previous = -1;
                do
                {
                    if (current < 0 || ring.Count == links.Count)
                        return false;
                    ring.Add(current);
                    var link = links[current];
                    int next = link.first == previous ? link.second : link.first;
                    previous = current;
                    current = next;
                } while (current != 0);

                // Only accept a single simple cross-section. A cut that would make disconnected
                // pieces or cross a through-hole can be retried in another direction.
                if (ring.Count != links.Count)
                    return false;

                Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 bitangent = Vector3.Cross(normal, tangent);
                Vector3 origin = positions[0];
                var face = new Vertex[ring.Count];
                var plane = new Vector2[ring.Count];
                float signedArea = 0;
                for (int i = 0; i < ring.Count; i++)
                {
                    Vector3 position = positions[ring[i]];
                    Vector3 local = position - origin;
                    plane[i] = new Vector2(Vector3.Dot(local, tangent), Vector3.Dot(local, bitangent));
                    face[i] = new Vertex(position, normal, plane[i]);
                    if (i > 0)
                        signedArea += Cross(plane[i - 1], plane[i]);
                    ring[i] = i;
                }
                if (signedArea < 0)
                    ring.Reverse();

                float areaTolerance = epsilon * epsilon;
                float convexTolerance = epsilon * LongestEdge();
                bool convex = true;
                Vector3 center = Vector3.zero;
                Vector2 centerUV = Vector2.zero;
                for (int i = 0; i < ring.Count; i++)
                {
                    int a = ring[i];
                    int b = ring[(i + 1) % ring.Count];
                    int c = ring[(i + 2) % ring.Count];
                    if (Cross(plane[b] - plane[a], plane[c] - plane[b]) < -convexTolerance)
                        convex = false;
                    center += face[a].Position;
                    centerUV += plane[a];
                }

                if (convex)
                {
                    var middle = new Vertex(center / ring.Count, normal, centerUV / ring.Count);
                    for (int i = 0; i < ring.Count; i++)
                        AddFace(middle, face[ring[i]], face[ring[(i + 1) % ring.Count]]);
                    return true;
                }

                // Ear clipping keeps collinear boundary vertices shared by the original faces.
                while (ring.Count > 3)
                {
                    bool removed = false;
                    for (int i = 0; i < ring.Count; i++)
                    {
                        int a = ring[(i + ring.Count - 1) % ring.Count];
                        int b = ring[i];
                        int c = ring[(i + 1) % ring.Count];
                        if (Cross(plane[b] - plane[a], plane[c] - plane[a]) <= areaTolerance)
                            continue;

                        bool blocked = false;
                        foreach (int other in ring)
                        {
                            if (other == a || other == b || other == c)
                                continue;
                            Vector2 p = plane[other];
                            if (Cross(plane[b] - plane[a], p - plane[a]) >= -areaTolerance &&
                                Cross(plane[c] - plane[b], p - plane[b]) >= -areaTolerance &&
                                Cross(plane[a] - plane[c], p - plane[c]) >= -areaTolerance)
                            {
                                blocked = true;
                                break;
                            }
                        }

                        if (blocked)
                            continue;
                        AddFace(face[a], face[b], face[c]);
                        ring.RemoveAt(i);
                        removed = true;
                        break;
                    }
                    if (!removed)
                        return false;
                }

                AddFace(face[ring[0]], face[ring[1]], face[ring[2]]);
                return true;

                float LongestEdge()
                {
                    float longest = 0;
                    for (int i = 0; i < plane.Length; i++)
                        longest = Mathf.Max(longest, (plane[i] - plane[(i + 1) % plane.Length]).sqrMagnitude);
                    return Mathf.Sqrt(longest);
                }

                void AddFace(Vertex a, Vertex b, Vertex c)
                {
                    minus.Add(new Triangle(a, b, c, material));
                    plus.Add(new Triangle(Reverse(a), Reverse(c), Reverse(b), material));
                }

                Vertex Reverse(Vertex vertex) => new Vertex(vertex.Position, -normal, vertex.UV);
            }

            private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        }
    }
}
