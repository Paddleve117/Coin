using System.Collections.Generic;
using Coin.Drag;
using Coin.DragEffects;
using Coin.FlickPhysics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Coin.Playground
{
    public sealed class FlickPlayground : MonoBehaviour
    {
        [SerializeField] private CoinDragLauncher launcher;
        [SerializeField] private CoinFlickBody flickBody;
        [SerializeField] private CoinDragVisuals visuals;
        [SerializeField] private MeshCollider shootingCoin;
        [SerializeField] private Rigidbody targetCoin;
        [SerializeField] private BoxCollider tabletop;

        private readonly List<Vector3> predictionPoints = new();
        private Rigidbody shotCoin;
        private Pose shotStart;
        private Pose targetStart;
        private float radius;
        private bool showingCues;

        private void Awake()
        {
            shotCoin = shootingCoin.attachedRigidbody;
            shotStart = new Pose(shotCoin.position, shotCoin.rotation);
            targetStart = new Pose(targetCoin.position, targetCoin.rotation);
            radius = shootingCoin.sharedMesh.bounds.extents.x;
        }

        private void OnEnable() => launcher.LaunchRequested += Launch;

        private void OnDisable()
        {
            launcher.LaunchRequested -= Launch;
            ClearCues();
        }

        private void Launch(Rigidbody _, CoinDragAim aim)
        {
            flickBody.TryQueueShot(aim.HitPoint, aim.PlaneNormal, aim.LaunchDirection, aim.Pull01);
            ClearCues();
        }

        private void LateUpdate()
        {
            if (Keyboard.current?.rKey.wasPressedThisFrame == true)
            {
                ResetCoin(shotCoin, shotStart);
                ResetCoin(targetCoin, targetStart);
                ClearCues();
                return;
            }

            if (!launcher.TryGetAim(out var aim))
            {
                ClearCues();
                return;
            }

            Vector3 center = shotCoin.transform.position;
            var state = new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = true,
                CoinCenterWS = center,
                CoinRadius = radius,
                SurfaceNormalWS = aim.PlaneNormal,
                HasTablePlanePoint = true,
                TablePlanePointWS = new Vector3(center.x, tabletop.bounds.max.y, center.z),
                ClickPointWS = aim.HitPoint,
                PullDirectionWS = -aim.LaunchDirection,
                ChargeRatio = aim.IsInDeadZone ? 0f : aim.Pull01,
                DeadzoneDistance = aim.DragDistance,
                DeadzoneRadius = aim.DeadZoneRadius
            };

            if (flickBody.TryResolveShot(aim.HitPoint, aim.PlaneNormal, aim.LaunchDirection, aim.Pull01, out var shot))
            {
                state.HasBackEdgePoint = true;
                state.BackEdgePointWS = shot.RearPoint;
            }

            if (!aim.IsInDeadZone &&
                flickBody.TryPredict(aim.HitPoint, aim.PlaneNormal, aim.LaunchDirection, aim.Pull01,
                    predictionPoints, out var prediction))
            {
                state.PredictionTruncatedByCollision = prediction.FirstObstacle != null;
                if (state.PredictionTruncatedByCollision)
                    predictionPoints.Add(prediction.FirstContactPoint);
                TrimInsideCoin(center, aim.PlaneNormal);
                state.PredictionPointsWS = predictionPoints;
            }

            visuals.ApplyState(state);
            showingCues = true;
        }

        private void ClearCues()
        {
            if (!showingCues)
                return;
            visuals.Clear();
            showingCues = false;
        }

        private void TrimInsideCoin(Vector3 center, Vector3 normal)
        {
            float radiusSquared = radius * radius;
            if (predictionPoints.Count == 0 ||
                Vector3.ProjectOnPlane(predictionPoints[0] - center, normal).sqrMagnitude >= radiusSquared)
                return;

            for (int index = 1; index < predictionPoints.Count; index++)
            {
                Vector3 end = Vector3.ProjectOnPlane(predictionPoints[index] - center, normal);
                if (end.sqrMagnitude <= radiusSquared)
                    continue;

                Vector3 start = Vector3.ProjectOnPlane(predictionPoints[index - 1] - center, normal);
                Vector3 segment = end - start;
                float lengthSquared = segment.sqrMagnitude;
                float dot = Vector3.Dot(start, segment);
                // Clip only the hidden beginning of the center path. Keep the supplied endpoint.
                float fraction = (-dot + Mathf.Sqrt(dot * dot + lengthSquared * (radiusSquared - start.sqrMagnitude))) /
                    lengthSquared;
                predictionPoints[index - 1] = Vector3.Lerp(predictionPoints[index - 1], predictionPoints[index], fraction);
                predictionPoints.RemoveRange(0, index - 1);
                return;
            }
            predictionPoints.Clear();
        }

        private static void ResetCoin(Rigidbody coin, Pose start)
        {
            // Rebuild tabletop contacts and clear any queued release before the next fixed step.
            coin.gameObject.SetActive(false);
            coin.transform.SetPositionAndRotation(start.position, start.rotation);
            coin.gameObject.SetActive(true);
            coin.linearVelocity = Vector3.zero;
            coin.angularVelocity = Vector3.zero;
        }
    }
}
