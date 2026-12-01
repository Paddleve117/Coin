using UnityEngine;

namespace Coin.Playground.Fracture
{
    internal static class FractureMomentum
    {
        internal readonly struct Error
        {
            internal readonly float Mass;
            internal readonly float Linear;
            internal readonly float Angular;
            internal readonly float SourceLinear;
            internal readonly float SourceAngular;

            internal Error(float mass, float linear, float angular, float sourceLinear, float sourceAngular)
            {
                Mass = mass;
                Linear = linear;
                Angular = angular;
                SourceLinear = sourceLinear;
                SourceAngular = sourceAngular;
            }
        }

        internal static bool TryTransfer(Rigidbody source, Rigidbody[] shards, float separationSpeed, out Error error)
        {
            error = default;
            // Collision has already been solved by PhysX. Read the body here, and never
            // apply Collision.impulse again.
            Vector3 targetLinear = source.mass * source.linearVelocity;
            Vector3 sourceCenter = source.worldCenterOfMass;
            Vector3 targetSpin = MultiplyInertia(source, source.angularVelocity);
            float mass = 0;
            Vector3 center = Vector3.zero;
            foreach (Rigidbody shard in shards)
            {
                mass += shard.mass;
                center += shard.mass * shard.worldCenterOfMass;
            }
            center /= mass;

            Vector3 targetAngular = targetSpin + Vector3.Cross(sourceCenter - center, targetLinear);
            Vector3 columnX = Vector3.zero;
            Vector3 columnY = Vector3.zero;
            Vector3 columnZ = Vector3.zero;
            float largestRadius = 0;
            foreach (Rigidbody shard in shards)
            {
                Vector3 offset = shard.worldCenterOfMass - center;
                columnX += GroupInertia(shard, offset, Vector3.right);
                columnY += GroupInertia(shard, offset, Vector3.up);
                columnZ += GroupInertia(shard, offset, Vector3.forward);
                largestRadius = Mathf.Max(largestRadius, offset.magnitude);
            }

            Vector3 a = Vector3.Cross(columnY, columnZ);
            Vector3 b = Vector3.Cross(columnZ, columnX);
            Vector3 c = Vector3.Cross(columnX, columnY);
            float determinant = Vector3.Dot(columnX, a);
            if (!float.IsFinite(determinant) || determinant <= 0)
                return false;

            Vector3 spin = new Vector3(Vector3.Dot(targetAngular, a), Vector3.Dot(targetAngular, b),
                Vector3.Dot(targetAngular, c)) / determinant;
            if (!float.IsFinite(spin.sqrMagnitude))
                return false;
            float spread = largestRadius > 0 ? separationSpeed / largestRadius : 0;
            Vector3 linear = Vector3.zero;
            Vector3 angular = Vector3.zero;
            foreach (Rigidbody shard in shards)
            {
                Vector3 offset = shard.worldCenterOfMass - center;
                shard.maxAngularVelocity = Mathf.Max(shard.maxAngularVelocity, spin.magnitude);
                shard.angularVelocity = spin;
                // This radial term has zero mass-weighted sum and zero torque about the group COM.
                shard.linearVelocity = targetLinear / mass + Vector3.Cross(spin, offset) + spread * offset;
                Vector3 momentum = shard.mass * shard.linearVelocity;
                linear += momentum;
                angular += MultiplyInertia(shard, shard.angularVelocity) + Vector3.Cross(offset, momentum);
            }

            error = new Error(Mathf.Abs(mass - source.mass), (linear - targetLinear).magnitude,
                (angular - targetAngular).magnitude, targetLinear.magnitude, targetAngular.magnitude);
            return true;
        }

        private static Vector3 GroupInertia(Rigidbody body, Vector3 offset, Vector3 axis)
        {
            return MultiplyInertia(body, axis) + body.mass * (offset.sqrMagnitude * axis - Vector3.Dot(offset, axis) * offset);
        }

        private static Vector3 MultiplyInertia(Rigidbody body, Vector3 spin)
        {
            Quaternion frame = body.rotation * body.inertiaTensorRotation;
            return frame * Vector3.Scale(body.inertiaTensor, Quaternion.Inverse(frame) * spin);
        }
    }
}
