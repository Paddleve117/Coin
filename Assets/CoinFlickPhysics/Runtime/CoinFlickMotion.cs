using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("Coin.FlickPhysics.PlayModeTests")]
[assembly: InternalsVisibleTo("Coin.FlickPhysics.Prototype")]

namespace Coin.FlickPhysics
{
    [Serializable]
    public sealed class CoinFlickSettings
    {
        [Min(0f)] public float MaximumImpulse = 0.35f;
        [Min(0f)] public float Coupling = 0.075f;
        [Min(0f)] public float MaximumSideAcceleration = 4f;
        [Min(0f)] public float MinimumSlideSpeed = 0.02f;
        [Min(0f)] public float MinimumSpin = 0.1f;
    }

    public readonly struct CoinFlickShot
    {
        public Vector3 RearPoint { get; }
        public Vector3 Impulse { get; }

        internal CoinFlickShot(Vector3 rearPoint, Vector3 impulse)
        {
            RearPoint = rearPoint;
            Impulse = impulse;
        }
    }

    internal static class CoinFlickMotion
    {
        internal static bool TryResolve(Vector3 center, float radius, Vector3 hitPoint, Vector3 normal,
            Vector3 direction, float pull01, CoinFlickSettings settings, out CoinFlickShot shot)
        {
            shot = default;
            if (!IsFinite(center) || !IsFinite(hitPoint) || !IsFinite(normal) || !IsFinite(direction) ||
                !float.IsFinite(radius) || radius <= 0f || !float.IsFinite(pull01) || pull01 <= 0f ||
                !float.IsFinite(settings.MaximumImpulse) || settings.MaximumImpulse <= 0f)
                return false;

            normal = normal.normalized;
            direction = Vector3.ProjectOnPlane(direction, normal).normalized;
            if (normal == Vector3.zero || direction == Vector3.zero)
                return false;

            var sideways = Vector3.Cross(normal, direction);
            Vector3 relativeHit = hitPoint - center;
            float offset = Vector3.Dot(relativeHit, sideways);
            if (Mathf.Abs(offset) > radius + 0.00001f)
                return false;

            offset = Mathf.Clamp(offset, -radius, radius);
            float reach = Mathf.Sqrt(Mathf.Max(0f, radius * radius - offset * offset));
            var rear = center + sideways * offset - direction * reach + normal * Vector3.Dot(relativeHit, normal);
            shot = new CoinFlickShot(rear, direction * (Mathf.Clamp01(pull01) * settings.MaximumImpulse));
            return true;
        }

        internal static void Launch(Rigidbody body, CoinFlickShot shot, Vector3 poseOffset)
        {
            body.AddForceAtPosition(shot.Impulse, shot.RearPoint + poseOffset, ForceMode.Impulse);
        }

        internal static Vector3 ApplySlide(Rigidbody body, bool onTable, CoinFlickSettings settings)
        {
            if (!onTable || settings.Coupling <= 0f || settings.MaximumSideAcceleration <= 0f)
                return Vector3.zero;

            var velocity = body.linearVelocity;
            velocity.y = 0f;
            float speed = velocity.magnitude;
            float spin = body.angularVelocity.y;
            if (speed <= 0f || speed < settings.MinimumSlideSpeed || Mathf.Abs(spin) < settings.MinimumSpin)
                return Vector3.zero;

            float cap = settings.MaximumSideAcceleration;
            float lateral = Mathf.Clamp(settings.Coupling * spin * speed, -cap, cap);
            var acceleration = lateral * Vector3.Cross(Vector3.up, velocity / speed);
            body.AddForce(acceleration, ForceMode.Acceleration);
            return acceleration;
        }

        internal static bool IsSupportingContact(ContactPoint contact) =>
            contact.normal.y >= 0.9f && contact.separation <= 0.002f;

        internal static Vector3 ContactCenter(Collision collision)
        {
            // A callback can report several points at one impact. Their enumeration
            // order is not stable between otherwise equivalent physics scenes.
            var center = Vector3.zero;
            for (int index = 0; index < collision.contactCount; index++)
                center += collision.GetContact(index).point;
            return center / collision.contactCount;
        }

        internal static Vector3 SelectContactEndpoint(Collider obstacle, Pose obstaclePose,
            Vector3 approachingCenter, Vector3 contactCenter)
        {
            if (obstacle is not (BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true }))
                return contactCenter;

            // A thin coin can produce a top- or bottom-face manifold for the same
            // discrete overlap. Anchor the endpoint on the confirmed obstacle at
            // its incoming pose, before the solver moves either body.
            var closest = Physics.ClosestPoint(approachingCenter, obstacle, obstaclePose.position, obstaclePose.rotation);
            return closest == approachingCenter ? contactCenter : closest;
        }

        private static bool IsFinite(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
