using UnityEngine;

namespace CoinFlick.Map
{
    /// <summary>Opt-in marker on a dynamic body's Rigidbody object for triggering map mines.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class CoinMapPropActivator : MonoBehaviour { }
}
