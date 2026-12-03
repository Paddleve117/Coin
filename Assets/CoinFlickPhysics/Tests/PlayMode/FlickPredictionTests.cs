using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Coin.FlickPhysics.Prototype;

namespace Coin.FlickPhysics.Tests
{
    public sealed class FlickPredictionTests
    {
        [Test]
        public void ResolveBackwardIntersectionOnTiltedFaceAndClampPull()
        {
            var settings = new CoinFlickSettings();
            var origin = new Vector3(1f, 2f, 3f);
            var rotation = Quaternion.Euler(28f, 51f, -12f);
            var normal = rotation * Vector3.up;
            var direction = rotation * Vector3.forward;
            var point = origin + rotation * new Vector3(0.065f, 0.012f, 0.04f);
            Assert.That(CoinFlickMotion.TryResolve(origin, 0.13f, point, normal, direction + normal,
                2f, settings, out var shot), Is.True);
            var expected = origin + rotation * new Vector3(0.065f, 0.012f, -0.1125833f);
            Assert.That(Vector3.Distance(shot.RearPoint, expected), Is.LessThan(1e-6f));
            Assert.That(Vector3.Distance(shot.Impulse, 0.35f * direction), Is.LessThan(1e-6f));

            Assert.That(CoinFlickMotion.TryResolve(origin, 0.13f, point, normal, direction,
                0.4f, settings, out var partial), Is.True);
            Assert.That(partial.Impulse.magnitude, Is.EqualTo(0.14f).Within(1e-6f));
            Assert.That(CoinFlickMotion.TryResolve(origin, 0.13f, point, normal, direction, 0f, settings, out _), Is.False);
            Assert.That(CoinFlickMotion.TryResolve(origin, 0.13f, point, normal, normal, 1f, settings, out _), Is.False);
            Assert.That(CoinFlickMotion.TryResolve(origin, 0.13f, origin + rotation * Vector3.right, normal, direction,
                1f, settings, out _), Is.False);
        }

        [UnityTest]
        public IEnumerator OneThirdOfArcAndFirstContactClip()
        {
            Assert.That(Application.isPlaying, Is.True);
            var free = new List<Vector3>();
            using (var open = new SlideTrial(0.15f, 0f, false))
            {
                Assert.That(open.Flick.TryPredict(open.AimPoint(-0.065f), Vector3.up, Vector3.forward, 1f, free,
                    out var result), Is.True);
                Assert.That(result.FirstObstacle, Is.Null);
                Assert.That(result.FullLength, Is.InRange(1.95f, 2.05f));
                Assert.That(Length(free), Is.EqualTo(result.FullLength / 3f).Within(1e-5f));
                Assert.That(free[free.Count - 1].x, Is.InRange(0.07f, 0.08f));
                yield return open.Close();
            }

            var clipped = new List<Vector3>();
            using (var near = new SlideTrial(0.15f, 0f, true))
            {
                Assert.That(near.Flick.TryPredict(near.AimPoint(-0.065f), Vector3.up, Vector3.forward, 1f, clipped,
                    out var result), Is.True);
                Assert.That(result.FirstObstacle, Is.EqualTo(near.Target.GetComponent<Collider>()));
                Assert.That(result.FirstContactStep, Is.EqualTo(5));
                Assert.That(result.FirstContactPoint.z, Is.InRange(0.32f, 0.39f));
                Assert.That(Length(clipped), Is.LessThan(result.FullLength / 3f));
                Assert.That(clipped.Count, Is.EqualTo(result.FirstContactStep));
                Assert.That(near.Target.linearVelocity.magnitude, Is.LessThan(0.001f));
                yield return near.Close();
            }

            using (var late = new SlideTrial(0.55f, 0f, true))
            {
                Assert.That(late.Flick.TryPredict(late.AimPoint(-0.065f), Vector3.up, Vector3.forward, 1f, clipped,
                    out var result), Is.True);
                Assert.That(result.FirstObstacle, Is.Null);
                Assert.That(Length(clipped), Is.EqualTo(result.FullLength / 3f).Within(1e-5f));
                yield return late.Close();
            }
        }

        internal static float Length(List<Vector3> points)
        {
            float result = 0f;
            for (int index = 1; index < points.Count; index++)
            {
                var d = points[index] - points[index - 1];
                result += new Vector2(d.x, d.z).magnitude;
            }
            return result;
        }
    }
}
