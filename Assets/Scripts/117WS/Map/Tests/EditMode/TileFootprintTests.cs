using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CoinFlick.Map.Tests
{
    public sealed class TileFootprintTests
    {
        private GameObject root;
        private CoinMapFloor floor;

        [SetUp]
        public void CreateFloor()
        {
            root = new GameObject("Map", typeof(CoinMapRoot));
            floor = new GameObject("Floor", typeof(CoinMapFloor)).GetComponent<CoinMapFloor>();
            floor.transform.SetParent(root.transform, false);
        }

        [TearDown] public void Cleanup() => Object.DestroyImmediate(root);

        [Test]
        public void ComplementaryTrianglesCanShareTheCellAndResolveByPoint()
        {
            AddTile(0, TileZone.Red);
            Assert.That(floor.TryGetZoneAtWorldPoint(new Vector3(.01f, 0, .01f), out _), Is.False);
            AddTile(2, TileZone.Deployment);
            Assert.That(floor.GetCellState(Vector2Int.zero, out var single), Is.EqualTo(CellState.Occupied));
            Assert.That(single, Is.Null);
            Assert.That(floor.TryGetZoneAtWorldPoint(new Vector3(-.01f, 0, -.01f), out var red), Is.True);
            Assert.That(red, Is.EqualTo(TileZone.Red));
            Assert.That(floor.TryGetZoneAtWorldPoint(new Vector3(.01f, 0, .01f), out var deployment), Is.True);
            Assert.That(deployment, Is.EqualTo(TileZone.Deployment));
        }

        [TestCase(0, -1, -1)]
        [TestCase(1, -1, 1)]
        [TestCase(2, 1, 1)]
        [TestCase(3, 1, -1)]
        public void RotatedTriangleContainsItsRightAngleCorner(int turns, int x, int z)
        {
            AddTile(turns, TileZone.Red);
            floor.transform.SetPositionAndRotation(new Vector3(.22f, .31f, -.44f), Quaternion.Euler(0, 35, 0));
            Vector3 World(int a, int b) => floor.transform.TransformPoint(new Vector3(a * .015f, .02f, b * .015f));
            Assert.That(floor.TryGetZoneAtWorldPoint(World(x, z), out _), Is.True);
            Assert.That(floor.TryGetZoneAtWorldPoint(World(-x, -z), out _), Is.False);
        }

        [TestCase(0)] [TestCase(1)] [TestCase(3)]
        public void SameOrCrossingDiagonalsConflict(int turns)
        {
            AddTile(0, TileZone.Red);
            AddTile(turns, TileZone.Safe);
            Assert.That(floor.GetCellState(Vector2Int.zero, out _), Is.EqualTo(CellState.Conflict));
        }

        private CoinMapTile AddTile(int turns, TileZone zone)
        {
            var tile = new GameObject("Tile", typeof(CoinMapTile)).GetComponent<CoinMapTile>();
            tile.transform.SetParent(floor.transform, false);
            using var data = new SerializedObject(tile);
            data.FindProperty("_shape").intValue = 1; // Reserved serialized id for RightTriangleHalf.
            data.FindProperty("_quarterTurns").intValue = turns;
            data.FindProperty("_zone").intValue = (int)zone;
            data.ApplyModifiedPropertiesWithoutUndo();
            return tile;
        }
    }
}
