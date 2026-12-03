using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Coin.FlickPhysics
{
    public readonly struct CoinFlickPrediction
    {
        /// <summary>Unobstructed planar travel to rest, counting tabletop friction.</summary>
        public float FullLength { get; }
        public float ShownLength { get; }
        public Collider FirstObstacle { get; }
        /// <summary>World-space endpoint on the first detected obstacle, using its incoming collision surface.</summary>
        public Vector3 FirstContactPoint { get; }
        /// <summary>One-based fixed step of the contact, or zero for an unobstructed preview.</summary>
        public int FirstContactStep { get; }

        internal Vector3 ContactCenter { get; }

        internal CoinFlickPrediction(float full, float shown, Collider obstacle, Vector3 point, int step,
            Vector3 contactCenter = default)
        {
            FullLength = full;
            ShownLength = shown;
            FirstObstacle = obstacle;
            FirstContactPoint = point;
            FirstContactStep = step;
            ContactCenter = contactCenter;
        }
    }

    internal sealed class CoinFlickPredictor : IDisposable
    {
        private static readonly Collider[] NoObstacles = Array.Empty<Collider>();
        private readonly Scene scene = SceneManager.CreateScene("Coin flick prediction " + Guid.NewGuid().ToString("N"),
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        private readonly List<Vector3> free = new();

        internal bool Predict(Rigidbody source, Collider[] table, Collider[] obstacles, CoinFlickSettings settings, CoinFlickShot shot,
            IReadOnlyCollection<Collider> supporting, float step, int stepLimit, List<Vector3> points,
            out CoinFlickPrediction result)
        {
            result = default;
            var physics = scene.GetPhysicsScene();
            free.Clear();
            float fullLength = 0f;
            using (var world = new PredictionWorld(scene))
            {
                var coin = world.Copy(source, table, NoObstacles, supporting, settings, out var motion, out _);
                if (coin == null)
                    return false;

                BeginShot(physics, world, coin, source, supporting.Count != 0, shot, step);
                free.Add(coin.position);
                for (int tick = 0; tick < stepLimit; tick++)
                {
                    motion.ApplyFixedStep();
                    physics.Simulate(step);
                    var next = coin.position;
                    fullLength += DistanceXZ(free[free.Count - 1], next);
                    free.Add(next);
                    if (coin.IsSleeping())
                        break;
                }
                if (!coin.IsSleeping() || fullLength <= 0f)
                    return false;
            }

            float budget = fullLength / 3f;
            float shown = 0f;
            if (obstacles.Length == 0)
            {
                points.Add(free[0]);
                for (int index = 1; index < free.Count; index++)
                {
                    if (Append(points, free[index], budget, ref shown))
                        break;
                }
                result = new CoinFlickPrediction(fullLength, shown, null, default, 0);
                return true;
            }

            using var blockedWorld = new PredictionWorld(scene);
            var blocked = blockedWorld.Copy(source, table, obstacles, supporting, settings, out var blockedMotion, out var contact);
            if (blocked == null)
                return false;

            BeginShot(physics, blockedWorld, blocked, source, supporting.Count != 0, shot, step);
            points.Add(blocked.position);
            for (int tick = 1; tick <= stepLimit; tick++)
            {
                contact.CaptureIncomingPose(blocked.position);
                blockedMotion.ApplyFixedStep();
                physics.Simulate(step);
                if (contact.HitCollider != null)
                {
                    // Keep the last pre-solver center sample; the hit point is on the contacting surface.
                    result = new CoinFlickPrediction(fullLength, shown, contact.HitCollider, contact.HitPoint, tick, contact.ContactCenter);
                    return true;
                }
                if (Append(points, blocked.position, budget, ref shown))
                {
                    result = new CoinFlickPrediction(fullLength, shown, null, default, 0);
                    return true;
                }
                if (blocked.IsSleeping())
                    break;
            }

            points.Clear();
            return false;
        }

        private static void BeginShot(PhysicsScene physics, PredictionWorld world, Rigidbody replica,
            Rigidbody source, bool hasSupport, CoinFlickShot shot, float step)
        {
            if (hasSupport && world.CanSettle)
            {
                for (int tick = 0; tick < 20; tick++)
                    physics.Simulate(step);
            }
            CoinFlickMotion.Launch(replica, shot, replica.position - source.position);
        }

        private static bool Append(List<Vector3> points, Vector3 next, float budget, ref float shown)
        {
            var last = points[points.Count - 1];
            float length = DistanceXZ(last, next);
            if (length <= 0f)
                return false;

            float remaining = budget - shown;
            if (length < remaining)
            {
                points.Add(next);
                shown += length;
                return false;
            }

            points.Add(Vector3.Lerp(last, next, remaining / length));
            shown = budget;
            return true;
        }

        private static float DistanceXZ(Vector3 a, Vector3 b)
        {
            var delta = b - a;
            return new Vector2(delta.x, delta.z).magnitude;
        }

        public void Dispose()
        {
            if (scene.isLoaded)
                SceneManager.UnloadSceneAsync(scene);
        }
    }
}
