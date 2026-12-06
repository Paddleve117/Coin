using UnityEngine;

namespace CoinFlick.Map
{
    /// <summary>Value snapshot of the first contact in a collision enter. Normal points toward the prop.</summary>
    public readonly struct MapPropCollision
    {
        public Collider OtherCollider { get; }
        public Rigidbody OtherBody { get; }
        public GameObject OtherObject => OtherBody != null ? OtherBody.gameObject :
            OtherCollider != null ? OtherCollider.gameObject : null;
        public Vector3 Point { get; }
        public Vector3 Normal { get; }
        public Vector3 RelativeVelocity { get; }
        public Vector3 Impulse { get; }

        internal MapPropCollision(Collision collision)
        {
            OtherCollider = collision.collider;
            OtherBody = collision.rigidbody;
            var contact = collision.GetContact(0);
            Point = contact.point;
            Normal = contact.normal;
            RelativeVelocity = collision.relativeVelocity;
            Impulse = collision.impulse;
        }

        // Unity's collision snapshot projects positively onto the receiver-facing normal for approach.
        public float NormalApproachSpeed => Mathf.Max(0f, Vector3.Dot(RelativeVelocity, Normal));

        internal bool IsExternalImpact(Rigidbody ownBody, float maximumSupportNormalY = 0.65f) =>
            OtherBody != null && OtherBody != ownBody && !OtherBody.isKinematic &&
            OtherCollider != null && !OtherCollider.isTrigger && Normal.y < maximumSupportNormalY;
    }
}
