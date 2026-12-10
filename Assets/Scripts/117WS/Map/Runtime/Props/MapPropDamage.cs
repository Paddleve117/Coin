using UnityEngine;

namespace CoinFlick.Map
{
    public readonly struct MapPropDamage
    {
        public float Amount { get; }
        public GameObject Source { get; }
        public Vector3 Point { get; }

        public MapPropDamage(float amount, GameObject source = null, Vector3 point = default)
        {
            Amount = amount;
            Source = source;
            Point = point;
        }
    }
}
