using UnityEngine;

namespace Coin.Playground.Lighting
{
    /// <summary>Marks an intact glass planchet. Attach it to the visual that is disabled at fracture.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class GlassLightSource : MonoBehaviour
    {
        [SerializeField] private MeshRenderer opaqueShadowProxy;

        private MeshFilter planchet;
        private MeshRenderer surface;
        private bool proxyWasEnabled;
        private bool hidingProxy;

        private void Awake()
        {
            planchet = GetComponent<MeshFilter>();
            surface = GetComponent<MeshRenderer>();
        }

        internal bool TryGetDisk(out Disk disk)
        {
            disk = default;
            if (!isActiveAndEnabled || !surface.enabled || !planchet.sharedMesh)
                return false;

            var material = surface.sharedMaterial;
            if (!material || !material.HasProperty("_IOR") || !material.HasProperty("_FaceAxis"))
                return false;

            Vector3 axis = ((Vector3)material.GetVector("_FaceAxis")).normalized;
            Vector3 right = Vector3.Cross(Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up, axis).normalized;
            if (right == Vector3.zero)
                return false;
            Vector3 up = Vector3.Cross(axis, right);
            Vector3 scaledRight = transform.TransformVector(right);
            Vector3 scaledUp = transform.TransformVector(up);
            Vector3 scaledAxis = transform.TransformVector(axis);
            Bounds bounds = planchet.sharedMesh.bounds;
            Vector3 size = bounds.extents;
            float radius = Mathf.Max(Extent(size, right) * scaledRight.magnitude, Extent(size, up) * scaledUp.magnitude);
            float halfThickness = Extent(size, axis) * scaledAxis.magnitude;
            if (radius < 0.0001f || halfThickness < 0.0001f)
                return false;

            disk = new Disk(transform.TransformPoint(bounds.center),
                Quaternion.LookRotation(scaledAxis, scaledUp), radius, halfThickness, material.GetFloat("_IOR"));
            return true;
        }

        internal void SuppressProxy(bool suppress)
        {
            if (!opaqueShadowProxy || hidingProxy == suppress)
                return;
            if (suppress)
            {
                proxyWasEnabled = opaqueShadowProxy.enabled;
                opaqueShadowProxy.enabled = false;
            }
            else
            {
                opaqueShadowProxy.enabled = proxyWasEnabled;
            }
            hidingProxy = suppress;
        }

        private void OnDisable() => SuppressProxy(false);

        private static float Extent(Vector3 halfSize, Vector3 direction) =>
            Vector3.Dot(halfSize, new Vector3(Mathf.Abs(direction.x), Mathf.Abs(direction.y), Mathf.Abs(direction.z)));

        internal readonly struct Disk
        {
            internal readonly Vector3 Center;
            internal readonly Quaternion Rotation;
            internal readonly Vector4 Optics;

            internal Disk(Vector3 center, Quaternion rotation, float radius, float halfThickness, float ior)
            {
                Center = center;
                Rotation = rotation;
                Optics = new Vector4(radius, halfThickness, Mathf.Max(1, ior),
                    Mathf.Min(halfThickness * 0.62f, radius * 0.08f));
            }
        }
    }
}
