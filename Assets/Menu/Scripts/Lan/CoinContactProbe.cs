using UnityEngine;

namespace Coin.Menu.Lan
{
    internal sealed class CoinContactProbe : MonoBehaviour
    {
        internal bool Hit;
        internal CoinContact Contact;

        private void OnCollisionEnter(Collision collision) => Observe(collision);
        private void OnCollisionStay(Collision collision) => Observe(collision);

        private void Observe(Collision collision)
        {
            if (collision.contactCount == 0)
                return;
            var selected = collision.GetContact(0);
            for (int i = 1; i < collision.contactCount; i++)
            {
                ContactPoint candidate = collision.GetContact(i);
                Vector3 a = candidate.point;
                Vector3 b = selected.point;
                if (a.x < b.x || (a.x == b.x && (a.y < b.y || (a.y == b.y && a.z < b.z))))
                    selected = candidate;
            }
            Hit = true;
            Contact = new CoinContact { point = selected.point, normal = selected.normal, impulse = collision.impulse };
        }
    }
}
