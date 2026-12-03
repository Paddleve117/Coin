using System.Collections.Generic;
using UnityEngine;

namespace Coin.FlickPhysics
{
    internal sealed class PredictionContact : MonoBehaviour
    {
        private readonly Dictionary<Collider, Pose> obstaclePoses = new();
        private Vector3 approachingCenter;

        internal IReadOnlyDictionary<Collider, Collider> Obstacles;
        internal Collider HitCollider { get; private set; }
        internal Vector3 HitPoint { get; private set; }
        internal Vector3 ContactCenter { get; private set; }

        internal void CaptureIncomingPose(Vector3 center)
        {
            approachingCenter = center;
            foreach (var obstacle in Obstacles.Keys)
            {
                obstacle.transform.GetPositionAndRotation(out var position, out var rotation);
                obstaclePoses[obstacle] = new Pose(position, rotation);
            }
        }

        private void OnCollisionEnter(Collision collision) => Detect(collision);
        private void OnCollisionStay(Collision collision) => Detect(collision);

        private void Detect(Collision collision)
        {
            if (HitCollider != null || collision.contactCount == 0 ||
                !Obstacles.TryGetValue(collision.collider, out var source))
                return;

            HitCollider = source;
            ContactCenter = CoinFlickMotion.ContactCenter(collision);
            HitPoint = obstaclePoses.TryGetValue(collision.collider, out var pose)
                ? CoinFlickMotion.SelectContactEndpoint(collision.collider, pose, approachingCenter, ContactCenter)
                : ContactCenter;
        }
    }
}
