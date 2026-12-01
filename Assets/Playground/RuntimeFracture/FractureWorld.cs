using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.LowLevel;

namespace Coin.Playground.Fracture
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class FractureWorld : MonoBehaviour
    {
        [SerializeField, Min(2)] private int maxActiveFragments = 40;
        [SerializeField, Min(1)] private int replacementsPerFrame = 2;

        private readonly Queue<BreakableBody> requests = new Queue<BreakableBody>();
        private readonly List<Fragment> fragments = new();
        private int frame = -1;
        internal FrameWork Work;

        public int MaxActiveFragments => maxActiveFragments;
        public int ReplacementsPerFrame => replacementsPerFrame;
        public int ActiveFragments => ReconcileActiveFragments();
        public event Action<FractureImpact> ImpactThresholdReached;
        public event Action<FractureResult> Completed;

        private struct Fragment
        {
            internal readonly Rigidbody Body;
            internal readonly MeshCollider Collider;
            internal bool Admitted;

            internal Fragment(Rigidbody body, MeshCollider collider)
            {
                Body = body;
                Collider = collider;
                Admitted = true;
            }
        }

        internal struct FrameWork
        {
            internal int Impacts;
            internal int Replaced;
            internal int Generated;
            internal double ContactsMs;
            internal double GeometryMs;
            internal double SpawnMs;
        }

        private void Awake()
        {
            // Pay for starting the managed worker pool during scene loading.
            Task.Run(() => { }).GetAwaiter().GetResult();
            AutomaticPhysics.Register(this);
        }

        private void OnDestroy() => AutomaticPhysics.Unregister(this);

        internal void PreparePhysicsStep() => ReconcileActiveFragments();

        internal void BeginFrame()
        {
            if (frame == Time.frameCount)
                return;
            frame = Time.frameCount;
            Work = default;
        }

        internal void NoteContact(long start)
        {
            BeginFrame();
            Work.ContactsMs += MillisecondsSince(start);
        }

        internal void Request(BreakableBody body, FractureImpact impact)
        {
            BeginFrame();
            requests.Enqueue(body);
            Work.Impacts++;
            ImpactThresholdReached?.Invoke(impact);
        }

        private void LateUpdate()
        {
            BeginFrame();
            int availableWork = Mathf.Min(replacementsPerFrame, requests.Count);
            for (int i = 0; i < availableWork; i++)
            {
                BreakableBody body = requests.Dequeue();
                if (!body)
                    continue;

                body.DropRequest();
                if (!body.isActiveAndEnabled)
                    continue;
                int active = ActiveFragments;
                int available = AvailableFor(body, active);
                if (available < 2)
                    continue;

                if (i + 1 < availableWork && requests.TryPeek(out BreakableBody next) && CanPlanTogether(body, next, available))
                {
                    requests.Dequeue();
                    next.DropRequest();
                    i++;
                    ProcessPair(body, next, active, available);
                }
                else
                    ProcessOne(body, available);
            }
        }

        private int AvailableFor(BreakableBody body, int active) =>
            maxActiveFragments - active + (body.ReplacesActiveFragment ? 1 : 0);

        private static bool CanPlanTogether(BreakableBody first, BreakableBody second, int available)
        {
            if (!second || !second.isActiveAndEnabled)
                return false;

            // The first body's slot, if any, is already included in available.
            int required = first.FragmentLimit + second.FragmentLimit - (second.ReplacesActiveFragment ? 1 : 0);
            return required <= available;
        }

        private void ProcessPair(BreakableBody first, BreakableBody second, int active, int available)
        {
            BreakableBody.CutPlan firstPlan = first.Plan(available);
            BreakableBody.CutPlan secondPlan = second.Plan(AvailableFor(second, active));
            long start = Stopwatch.GetTimestamp();
            // Mesh cooking and scene changes stay on the main thread.
            Task<List<FractureSolid>> pending = Task.Run(secondPlan.Run);
            List<FractureSolid> firstPieces = firstPlan.Run();
            List<FractureSolid> secondPieces = pending.GetAwaiter().GetResult();
            Work.GeometryMs += MillisecondsSince(start);
            Complete(first, firstPieces);

            // A Completed subscriber may disable another body or change the active budget.
            if (!second || !second.isActiveAndEnabled)
                return;
            int remaining = AvailableFor(second, ActiveFragments);
            if (secondPieces.Count > remaining)
                ProcessOne(second, remaining);
            else
                Complete(second, secondPieces);
        }

        private void ProcessOne(BreakableBody body, int available)
        {
            if (available < 2)
                return;
            long start = Stopwatch.GetTimestamp();
            List<FractureSolid> pieces = body.Plan(available).Run();
            Work.GeometryMs += MillisecondsSince(start);
            Complete(body, pieces);
        }

        private void Complete(BreakableBody body, List<FractureSolid> pieces)
        {
            if (pieces.Count < 2)
                return;

            long start = Stopwatch.GetTimestamp();
            bool replaced = body.TryReplace(pieces, out FractureResult result);
            Work.SpawnMs += MillisecondsSince(start);
            if (!replaced)
                return;

            Work.Replaced++;
            Work.Generated += pieces.Count;
            Completed?.Invoke(result);
        }

        internal int TestSetActiveLimit(int limit)
        {
            int previous = maxActiveFragments;
            maxActiveFragments = limit;
            return previous;
        }

        internal void TrackFragment(Rigidbody body, MeshCollider collider) => fragments.Add(new Fragment(body, collider));

        internal static bool HasActivePhysics(Rigidbody body, MeshCollider collider) =>
            body && collider && body.gameObject.activeInHierarchy && !body.isKinematic &&
            body.detectCollisions && collider.enabled && collider.sharedMesh;

        private int ReconcileActiveFragments()
        {
            int occupied = 0;
            bool hasRestoreRequests = false;
            for (int i = fragments.Count - 1; i >= 0; i--)
            {
                Fragment fragment = fragments[i];
                if (!fragment.Body || !fragment.Collider)
                {
                    fragments.RemoveAt(i);
                    continue;
                }

                if (HasActivePhysics(fragment.Body, fragment.Collider))
                {
                    if (fragment.Admitted)
                        occupied++;
                    else
                        hasRestoreRequests = true;
                }
                else if (fragment.Admitted)
                {
                    fragment.Admitted = false;
                    fragments[i] = fragment;
                }
            }

            if (!hasRestoreRequests)
                return occupied;

            // Keep occupied slots. Tie-break simultaneous returns by fragment registration order.
            for (int i = 0; i < fragments.Count; i++)
            {
                Fragment fragment = fragments[i];
                if (fragment.Admitted || !HasActivePhysics(fragment.Body, fragment.Collider))
                    continue;

                if (occupied >= maxActiveFragments)
                {
                    fragment.Collider.enabled = false;
                    continue;
                }

                fragment.Admitted = true;
                fragments[i] = fragment;
                occupied++;
            }

            return occupied;
        }

        private static class AutomaticPhysics
        {
            private static readonly List<FractureWorld> worlds = new();

            private struct BeforePhysics { }

            internal static void Register(FractureWorld world)
            {
                if (worlds.Count == 0)
                {
                    PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
                    InsertBefore(ref loop, typeof(UnityEngine.PlayerLoop.FixedUpdate.PhysicsFixedUpdate),
                        () => Prepare(SimulationMode.FixedUpdate));
                    InsertBefore(ref loop, typeof(UnityEngine.PlayerLoop.PreUpdate.PhysicsUpdate),
                        () => Prepare(SimulationMode.Update));
                    PlayerLoop.SetPlayerLoop(loop);
                }
                worlds.Add(world);
            }

            internal static void Unregister(FractureWorld world) => worlds.Remove(world);

            private static void Prepare(SimulationMode mode)
            {
                if (worlds.Count == 0 || Physics.simulationMode != mode)
                    return;
                foreach (FractureWorld world in worlds)
                    world.PreparePhysicsStep();
            }

            private static bool InsertBefore(ref PlayerLoopSystem loop, Type target, PlayerLoopSystem.UpdateFunction run)
            {
                PlayerLoopSystem[] steps = loop.subSystemList;
                if (steps == null)
                    return false;
                for (int i = 0; i < steps.Length; i++)
                {
                    if (steps[i].type == target)
                    {
                        if (i > 0 && steps[i - 1].type == typeof(BeforePhysics))
                            return true;

                        var updated = new PlayerLoopSystem[steps.Length + 1];
                        Array.Copy(steps, 0, updated, 0, i);
                        updated[i] = new PlayerLoopSystem { type = typeof(BeforePhysics), updateDelegate = run };
                        Array.Copy(steps, i, updated, i + 1, steps.Length - i);
                        loop.subSystemList = updated;
                        return true;
                    }
                    if (InsertBefore(ref steps[i], target, run))
                        return true;
                }
                return false;
            }
        }

        internal static double MillisecondsSince(long tick) => (Stopwatch.GetTimestamp() - tick) * 1000.0 / Stopwatch.Frequency;
    }

    public readonly struct FractureImpact
    {
        public readonly BreakableBody Source;
        public readonly Vector3 Point;
        public readonly Vector3 LocalPoint;
        public readonly Vector3 Normal;
        public readonly Vector3 Impulse;
        public readonly int Frame;
        public readonly float NormalImpulse;
        public readonly float Severity;

        internal FractureImpact(BreakableBody source, Vector3 point, Vector3 localPoint, Vector3 normal,
            Vector3 impulse, float normalImpulse, float severity)
        {
            Source = source;
            Point = point;
            LocalPoint = localPoint;
            Normal = normal;
            Impulse = impulse;
            Frame = Time.frameCount;
            NormalImpulse = normalImpulse;
            Severity = severity;
        }
    }

    public readonly struct FractureResult
    {
        public readonly FractureImpact Impact;
        internal readonly Rigidbody[] Shards;
        public IReadOnlyList<Rigidbody> Fragments => Shards;
        internal readonly FractureMomentum.Error Error;
        public readonly int ReadyFrame;
        public readonly int Depth;
        public readonly string Name;
        internal readonly string Distribution;

        internal FractureResult(FractureImpact impact, Rigidbody[] shards, FractureMomentum.Error error,
            int depth, string name, string distribution)
        {
            Impact = impact;
            Shards = shards;
            Error = error;
            ReadyFrame = Time.frameCount;
            Depth = depth;
            Name = name;
            Distribution = distribution;
        }
    }
}
