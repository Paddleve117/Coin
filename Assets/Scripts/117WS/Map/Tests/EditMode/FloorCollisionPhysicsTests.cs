using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CoinFlick.Map.Tests
{
    public sealed class FloorCollisionPhysicsTests
    {
        private enum Surface { IndividualTiles, BakedMesh, SingleSlab }
        private const float Step = 0.02f, Thickness = 0.005f;
        // Representative test fixture: 25 mm diameter, 2 mm thick, 6 g. Not a production coin asset.
        private const float Radius = 0.0125f, HalfHeight = 0.001f;
        private const int Width = 13, Depth = 7;

        [UnityTest]
        public IEnumerator SameSettingsForTiledBakedAndSingleSlabWithRepresentativeCoin()
        {
            yield return new EnterPlayMode();
            var material = new PhysicsMaterial("Floor A/B zero friction")
            {
                dynamicFriction = 0, staticFriction = 0, bounciness = 0,
                frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum
            };
            try
            {
                foreach (bool triangles in new[] { false, true })
                foreach (float angle in new[] { 0f, 22f })
                foreach (float speed in new[] { 0.10f, 0.30f, 0.75f })
                foreach (Surface mode in Enum.GetValues(typeof(Surface)))
                {
                    var trial = SceneManager.CreateScene("Floor A/B", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                    var meshes = new List<Mesh>();
                    try
                    {
                        BuildBoard(trial, mode, triangles, false, material, meshes);
                        var direction = Quaternion.Euler(0, angle, 0) * Vector3.right;
                        var coin = MakeCoin(trial, new Vector3(-0.02f, HalfHeight + 0.0001f, 0.008f), material, meshes);
                        Run(trial.GetPhysicsScene(), coin, direction, speed, triangles, angle, mode);
                    }
                    finally
                    {
                        foreach (var mesh in meshes) Object.Destroy(mesh);
                        SceneManager.UnloadSceneAsync(trial);
                    }
                    yield return null;
                }

                var hole = SceneManager.CreateScene("Floor hole", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                var holeMeshes = new List<Mesh>();
                try
                {
                    BuildBoard(hole, Surface.BakedMesh, false, true, material, holeMeshes);
                    var coin = MakeCoin(hole, new Vector3(0.15f, 0.05f, 0), material, holeMeshes);
                    for (int i = 0; i < 20; i++) hole.GetPhysicsScene().Simulate(Step);
                    Assert.That(coin.position.y, Is.LessThan(-0.03f), "Coin must fall through the authored hole.");
                }
                finally
                {
                    foreach (var mesh in holeMeshes) Object.Destroy(mesh);
                    SceneManager.UnloadSceneAsync(hole);
                }
            }
            finally { Object.Destroy(material); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RepresentativeCoinsSlideOffBothSidesOfTheHouseRoof()
        {
            yield return new EnterPlayMode();
            var trial = SceneManager.CreateScene("House roof slide", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            var meshes = new List<Mesh>();
            try
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/117WS/Map/Props/MapProp_House.prefab");
                var house = Object.Instantiate(asset);
                SceneManager.MoveGameObjectToScene(house, trial);
                MakeBox(trial, Vector3.zero, new Vector3(1f, .03f, 1f), null);
                var physics = trial.GetPhysicsScene();
                Assert.That(physics.Raycast(new Vector3(.02f,.08f,.006f), Vector3.down, out var hit, .05f), Is.True);
                Assert.That(hit.collider, Is.SameAs(house.GetComponentInChildren<MeshCollider>()));
                Assert.That(Vector3.Angle(hit.normal, Vector3.up), Is.InRange(60f,67f));
                var left = MakeCoin(trial, new Vector3(-.023f,.073f,-.008f), null, meshes);
                var right = MakeCoin(trial, new Vector3(.023f,.073f,.008f), null, meshes);
                for (int i = 0; i < 65; i++) physics.Simulate(Step);
                Assert.That(left.position.y, Is.LessThan(.023f), $"Left coin stalled: {left.position}");
                Assert.That(right.position.y, Is.LessThan(.023f), $"Right coin stalled: {right.position}");
                Assert.That(left.position.z, Is.LessThan(-.015f));
                Assert.That(right.position.z, Is.GreaterThan(.015f));
            }
            finally
            {
                foreach (var mesh in meshes) Object.Destroy(mesh);
                SceneManager.UnloadSceneAsync(trial);
            }
            yield return new ExitPlayMode();
        }

        private static void Run(PhysicsScene physics, Rigidbody coin, Vector3 direction, float speed, bool triangles, float angle, Surface mode)
        {
            for (int i = 0; i < 5; i++) physics.Simulate(Step);
            coin.linearVelocity = direction * speed;
            int steps = Mathf.CeilToInt(0.15f / speed / Step);
            float highestUp = 0, lowestAlong = speed, lowestNormalY = 1, penetration = 0;
            int contacts = 0;
            void Observe(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly headers)
            {
                if (scene != physics) return;
                foreach (var header in headers)
                for (int i = 0; i < header.pairCount; i++)
                {
                    var pair = header.GetContactPair(i);
                    for (int j = 0; j < pair.contactCount; j++)
                    {
                        var point = pair.GetContactPoint(j);
                        contacts++;
                        lowestNormalY = Mathf.Min(lowestNormalY, Mathf.Abs(point.normal.y));
                        penetration = Mathf.Max(penetration, -point.separation);
                    }
                }
            }
            Physics.ContactEvent += Observe;
            try
            {
                for (int i = 0; i < steps; i++)
                {
                    physics.Simulate(Step);
                    highestUp = Mathf.Max(highestUp, coin.linearVelocity.y);
                    lowestAlong = Mathf.Min(lowestAlong, Vector3.Dot(coin.linearVelocity, direction));
                }
            }
            finally { Physics.ContactEvent -= Observe; }
            string label = $"{mode} {(triangles ? "half-cell" : "square")} angle={angle} speed={speed}";
            Debug.Log($"Floor A/B {label}: contacts={contacts}, min|normal.y|={lowestNormalY:F4}, maxPenetration={penetration:F5}, maxVy={highestUp:F4}, minForward={lowestAlong:F4}");
            if (mode != Surface.IndividualTiles)
            {
                Assert.That(contacts, Is.GreaterThan(0), label);
                Assert.That(lowestAlong, Is.GreaterThanOrEqualTo(-0.01f), "Unexpected reversal: " + label);
                Assert.That(coin.position.x, Is.GreaterThan(0.05f), "Coin did not cross seam: " + label);
                Assert.That(coin.position.y, Is.GreaterThan(-0.01f), "Tunneled onto floor underside: " + label);
            }
        }

        private static void BuildBoard(Scene scene, Surface mode, bool triangles, bool hole, PhysicsMaterial material, List<Mesh> meshes)
        {
            const float cell = CoinGridMath.CellSizeMeters;
            if (mode == Surface.SingleSlab)
            {
                MakeBox(scene, new Vector3((Width - 3) * cell / 2, 0, 0), new Vector3(Width * cell, Thickness, Depth * cell), material);
                return;
            }
            var coverage = new Dictionary<Vector2Int, int>();
            for (int x = -1; x < Width - 1; x++)
            for (int z = -Depth / 2; z <= Depth / 2; z++)
            {
                if (hole && x >= 2 && x <= 4 && Mathf.Abs(z) <= 1) continue;
                var key = new Vector2Int(x, z);
                coverage[key] = 15;
                if (mode != Surface.IndividualTiles) continue;
                if (!triangles) MakeBox(scene, CoinGridMath.CellToLocal(key), new Vector3(cell, Thickness, cell), material);
                else
                    foreach (int mask in new[] { 12, 3 })
                        MakeMesh(scene, Editor.CoinFloorCollisionMeshBuilder.Build(new Dictionary<Vector2Int, int> { [Vector2Int.zero] = mask }, Thickness),
                            CoinGridMath.CellToLocal(key), true, material, meshes);
            }
            if (mode == Surface.BakedMesh)
                MakeMesh(scene, Editor.CoinFloorCollisionMeshBuilder.Build(coverage, Thickness), Vector3.zero, false, material, meshes);
        }

        private static GameObject Create(Scene scene, string name, Vector3 position)
        {
            var obj = new GameObject(name);
            SceneManager.MoveGameObjectToScene(obj, scene);
            obj.transform.position = position;
            return obj;
        }

        private static void MakeBox(Scene scene, Vector3 position, Vector3 size, PhysicsMaterial material)
        {
            var box = Create(scene, "Slab", position).AddComponent<BoxCollider>();
            box.size = size;
            box.center = Vector3.down * (size.y * 0.5f);
            box.sharedMaterial = material;
        }

        private static MeshCollider MakeMesh(Scene scene, Mesh mesh, Vector3 position, bool convex, PhysicsMaterial material, List<Mesh> meshes)
        {
            meshes.Add(mesh);
            var collider = Create(scene, convex ? "Convex piece" : "Static floor", position).AddComponent<MeshCollider>();
            collider.convex = convex;
            collider.sharedMesh = mesh;
            collider.sharedMaterial = material;
            return collider;
        }

        private static Rigidbody MakeCoin(Scene scene, Vector3 position, PhysicsMaterial material, List<Mesh> meshes)
        {
            const int sides = 24;
            var vertices = new Vector3[sides * 2 + 2];
            var indices = new List<int>();
            vertices[sides * 2] = Vector3.up * HalfHeight;
            vertices[sides * 2 + 1] = Vector3.down * HalfHeight;
            for (int i = 0; i < sides; i++)
            {
                float a = -i * Mathf.PI * 2f / sides;
                var v = new Vector3(Mathf.Cos(a) * Radius, HalfHeight, Mathf.Sin(a) * Radius);
                vertices[i * 2] = v;
                vertices[i * 2 + 1] = new Vector3(v.x, -HalfHeight, v.z);
                int next = (i + 1) % sides * 2, here = i * 2;
                indices.AddRange(new[] { sides * 2, here, next, sides * 2 + 1, next + 1, here + 1,
                    next, here, here + 1, next, here + 1, next + 1 });
            }
            var mesh = new Mesh { vertices = vertices, triangles = indices.ToArray() };
            var collider = MakeMesh(scene, mesh, position, true, material, meshes);
            collider.providesContacts = true;
            var coin = collider.gameObject.AddComponent<Rigidbody>();
            coin.mass = 0.006f;
            coin.linearDamping = 0;
            coin.angularDamping = 0;
            coin.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            return coin;
        }
    }
}
