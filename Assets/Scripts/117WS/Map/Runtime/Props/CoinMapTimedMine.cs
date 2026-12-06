using System;
using UnityEngine;

namespace CoinFlick.Map
{
    public enum MapPropMineState { Idle = 0, Armed = 1, Detonated = 2 }

    [DisallowMultipleComponent, RequireComponent(typeof(CoinMapProp), typeof(Rigidbody))]
    public sealed class CoinMapTimedMine : MonoBehaviour
    {
        [Header("Activation")]
        [SerializeField, Min(0f), Tooltip("Seconds from valid contact to detonation.")]
        private float _delaySeconds = 0.4f;
        [Tooltip("Requires CoinMapPropActivator on the other Rigidbody as well as a matching collider layer.")]
        [SerializeField] private LayerMask _activationLayers = ~0;
        [SerializeField, Range(-1f, 1f), Tooltip("Ignore upward support normals above this value.")]
        private float _maximumSupportNormalY = 0.65f;

        [Header("Shared Blast Settings")]
        [SerializeField, Tooltip("Which colliders are affected by the blast; independent of activation layers.")]
        private LayerMask _effectLayers = ~0;
        [SerializeField, Min(0f), Tooltip("Default blast radius in meters for both effects. Either channel can override it below.")]
        private float _effectRadius = 0.18f;

        [Header("Push · All Dynamic Bodies")]
        [SerializeField, Min(0f), InspectorName("Peak Push Impulse"), Tooltip("Center impulse, in N·s. Zero disables pushing.")]
        private float _impulse = 0.15f;
        [SerializeField, Min(0f), Tooltip("Meters. Zero uses the shared blast radius.")]
        private float _pushRadiusOverride;
        [SerializeField, Tooltip("X: normalized distance (center to edge). Y: fraction of peak impulse. Empty means linear.")]
        private AnimationCurve _pushFalloff = AnimationCurve.Linear(0f, 1f, 1f, 0f);

        [Header("Damage · Destructible Props Only")]
        [SerializeField, Min(0f), InspectorName("Peak Damage"), Tooltip("Center damage in HP. Zero disables blast damage.")]
        private float _damage = 1f;
        [SerializeField, Min(0f), Tooltip("Meters. Zero uses the shared blast radius.")]
        private float _damageRadiusOverride;
        [SerializeField, Tooltip("X: normalized distance (center to edge). Y: fraction of peak damage. Empty means linear.")]
        private AnimationCurve _damageFalloff = AnimationCurve.Linear(0f, 1f, 1f, 0f);

        [Header("Optional Visuals")]
        [SerializeField] private GameObject _armedIndicator;
        [SerializeField] private GameObject _spentIndicator;

        private CoinMapProp _prop;
        private Rigidbody _body;

        public MapPropMineState State { get; private set; }
        public float DelaySeconds => float.IsFinite(_delaySeconds) ? Mathf.Max(0f, _delaySeconds) : 0f;
        public float RemainingSeconds { get; private set; }
        public event Action<MapPropCollision> Armed;
        /// <summary>Reports the world position used for the effect, after applying it.</summary>
        public event Action<Vector3> Detonated;

        private void OnEnable()
        {
            _prop = GetComponent<CoinMapProp>();
            _body = GetComponent<Rigidbody>();
            _prop.Collided += OnImpact;
        }

        private void OnDisable() => _prop.Collided -= OnImpact;

        private void OnImpact(MapPropCollision hit)
        {
            if (!isActiveAndEnabled || State != MapPropMineState.Idle || !hit.IsExternalImpact(_body, _maximumSupportNormalY) ||
                (_activationLayers.value & (1 << hit.OtherCollider.gameObject.layer)) == 0 ||
                hit.OtherBody.TryGetComponent<CoinMapTimedMine>(out _) ||
                !hit.OtherBody.TryGetComponent<CoinMapPropActivator>(out var marker) || !marker.isActiveAndEnabled)
                return;

            RemainingSeconds = DelaySeconds;
            State = MapPropMineState.Armed;
            if (_armedIndicator != null)
                _armedIndicator.SetActive(true);
            Armed?.Invoke(hit);
        }

        private void FixedUpdate()
        {
            if (State != MapPropMineState.Armed || _prop.IsBroken)
                return;

            RemainingSeconds = Mathf.Max(0f, RemainingSeconds - Time.fixedDeltaTime);
            if (RemainingSeconds > 0.00001f)
                return;

            RemainingSeconds = 0f;
            State = MapPropMineState.Detonated;
            var center = _body.position;
            if (_armedIndicator != null)
                _armedIndicator.SetActive(false);
            if (_spentIndicator != null)
                _spentIndicator.SetActive(true);
            ApplyLocalEffect(center);
            Detonated?.Invoke(center);
        }

        private void ApplyLocalEffect(Vector3 center)
        {
            float pushRadius = MapPropRadialEffect.Radius(_pushRadiusOverride, _effectRadius);
            float damageRadius = MapPropRadialEffect.Radius(_damageRadiusOverride, _effectRadius);
            MapPropRadialEffect.Collect(gameObject.scene, center, Mathf.Max(pushRadius, damageRadius), _effectLayers,
                _prop, _body, IsOtherMine, out var bodies, out var props);

            foreach (var hit in bodies)
            {
                float amount = MapPropRadialEffect.Amount(_impulse, pushRadius, _pushFalloff, hit.Value);
                if (amount <= 0f) continue;
                var direction = hit.Key.worldCenterOfMass - center;
                hit.Key.AddForce((direction.sqrMagnitude > 0.000001f ? direction.normalized : Vector3.up) * amount,
                    ForceMode.Impulse);
            }
            foreach (var hit in props)
            {
                float amount = MapPropRadialEffect.Amount(_damage, damageRadius, _damageFalloff, hit.Value);
                if (amount > 0f && hit.Key != null)
                    hit.Key.TryApplyDamage(new MapPropDamage(amount, gameObject, center));
            }
        }

        private static bool IsOtherMine(CoinMapProp prop) => prop.TryGetComponent<CoinMapTimedMine>(out _);
    }
}
