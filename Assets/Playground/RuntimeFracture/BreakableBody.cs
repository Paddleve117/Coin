using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Coin.Playground.Fracture
{
    [Serializable]
    public sealed class FractureMaterial
    {
        [Min(0.001f)] public float impulseToBreak = 3f;
        [Min(0f)] public float minimumDamageImpulse = 0.5f;
        [Min(0f)] public float accumulatedDamagePerImpulse = 0.72f;
        [Min(0.001f)] public float damageRadius = 0.13f;
        [Min(0f)] public float damageDecayPerSecond = 0.05f;
        [Min(0.001f)] public float minimumFragmentSize = 0.12f;
        [Range(2, 12)] public int maxFragmentsPerImpact = 6;
        [Min(1.1f)] public float fullFragmentCountAtSeverity = 3f;
        [Min(0f)] public float separationSpeed = 1.45f;
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BreakableBody : MonoBehaviour
    {
        [SerializeField] private FractureWorld fractureWorld;
        [SerializeField] private Material cutMaterial;
        [SerializeField] private FractureMaterial response = new FractureMaterial();
        [Tooltip("Set the local thickness axis for flat solids. Zero allows three-dimensional cuts.")]
        [SerializeField] private Vector3 thinAxis;
        [Tooltip("An optional separate intact visual. It disappears during fracture and contributes no mass.")]
        [SerializeField] private GameObject intactVisual;

        private readonly DamageSite[] damage = new DamageSite[12];
        private readonly HashSet<Collider> sampledContacts = new HashSet<Collider>();
        private Rigidbody body;
        private Collider[] sourceColliders;
        private FractureSolid solid;
        private Material[] shardMaterials;
        private Vector3[] sizeAxes;
        private FractureImpact hit;
        private Vector3 localHitNormal;
        private float scale;
        private int damageSiteCount;
        private int depth;
        private bool pending;
        private Mesh ownedMesh;

        private struct DamageSite
        {
            internal Vector3 Point;
            internal float Energy;
            internal float Time;
        }

        internal bool IsFragment => depth > 0;
        internal bool ReplacesActiveFragment =>
            IsFragment && FractureWorld.HasActivePhysics(body, sourceColliders[0] as MeshCollider);
        internal float LastDamage { get; private set; }
        internal float LastNormalImpulse { get; private set; }
        internal int SampledImpacts { get; private set; }
        internal FractureMaterial Response => response;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (solid != null)
                return;

            var filter = GetComponent<MeshFilter>();
            var surface = GetComponent<MeshRenderer>();
            Vector3 axes = transform.lossyScale;
            try
            {
                if (!fractureWorld || !cutMaterial || axes.x <= 0 ||
                    Mathf.Abs(axes.x - axes.y) > axes.x * 0.0001f || Mathf.Abs(axes.x - axes.z) > axes.x * 0.0001f)
                    throw new ArgumentException("Assign the fracture world and cut material, and use a positive uniform scale.");
                solid = FractureSolid.Read(filter.sharedMesh);
                if (surface.sharedMaterials.Length != solid.MaterialCount - 1)
                    throw new ArgumentException("Assign a surface material for each mesh submesh.");

                scale = axes.x;
                shardMaterials = new Material[solid.MaterialCount];
                surface.sharedMaterials.CopyTo(shardMaterials, 0);
                shardMaterials[shardMaterials.Length - 1] = cutMaterial;
                thinAxis = thinAxis.normalized;
                sizeAxes = MakeSizeAxes(thinAxis);
                sourceColliders = GetComponentsInChildren<Collider>();
                if (sourceColliders.Length == 0 || body.isKinematic || body.constraints != RigidbodyConstraints.None)
                    throw new ArgumentException("Use an unconstrained dynamic Rigidbody and at least one collider.");
                if (intactVisual)
                    surface.enabled = false;
            }
            catch (ArgumentException exception)
            {
                UnityEngine.Debug.LogError($"{name}: {exception.Message}", this);
                enabled = false;
            }
        }

        private void OnDisable() => sampledContacts.Clear();

        private void OnDestroy()
        {
            if (ownedMesh)
                Destroy(ownedMesh);
        }

        private void OnCollisionEnter(Collision collision) => ObserveContact(collision);

        // Speculative CCD can report an enter without an impulse. Use the first load-bearing
        // contact of the episode and skip later support impulses from the same collider.
        private void OnCollisionStay(Collision collision) => ObserveContact(collision);

        private void OnCollisionExit(Collision collision) => sampledContacts.Remove(collision.collider);

        private void ObserveContact(Collision collision)
        {
            if (!isActiveAndEnabled || pending || !fractureWorld || collision.contactCount == 0 ||
                sampledContacts.Contains(collision.collider))
                return;

            long start = Stopwatch.GetTimestamp();
            try
            {
                float normalImpulse = 0;
                Vector3 point = Vector3.zero;
                Vector3 normal = Vector3.zero;
                for (int i = 0; i < collision.contactCount; i++)
                {
                    ContactPoint contact = collision.GetContact(i);
                    float weight = Mathf.Abs(Vector3.Dot(contact.impulse, contact.normal));
                    point += contact.point * weight;
                    normal += contact.normal * weight;
                    normalImpulse += weight;
                }

                if (normalImpulse <= 0.00001f)
                {
                    ContactPoint contact = collision.GetContact(0);
                    point = contact.point;
                    normal = contact.normal;
                    normalImpulse = Mathf.Abs(Vector3.Dot(collision.impulse, normal));
                }
                else
                {
                    point /= normalImpulse;
                    normal = normal.normalized;
                }



                if (normalImpulse < response.minimumDamageImpulse ||
                    collision.relativeVelocity.sqrMagnitude < 0.0025f)
                    return;

                sampledContacts.Add(collision.collider);
                LastNormalImpulse = normalImpulse;
                SampledImpacts++;
                Vector3 localPoint = transform.InverseTransformPoint(point);
                int site = FindDamageSite(localPoint);
                float previousDamage = site >= 0 ? RemainingDamage(site) : 0;
                float severity = (normalImpulse + previousDamage) / response.impulseToBreak;
                if (severity < 1f)
                {
                    Accumulate(site, localPoint, previousDamage, normalImpulse);
                    return;
                }

                hit = new FractureImpact(this, point, localPoint, normal, collision.impulse, normalImpulse, severity);
                localHitNormal = transform.InverseTransformDirection(normal);
                pending = true;
                fractureWorld.Request(this, hit);
            }
            finally
            {
                fractureWorld.NoteContact(start);
            }
        }

        private float RemainingDamage(int site)
        {
            return Mathf.Max(0f, damage[site].Energy - response.damageDecayPerSecond * (Time.time - damage[site].Time));
        }

        private int FindDamageSite(Vector3 point)
        {
            int nearest = -1;
            float radius = response.damageRadius / scale;
            float limit = radius * radius;
            for (int i = 0; i < damageSiteCount; i++)
            {
                float distance = (damage[i].Point - point).sqrMagnitude;
                if (distance <= limit)
                {
                    nearest = i;
                    limit = distance;
                }
            }

            return nearest;
        }

        private void Accumulate(int site, Vector3 point, float previousDamage, float impulse)
        {
            if (site < 0)
            {
                if (damageSiteCount < damage.Length)
                    site = damageSiteCount++;
                else
                {
                    site = 0;
                    for (int i = 1; i < damage.Length; i++)
                        if (RemainingDamage(i) < RemainingDamage(site))
                            site = i;
                }
                damage[site].Point = point;
            }
            LastDamage = previousDamage + impulse * response.accumulatedDamagePerImpulse;
            damage[site].Energy = LastDamage;
            damage[site].Time = Time.time;
        }

        internal void DropRequest() => pending = false;

        internal int FragmentLimit => response.maxFragmentsPerImpact;

        internal CutPlan Plan(int available)
        {
            return new CutPlan(solid, sizeAxes, thinAxis, hit.LocalPoint, localHitNormal, hit.Severity,
                response.minimumFragmentSize / scale, response.fullFragmentCountAtSeverity, FragmentLimit, available);
        }

        // Holds only immutable geometry and copied parameters. Run never touches a scene object.
        internal readonly struct CutPlan
        {
            private readonly FractureSolid solid;
            private readonly Vector3[] sizeAxes;
            private readonly Vector3 thinAxis;
            private readonly Vector3 hitPoint;
            private readonly Vector3 hitNormal;
            private readonly float severity;
            private readonly float minimum;
            private readonly float fullCountSeverity;
            private readonly int materialCap;
            private readonly int available;

            internal CutPlan(FractureSolid solid, Vector3[] sizeAxes, Vector3 thinAxis, Vector3 hitPoint,
                Vector3 hitNormal, float severity, float minimum, float fullCountSeverity, int materialCap, int available)
            {
                this.solid = solid;
                this.sizeAxes = sizeAxes;
                this.thinAxis = thinAxis;
                this.hitPoint = hitPoint;
                this.hitNormal = hitNormal;
                this.severity = severity;
                this.minimum = minimum;
                this.fullCountSeverity = fullCountSeverity;
                this.materialCap = materialCap;
                this.available = available;
            }

            internal List<FractureSolid> Run()
            {
                float strength = Mathf.InverseLerp(1f, fullCountSeverity, severity);
                int target = Mathf.Min(available, 2 + Mathf.FloorToInt(strength * (materialCap - 2) + 0.0001f));
                var pieces = new List<FractureSolid>(target) { solid };
                var exhausted = new HashSet<FractureSolid>();
                Vector3 size = solid.Bounds.size;
                float extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                Vector3 anchor = Vector3.Lerp(solid.Centroid, hitPoint, 0.58f);
                Vector3 direction = solid.Centroid - hitPoint + hitNormal * extent * 0.36f;
                bool planar = thinAxis.sqrMagnitude > 0.5f;
                if (planar)
                    direction = Vector3.ProjectOnPlane(direction, thinAxis);
                if (direction.sqrMagnitude < extent * extent * 0.000001f)
                    direction = sizeAxes[0] * extent;
                direction.Normalize();

                int cut = 0;
                while (pieces.Count < target)
                {
                    int largest = -1;
                    for (int i = 0; i < pieces.Count; i++)
                        if (!exhausted.Contains(pieces[i]) && (largest < 0 || pieces[i].Volume > pieces[largest].Volume))
                            largest = i;

                    if (largest < 0)
                        break;

                    FractureSolid candidate = pieces[largest];
                    if (TryCut(candidate, cut++, anchor, direction, minimum, planar, out var a, out var b))
                    {
                        pieces[largest] = a;
                        pieces.Add(b);
                    }
                    else
                        exhausted.Add(candidate);
                }
                return pieces;
            }

            private bool TryCut(FractureSolid candidate, int cut, Vector3 anchor, Vector3 direction, float minimum,
                bool planar, out FractureSolid a, out FractureSolid b)
            {
                Vector3 spinAxis = planar ? thinAxis : Vector3.Cross(direction,
                    Mathf.Abs(direction.y) < 0.85f ? Vector3.up : Vector3.right).normalized;
                for (int retry = 0; retry < 5; retry++)
                {
                    float angle = 47f + cut * 71f + retry * 23f;
                    Vector3 normal = Rotate(direction, spinAxis, angle);
                    if (!planar && cut > 0)
                        normal = Rotate(normal, direction, cut * 31f + retry * 17f);

                    float influence = cut == 0 ? 0.93f : 0.34f;
                    Vector3 point = Vector3.Lerp(candidate.Centroid, anchor, influence / (retry + 1));
                    point += normal * (candidate.Bounds.size.magnitude * (0.00039f + retry * 0.00057f));
                    if (candidate.TrySplit(normal, point, out a, out b) &&
                        a.Fits(sizeAxes, normal, minimum) && b.Fits(sizeAxes, normal, minimum))
                        return true;
                }

                // Leave an undersized region joined to its neighbor by retaining the unsplit parent.
                a = b = null;
                return false;
            }

            private static Vector3 Rotate(Vector3 vector, Vector3 axis, float degrees)
            {
                double radians = degrees * (Math.PI / 180.0);
                float cosine = (float)Math.Cos(radians);
                float sine = (float)Math.Sin(radians);
                return vector * cosine + Vector3.Cross(axis, vector) * sine +
                    axis * (Vector3.Dot(axis, vector) * (1f - cosine));
            }
        }

        private static Vector3[] MakeSizeAxes(Vector3 thin)
        {
            if (thin.sqrMagnitude < 0.5f)
                return new[] { Vector3.right, Vector3.up, Vector3.forward,
                    new Vector3(1, 1, 1).normalized, new Vector3(-1, 1, 1).normalized,
                    new Vector3(1, -1, 1).normalized, new Vector3(1, 1, -1).normalized };

            Vector3 axis = Vector3.Cross(thin, Mathf.Abs(thin.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var result = new Vector3[12];
            for (int i = 0; i < result.Length; i++)
                result[i] = Quaternion.AngleAxis(180f * i / result.Length, thin) * axis;
            return result;
        }

        internal bool TryReplace(List<FractureSolid> pieces, out FractureResult result)
        {
            result = default;
            var shards = new Rigidbody[pieces.Count];
            var colliders = new MeshCollider[pieces.Count];
            float volume = 0;
            foreach (FractureSolid piece in pieces)
                volume += piece.Volume;

            string rootName = name;
            Transform original = transform;
            PhysicsMaterial colliderMaterial = sourceColliders[0].sharedMaterial;
            float contactOffset = sourceColliders[0].contactOffset;
            ShadowCastingMode shadows = GetComponent<MeshRenderer>().shadowCastingMode;
            var fractions = new float[pieces.Count];
            for (int i = 0; i < pieces.Count; i++)
            {
                FractureSolid piece = pieces[i];
                fractions[i] = piece.Volume / volume;
                string shardName = $"{rootName}.{i + 1}";
                Mesh mesh = piece.CreateMesh(shardName);
                var shard = new GameObject(shardName);
                shard.SetActive(false);
                shard.transform.SetParent(original.parent, false);
                shard.transform.SetPositionAndRotation(original.position, original.rotation);
                shard.transform.localScale = original.localScale;
                shard.layer = gameObject.layer;

                shard.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer surface = shard.AddComponent<MeshRenderer>();
                surface.sharedMaterials = shardMaterials;
                surface.shadowCastingMode = shadows;
                var collider = shard.AddComponent<MeshCollider>();
                collider.convex = true;
                collider.cookingOptions = MeshColliderCookingOptions.EnableMeshCleaning |
                    MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;
                collider.contactOffset = contactOffset;
                collider.sharedMaterial = colliderMaterial;
                collider.sharedMesh = mesh;
                var rigid = shard.AddComponent<Rigidbody>();
                rigid.mass = body.mass * fractions[i];
                rigid.centerOfMass = piece.Centroid * scale; // Rigidbody COM ignores Transform scale.
                rigid.linearDamping = body.linearDamping;
                rigid.angularDamping = body.angularDamping;
                rigid.useGravity = body.useGravity;
                rigid.interpolation = body.interpolation;
                rigid.solverIterations = body.solverIterations;
                rigid.solverVelocityIterations = body.solverVelocityIterations;
                rigid.maxLinearVelocity = body.maxLinearVelocity;
                rigid.maxAngularVelocity = body.maxAngularVelocity;
                rigid.includeLayers = body.includeLayers;
                rigid.excludeLayers = body.excludeLayers;
                rigid.collisionDetectionMode = body.collisionDetectionMode == CollisionDetectionMode.Continuous ||
                    body.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic
                    ? CollisionDetectionMode.ContinuousSpeculative : body.collisionDetectionMode;
                BreakableBody breakable = shard.AddComponent<BreakableBody>();
                breakable.solid = piece;
                breakable.fractureWorld = fractureWorld;
                breakable.cutMaterial = cutMaterial;
                breakable.response = response;
                breakable.thinAxis = thinAxis;
                breakable.sizeAxes = sizeAxes;
                breakable.shardMaterials = shardMaterials;
                breakable.depth = depth + 1;
                breakable.scale = scale;
                breakable.ownedMesh = mesh;
                breakable.sourceColliders = new Collider[] { collider };
                shards[i] = rigid;
                colliders[i] = collider;
            }

            foreach (Rigidbody shard in shards)
            {
                shard.gameObject.SetActive(true);
                shard.ResetInertiaTensor();
            }

            // Convex cooking can fail for degenerate input or a collider exceeding PhysX limits.
            foreach (MeshCollider collider in colliders)
            {
                if (collider.bounds.size.sqrMagnitude > 0)
                    continue;
                Discard(shards);
                return false;
            }

            float speed = response.separationSpeed * Mathf.Clamp(hit.Severity - 0.7f, 0.3f, 1.7f);
            if (!FractureMomentum.TryTransfer(body, shards, speed, out FractureMomentum.Error error))
            {
                Discard(shards);
                return false;
            }

            gameObject.SetActive(false);
            Destroy(gameObject);
            for (int i = 0; i < shards.Length; i++)
                fractureWorld.TrackFragment(shards[i], colliders[i]);

            Array.Sort(fractions);
            string distribution = string.Join("|", Array.ConvertAll(fractions,
                value => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)));
            result = new FractureResult(hit, shards, error, depth + 1, rootName, distribution);
            return true;
        }

        private void Discard(Rigidbody[] shards)
        {
            foreach (Rigidbody shard in shards)
            {
                shard.gameObject.SetActive(false);
                Destroy(shard.gameObject);
            }
        }
    }
}
