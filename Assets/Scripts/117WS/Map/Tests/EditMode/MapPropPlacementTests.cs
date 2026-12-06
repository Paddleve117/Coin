using System;
using CoinFlick.Map.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CoinFlick.Map.Tests
{
    public sealed class MapPropPlacementTests
    {
        private const string TestFolder = "Assets/Scripts/117WS/Map/Tests/EditMode";
        private const string FixtureName = "MapPropPlacementFixture";
        private static readonly Pose FreePose = new Pose(new Vector3(.017f, .072f, -.033f), Quaternion.Euler(12f, 37f, -8f));

        private readonly CoinMapPropEditService service = new CoinMapPropEditService();
        private Scene scene;
        private CoinMapFloor floor;
        private GameObject prefab;
        private string scenePath;
        private string prefabPath;

        [SetUp]
        public void SetUp()
        {
            scenePath = AssetDatabase.GenerateUniqueAssetPath(TestFolder + "/TemporaryMapPropScene.unity");
            Assert.That(AssetDatabase.CopyAsset("Assets/Scripts/117WS/Map/Samples/MapSandbox.unity", scenePath), Is.True);
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            foreach (var original in scene.GetRootGameObjects()) Object.DestroyImmediate(original);
            var map = new GameObject(FixtureName, typeof(CoinMapRoot));
            SceneManager.MoveGameObjectToScene(map, scene);
            floor = AddFloor(map.transform, 0);
            floor.transform.SetLocalPositionAndRotation(new Vector3(1f, .8f, 2f), Quaternion.Euler(0, 58f, 0));

            prefabPath = AssetDatabase.GenerateUniqueAssetPath(TestFolder + "/TemporaryHouse.prefab");
            var source = new GameObject("Test house", typeof(CoinMapProp), typeof(BoxCollider));
            try
            {
                source.transform.localScale = new Vector3(.9f, 1.2f, 1.1f);
                prefab = PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
                Assert.That(prefab, Is.Not.Null);
            }
            finally { Object.DestroyImmediate(source); }
            Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
        }

        [TearDown]
        public void TearDown()
        {
            if (scene.IsValid() && scene.isLoaded)
            {
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var transform in go.GetComponentsInChildren<Transform>(true))
                        Undo.ClearUndo(transform.gameObject);
                EditorSceneManager.CloseScene(scene, true);
            }
            if (!string.IsNullOrEmpty(scenePath)) AssetDatabase.DeleteAsset(scenePath);
            if (!string.IsNullOrEmpty(prefabPath)) AssetDatabase.DeleteAsset(prefabPath);
        }

        [Test]
        public void PreviewDoesNotCreateAnOrganizerOrDirtyTheScene()
        {
            var surface = floor.transform.TransformPoint(new Vector3(.017f, 0f, -.033f));
            var ray = new Ray(surface + Vector3.up, Vector3.down);
            Assert.That(service.TryProject(floor, ray, out var world), Is.True);
            Assert.That(Vector3.Distance(world, surface), Is.LessThan(1e-5f));
            Assert.That(service.EvaluatePlacement(floor, prefab, AtFloorPose(FreePose)).Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(scene.isDirty, Is.False);
            Assert.That(floor.transform.childCount, Is.Zero);
        }

        [Test]
        public void PlacementAndOrganizerAreOneUndoAndRedoRestoresPrefabAndPose()
        {
            var pose = AtFloorPose(FreePose);
            var placed = Place(floor, pose);
            AssertPlaced(placed, floor, pose);
            Assert.That(floor.transform.childCount, Is.EqualTo(1));
            var organizer = placed.transform.parent;
            Assert.That(organizer.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(organizer.localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(organizer.localScale, Is.EqualTo(Vector3.one));

            Undo.PerformUndo();
            Assert.That(floor.transform.childCount, Is.Zero);
            Undo.PerformRedo();
            Assert.That(floor.transform.childCount, Is.EqualTo(1));
            var restored = floor.transform.Find("MapProps").GetChild(0).GetComponent<CoinMapProp>();
            AssertPlaced(restored, floor, pose);
        }

        [Test]
        public void PropDropPreviewsWithoutWritingAndCommitsWithFreeRotationAndHeight()
        {
            var point = floor.transform.TransformPoint(new Vector3(.013f, 0, -.017f));
            var ray = new Ray(point + Vector3.up, Vector3.down);
            var angles = new Vector3(12, 37, -8);
            GameObject selected = null;
            var preview = CoinMapSceneTool.ResolvePropDrop(service, floor, prefab, ray, .021f, angles, false, x => selected = x);
            Assert.That(preview.Status, Is.EqualTo(MapEditStatus.Ok), preview.Message);
            Assert.That(floor.transform.Find("MapProps"), Is.Null);
            Assert.That(selected, Is.Null);
            var committed = CoinMapSceneTool.ResolvePropDrop(service, floor, prefab, ray, .021f, angles, true, x => selected = x);
            Assert.That(committed.Status, Is.EqualTo(MapEditStatus.Ok), committed.Message);
            Assert.That(selected, Is.SameAs(prefab));
            var prop = floor.transform.Find("MapProps").GetChild(0);
            Assert.That(Vector3.Distance(prop.position, point + Vector3.up * .021f), Is.LessThan(.00002f));
            Assert.That(Quaternion.Angle(prop.rotation, floor.transform.rotation * Quaternion.Euler(angles)), Is.LessThan(.02f));
        }

        [TestCase("PushBlock", .021f, .014f, .021f)]
        [TestCase("Crate", .016f, .016f, .0195555f)]
        [TestCase("TimedMine", .010f, .010f, .013859f, .002f)]
        public void BuiltInPropGeometryIsCompactAndKeepsItsFloorPivot(string name, float colliderWidth, float colliderDepth, float visualWidth, float colliderClearance = 0f)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Scripts/117WS/Map/Props/MapProp_{name}.prefab");
            Assert.That(asset, Is.Not.Null);
            Assert.That(asset.transform.localScale, Is.EqualTo(Vector3.one));
            var colliders = asset.GetComponents<BoxCollider>();
            Assert.That(System.Linq.Enumerable.Max(colliders, c => c.size.x), Is.EqualTo(colliderWidth).Within(.00001f));
            Assert.That(System.Linq.Enumerable.Max(colliders, c => c.size.z), Is.EqualTo(colliderDepth).Within(.00001f));
            Assert.That(System.Linq.Enumerable.Min(colliders, c => c.center.y - c.size.y * .5f), Is.EqualTo(colliderClearance).Within(.00001f));
            Assert.That(System.Linq.Enumerable.Max(asset.GetComponentsInChildren<Renderer>(true), r => r.transform.localScale.x),
                Is.EqualTo(visualWidth).Within(.00001f), "Visual geometry must shrink with collision.");
        }

        [Test]
        public void HouseUsesOneSquareSectionWallAndAnExactSteepConvexRoof()
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/117WS/Map/Props/MapProp_House.prefab");
            Assert.That(asset.GetComponentsInChildren<Collider>().Length, Is.EqualTo(2));
            Assert.That(asset.GetComponents<BoxCollider>().Length, Is.EqualTo(1));
            var wall = asset.GetComponent<BoxCollider>();
            Assert.That(wall.size, Is.EqualTo(new Vector3(.10f, .025f, .025f)));
            Assert.That(wall.center.y, Is.EqualTo(.0125f));
            var roof = asset.GetComponentInChildren<MeshCollider>();
            Assert.That(roof, Is.Not.Null);
            Assert.That(roof.convex, Is.True);
            Assert.That(roof.sharedMesh, Is.SameAs(roof.GetComponent<MeshFilter>().sharedMesh));
            var bounds = roof.sharedMesh.bounds;
            Assert.That(bounds.size, Is.EqualTo(new Vector3(.10f, .025f, .025f)));
            Assert.That(bounds.min.y, Is.EqualTo(.025f).Within(.00001f));
            foreach (var vertex in roof.sharedMesh.vertices)
                if (vertex.y > .049f) Assert.That(vertex.z, Is.EqualTo(0f).Within(.00001f), "No flat ridge");
            Assert.That(asset.GetComponent<Rigidbody>(), Is.Null);
        }

        [Test]
        public void FenceIsADestructiblePropWithTheSpecifiedFootprint()
        {
            var fence = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/117WS/Map/Props/MapProp_WoodFence.prefab");
            Assert.That(fence, Is.Not.Null);
            var prop = fence.GetComponent<CoinMapProp>();
            Assert.That(prop.Destructible && !prop.Movable, Is.True);
            Assert.That(fence.GetComponent<CoinMapImpactDamage>(), Is.Not.Null);
            var block = fence.GetComponent<BoxCollider>();
            Assert.That(block.size.x, Is.EqualTo(.05f));
            Assert.That(block.size.z, Is.EqualTo(.005f));
            var result = service.TryPlace(floor, fence, AtFloorPose(FreePose), out var placed);
            Assert.That(result.Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(placed.transform.parent.name, Is.EqualTo("MapProps"));
        }

        [Test]
        public void NativeRoutingDropsPropsFromTileModeAndTilesFromPropMode()
        {
            const string dir = "Assets/Scripts/117WS/Map/";
            var propAsset = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "Props/MapProp_PushBlock.prefab");
            var tileAsset = AssetDatabase.LoadAssetAtPath<GameObject>(dir + "Tiles/CoinTile_Sandbox.prefab");
            GameObject selection = null;
            int selections = 0;
            using var tool = new CoinMapSceneTool((_, _) => { }, asset => { selection = asset; selections++; });
            tool.Configure(floor, tileAsset, 1, MapToolMode.SelectMove, true);
            var point = floor.transform.TransformPoint(new Vector3(.017f, 0f, -.013f));
            var propRay = new Ray(point + Vector3.up, Vector3.down);
            Assert.That(tool.RoutePrefabDrop(propAsset, propRay, false), Is.EqualTo(DragAndDropVisualMode.Copy));
            Assert.That(floor.transform.Find("MapProps"), Is.Null);
            Assert.That(selections, Is.Zero);
            Assert.That(tool.RoutePrefabDrop(propAsset, propRay, true), Is.EqualTo(DragAndDropVisualMode.Copy));
            Assert.That(selection, Is.SameAs(propAsset));
            var placed = floor.transform.Find("MapProps").GetChild(0).GetComponent<CoinMapProp>();
            Assert.That(Vector3.Distance(placed.transform.position, point), Is.LessThan(.00002f));
            Assert.That(floor.GetCellState(Vector2Int.zero, out _), Is.EqualTo(CellState.Empty));

            var tileRay = new Ray(floor.transform.position + Vector3.up, Vector3.down);
            Assert.That(tool.RoutePrefabDrop(tileAsset, tileRay, true), Is.EqualTo(DragAndDropVisualMode.Copy));
            Assert.That(selection, Is.SameAs(tileAsset));
            Assert.That(floor.GetCellState(Vector2Int.zero, out var tile), Is.EqualTo(CellState.Occupied));
            Assert.That(tile.QuarterTurns, Is.EqualTo(1));
            Assert.That(tool.RoutePrefabDrop(tileAsset, tileRay, true), Is.EqualTo(DragAndDropVisualMode.Rejected));
            Assert.That(tool.RoutePrefabDrop(floor.gameObject, tileRay, true), Is.EqualTo(DragAndDropVisualMode.None));
            Assert.That(selections, Is.EqualTo(2));
        }

        [TestCase("Triangle_Base")]
        [TestCase("Triangle_Safe")]
        [TestCase("Triangle_Red")]
        [TestCase("Triangle_Dep")]
        public void TrianglePrefabsHaveAnExplicitUrpSurface(string name)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Scripts/117WS/Map/Tiles/{name}.prefab");
            Assert.That(asset, Is.Not.Null);
            var surface = asset.GetComponentInChildren<MeshRenderer>().sharedMaterial;
            Assert.That(surface, Is.Not.Null, "Do not rely on the editor's default material.");
            Assert.That(surface.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
        }

        [Test]
        public void DroppedPropUsesLatestWheelYawWithoutMovingItsAnchor()
        {
            using var tool = new CoinMapSceneTool((_, _) => { }, null);
            var initial = new Vector3(11f, 37f, -6f);
            tool.ConfigureProps(floor, prefab, .021f, initial, MapToolMode.Place, true);
            var point = floor.transform.TransformPoint(new Vector3(.017f, 0f, -.013f));
            var ray = new Ray(point + Vector3.up, Vector3.down);
            var wheel = new Event { type = EventType.ScrollWheel, delta = new Vector2(0f, -3f) };
            Assert.That(tool.HandlePlacementScroll(wheel, true), Is.True);
            Assert.That(tool.RoutePrefabDrop(prefab, ray, true), Is.EqualTo(DragAndDropVisualMode.Copy));
            var placed = floor.transform.Find("MapProps").GetChild(0);
            Assert.That(Vector3.Distance(placed.position, point + Vector3.up * .021f), Is.LessThan(.00002f));
            Assert.That(Quaternion.Angle(placed.rotation, floor.transform.rotation * Quaternion.Euler(11f, 52f, -6f)), Is.LessThan(.02f));
        }

        [Test]
        public void ProjectionRejectsParallelOrBehindRays()
        {
            var above = floor.transform.position + Vector3.up;
            Assert.That(service.TryProject(floor, new Ray(above, Vector3.right), out _), Is.False);
            Assert.That(service.TryProject(floor, new Ray(above, Vector3.up), out _), Is.False);
        }

        [Test]
        public void PlacementAllowsExactOverlapWithTilesAndPropsWithoutTakingCells()
        {
            var tileObject = new GameObject("Tile", typeof(CoinMapTile));
            SceneManager.MoveGameObjectToScene(tileObject, scene);
            tileObject.transform.SetParent(floor.transform, false);
            var tile = tileObject.GetComponent<CoinMapTile>();
            var pose = new Pose(floor.transform.position, Quaternion.identity);
            var first = Place(floor, pose);
            var second = Place(floor, pose);

            Assert.That(second.transform.parent, Is.SameAs(first.transform.parent));
            Assert.That(service.EnumerateProps(floor), Is.EquivalentTo(new[] { first, second }));
            Assert.That(floor.GetCellState(Vector2Int.zero, out var occupant), Is.EqualTo(CellState.Occupied));
            Assert.That(occupant, Is.SameAs(tile));
            Assert.That(tile.transform.localPosition, Is.EqualTo(Vector3.zero));
            AssertPose(second, pose);
        }

        [Test]
        public void CommitRejectsSceneObjectsInvalidPosesAndDuplicateOrganizers()
        {
            Assert.That(service.TryPlace(floor, floor.gameObject, AtFloorPose(FreePose), out var rejected).Status,
                Is.EqualTo(MapEditStatus.InvalidPrefab));
            Assert.That(rejected, Is.Null);
            Assert.That(service.TryPlace(floor, prefab, new Pose(Vector3.one, default), out rejected).Status,
                Is.EqualTo(MapEditStatus.InvalidTransform));
            Assert.That(rejected, Is.Null);
            Assert.That(service.TryPlace(floor, prefab, new Pose(new Vector3(float.NaN, 0, 0), Quaternion.identity),
                out rejected).Status, Is.EqualTo(MapEditStatus.InvalidTransform));
            Assert.That(rejected, Is.Null);
            Assert.That(scene.isDirty, Is.False);
            Assert.That(floor.transform.childCount, Is.Zero);

            var pose = AtFloorPose(FreePose);
            Assert.That(service.EvaluatePlacement(floor, prefab, pose).Status, Is.EqualTo(MapEditStatus.Ok));
            var placed = Place(floor, pose);
            var conflictingOrganizer = new GameObject("MapProps");
            SceneManager.MoveGameObjectToScene(conflictingOrganizer, scene);
            conflictingOrganizer.transform.SetParent(floor.transform, false);
            Assert.That(service.TryPlace(floor, prefab, pose, out rejected).Status, Is.EqualTo(MapEditStatus.InvalidHierarchy));
            Assert.That(rejected, Is.Null);
            Assert.That(conflictingOrganizer.transform.childCount, Is.Zero);
            Assert.That(placed.transform.parent.childCount, Is.EqualTo(1));
            Assert.That(service.EnumerateProps(floor), Is.Empty);
        }

        [Test]
        public void GroupMoveUsesOneUndoAndPreservesOffsetAndRotation()
        {
            var start = AtFloorPose(FreePose);
            var otherStart = AtFloorPose(new Pose(new Vector3(-.145f, .019f, .21f), Quaternion.Euler(-19, 71, 32)));
            var a = Place(floor, start);
            var b = Place(floor, otherStart);
            var selected = new[] { a, b };
            var delta = new Vector3(.017f, -.083f, .139f);
            var end = new Pose(start.position + delta, start.rotation);
            var otherEnd = new Pose(otherStart.position + delta, otherStart.rotation);
            Assert.That(service.EvaluateMove(floor, selected, delta).Status, Is.EqualTo(MapEditStatus.Ok));
            AssertPose(a, start);
            AssertPose(b, otherStart);
            Assert.That(service.TryMove(floor, selected, delta).Status, Is.EqualTo(MapEditStatus.Ok));
            AssertPlaced(a, floor, end);
            AssertPlaced(b, floor, otherEnd);
            Undo.PerformUndo();
            AssertPlaced(a, floor, start);
            AssertPlaced(b, floor, otherStart);
            Undo.PerformRedo();
            AssertPlaced(a, floor, end);
            AssertPlaced(b, floor, otherEnd);
        }

        [Test]
        public void MoveRejectsOtherFloorsDuplicateMembersAndNonFiniteDeltasBeforeChangingAnything()
        {
            var pose = AtFloorPose(FreePose);
            var mine = Place(floor, pose);
            var otherFloor = AddFloor(floor.transform.parent, 1);
            var foreign = Place(otherFloor, pose);
            Assert.That(service.EnumerateProps(floor), Is.EqualTo(new[] { mine }));
            Assert.That(service.EnumerateProps(otherFloor), Is.EqualTo(new[] { foreign }));
            Assert.That(service.TryMove(floor, new[] { mine, foreign }, Vector3.up).Status, Is.EqualTo(MapEditStatus.InvalidHierarchy));
            Assert.That(service.TryMove(floor, new[] { mine, mine }, Vector3.up).Status, Is.EqualTo(MapEditStatus.InvalidHierarchy));
            Assert.That(service.TryMove(floor, new[] { mine }, new Vector3(0, 0, float.PositiveInfinity)).Status,
                Is.EqualTo(MapEditStatus.InvalidTransform));
            Assert.That(service.TryMove(floor, new[] { mine }, Vector3.zero).Status, Is.EqualTo(MapEditStatus.NoChange));
            AssertPose(mine, pose);
            AssertPose(foreign, pose);
            Undo.PerformUndo();
            Assert.That(service.EnumerateProps(otherFloor), Is.Empty);
            AssertPose(mine, pose);
        }

        [Test]
        public void SaveAndReopenPreservesMovedPrefabAndFullPose()
        {
            var pose = AtFloorPose(FreePose);
            var placed = Place(floor, pose);
            var delta = new Vector3(.009f, .038f, -.017f);
            Assert.That(service.TryMove(floor, new[] { placed }, delta).Status, Is.EqualTo(MapEditStatus.Ok));
            Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
            Assert.That(EditorSceneManager.CloseScene(scene, true), Is.True);
            scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            floor = Array.Find(scene.GetRootGameObjects(), go => go.name == FixtureName).GetComponentInChildren<CoinMapFloor>();
            var restored = floor.transform.Find("MapProps").GetChild(0).GetComponent<CoinMapProp>();
            AssertPlaced(restored, floor, new Pose(pose.position + delta, pose.rotation));
        }

        private CoinMapFloor AddFloor(Transform map, int index)
        {
            var go = new GameObject("Floor " + index, typeof(CoinMapFloor));
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.SetParent(map, false);
            var result = go.GetComponent<CoinMapFloor>();
            using var data = new SerializedObject(result);
            data.FindProperty("_floorIndex").intValue = index;
            data.ApplyModifiedPropertiesWithoutUndo();
            return result;
        }

        private Pose AtFloorPose(Pose localPose) => new Pose(floor.transform.TransformPoint(localPose.position),
            floor.transform.rotation * localPose.rotation);

        private CoinMapProp Place(CoinMapFloor target, Pose pose)
        {
            var result = service.TryPlace(target, prefab, pose, out var prop);
            Assert.That(result.Status, Is.EqualTo(MapEditStatus.Ok), result.Message);
            return prop;
        }

        private void AssertPlaced(CoinMapProp prop, CoinMapFloor target, Pose pose)
        {
            Assert.That(prop, Is.Not.Null);
            Assert.That(prop.gameObject.scene, Is.EqualTo(scene));
            Assert.That(prop.transform.parent.name, Is.EqualTo("MapProps"));
            Assert.That(prop.transform.parent.parent, Is.SameAs(target.transform));
            Assert.That(prop.transform.localScale, Is.EqualTo(prefab.transform.localScale));
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(prop.gameObject), Is.SameAs(prefab));
            AssertPose(prop, pose);
        }

        private static void AssertPose(CoinMapProp prop, Pose pose)
        {
            Assert.That(Vector3.Distance(prop.transform.position, pose.position), Is.LessThan(1e-5f));
            Assert.That(Quaternion.Angle(prop.transform.rotation, pose.rotation), Is.LessThan(.1f));
        }
    }
}
