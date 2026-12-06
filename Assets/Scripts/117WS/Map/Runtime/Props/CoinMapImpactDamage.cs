using System.Collections.Generic;
using UnityEngine;

namespace CoinFlick.Map
{
    [DisallowMultipleComponent, RequireComponent(typeof(CoinMapProp))]
    public sealed class CoinMapImpactDamage : MonoBehaviour
    {
        [Header("Impact Damage · Kinetic Energy")]
        [SerializeField, Min(0f), Tooltip("Minimum normal impact energy in joules. Below it, no HP is lost.")]
        private float _minimumImpactEnergy = 0.01f;
        [SerializeField, Min(0f), Tooltip("HP lost per joule once the energy threshold is reached.")]
        private float _damagePerJoule = 2.5f;
        [SerializeField, Range(-1f, 1f), Tooltip("Ignore contacts with a more upward normal, such as support from below.")]
        private float _maximumSupportNormalY = 0.65f;

        private readonly HashSet<Rigidbody> _hitThisStep = new();
        private CoinMapProp _prop;
        private Rigidbody _body;

        private void OnEnable()
        {
            _prop = GetComponent<CoinMapProp>();
            _body = GetComponent<Rigidbody>();
            _prop.Collided += OnImpact;
        }

        private void OnDisable()
        {
            _prop.Collided -= OnImpact;
            _hitThisStep.Clear();
        }

        private void FixedUpdate() => _hitThisStep.Clear();

        private void OnImpact(MapPropCollision hit)
        {
            if (!isActiveAndEnabled || !_prop.Destructible || _prop.IsBroken ||
                !hit.IsExternalImpact(_body, _maximumSupportNormalY)) return;

            float speed = hit.NormalApproachSpeed;
            float energy = 0.5f * hit.OtherBody.mass * speed * speed;
            if (!float.IsFinite(energy) || energy <= 0f || energy < _minimumImpactEnergy || !_hitThisStep.Add(hit.OtherBody))
                return;
            _prop.TryApplyDamage(new MapPropDamage(energy * _damagePerJoule, hit.OtherObject, hit.Point));
        }
    }
}
