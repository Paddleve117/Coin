using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Coin.FlickPhysics.Prototype;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Coin.FlickPhysics.Tests
{
    public sealed class NaturalContactExperiment
    {
        private static readonly float[] SurfaceFriction = { 0.15f, 0.55f };
        private static readonly float[] Offsets = { -0.5f * SlideTrial.Radius, 0f, 0.5f * SlideTrial.Radius };
        private static readonly float[] InitialYaw = { -6f, -3f, 0f, 3f, 6f };
        private static readonly bool[] Both = { false, true };

        [UnityTest]
        public IEnumerator MeasureNaturalContactWithAndWithoutTarget() => MeasureMatrix(false);

        [UnityTest]
        public IEnumerator MeasureBoundedCouplingWithAndWithoutTarget() => MeasureMatrix(true);

        private static IEnumerator MeasureMatrix(bool coupled)
        {
            Assert.That(Application.isPlaying, Is.True);
            string mode = coupled ? "coupled" : "natural";
            var output = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "DEA-603", mode);
            Directory.CreateDirectory(output);
            using var frames = File.CreateText(Path.Combine(output, "frames.csv"));
            using var contacts = File.CreateText(Path.Combine(output, "contacts.csv"));
            frames.WriteLine("mu,offset_m,yaw_deg,with_target,tick,x_m,y_m,z_m,vx_mps,vz_mps,spin_y_radps,awake,support_before,side_ax_mps2,side_az_mps2");
            contacts.WriteLine("mu,offset_m,yaw_deg,tick,point_x_m,point_y_m,point_z_m,normal_x,normal_y,normal_z,impulse_x_Ns,impulse_y_Ns,impulse_z_Ns,in_vx_mps,in_vz_mps,out_vx_mps,out_vz_mps,target_vx_mps,target_vz_mps");
            using var forecasts = File.CreateText(Path.Combine(output, "predictions.csv"));
            forecasts.WriteLine("mu,offset_m,yaw_deg,with_target,full_m,shown_m,hit_step,max_center_error_m,hit_point_error_m,centroid_error_m,forecast_x_m,forecast_y_m,forecast_z_m,live_x_m,live_y_m,live_z_m,forecast_centroid_x_m,forecast_centroid_y_m,forecast_centroid_z_m,live_centroid_x_m,live_centroid_y_m,live_centroid_z_m");
            TestContext.Out.WriteLine(FormattableString.Invariant(
                $"Unity {Application.unityVersion} | {mode} | J={SlideTrial.LaunchImpulse} N*s along +Z | mass={SlideTrial.Mass} kg | radius={SlideTrial.Radius} m | step={SlideTrial.Step} s | target z={SlideTrial.TargetDistance} m | gain={SlideTrial.Coupling} | cap={SlideTrial.MaxSideAcceleration} m/s^2"));

            var predictionFailures = new List<string>();
            foreach (float mu in SurfaceFriction)
            foreach (float offset in Offsets)
            foreach (float yaw in InitialYaw)
            foreach (bool withTarget in Both)
            {
                using var trial = new SlideTrial(mu, yaw, withTarget);
                RunTrial(trial, mu, offset, yaw, withTarget, coupled, frames, contacts, forecasts, predictionFailures);
                yield return trial.Close();
            }
            Assert.That(predictionFailures, Is.Empty, string.Join("\n", predictionFailures));
        }

        private static void RunTrial(SlideTrial trial, float mu, float offset, float yaw, bool withTarget, bool coupled,
            StreamWriter frames, StreamWriter contacts, StreamWriter forecasts, List<string> predictionFailures)
        {
            var coin = trial.Coin;
            var contact = trial.Contact;
            Assert.That(trial.Start.y, Is.EqualTo(SlideTrial.HalfThickness).Within(0.002f));
            Assert.That(coin.linearVelocity.magnitude, Is.LessThan(0.01f));
            var points = new List<Vector3>();
            CoinFlickPrediction forecast = default;
            var targetCollider = withTarget ? trial.Target.GetComponent<Collider>() : null;
            float maxError = 0f, pointError = 0f, centroidError = 0f;
            Vector3 actualEndpoint = default;
            if (coupled)
            {
                Assert.That(trial.Flick.TryPredict(trial.AimPoint(offset), Vector3.up, Vector3.forward, 1f,
                    points, out forecast), Is.True, $"Prediction at mu={mu}, offset={offset}, yaw={yaw}, target={withTarget}");
                Assert.That(FlickPredictionTests.Length(points), Is.EqualTo(forecast.ShownLength).Within(1e-5f));
                Assert.That(forecast.FirstObstacle, Is.EqualTo(mu < 0.2f ? targetCollider : null));
                if (forecast.FirstObstacle == null)
                    Assert.That(forecast.ShownLength, Is.EqualTo(forecast.FullLength / 3f).Within(1e-5f));
                else
                    Assert.That(forecast.ShownLength, Is.LessThan(forecast.FullLength / 3f));
                maxError = Vector3.Distance(points[0], coin.position);
            }

            trial.Launch(offset);
            WriteFrame(frames, mu, offset, yaw, withTarget, 0, trial, contact.OnTable);

            bool wroteContact = false;
            float peakAcceleration = 0f;
            for (int tick = 1; tick <= SlideTrial.SampleSteps; tick++)
            {
                var before = coin.linearVelocity;
                float spinBefore = coin.angularVelocity.y;
                bool onTable = contact.OnTable;
                var prior = coin.position;
                Pose incomingTarget = default;
                if (tick == forecast.FirstContactStep)
                {
                    targetCollider.transform.GetPositionAndRotation(out var position, out var rotation);
                    incomingTarget = new Pose(position, rotation);
                }
                trial.Advance(coupled);
                if (tick < points.Count)
                {
                    var actual = coin.position;
                    // The final unobstructed point can lie inside a fixed step.
                    if (tick == points.Count - 1 && forecast.FirstObstacle == null)
                    {
                        var segment = actual - prior;
                        float fraction = Vector3.Dot(points[tick] - points[tick - 1], segment) / segment.sqrMagnitude;
                        actual = Vector3.Lerp(prior, actual, fraction);
                    }
                    maxError = Mathf.Max(maxError, Vector3.Distance(actual, points[tick]));
                }
                WriteFrame(frames, mu, offset, yaw, withTarget, tick, trial, onTable);

                var acceleration = trial.AppliedAcceleration;
                peakAcceleration = Mathf.Max(peakAcceleration, acceleration.magnitude);
                Assert.That(acceleration.magnitude, Is.LessThanOrEqualTo(SlideTrial.MaxSideAcceleration + 1e-5f));
                Assert.That(Vector3.Dot(before, acceleration), Is.EqualTo(0f).Within(1e-5f));
                if (!coupled || !onTable || new Vector2(before.x, before.z).magnitude < SlideTrial.MinSpeed ||
                    Mathf.Abs(spinBefore) < SlideTrial.MinSpin)
                    Assert.That(acceleration, Is.EqualTo(Vector3.zero));

                if (tick == 1)
                {
                    Assert.That(coin.linearVelocity.z, Is.GreaterThan(3f));
                    // Signed angular impulse about +Y is -X * J.
                    float spin = coin.angularVelocity.y;
                    if (offset == 0f)
                        Assert.That(Mathf.Abs(spin), Is.LessThan(1f));
                    else
                        Assert.That(-Mathf.Sign(offset) * spin, Is.GreaterThan(10f));
                }

                if (contact.HitTarget && !wroteContact)
                {
                    var p = contact.Point;
                    if (forecast.FirstObstacle != null)
                    {
                        Assert.That(tick, Is.EqualTo(forecast.FirstContactStep));
                        Assert.That(points.Count, Is.EqualTo(tick), "The preview must omit the post-impact sample.");
                        actualEndpoint = CoinFlickMotion.SelectContactEndpoint(targetCollider, incomingTarget, prior, contact.ContactCenter);
                        pointError = Vector3.Distance(actualEndpoint, forecast.FirstContactPoint);
                        centroidError = Vector3.Distance(contact.ContactCenter, forecast.ContactCenter);
                    }
                    var n = contact.Normal;
                    var j = contact.Impulse;
                    var after = coin.linearVelocity;
                    var target = trial.Target.linearVelocity;
                    contacts.WriteLine(FormattableString.Invariant(
                        $"{mu:R},{offset:R},{yaw:R},{tick},{p.x:R},{p.y:R},{p.z:R},{n.x:R},{n.y:R},{n.z:R},{j.x:R},{j.y:R},{j.z:R},{before.x:R},{before.z:R},{after.x:R},{after.z:R},{target.x:R},{target.z:R}"));
                    wroteContact = true;
                }
            }

            if (coupled)
            {
                string errors = FormattableString.Invariant(
                    $"{mu:R},{offset:R},{yaw:R},{(withTarget ? 1 : 0)},{forecast.FullLength:R},{forecast.ShownLength:R},{forecast.FirstContactStep},{maxError:R},{pointError:R},{centroidError:R}");
                if (forecast.FirstObstacle != null)
                {
                    forecasts.WriteLine($"{errors},{CsvPoint(forecast.FirstContactPoint)},{CsvPoint(actualEndpoint)}," +
                        $"{CsvPoint(forecast.ContactCenter)},{CsvPoint(contact.ContactCenter)}");
                }
                else
                {
                    forecasts.WriteLine(errors + new string(',', 12));
                }
                if (maxError >= 0.005f || pointError >= 0.005f)
                    predictionFailures.Add(FormattableString.Invariant(
                        $"mu={mu}, offset={offset}, yaw={yaw}, target={withTarget}: center error {maxError:R} m, contact error {pointError:R} m"));
                if (offset != 0f)
                    Assert.That(peakAcceleration, Is.GreaterThan(0f));
            }
            Assert.That(contact.HitTarget, Is.EqualTo(withTarget), $"Target contact at mu={mu}, offset={offset}, yaw={yaw}");
            Assert.That(coin.IsSleeping(), Is.True, $"Stop at mu={mu}, offset={offset}, yaw={yaw}, target={withTarget}");
        }

        private static string CsvPoint(Vector3 point) => FormattableString.Invariant($"{point.x:R},{point.y:R},{point.z:R}");

        private static void WriteFrame(StreamWriter frames, float mu, float offset, float yaw, bool withTarget,
            int tick, SlideTrial trial, bool onTable)
        {
            var coin = trial.Coin;
            var p = coin.position - trial.Start;
            var v = coin.linearVelocity;
            var a = trial.AppliedAcceleration;
            frames.WriteLine(FormattableString.Invariant(
                $"{mu:R},{offset:R},{yaw:R},{(withTarget ? 1 : 0)},{tick},{p.x:R},{p.y:R},{p.z:R},{v.x:R},{v.z:R},{coin.angularVelocity.y:R},{(coin.IsSleeping() ? 0 : 1)},{(onTable ? 1 : 0)},{a.x:R},{a.z:R}"));
        }
    }
}
