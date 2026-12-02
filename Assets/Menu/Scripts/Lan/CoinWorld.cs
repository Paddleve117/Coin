using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Coin.Menu.Lan
{
    [Serializable]
    internal struct CoinBody
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 velocity;
        public Vector3 spin;
        public bool asleep;
    }

    [Serializable]
    internal struct CoinContact
    {
        public int phase;
        public Vector3 point;
        public Vector3 normal;
        public Vector3 impulse;
    }

    [Serializable]
    internal sealed class CoinFrame
    {
        public int tick;
        public CoinBody left;
        public CoinBody right;
        public CoinContact contact;
        public int leftShot;
        public int rightShot;
        public string hash;

        internal string CalculateHash()
        {
            using var stream = new MemoryStream(160);
            using var writer = new BinaryWriter(stream);
            writer.Write(1);
            writer.Write(tick);
            writer.Write(leftShot);
            writer.Write(rightShot);
            Write(writer, left);
            Write(writer, right);
            writer.Write(contact.phase);
            Write(writer, contact.point);
            Write(writer, contact.normal);
            Write(writer, contact.impulse);
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(stream.GetBuffer(), 0, (int)stream.Length));
        }

        private static void Write(BinaryWriter writer, CoinBody body)
        {
            Write(writer, body.position);
            Write(writer, body.velocity);
            Write(writer, body.spin);
            var q = body.rotation;
            if (q.w < 0 || (q.w == 0 && (q.x < 0 || (q.x == 0 && (q.y < 0 || (q.y == 0 && q.z < 0))))))
                q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            Write(writer, new Vector3(q.x, q.y, q.z));
            Write(writer, q.w);
            writer.Write(body.asleep);
        }

        private static void Write(BinaryWriter writer, Vector3 value)
        {
            Write(writer, value.x);
            Write(writer, value.y);
            Write(writer, value.z);
        }

        private static void Write(BinaryWriter writer, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidDataException("Non-finite coin state");
            writer.Write(value == 0 ? 0f : value);
        }
    }

    internal sealed class CoinWorld : IDisposable
    {
        internal const float StepSeconds = 1f / 60;
        internal const int Duration = 360;
        // Leave room for the trial start to reach the guest and for reliable input retransmissions.
        internal const int ConfirmDelay = 72;
        internal const int MaxInputLead = 24;
        internal const string Configuration = "coin-physx-v1/60Hz/72f";
        private readonly Scene scene;
        private readonly PhysicsScene physics;
        private readonly Mesh mesh;
        private readonly PhysicsMaterial material;
        private readonly Rigidbody[] coins = new Rigidbody[2];
        private readonly CoinContactProbe contactProbe;
        private bool touching;
        private CoinContact contact;
        private int leftShot;
        private int rightShot;

        internal int Tick { get; private set; }

        internal CoinWorld()
        {
            scene = SceneManager.CreateScene("Two coins " + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            mesh = BuildCoinMesh();
            material = new PhysicsMaterial("Coin edges")
            {
                bounciness = 0.47f, staticFriction = 0.36f, dynamicFriction = 0.28f
            };

            for (int i = 0; i < 2; i++)
            {
                var coin = new GameObject($"Coin {i + 1}");
                SceneManager.MoveGameObjectToScene(coin, scene);
                coin.transform.position = i == 0 ? new Vector3(-1.5f, 0f, -.13f) : new Vector3(1.5f, 0f, .13f);
                var collider = coin.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true;
                collider.sharedMaterial = material;
                var body = coin.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.mass = 1;
                body.linearDamping = 0.6f;
                body.angularDamping = 0.4f;
                body.constraints = RigidbodyConstraints.FreezePositionY |
                    RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
                coins[i] = body;
            }
            contactProbe = coins[0].gameObject.AddComponent<CoinContactProbe>();
        }

        internal CoinFrame Step(int left, int right)
        {
            Tick++;
            if (left != 0 && leftShot == 0)
            {
                leftShot = left;
                coins[0].AddForce(new Vector3(5, 0, .05f), ForceMode.Impulse);
                coins[0].AddTorque(Vector3.up * 0.08f, ForceMode.Impulse);
            }
            if (right != 0 && rightShot == 0)
            {
                rightShot = right;
                coins[1].AddForce(new Vector3(-5, 0, -.05f), ForceMode.Impulse);
                coins[1].AddTorque(Vector3.up * -0.08f, ForceMode.Impulse);
            }
            contactProbe.Hit = false;
            physics.Simulate(StepSeconds);
            bool hit = contactProbe.Hit;
            contact = hit ? contactProbe.Contact : default;
            contact.phase = hit ? (touching ? 2 : 1) : (touching ? 3 : 0);
            touching = hit;
            return Capture();
        }

        internal CoinFrame Capture() => new()
        {
            tick = Tick, left = Read(coins[0]), right = Read(coins[1]), contact = contact,
            leftShot = leftShot, rightShot = rightShot
        };

        internal void Restore(CoinFrame frame)
        {
            Tick = frame.tick;
            leftShot = frame.leftShot;
            rightShot = frame.rightShot;
            contact = frame.contact;
            touching = contact.phase == 1 || contact.phase == 2;
            Apply(coins[0], frame.left);
            Apply(coins[1], frame.right);
        }

        private static CoinBody Read(Rigidbody body) => new()
        {
            position = body.position, rotation = body.rotation, velocity = body.linearVelocity,
            spin = body.angularVelocity, asleep = body.IsSleeping()
        };

        private static void Apply(Rigidbody body, CoinBody state)
        {
            body.position = state.position;
            body.rotation = state.rotation;
            body.linearVelocity = state.velocity;
            body.angularVelocity = state.spin;
            if (state.asleep)
                body.Sleep();
            else
                body.WakeUp();
        }

        private static Mesh BuildCoinMesh()
        {
            const int sides = 24;
            const float radius = .46f;
            var vertices = new Vector3[sides * 2];
            var triangles = new int[(4 * sides - 4) * 3];
            int triangle = 0;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * (2 * Mathf.PI / sides);
                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;
                vertices[i] = new Vector3(x, -.09f, z);
                vertices[i + sides] = new Vector3(x, .09f, z);
                int next = (i + 1) % sides;
                triangles[triangle++] = i;
                triangles[triangle++] = i + sides;
                triangles[triangle++] = next + sides;
                triangles[triangle++] = i;
                triangles[triangle++] = next + sides;
                triangles[triangle++] = next;
                if (i == 0 || i == sides - 1)
                    continue;
                triangles[triangle++] = 0;
                triangles[triangle++] = i;
                triangles[triangle++] = next;
                triangles[triangle++] = sides;
                triangles[triangle++] = next + sides;
                triangles[triangle++] = i + sides;
            }

            var result = new Mesh { name = "24-sided coin collider" };
            result.vertices = vertices;
            result.triangles = triangles;
            result.RecalculateBounds();
            return result;
        }

        public void Dispose()
        {
            if (scene.isLoaded)
                SceneManager.UnloadSceneAsync(scene);
            UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(material);
        }
    }
}
