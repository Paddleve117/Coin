using UnityEngine;

namespace Coin.FlickPhysics.Prototype
{
    internal sealed class TableContact : MonoBehaviour
    {
        internal Collider Table;
        internal Rigidbody Target;
        internal bool OnTable { get; private set; }
        internal bool HitTarget { get; private set; }
        internal Vector3 Point { get; private set; }
        internal Vector3 ContactCenter { get; private set; }
        internal Vector3 Normal { get; private set; }
        internal Vector3 Impulse { get; private set; }

        private void OnCollisionEnter(Collision collision)
        {
            UpdateSupport(collision);
            if (HitTarget || Target == null || collision.rigidbody != Target)
                return;

            HitTarget = true;
            var contact = collision.GetContact(0);
            Point = contact.point;
            ContactCenter = CoinFlickMotion.ContactCenter(collision);
            Normal = contact.normal;
            Impulse = collision.impulse;
        }

        private void OnCollisionStay(Collision collision) => UpdateSupport(collision);

        private void OnCollisionExit(Collision collision)
        {
            if (collision.collider == Table)
                OnTable = false;
        }

        private void UpdateSupport(Collision collision)
        {
            if (collision.collider != Table)
                return;

            OnTable = false;
            for (int index = 0; index < collision.contactCount; index++)
            {
                var contact = collision.GetContact(index);
                if (CoinFlickMotion.IsSupportingContact(contact))
                {
                    OnTable = true;
                    return;
                }
            }
        }
    }
}
