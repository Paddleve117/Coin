using CoinFlick.Map.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CoinFlick.Map.Tests
{
    public sealed class MapPlacementTests
    {
        private const string TestFolder = "Assets/Scripts/117WS/Map/Tests/EditMode";
        private CoinMapEditService service;
        private Scene scene;
        private CoinMapFloor floor;
        private GameObject prefab;
        private string prefabPath;
        private string scenePath;

        [SetUp]
        public void SetUp()
        {
            service = new CoinMapEditService();
            scenePath = AssetDatabase.GenerateUniqueAssetPath(TestFolder + "/TemporaryMapPlacementScene.unity");
            Assert.That(AssetDatabase.CopyAsset("Assets/Scripts/117WS/Map/Samples/MapSandbox.unity", scenePath), Is.True);
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            foreach (var original in scene.GetRootGameObjects()) UnityEngine.Object.DestroyImmediate(original);
            var root = new GameObject("MapPlacementFixture", typeof(CoinMapRoot));
            SceneManager.MoveGameObjectToScene(root, scene);
            var go = new GameObject("Floor", typeof(CoinMapFloor));
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.SetParent(root.transform, false);
            go.transform.SetLocalPositionAndRotation(new Vector3(1f, .8f, 2f), Quaternion.Euler(0, 37, 0));
            floor = go.GetComponent<CoinMapFloor>();

            prefabPath = AssetDatabase.GenerateUniqueAssetPath(TestFolder + "/TemporaryMapPlacementTile.prefab");
            var source = new GameObject("Test deployment tile", typeof(CoinMapTile));
            try
            {
                using var tile = new SerializedObject(source.GetComponent<CoinMapTile>());
                tile.FindProperty("_zone").intValue = (int)TileZone.Deployment;
                tile.FindProperty("_deploymentGroupId").intValue = 2;
                tile.ApplyModifiedPropertiesWithoutUndo();
                prefab = PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
                Assert.That(prefab, Is.Not.Null);
            }
            finally { Object.DestroyImmediate(source); }
        }

        [TearDown]
        public void TearDown()
        {
            if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            if (!string.IsNullOrEmpty(scenePath)) AssetDatabase.DeleteAsset(scenePath);
            if (!string.IsNullOrEmpty(prefabPath)) AssetDatabase.DeleteAsset(prefabPath);
        }

        [Test]
        public void PlaceCreatesConnectedPrefabOnTargetFloorAndKeepsDefaults()
        {
            var request = new TilePlacementRequest(floor, prefab, new Vector2Int(-2, 3), -1);
            Assert.That(service.EvaluatePlacement(request).Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(floor.transform.childCount, Is.Zero);
            AssertPlaced(request);
        }

        [Test]
        public void CommitRechecksCellAndRejectsOccupiedWithoutCreatingAnotherObject()
        {
            var request = new TilePlacementRequest(floor, prefab, Vector2Int.one, -1);
            Assert.That(service.EvaluatePlacement(request).Status, Is.EqualTo(MapEditStatus.Ok));
            var firstTile = AssertPlaced(request);
            Assert.That(service.TryPlaceTile(request, out var rejected).Status, Is.EqualTo(MapEditStatus.Occupied));
            Assert.That(rejected, Is.Null);
            Assert.That(floor.transform.childCount, Is.EqualTo(1));
            Assert.That(floor.GetCellState(request.Cell, out var occupied), Is.EqualTo(CellState.Occupied));
            Assert.That(occupied, Is.SameAs(firstTile));
        }

        [Test]
        public void UndoRedoRestoresBothLayoutAndPrefabConnection()
        {
            var request = new TilePlacementRequest(floor, prefab, new Vector2Int(3, -2), -1);
            AssertPlaced(request);
            Undo.PerformUndo();
            Assert.That(floor.transform.childCount, Is.Zero);
            Assert.That(floor.GetCellState(request.Cell, out _), Is.EqualTo(CellState.Empty));
            Undo.PerformRedo();
            Assert.That(floor.transform.childCount, Is.EqualTo(1));
            Assert.That(floor.GetCellState(request.Cell, out var restored), Is.EqualTo(CellState.Occupied));
            AssertTile(restored, request);
        }

        [Test]
        public void SceneSaveAndReopenPreservesPrefabOverrides()
        {
            var request = new TilePlacementRequest(floor, prefab, new Vector2Int(-3, 4), -1);
            AssertPlaced(request);
            Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
            Assert.That(EditorSceneManager.CloseScene(scene, true), Is.True);
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            floor = System.Array.Find(scene.GetRootGameObjects(), go => go.name == "MapPlacementFixture")
                .GetComponentInChildren<CoinMapFloor>();
            request = new TilePlacementRequest(floor, prefab, request.Cell, request.QuarterTurns);
            Assert.That(floor.GetCellState(request.Cell, out var restored), Is.EqualTo(CellState.Occupied));
            AssertTile(restored, request);
        }

        [Test]
        public void SceneObjectIsNotAPrefabAndScaledFloorIsRejected()
        {
            var request = new TilePlacementRequest(floor, floor.gameObject, Vector2Int.zero);
            Assert.That(service.TryPlaceTile(request, out _).Status, Is.EqualTo(MapEditStatus.InvalidPrefab));
            floor.transform.localScale = new Vector3(2, 1, 1);
            request = new TilePlacementRequest(floor, prefab, Vector2Int.zero);
            Assert.That(service.TryPlaceTile(request, out _).Status, Is.EqualTo(MapEditStatus.InvalidTransform));
            Assert.That(floor.transform.childCount, Is.Zero);
        }

        [Test]
        public void MoveSelectionUsesOneUndoAndAllowsCellsVacatedByTheGroup()
        {
            var a = AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.zero, -1));
            var b = AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.right, -1));
            var group = new[] { a, b };
            var delta = Vector2Int.right;
            Assert.That(service.EvaluateMove(floor, group, delta).Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(a.Cell, Is.EqualTo(Vector2Int.zero));
            Assert.That(service.TryMoveTiles(floor, group, delta).Status, Is.EqualTo(MapEditStatus.Ok));
            AssertMoved(a, Vector2Int.right);
            AssertMoved(b, new Vector2Int(2, 0));
            Undo.PerformUndo();
            AssertMoved(a, Vector2Int.zero);
            AssertMoved(b, Vector2Int.right);
            Undo.PerformRedo();
            AssertMoved(a, Vector2Int.right);
            AssertMoved(b, new Vector2Int(2, 0));
        }

        [Test]
        public void MoveRechecksCollisionAndNeverPartiallyMovesSelection()
        {
            var a = AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.zero, -1));
            var b = AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.right, -1));
            var group = new[] { a, b };
            var delta = Vector2Int.up;
            Assert.That(service.EvaluateMove(floor, group, delta).Status, Is.EqualTo(MapEditStatus.Ok));
            AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.one, -1));
            Assert.That(service.TryMoveTiles(floor, group, delta).Status, Is.EqualTo(MapEditStatus.Occupied));
            AssertMoved(a, Vector2Int.zero);
            AssertMoved(b, Vector2Int.right);
            Assert.That(floor.GetCellState(Vector2Int.up, out _), Is.EqualTo(CellState.Empty));
        }

        [Test]
        public void BoxSelectionAndMovementAreScopedToTheCurrentFloor()
        {
            var a = AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.zero, -1));
            var b = AssertPlaced(new TilePlacementRequest(floor, prefab, new Vector2Int(2, 2), -1));
            var sibling = new GameObject("Other floor", typeof(CoinMapFloor));
            SceneManager.MoveGameObjectToScene(sibling, scene);
            sibling.transform.SetParent(floor.transform.parent, false);
            var other = sibling.GetComponent<CoinMapFloor>();
            using (var data = new SerializedObject(other))
            {
                data.FindProperty("_floorIndex").intValue = 1;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            Assert.That(service.TryPlaceTile(new TilePlacementRequest(other, prefab, Vector2Int.zero), out var foreign).Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(CoinMapSelection.InCellRectangle(floor, Vector2Int.one, -Vector2Int.one), Is.EqualTo(new[] { a }));
            Assert.That(service.TryMoveTiles(floor, new[] { a, foreign }, Vector2Int.one).Status, Is.EqualTo(MapEditStatus.InvalidHierarchy));
            AssertMoved(a, Vector2Int.zero);
            AssertMoved(b, new Vector2Int(2, 2));
            Assert.That(foreign.Cell, Is.EqualTo(Vector2Int.zero));
        }

        [Test]
        public void ProjectPrefabDropPreviewsThenPlacesOnReleaseAndUndoRemovesOnlyThatTile()
        {
            var target = new Vector2Int(3, -2);
            var ray = new Ray(floor.GetCellWorldPose(target).position + Vector3.up, Vector3.down);
            GameObject selectedPrefab = null;
            int selectionChanges = 0;
            void SelectPrefab(GameObject asset) { selectedPrefab = asset; selectionChanges++; }
            Assert.That(CoinMapSceneTool.ResolvePrefabDrop(service, floor, prefab, ray, -1, false, SelectPrefab).Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(floor.transform.childCount, Is.Zero);
            Assert.That(selectedPrefab, Is.Null);
            Assert.That(CoinMapSceneTool.ResolvePrefabDrop(service, floor, prefab, ray, -1, true, SelectPrefab).Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(selectedPrefab, Is.SameAs(prefab));
            Assert.That(CoinMapSceneTool.ResolvePrefabDrop(service, floor, prefab, ray, -1, true, SelectPrefab).Status, Is.EqualTo(MapEditStatus.Occupied));
            Assert.That(selectionChanges, Is.EqualTo(1));
            Assert.That(floor.transform.childCount, Is.EqualTo(1));
            Assert.That(floor.GetCellState(target, out var placed), Is.EqualTo(CellState.Occupied));
            AssertTile(placed, new TilePlacementRequest(floor, prefab, target, -1));
            Undo.PerformUndo();
            Assert.That(floor.GetCellState(target, out _), Is.EqualTo(CellState.Empty));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator ZoneFxUpdatesOnPlacementMoveUndoAndRedoWithoutSavingGeneratedChildren()
        {
            var outline = floor.gameObject.AddComponent<CoinZoneOutline>();
            AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.zero, -1));
            var tile = AssertPlaced(new TilePlacementRequest(floor, prefab, Vector2Int.right, -1));
            yield return null;
            yield return null;
            var visual = floor.transform.Find("ZoneFX");
            Assert.That(visual, Is.Not.Null);
            var mesh = visual.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.vertexCount, Is.EqualTo(48));
            var vertices = mesh.vertices;
            var colors = mesh.colors;
            for (int i = 0; i < vertices.Length; i += 12)
            {
                Assert.That(vertices[i + 4], Is.EqualTo(vertices[i]));
                Assert.That(vertices[i + 5], Is.EqualTo(vertices[i + 1]));
                Assert.That(vertices[i + 8], Is.EqualTo(vertices[i + 3]));
                Assert.That(vertices[i + 9], Is.EqualTo(vertices[i + 2]));
                Assert.That(vertices[i + 7].y - vertices[i + 4].y, Is.GreaterThan(0));
                Assert.That(vertices[i + 11].y - vertices[i + 8].y, Is.GreaterThan(0));
                Assert.That(colors[i + 7].a, Is.Zero);
                Assert.That(colors[i + 11].a, Is.Zero);
            }
            Assert.That(visual.GetComponent<Collider>(), Is.Null);
            Assert.That(visual.gameObject.hideFlags.HasFlag(HideFlags.DontSaveInEditor));
            Assert.That(service.TryMoveTiles(floor, new[] { tile }, Vector2Int.right).Status, Is.EqualTo(MapEditStatus.Ok));
            yield return null;
            yield return null;
            Assert.That(mesh.vertexCount, Is.EqualTo(96));
            Undo.PerformUndo();
            yield return null;
            yield return null;
            Assert.That(floor.transform.Find("ZoneFX").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(48));
            Undo.PerformRedo();
            yield return null;
            yield return null;
            Assert.That(floor.transform.Find("ZoneFX").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(96));
            Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
            Assert.That(System.IO.File.ReadAllText(scenePath), Does.Not.Contain("m_Name: ZoneFX"));
            outline.enabled = false;
            Assert.That(floor.transform.Find("ZoneFX"), Is.Null);
        }

        private void AssertMoved(CoinMapTile tile, Vector2Int cell) =>
            AssertTile(tile, new TilePlacementRequest(floor, prefab, cell, -1));

        private CoinMapTile AssertPlaced(TilePlacementRequest request)
        {
            var result = service.TryPlaceTile(request, out var tile);
            Assert.That(result.Status, Is.EqualTo(MapEditStatus.Ok), result.Message);
            AssertTile(tile, request);
            return tile;
        }

        private void AssertTile(CoinMapTile tile, TilePlacementRequest request)
        {
            Assert.That(tile, Is.Not.Null);
            Assert.That(tile.gameObject.scene, Is.EqualTo(scene));
            Assert.That(tile.Floor, Is.SameAs(floor));
            Assert.That(tile.Cell, Is.EqualTo(request.Cell));
            Assert.That(tile.QuarterTurns, Is.EqualTo(3));
            Assert.That(tile.Zone, Is.EqualTo(TileZone.Deployment));
            Assert.That(tile.DeploymentGroupId, Is.EqualTo(2));
            Assert.That(tile.transform.localPosition, Is.EqualTo(CoinGridMath.CellToLocal(request.Cell)));
            Assert.That(Quaternion.Angle(tile.transform.localRotation, Quaternion.Euler(0, 270, 0)), Is.LessThan(.1f));
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(tile.gameObject), Is.SameAs(prefab));
        }
    }
}
