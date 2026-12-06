using System;
using System.Linq;
using NUnit.Framework;
using CoinFlick.Map.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CoinFlick.Map.Tests
{
    public sealed class FloorCollisionBakeTests
    {
        private const string Seed = "Assets/Scripts/117WS/Map/Samples/MapSandbox.unity";
        private string path, folder;
        private Scene scene;
        private CoinMapFloor floor;

        [SetUp]
        public void SetUp()
        {
            string suffix = "FloorBakeTest_" + Guid.NewGuid().ToString("N");
            path = "Assets/Scripts/117WS/Map/Tests/" + suffix + ".unity";
            Assert.That(AssetDatabase.CopyAsset(Seed, path), Is.True);
            folder = "Assets/Scripts/117WS/Map/Generated/Collision/" + AssetDatabase.AssetPathToGUID(path);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            var root = new GameObject(suffix);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<CoinMapRoot>();
            var child = new GameObject("Test floor");
            child.transform.SetParent(root.transform, false);
            floor = child.AddComponent<CoinMapFloor>();
            Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
        }

        [TearDown]
        public void TearDown()
        {
            if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            if (!string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            if (!string.IsNullOrEmpty(path)) AssetDatabase.DeleteAsset(path);
        }

        [Test]
        public void BakeAndClearRestoreOnlyParticipatingSourcesThroughUndoRedo()
        {
            var box = Tile(Vector2Int.zero);
            var second = Tile(Vector2Int.right);
            var trigger = box.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            var disabled = box.gameObject.AddComponent<BoxCollider>();
            disabled.enabled = false;
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out var message), Is.True, message);
            var output = floor.GetComponentInChildren<MeshCollider>();
            Assert.That(output, Is.Not.Null);
            Assert.That(output.enabled && !output.convex && output.attachedRigidbody == null, Is.True);
            Assert.That(box.enabled || second.enabled, Is.False);
            Assert.That(trigger.enabled && !disabled.enabled, Is.True);
            Undo.PerformUndo();
            Assert.That(floor.GetComponentInChildren<MeshCollider>(), Is.Null);
            Assert.That(box.enabled && second.enabled, Is.True);
            Undo.PerformRedo();
            Assert.That(floor.GetComponentsInChildren<MeshCollider>().Single().enabled, Is.True);
            Assert.That(box.enabled || second.enabled, Is.False);
            Assert.That(CoinFloorCollisionBakeService.Clear(floor, out message), Is.True, message);
            Assert.That(floor.GetComponentInChildren<MeshCollider>(), Is.Null);
            Assert.That(box.enabled && second.enabled && trigger.enabled && !disabled.enabled, Is.True);
            Undo.PerformUndo();
            Assert.That(floor.GetComponentsInChildren<MeshCollider>().Single().enabled, Is.True);
            Assert.That(box.enabled || second.enabled, Is.False);
        }

        [Test]
        public void InvalidBakeDoesNotDisableSourcesOrGenerateCollision()
        {
            var box = Tile(Vector2Int.zero);
            var other = Tile(Vector2Int.right);
            other.center += Vector3.right * 0.01f;
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out var message), Is.False);
            Assert.That(message, Does.Contain(other.name));
            Assert.That(box.enabled && other.enabled, Is.True);
            Assert.That(floor.GetComponentInChildren<MeshCollider>(), Is.Null);
            Assert.That(AssetDatabase.IsValidFolder(folder), Is.False);
        }

        [Test]
        public void StaleBakeFallsBackAndNextBakeUsesNewSourceSet()
        {
            var box = Tile(Vector2Int.zero);
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out var message), Is.True, message);
            var bake = floor.GetComponent<CoinFloorCollisionBake>();
            Mesh before = bake.Mesh;
            var added = Tile(Vector2Int.right);
            Assert.That(CoinFloorCollisionBakeService.GetStatus(floor, out _), Is.EqualTo(CoinFloorCollisionBakeStatus.Stale));
            Assert.That(CoinFloorCollisionBakeService.RestoreIfStale(bake, out _), Is.True);
            Assert.That(!bake.Output.enabled && box.enabled && added.enabled, Is.True);
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out message), Is.True, message);
            Assert.That(bake.Output.enabled && !box.enabled && !added.enabled, Is.True);
            Assert.That(bake.Mesh, Is.Not.SameAs(before));
            Assert.That(AssetDatabase.Contains(before), Is.True, "Rebake must not overwrite the previous asset.");
        }

        [Test]
        public void SavedBakeReopensWithPersistentMeshAndIdenticalSignature()
        {
            Tile(Vector2Int.zero);
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out var message), Is.True, message);
            var bake = floor.GetComponent<CoinFloorCollisionBake>();
            var signature = bake.SourceSignature;
            var meshPath = AssetDatabase.GetAssetPath(bake.Mesh);
            string rootName = floor.transform.parent.name;
            Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
            EditorSceneManager.CloseScene(scene, true);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            floor = scene.GetRootGameObjects().Single(go => go.name == rootName).GetComponentInChildren<CoinMapFloor>();
            bake = floor.GetComponent<CoinFloorCollisionBake>();
            Assert.That(CoinFloorCollisionBakeService.GetStatus(floor, out _), Is.EqualTo(CoinFloorCollisionBakeStatus.BakedStaticMesh));
            Assert.That(bake.SourceSignature, Is.EqualTo(signature));
            Assert.That(AssetDatabase.GetAssetPath(bake.Output.sharedMesh), Is.EqualTo(meshPath));
            Assert.That(floor.GetComponentInChildren<BoxCollider>().enabled, Is.False);
        }

        [Test]
        public void EmptyFloorIsSuccessfulWithoutCreatingOutput()
        {
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out var message), Is.True, message);
            Assert.That(message, Does.Contain("No Geometry"));
            Assert.That(floor.GetComponentInChildren<MeshCollider>(), Is.Null);
        }

        [Test]
        public void SceneSaveRestoresSourcesAfterDirectInspectorLikeEdit()
        {
            var box = Tile(Vector2Int.zero);
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out var message), Is.True, message);
            var bake = floor.GetComponent<CoinFloorCollisionBake>();
            using var tile = new SerializedObject(box.GetComponent<CoinMapTile>());
            tile.FindProperty("_zone").enumValueIndex = (int)TileZone.Red;
            tile.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(CoinFloorCollisionBakeService.GetStatus(floor, out _), Is.EqualTo(CoinFloorCollisionBakeStatus.BakedStaticMesh));
            box.size += Vector3.up * 0.01f;
            Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
            Assert.That(bake.IsStale, Is.True);
            Assert.That(!bake.Output.enabled && box.enabled, Is.True);
        }

        [Test]
        public void ComplementaryTrianglePrefabsBakeTogetherWithoutChangingPrefabAssets()
        {
            const string tiles = "Assets/Scripts/117WS/Map/Tiles/";
            var red = AssetDatabase.LoadAssetAtPath<GameObject>(tiles + "Triangle_Red.prefab");
            var safe = AssetDatabase.LoadAssetAtPath<GameObject>(tiles + "Triangle_Safe.prefab");
            Assert.That(red, Is.Not.Null);
            Assert.That(safe, Is.Not.Null);
            var first = (GameObject)PrefabUtility.InstantiatePrefab(red, floor.transform);
            var second = (GameObject)PrefabUtility.InstantiatePrefab(safe, floor.transform);
            second.transform.localRotation = CoinGridMath.QuarterTurnsToLocalRotation(2);
            using var serialized = new SerializedObject(second.GetComponent<CoinMapTile>());
            serialized.FindProperty("_quarterTurns").intValue = 2;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(CoinFloorCollisionBakeService.Bake(floor, out var message), Is.True, message);
            var bake = floor.GetComponent<CoinFloorCollisionBake>();
            Assert.That(bake.Output.convex, Is.False);
            Assert.That(bake.Mesh.bounds.size, Is.EqualTo(new Vector3(0.05f, 0.005f, 0.05f)));
            Assert.That(first.GetComponentInChildren<MeshCollider>().enabled, Is.False);
            Assert.That(second.GetComponentInChildren<MeshCollider>().enabled, Is.False);
            Assert.That(red.GetComponentInChildren<MeshCollider>().enabled, Is.True);
            Assert.That(safe.GetComponentInChildren<MeshCollider>().enabled, Is.True);
        }

        private BoxCollider Tile(Vector2Int cell)
        {
            var obj = new GameObject("Test tile " + cell);
            obj.transform.SetParent(floor.transform, false);
            obj.transform.localPosition = CoinGridMath.CellToLocal(cell);
            using var serialized = new SerializedObject(obj.AddComponent<CoinMapTile>());
            serialized.FindProperty("_cell").vector2IntValue = cell;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var box = obj.AddComponent<BoxCollider>();
            box.size = new Vector3(0.05f, 0.005f, 0.05f);
            box.center = new Vector3(0, -0.0025f, 0);
            return box;
        }
    }
}
