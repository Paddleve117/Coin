using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Coin.FlickPhysics
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CoinFlickBody : MonoBehaviour
    {
        [SerializeField, Min(0.001f), Tooltip("Circular radius in world units.")]
        private float radius = 0.13f;
        [SerializeField, Tooltip("Geometric center in the Rigidbody's local space.")]
        private Vector3 localCenter;
        [SerializeField] private CoinFlickSettings motion = new();
        [SerializeField, Tooltip("Fixed colliders that support sliding. Include all tabletop surfaces to simulate.")]
        private Collider[] tabletop = Array.Empty<Collider>();
        [SerializeField, Tooltip("Collision geometry for prediction, including the full collider set of each target.")]
        private Collider[] predictionObstacles = Array.Empty<Collider>();
        [SerializeField, Min(1), Tooltip("Prediction returns false if the unobstructed shot has not stopped by this many ticks.")]
        private int predictionStepLimit = 300;

        private readonly HashSet<Collider> supports = new();
        private Rigidbody body;
        private CoinFlickShot? pending;
        private CoinFlickPredictor predictor;

        public CoinFlickSettings Motion => motion;

        /// <summary>Set the collision participants before play, or while the coin is resting.</summary>
        public void SetPredictionGeometry(Collider[] supportColliders, Collider[] obstacleColliders)
        {
            tabletop = supportColliders ?? Array.Empty<Collider>();
            predictionObstacles = obstacleColliders ?? Array.Empty<Collider>();
            supports.Clear();
        }

        private void Awake() => body = GetComponent<Rigidbody>();

        public bool TryResolveShot(Vector3 hitPoint, Vector3 planeNormal, Vector3 launchDirection,
            float pull01, out CoinFlickShot shot)
        {
            return CoinFlickMotion.TryResolve(transform.TransformPoint(localCenter), radius,
                hitPoint, planeNormal, launchDirection, pull01, motion, out shot);
        }

        /// <summary>Submit on valid release. The next FixedUpdate applies one impulse.</summary>
        public bool TryQueueShot(Vector3 hitPoint, Vector3 planeNormal, Vector3 launchDirection, float pull01)
        {
            if (!isActiveAndEnabled || body.isKinematic || pending.HasValue ||
                !TryResolveShot(hitPoint, planeNormal, launchDirection, pull01, out var shot))
                return false;

            pending = shot;
            return true;
        }

        /// <summary>Writes world-space coin center samples. FirstContactPoint is the separate surface hit.</summary>
        public bool TryPredict(Vector3 hitPoint, Vector3 planeNormal, Vector3 launchDirection,
            float pull01, List<Vector3> points, out CoinFlickPrediction result)
        {
            points.Clear();
            result = default;
            if (!isActiveAndEnabled || body.isKinematic || pending.HasValue ||
                !TryResolveShot(hitPoint, planeNormal, launchDirection, pull01, out var shot))
                return false;

            predictor ??= new CoinFlickPredictor();
            return predictor.Predict(body, tabletop, predictionObstacles, motion, shot,
                supports, Time.fixedDeltaTime, predictionStepLimit, points, out result);
        }

        internal void ConfigureReplica(CoinFlickSettings settings, Collider[] table, IEnumerable<Collider> supporting)
        {
            motion = settings;
            SetPredictionGeometry(table, null);
            supports.UnionWith(supporting);
        }

        private void FixedUpdate()
        {
            // Local physics scenes are advanced explicitly, including the prediction replicas.
            if (gameObject.scene.GetPhysicsScene() == Physics.defaultPhysicsScene)
                ApplyFixedStep();
        }

        // A caller that explicitly simulates its own PhysicsScene uses this before Simulate.
        internal Vector3 ApplyFixedStep()
        {
            if (body.isKinematic)
            {
                pending = null;
                return Vector3.zero;
            }

            if (pending is { } shot)
            {
                pending = null;
                CoinFlickMotion.Launch(body, shot, Vector3.zero);
            }
            return CoinFlickMotion.ApplySlide(body, supports.Count != 0, motion);
        }

        private void OnCollisionEnter(Collision collision) => UpdateSupport(collision);
        private void OnCollisionStay(Collision collision) => UpdateSupport(collision);
        private void OnCollisionExit(Collision collision) => supports.Remove(collision.collider);

        private void UpdateSupport(Collision collision)
        {
            var surface = collision.collider;
            if (Array.IndexOf(tabletop, surface) < 0)
                return;

            supports.Remove(surface);
            for (int index = 0; index < collision.contactCount; index++)
            {
                if (!CoinFlickMotion.IsSupportingContact(collision.GetContact(index)))
                    continue;
                supports.Add(surface);
                break;
            }
        }

        private void OnDisable()
        {
            pending = null;
            supports.Clear();
            predictor?.Dispose();
            predictor = null;
        }
    }
}
