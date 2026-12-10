using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace CoinFlick.Map.Tests
{
    public sealed class FloorCollisionMeshTests
    {
        [Test]
        public void LShapeKeepsMissingCornerAndHasNoBuriedWalls()
        {
            var cells = new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1) };
            var mesh = Editor.CoinFloorCollisionMeshBuilder.Build(cells.ToDictionary(c => c, _ => 15), 0.005f);
            try
            {
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                int walls = 0;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    if (a.y == b.y && b.y == c.y)
                    {
                        var centroid = (a + b + c) / 3;
                        Assert.That(centroid.x <= 0.025f || centroid.z <= 0.025f, "Filled the concave corner.");
                    }
                    else walls++;
                }
                Assert.That(walls, Is.EqualTo(16));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void VertexTouchingSheetsUseDistinctIndicesAndEachEdgeHasTwoFaces()
        {
            var coverage = new Dictionary<Vector2Int, int> { [Vector2Int.zero] = 15, [Vector2Int.one] = 15 };
            var mesh = Editor.CoinFloorCollisionMeshBuilder.Build(coverage, 0.005f);
            try
            {
                Assert.That(mesh.vertices.Count(v => v == new Vector3(0.025f, 0, 0.025f)), Is.EqualTo(2));
                var sides = new Dictionary<(int, int), int>();
                var triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                for (int j = 0; j < 3; j++)
                {
                    int a = triangles[i + j], b = triangles[i + (j + 1) % 3];
                    var key = a < b ? (a, b) : (b, a);
                    sides.TryGetValue(key, out int count);
                    sides[key] = count + 1;
                }
                Assert.That(sides.Values, Is.All.EqualTo(2));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void RingHoleAndMissingTriangleHalfDoNotCatchVerticalRays()
        {
            var coverage = new Dictionary<Vector2Int, int>();
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                if (x != 0 || z != 0) coverage[new Vector2Int(x, z)] = 15;
            coverage[new Vector2Int(3, 0)] = 12;
            var mesh = Editor.CoinFloorCollisionMeshBuilder.Build(coverage, 0.005f);
            var obj = new GameObject("Test triangle and hole");
            try
            {
                var collider = obj.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                Physics.SyncTransforms();
                bool Hit(float x, float z) => collider.Raycast(new Ray(new Vector3(x, 0.1f, z), Vector3.down), out _, 0.2f);
                Assert.That(Hit(0, 0), Is.False, "Ring hole");
                Assert.That(Hit(-0.05f, 0), Is.True, "Ring wall surface");
                Assert.That(Hit(0.16f, 0.01f), Is.False, "Unoccupied half");
                Assert.That(Hit(0.14f, -0.01f), Is.True, "Occupied half");
                Assert.That(collider.Raycast(new Ray(new Vector3(-0.05f, -0.0025f, -0.015f), Vector3.forward), out _, 0.03f), Is.False,
                    "Internal full-cell boundary should not be a buried wall.");
            }
            finally { Object.DestroyImmediate(obj); Object.DestroyImmediate(mesh); }
        }
    }
}
