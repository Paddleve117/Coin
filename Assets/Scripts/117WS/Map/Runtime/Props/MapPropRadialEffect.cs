using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CoinFlick.Map
{
    // Shared distance policy for radial prop effects; unrelated to collision HP or mine timing.
    internal static class MapPropRadialEffect
    {
        internal static float Radius(float overrideRadius, float fallback) =>
            float.IsFinite(overrideRadius) && overrideRadius > 0f ? overrideRadius : Positive(fallback);

        internal static float Amount(float peak, float radius, AnimationCurve falloff, float distance)
        {
            if (Positive(peak) == 0f || Positive(radius) == 0f || !float.IsFinite(distance) || distance >= radius)
                return 0f;
            float t = Mathf.Clamp01(distance / radius);
            float scale = falloff == null || falloff.length == 0 ? 1f - t : falloff.Evaluate(t);
            return float.IsFinite(scale) ? peak * Mathf.Clamp01(scale) : 0f;
        }

        internal static void Collect(Scene scene, Vector3 center, float radius, LayerMask layers,
            CoinMapProp source, Rigidbody sourceBody, Predicate<CoinMapProp> exclude, out Dictionary<Rigidbody, float> bodies,
            out Dictionary<CoinMapProp, float> props)
        {
            bodies = new Dictionary<Rigidbody, float>();
            props = new Dictionary<CoinMapProp, float>();
            var physics = scene.GetPhysicsScene();
            if (!physics.IsValid() || radius <= 0f) return;

            var hits = new Collider[16];
            int count = physics.OverlapSphere(center, radius, hits, layers, QueryTriggerInteraction.Ignore);
            while (count == hits.Length)
            {
                hits = new Collider[hits.Length * 2];
                count = physics.OverlapSphere(center, radius, hits, layers, QueryTriggerInteraction.Ignore);
            }

            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit == null) continue;
                var body = hit.attachedRigidbody;
                var prop = hit.GetComponentInParent<CoinMapProp>();
                if (body == sourceBody || prop == source || (prop != null && exclude != null && exclude(prop)))
                    continue;
                bool canPush = body != null && !body.isKinematic;
                bool canDamage = prop != null && prop.Destructible && prop.isActiveAndEnabled && !prop.IsBroken;
                if (!canPush && !canDamage) continue;
                // ClosestPoint supports primitives and convex meshes; for other static authoring geometry use bounds.
                Vector3 closest = hit is BoxCollider or SphereCollider or CapsuleCollider || hit is MeshCollider { convex: true }
                    ? hit.ClosestPoint(center) : hit.bounds.ClosestPoint(center);
                float distance = Vector3.Distance(center, closest);
                if (canPush) KeepNearest(bodies, body, distance);
                if (canDamage) KeepNearest(props, prop, distance);
            }
        }

        private static float Positive(float value) => float.IsFinite(value) && value > 0f ? value : 0f;

        private static void KeepNearest<T>(Dictionary<T, float> targets, T target, float distance)
        {
            if (!targets.TryGetValue(target, out var previous) || distance < previous) targets[target] = distance;
        }
    }
}
