using CoinFlick.Map.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CoinFlick.Map.Tests
{
    public sealed class MapFoundationTests
    {
        private GameObject root;

        [SetUp] public void SetUp() => root = new GameObject("Test map", typeof(CoinMapRoot));
        [TearDown] public void TearDown() => Object.DestroyImmediate(root);

        [TestCase(.025f, 1)]
        [TestCase(-.025f, 0)]
        [TestCase(-.026f, -1)]
        [TestCase(.024f, 0)]
        public void CellBoundariesUseHigherIndex(float x, int expected)
        {
            Assert.That(CoinGridMath.TryLocalToCell(new Vector3(x, 0, x), out var cell), Is.True);
            Assert.That(cell, Is.EqualTo(new Vector2Int(expected, expected)));
        }

        [Test] public void GridRejectsInvalidInput()
        {
            Assert.That(CoinGridMath.TryLocalToCell(new Vector3(float.NaN, 0, 0), out _), Is.False);
            Assert.That(CoinGridMath.TryLocalToCell(new Vector3(float.MaxValue, 0, 0), out _), Is.False);
        }

        [Test] public void FloorPoseRoundTripsUnderRaisedRotatedHierarchy()
        {
            root.transform.SetPositionAndRotation(new Vector3(2, 3, 4), Quaternion.Euler(0, 29, 0));
            var floor = AddFloor(0);
            floor.transform.SetLocalPositionAndRotation(new Vector3(.2f, .8f, -1), Quaternion.Euler(0, 37, 0));
            var target = new Vector2Int(-2, 3);
            var pose = floor.GetCellWorldPose(target, -1);
            Assert.That(floor.TryWorldToCell(pose.position + Vector3.up * .2f, out var cell), Is.True);
            Assert.That(cell, Is.EqualTo(target));
            Assert.That(floor.GetHeightAbovePlane(pose.position - Vector3.up * .2f), Is.EqualTo(-.2f).Within(1e-5f));
            Assert.That(Quaternion.Angle(pose.rotation, floor.transform.rotation * Quaternion.Euler(0, 270, 0)), Is.LessThan(.1f));
        }

        [Test] public void SameCellIsIndependentAcrossFloorsButDuplicatesConflict()
        {
            var a = AddFloor(0);
            var b = AddFloor(1);
            var map = root.GetComponent<CoinMapRoot>();
            Assert.That(map.TryGetFloor(1, out var foundFloor), Is.True);
            Assert.That(foundFloor, Is.SameAs(b));
            var tile = AddTile(a, new Vector2Int(2, -1), TileZone.Red);
            AddTile(b, tile.Cell, TileZone.Safe);
            Assert.That(a.TryGetZoneAtWorldPoint(a.GetCellWorldPose(tile.Cell).position, out var zone), Is.True);
            Assert.That(zone, Is.EqualTo(TileZone.Red));
            tile.gameObject.SetActive(false);
            Assert.That(a.GetCellState(tile.Cell, out var foundTile), Is.EqualTo(CellState.Occupied));
            Assert.That(foundTile, Is.SameAs(tile));
            AddTile(a, tile.Cell, TileZone.Deployment);
            Assert.That(a.GetCellState(tile.Cell, out foundTile), Is.EqualTo(CellState.Conflict));
            Assert.That(foundTile, Is.Null);
            Assert.That(a.TryGetZoneAtWorldPoint(a.GetCellWorldPose(tile.Cell).position, out _), Is.False);
            Assert.That(b.GetCellState(tile.Cell, out _), Is.EqualTo(CellState.Occupied));
        }

        [Test] public void DuplicateFloorNumberReturnsNoArbitraryMatch()
        {
            AddFloor(0);
            AddFloor(0);
            Assert.That(root.GetComponent<CoinMapRoot>().TryGetFloor(0, out var floor), Is.False);
            Assert.That(floor, Is.Null);
        }

        [Test] public void PreviewFindsEmptyCellWithoutColliderAndTracksOccupancyWithoutWriting()
        {
            var floor = AddFloor(0);
            floor.transform.SetLocalPositionAndRotation(new Vector3(1, .8f, 2), Quaternion.Euler(0, 37, 0));
            var cell = new Vector2Int(2, -3);
            var ray = new Ray(floor.GetCellWorldPose(cell).position + Vector3.up, Vector3.down);
            Assert.That(CoinMapPlacementPreview.TryEvaluate(floor, ray, 0, out var hit), Is.True);
            Assert.That(hit.Cell, Is.EqualTo(cell));
            Assert.That(hit.State, Is.EqualTo(CellState.Empty));
            Assert.That(floor.transform.childCount, Is.Zero);
            AddTile(floor, cell, TileZone.Safe);
            Assert.That(CoinMapPlacementPreview.TryEvaluate(floor, ray, 0, out hit), Is.True);
            Assert.That(hit.State, Is.EqualTo(CellState.Occupied));
            Assert.That(floor.transform.childCount, Is.EqualTo(1));
        }

        [Test] public void PreviewRejectsParallelBackwardAndTiltedFloor()
        {
            var floor = AddFloor(0);
            Assert.That(CoinMapPlacementPreview.TryEvaluate(floor, new Ray(Vector3.up, Vector3.right), 0, out _), Is.False);
            Assert.That(CoinMapPlacementPreview.TryEvaluate(floor, new Ray(Vector3.up, Vector3.up), 0, out _), Is.False);
            root.transform.rotation = Quaternion.Euler(10, 30, 0);
            Assert.That(CoinMapPlacementPreview.TryEvaluate(floor, new Ray(Vector3.up, Vector3.down), 0, out _), Is.False);
        }

        private CoinMapFloor AddFloor(int index)
        {
            var go = new GameObject("Floor", typeof(CoinMapFloor));
            go.transform.SetParent(root.transform, false);
            var floor = go.GetComponent<CoinMapFloor>();
            using var so = new SerializedObject(floor);
            so.FindProperty("_floorIndex").intValue = index;
            so.ApplyModifiedPropertiesWithoutUndo();
            return floor;
        }

        private static CoinMapTile AddTile(CoinMapFloor floor, Vector2Int cell, TileZone zone)
        {
            var go = new GameObject("Tile", typeof(CoinMapTile));
            go.transform.SetParent(floor.transform, false);
            var tile = go.GetComponent<CoinMapTile>();
            using var so = new SerializedObject(tile);
            so.FindProperty("_cell").vector2IntValue = cell;
            so.FindProperty("_zone").intValue = (int)zone;
            so.ApplyModifiedPropertiesWithoutUndo();
            return tile;
        }
    }
}
