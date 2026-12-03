using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[assembly: InternalsVisibleTo("Coin.FlickPhysics.PlayModeTests")]

namespace Coin.FlickPhysics.Prototype
{
    internal sealed class SlideTrial : IDisposable
    {
        internal const float Radius = 0.13f;
        internal const float HalfThickness = 0.012f;
        internal const float Mass = 0.10f;
        internal const float Step = 0.02f;
        internal const float LaunchImpulse = 0.35f;
        internal const float TargetDistance = 0.48f;
        internal const float Coupling = 0.075f;
        internal const float MaxSideAcceleration = 4f;
        internal const float MinSpeed = 0.02f;
        internal const float MinSpin = 0.1f;
        internal const int SampleSteps = 150;

        private Scene scene;
        private readonly PhysicsScene physics;
        private readonly Mesh mesh;
        private readonly PhysicsMaterial coinMaterial;
        private readonly PhysicsMaterial tableMaterial;
        private readonly CoinFlickBody flick;

        internal BoxCollider Table { get; }
        internal Rigidbody Coin { get; }
        internal Rigidbody Target { get; }
        internal CoinFlickBody Flick => flick;
        internal TableContact Contact { get; }
        internal Vector3 Start { get; }
        internal Vector3 AppliedAcceleration { get; private set; }

        internal SlideTrial(float friction, float yaw, bool withTarget, float targetDistance = TargetDistance)
        {
            scene = SceneManager.CreateScene("Coin slide comparison " + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();

            var primitive = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mesh = Object.Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);
            Object.Destroy(primitive);
            var vertices = mesh.vertices;
            for (int index = 0; index < vertices.Length; index++)
                vertices[index] = Vector3.Scale(vertices[index], new Vector3(2 * Radius, HalfThickness, 2 * Radius));
            mesh.vertices = vertices;
            mesh.RecalculateBounds();

            // Average gives the requested coin/table friction and keeps coin/coin friction fixed.
            coinMaterial = new PhysicsMaterial { staticFriction = 0.25f, dynamicFriction = 0.25f, bounciness = 0.55f };
            float tableFriction = 2f * friction - coinMaterial.dynamicFriction;
            tableMaterial = new PhysicsMaterial
            {
                staticFriction = tableFriction, dynamicFriction = tableFriction,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };

            Table = NewObject("Table", new Vector3(0f, -0.10f, 0f), Quaternion.identity).AddComponent<BoxCollider>();
            Table.size = new Vector3(12f, 0.20f, 12f);
            Table.contactOffset = 0.001f;
            Table.sharedMaterial = tableMaterial;
            Coin = BuildCoin("Shot coin", 0f, yaw);
            Contact = Coin.gameObject.AddComponent<TableContact>();
            Contact.Table = Table;
            if (withTarget)
            {
                Target = BuildCoin("Target coin", targetDistance, 0f);
                Contact.Target = Target;
            }

            flick = Coin.gameObject.AddComponent<CoinFlickBody>();
            flick.SetPredictionGeometry(new Collider[] { Table },
                Target == null ? Array.Empty<Collider>() : Target.GetComponents<Collider>());
            for (int tick = 0; tick < 20; tick++)
                physics.Simulate(Step);
            Start = Coin.position;
        }

        internal void Launch(float offset)
        {
            if (!flick.TryQueueShot(AimPoint(offset), Vector3.up, Vector3.forward, 1f))
                throw new InvalidOperationException("Could not queue the comparison shot.");
        }

        internal Vector3 AimPoint(float offset) => Start + Vector3.right * offset;

        internal void Advance(bool coupled)
        {
            flick.Motion.Coupling = coupled ? Coupling : 0f;
            AppliedAcceleration = flick.ApplyFixedStep();
            physics.Simulate(Step);
        }

        private Rigidbody BuildCoin(string name, float z, float yaw)
        {
            var coin = NewObject(name, new Vector3(0f, HalfThickness + 0.0005f, z), Quaternion.Euler(0f, yaw, 0f));
            var collider = coin.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            collider.contactOffset = 0.001f;
            collider.sharedMaterial = coinMaterial;
            var body = coin.AddComponent<Rigidbody>();
            body.mass = Mass;
            body.linearDamping = 0.05f;
            body.angularDamping = 0.05f;
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            return body;
        }

        private GameObject NewObject(string name, Vector3 position, Quaternion rotation)
        {
            var instance = new GameObject(name);
            SceneManager.MoveGameObjectToScene(instance, scene);
            instance.transform.SetPositionAndRotation(position, rotation);
            return instance;
        }

        internal AsyncOperation Close()
        {
            if (!scene.IsValid())
                return null;

            var unload = SceneManager.UnloadSceneAsync(scene);
            scene = default;
            Object.Destroy(mesh);
            Object.Destroy(coinMaterial);
            Object.Destroy(tableMaterial);
            return unload;
        }

        public void Dispose() => Close();
    }
}
