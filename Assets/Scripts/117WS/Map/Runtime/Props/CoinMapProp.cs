using System;
using UnityEngine;

namespace CoinFlick.Map
{
    [DisallowMultipleComponent]
    public sealed class CoinMapProp : MonoBehaviour
    {
        [SerializeField] private bool _movable;
        [SerializeField] private bool _destructible;
        [SerializeField, Min(0.001f)] private float _maxHealth = 1f;

        private float? _currentHealth;
        private Rigidbody _body;

        public bool Movable => _movable;
        public bool Destructible => _destructible;
        public float MaxHealth => float.IsFinite(_maxHealth) && _maxHealth > 0f ? _maxHealth : 1f;
        public float CurrentHealth => _currentHealth ?? MaxHealth;
        public bool IsBroken => _currentHealth == 0f;

        /// <summary>Reports contact enter, not continued contact; listeners can retain the snapshot.</summary>
        public event Action<MapPropCollision> Collided;
        /// <summary>Raised once, after health and physical/visual state have been updated.</summary>
        public event Action<MapPropDamage> Broken;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            if (_movable && _body == null)
                _body = gameObject.AddComponent<Rigidbody>();
            if (_body != null)
                _body.isKinematic = !_movable;
        }

        public bool TryApplyDamage(in MapPropDamage damage)
        {
            if (!isActiveAndEnabled || !Destructible || IsBroken ||
                !float.IsFinite(damage.Amount) || damage.Amount <= 0f)
                return false;

            _currentHealth = Mathf.Max(0f, CurrentHealth - damage.Amount);
            if (!IsBroken)
                return true;

            foreach (var collider in GetComponentsInChildren<Collider>(true))
                if (collider.GetComponentInParent<CoinMapProp>(true) == this)
                    collider.enabled = false;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                if (renderer.GetComponentInParent<CoinMapProp>(true) == this)
                    renderer.enabled = false;
            if (_body != null)
            {
                _body.detectCollisions = false;
                _body.isKinematic = true;
            }
            Broken?.Invoke(damage);
            return true;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (isActiveAndEnabled && !IsBroken && collision.contactCount > 0 && (_body == null || collision.rigidbody != _body))
                Collided?.Invoke(new MapPropCollision(collision));
        }
    }
}
