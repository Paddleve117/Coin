using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Coin.FlickPhysics
{
    // Copies just the registered colliders and their bodies. No scripts or joints from the live scene run here.
    internal sealed class PredictionWorld : IDisposable
    {
        private readonly Scene scene;
        private readonly List<GameObject> objects = new();
        private readonly Dictionary<Rigidbody, Rigidbody> bodies = new();
        private readonly Dictionary<Collider, Collider> colliders = new();

        internal PredictionWorld(Scene scene) => this.scene = scene;

        internal Rigidbody Copy(Rigidbody source, Collider[] table, Collider[] obstacles,
            IReadOnlyCollection<Collider> supporting, CoinFlickSettings settings,
            out CoinFlickBody motion, out PredictionContact contact)
        {
            motion = null;
            contact = null;
            var baseScene = source.gameObject.scene.GetPhysicsScene();
            var tableCopies = new List<Collider>();
            var supportCopies = new List<Collider>();
            foreach (var collider in table)
            {
                if (!IsSolid(collider, baseScene) || collider.attachedRigidbody == source)
                    continue;
                if (!CopyCollider(collider))
                    return null;
                tableCopies.Add(colliders[collider]);
            }

            Rigidbody copy = CopyBody(source);
            int tableShapeCount = colliders.Count;
            foreach (var collider in source.GetComponentsInChildren<Collider>())
            {
                if (collider.attachedRigidbody == source && IsSolid(collider, baseScene) && !CopyCollider(collider))
                    return null;
            }
            if (colliders.Count == tableShapeCount)
                return null;

            foreach (var collider in supporting)
            {
                if (colliders.TryGetValue(collider, out var replica))
                    supportCopies.Add(replica);
            }

            var obstacleCopies = new Dictionary<Collider, Collider>();
            foreach (var collider in obstacles)
            {
                if (!IsSolid(collider, baseScene) || collider.attachedRigidbody == source || Array.IndexOf(table, collider) >= 0)
                    continue;
                if (!CopyCollider(collider))
                    return null;
                obstacleCopies[colliders[collider]] = collider;
            }

            foreach (var pair in bodies)
                CopyState(pair.Key, pair.Value);

            var sourceColliders = new List<Collider>(colliders.Keys);
            for (int a = 0; a < sourceColliders.Count; a++)
            for (int b = a + 1; b < sourceColliders.Count; b++)
            {
                var first = sourceColliders[a];
                var second = sourceColliders[b];
                if (Physics.GetIgnoreCollision(first, second))
                    Physics.IgnoreCollision(colliders[first], colliders[second]);
            }

            motion = copy.gameObject.AddComponent<CoinFlickBody>();
            motion.ConfigureReplica(settings, tableCopies.ToArray(), supportCopies);
            contact = copy.gameObject.AddComponent<PredictionContact>();
            contact.Obstacles = obstacleCopies;
            return copy;
        }

        // Rebuild resting contacts before the shot. Moving snapshots retain their initial velocities and pose.
        internal bool CanSettle
        {
            get
            {
                foreach (var body in bodies.Keys)
                {
                    if (!body.isKinematic && (body.linearVelocity.sqrMagnitude >= 1e-6f ||
                        body.angularVelocity.sqrMagnitude >= 1e-6f))
                        return false;
                }
                return true;
            }
        }

        private static bool IsSolid(Collider collider, PhysicsScene sourceScene) =>
            collider != null && collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy &&
            collider.gameObject.scene.GetPhysicsScene() == sourceScene;

        private Rigidbody CopyBody(Rigidbody source)
        {
            if (bodies.TryGetValue(source, out var body))
                return body;

            var root = NewObject(source.gameObject.layer);
            root.transform.SetPositionAndRotation(source.position, source.rotation);
            body = root.AddComponent<Rigidbody>();
            bodies.Add(source, body);
            return body;
        }

        private bool CopyCollider(Collider source)
        {
            if (colliders.ContainsKey(source))
                return true;

            Rigidbody sourceBody = source.attachedRigidbody;
            GameObject shape;
            if (sourceBody != null && source.gameObject == sourceBody.gameObject && source.transform.lossyScale == Vector3.one)
            {
                shape = CopyBody(sourceBody).gameObject;
            }
            else
            {
                shape = NewObject(source.gameObject.layer);
                shape.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                shape.transform.localScale = source.transform.lossyScale;
                if (sourceBody != null)
                {
                    var root = CopyBody(sourceBody).transform;
                    // A collider transform can be rendered at an interpolated pose.
                    Quaternion toPhysics = sourceBody.rotation * Quaternion.Inverse(sourceBody.transform.rotation);
                    shape.transform.SetPositionAndRotation(
                        sourceBody.position + toPhysics * (shape.transform.position - sourceBody.transform.position),
                        toPhysics * shape.transform.rotation);
                    shape.transform.SetParent(root, true);
                }
            }

            Collider replica;
            switch (source)
            {
                case BoxCollider box:
                    var otherBox = shape.AddComponent<BoxCollider>();
                    otherBox.center = box.center;
                    otherBox.size = box.size;
                    replica = otherBox;
                    break;
                case SphereCollider sphere:
                    var otherSphere = shape.AddComponent<SphereCollider>();
                    otherSphere.center = sphere.center;
                    otherSphere.radius = sphere.radius;
                    replica = otherSphere;
                    break;
                case CapsuleCollider capsule:
                    var otherCapsule = shape.AddComponent<CapsuleCollider>();
                    otherCapsule.center = capsule.center;
                    otherCapsule.radius = capsule.radius;
                    otherCapsule.height = capsule.height;
                    otherCapsule.direction = capsule.direction;
                    replica = otherCapsule;
                    break;
                case MeshCollider mesh:
                    var otherMesh = shape.AddComponent<MeshCollider>();
                    otherMesh.convex = mesh.convex;
                    otherMesh.cookingOptions = mesh.cookingOptions;
                    otherMesh.sharedMesh = mesh.sharedMesh;
                    replica = otherMesh;
                    break;
                default:
                    return false;
            }

            replica.contactOffset = source.contactOffset;
            replica.sharedMaterial = source.sharedMaterial;
            replica.includeLayers = source.includeLayers;
            replica.excludeLayers = source.excludeLayers;
            replica.layerOverridePriority = source.layerOverridePriority;
            colliders.Add(source, replica);
            return true;
        }

        private static void CopyState(Rigidbody source, Rigidbody copy)
        {
            copy.isKinematic = source.isKinematic;
            copy.useGravity = source.useGravity;
            copy.detectCollisions = source.detectCollisions;
            copy.mass = source.mass;
            copy.constraints = source.constraints;
            copy.centerOfMass = source.centerOfMass;
            copy.inertiaTensor = source.inertiaTensor;
            copy.inertiaTensorRotation = source.inertiaTensorRotation;
            copy.linearDamping = source.linearDamping;
            copy.angularDamping = source.angularDamping;
            copy.sleepThreshold = source.sleepThreshold;
            copy.maxAngularVelocity = source.maxAngularVelocity;
            copy.maxLinearVelocity = source.maxLinearVelocity;
            copy.maxDepenetrationVelocity = source.maxDepenetrationVelocity;
            copy.solverIterations = source.solverIterations;
            copy.solverVelocityIterations = source.solverVelocityIterations;
            copy.collisionDetectionMode = source.collisionDetectionMode;
            copy.includeLayers = source.includeLayers;
            copy.excludeLayers = source.excludeLayers;

            if (copy.isKinematic)
                return;

            copy.linearVelocity = source.linearVelocity;
            copy.angularVelocity = source.angularVelocity;
            if (source.IsSleeping())
                copy.Sleep();
        }

        private GameObject NewObject(int layer)
        {
            var instance = new GameObject("Prediction physics") { layer = layer };
            SceneManager.MoveGameObjectToScene(instance, scene);
            objects.Add(instance);
            return instance;
        }

        public void Dispose()
        {
            foreach (var instance in objects)
            {
                instance.SetActive(false);
                Object.Destroy(instance);
            }
        }
    }
}
