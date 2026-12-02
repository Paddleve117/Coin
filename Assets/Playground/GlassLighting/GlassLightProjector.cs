using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Coin.Playground.Lighting
{
    /// <summary>Projects only live, tagged planchets onto a bounded horizontal surface.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(300)]
    public sealed class GlassLightProjector : MonoBehaviour
    {
        private const int Resolution = 96;
        private const int Groups = Resolution / 8;
        private const int CoinLimit = 5;
        private const float DepthOffset = 0.0015f;
        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("Playground.GlassLight");

        private static readonly int SumId = Shader.PropertyToID("_TransportSum");
        private static readonly int TransportId = Shader.PropertyToID("_Transport");
        private static readonly int ResolutionId = Shader.PropertyToID("_Resolution");
        private static readonly int FootprintId = Shader.PropertyToID("_Footprint");
        private static readonly int DiskOpticsId = Shader.PropertyToID("_DiskOptics");
        private static readonly int DiskToWorldId = Shader.PropertyToID("_DiskToWorld");
        private static readonly int WorldToDiskId = Shader.PropertyToID("_WorldToDisk");
        private static readonly int LightPositionId = Shader.PropertyToID("_LightPosition");
        private static readonly int LightForwardId = Shader.PropertyToID("_LightForward");
        private static readonly int LightConeId = Shader.PropertyToID("_LightCone");
        private static readonly int ReceiverHeightId = Shader.PropertyToID("_ReceiverHeight");
        private static readonly int WorldToReceiverId = Shader.PropertyToID("_WorldToReceiver");

        [SerializeField] private ComputeShader transport;
        [SerializeField] private Shader projection;
        [SerializeField] private Transform sourceRoot;
        [SerializeField] private Light sourceLight;
        [Tooltip("World-horizontal plane at local Y=0, with local X and Z from -0.5 to +0.5.")]
        [SerializeField] private Transform receiver;
        [SerializeField] private Camera[] cameras;

        private readonly List<GlassLightSource> sources = new List<GlassLightSource>(CoinLimit);
        private readonly GlassLightSource[] managedSources = new GlassLightSource[CoinLimit];
        private readonly GlassLightSource[] nextManagedSources = new GlassLightSource[CoinLimit];
        private int managedCount;
        private readonly Slot[] slots = new Slot[CoinLimit];
        private GraphicsBuffer sum;
        private Material material;
        private Mesh quad;
        private int clear;
        private int trace;
        private int resolve;

        private sealed class Slot
        {
            internal readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
            internal RenderTexture Texture;
            internal bool HasMask;
            internal Vector3 Center;
            internal Quaternion Rotation;
            internal Vector4 Optics;
            internal Vector4 Footprint;
            internal Vector3 LightPosition;
            internal float Height;
        }

        private void OnEnable()
        {
            if (!transport || !projection || !sourceRoot || !sourceLight || !receiver || cameras == null || cameras.Length == 0)
            {
                Debug.LogWarning("Glass Light Projector requires a source root, light, receiver and zone cameras.", this);
                enabled = false;
                return;
            }

            const GraphicsFormat format = GraphicsFormat.R32G32_SFloat;
            if (!SystemInfo.supportsComputeShaders || !projection.isSupported ||
                !SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.LoadStore) ||
                !SystemInfo.IsFormatSupported(format, GraphicsFormatUsage.Sample))
            {
                Debug.LogWarning("Dynamic glass lighting is unavailable on the current graphics device.", this);
                enabled = false;
                return;
            }

            clear = transport.FindKernel("ClearTransport");
            trace = transport.FindKernel("TraceTransport");
            resolve = transport.FindKernel("ResolveTransport");
            sum = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Resolution * Resolution, sizeof(int));
            material = new Material(projection) { name = "Glass light projection (runtime)" };
            quad = new Mesh { name = "Glass light receiver quad" };
            quad.vertices = new[]
            {
                new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f),
                new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f)
            };
            quad.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            quad.UploadMeshData(true);
        }

        private void LateUpdate()
        {
            if (!sourceRoot || !receiver || !receiver.gameObject.activeInHierarchy ||
                !sourceLight || !sourceLight.isActiveAndEnabled ||
                sourceLight.intensity <= 0 ||
                (sourceLight.type != LightType.Point && sourceLight.type != LightType.Spot))
            {
                RestoreProxies();
                return;
            }

            int receiverLayerMask = 1 << receiver.gameObject.layer;
            int activeCameraMask = GetActiveCameraMask(receiverLayerMask);
            if (activeCameraMask == 0)
            {
                RestoreProxies();
                return;
            }

            using var sample = UpdateMarker.Auto();
            sourceRoot.GetComponentsInChildren(false, sources);
            Matrix4x4 worldToReceiver = receiver.worldToLocalMatrix;
            Vector3 receiverCenter = receiver.position;
            Vector3 right = receiver.TransformVector(Vector3.right);
            Vector3 forward = receiver.TransformVector(Vector3.forward);
            Vector2 receiverHalf = (XZAbs(right) + XZAbs(forward)) * 0.5f;
            Vector2 receiverXZ = XZ(receiverCenter);
            Vector3 lightPosition = sourceLight.transform.position;
            Vector3 lightForward = sourceLight.transform.forward;
            Vector4 cone = sourceLight.type == LightType.Spot
                ? new Vector4(Mathf.Cos(sourceLight.spotAngle * Mathf.Deg2Rad * 0.5f),
                    Mathf.Cos(sourceLight.innerSpotAngle * Mathf.Deg2Rad * 0.5f), sourceLight.range, 1)
                : new Vector4(0, 1, sourceLight.range, 0);

            int count = 0;
            foreach (var source in sources)
            {
                if (count == CoinLimit)
                    break;
                int sourceLayerMask = 1 << source.gameObject.layer;
                if ((activeCameraMask & sourceLayerMask) == 0)
                    continue;
                if (!source.TryGetDisk(out var disk))
                    continue;

                nextManagedSources[count] = source;
                if (TryGetFootprint(disk, lightPosition, receiverCenter.y, out Rect footprint))
                {
                    Vector2 min = Vector2.Max(footprint.min, receiverXZ - receiverHalf);
                    Vector2 max = Vector2.Min(footprint.max, receiverXZ + receiverHalf);
                    if (max.x > min.x && max.y > min.y)
                    {
                        Slot slot = GetSlot(count);
                        UpdateMask(slot, disk, footprint, lightPosition, receiverCenter.y);
                        Draw(slot, min, max, receiverCenter.y, worldToReceiver, lightPosition, lightForward, cone,
                            sourceLayerMask, receiverLayerMask);
                    }
                }
                count++;
            }
            SyncProxies(count);
        }

        private int GetActiveCameraMask(int receiverLayerMask)
        {
            int mask = 0;
            foreach (Camera camera in cameras)
            {
                if (camera && camera.isActiveAndEnabled && (camera.cullingMask & receiverLayerMask) != 0)
                    mask |= camera.cullingMask;
            }
            return mask;
        }

        private void SyncProxies(int nextCount)
        {
            for (int i = 0; i < managedCount; i++)
            {
                var previous = managedSources[i];
                if (previous && !ContainsSource(nextManagedSources, nextCount, previous))
                    previous.SuppressProxy(false);
                managedSources[i] = null;
            }
            for (int i = 0; i < nextCount; i++)
            {
                var next = nextManagedSources[i];
                next.SuppressProxy(true);
                managedSources[i] = next;
                nextManagedSources[i] = null;
            }
            managedCount = nextCount;
        }

        private static bool ContainsSource(GlassLightSource[] list, int count, GlassLightSource target)
        {
            for (int i = 0; i < count; i++)
            {
                if (list[i] == target)
                    return true;
            }
            return false;
        }

        private void RestoreProxies()
        {
            for (int i = 0; i < managedCount; i++)
            {
                if (managedSources[i])
                    managedSources[i].SuppressProxy(false);
                managedSources[i] = null;
            }
            managedCount = 0;
        }

        private static bool TryGetFootprint(GlassLightSource.Disk disk, Vector3 light, float receiverY, out Rect footprint)
        {
            footprint = default;
            Vector3 axis = disk.Rotation * Vector3.forward;
            float radius = disk.Optics.x;
            float halfThickness = disk.Optics.y;
            var extent = new Vector3(DiskExtent(axis.x, radius, halfThickness),
                DiskExtent(axis.y, radius, halfThickness), DiskExtent(axis.z, radius, halfThickness));
            if (disk.Center.y + extent.y <= receiverY || disk.Center.y + extent.y >= light.y - 0.001f)
                return false;

            Vector2 min = Vector2.one * float.PositiveInfinity;
            Vector2 max = Vector2.one * float.NegativeInfinity;
            for (int corner = 0; corner < 8; corner++)
            {
                var point = disk.Center + new Vector3((corner & 1) == 0 ? -extent.x : extent.x,
                    (corner & 2) == 0 ? -extent.y : extent.y, (corner & 4) == 0 ? -extent.z : extent.z);
                point.y = Mathf.Max(receiverY, point.y);
                float depth = (light.y - receiverY) / (light.y - point.y);
                Vector2 hit = XZ(light + (point - light) * depth);
                min = Vector2.Min(min, hit);
                max = Vector2.Max(max, hit);
            }
            var padding = Vector2.one * (radius * 0.6f);
            min -= padding;
            max += padding;
            footprint = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        private static float DiskExtent(float axis, float radius, float halfThickness) =>
            radius * Mathf.Sqrt(Mathf.Max(0, 1 - axis * axis)) + halfThickness * Mathf.Abs(axis);

        private static Vector2 XZ(Vector3 point) => new Vector2(point.x, point.z);
        private static Vector2 XZAbs(Vector3 point) => new Vector2(Mathf.Abs(point.x), Mathf.Abs(point.z));

        private Slot GetSlot(int index)
        {
            var slot = slots[index] ??= new Slot();
            if (!slot.Texture)
            {
                slot.Texture = new RenderTexture(new RenderTextureDescriptor(Resolution, Resolution,
                    GraphicsFormat.R32G32_SFloat, GraphicsFormat.None)
                {
                    enableRandomWrite = true,
                    useMipMap = true,
                    autoGenerateMips = false
                })
                {
                    name = "Glass light transport",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear
                };
                slot.Properties.SetTexture(TransportId, slot.Texture);
            }
            if (!slot.Texture.IsCreated())
            {
                slot.Texture.Create();
                slot.HasMask = false;
            }
            return slot;
        }

        private void UpdateMask(Slot slot, GlassLightSource.Disk disk, Rect rect, Vector3 light, float height)
        {
            var footprint = new Vector4(rect.xMin, rect.yMin, rect.width, rect.height);
            if (slot.HasMask && slot.Center.Equals(disk.Center) && slot.Rotation.Equals(disk.Rotation) &&
                slot.Optics.Equals(disk.Optics) && slot.Footprint.Equals(footprint) &&
                slot.LightPosition.Equals(light) && slot.Height == height)
                return;

            Matrix4x4 diskToWorld = Matrix4x4.TRS(disk.Center, disk.Rotation, Vector3.one);
            transport.SetInt(ResolutionId, Resolution);
            transport.SetVector(FootprintId, footprint);
            transport.SetVector(DiskOpticsId, disk.Optics);
            transport.SetVector(LightPositionId, light);
            transport.SetFloat(ReceiverHeightId, height);
            transport.SetMatrix(DiskToWorldId, diskToWorld);
            transport.SetMatrix(WorldToDiskId, diskToWorld.inverse);
            transport.SetBuffer(clear, SumId, sum);
            transport.SetBuffer(trace, SumId, sum);
            transport.SetBuffer(resolve, SumId, sum);
            transport.SetTexture(resolve, TransportId, slot.Texture);
            transport.Dispatch(clear, Groups, Groups, 1);
            transport.Dispatch(trace, Groups * 2, Groups * 2, 1);
            transport.Dispatch(resolve, Groups, Groups, 1);
            slot.Texture.GenerateMips();

            slot.HasMask = true;
            slot.Center = disk.Center;
            slot.Rotation = disk.Rotation;
            slot.Optics = disk.Optics;
            slot.Footprint = footprint;
            slot.LightPosition = light;
            slot.Height = height;
            slot.Properties.SetVector(FootprintId, footprint);
        }

        private void Draw(Slot slot, Vector2 min, Vector2 max, float height, Matrix4x4 worldToReceiver,
            Vector3 light, Vector3 lightForward, Vector4 cone, int sourceLayerMask, int receiverLayerMask)
        {
            slot.Properties.SetMatrix(WorldToReceiverId, worldToReceiver);
            slot.Properties.SetVector(LightPositionId, light);
            slot.Properties.SetVector(LightForwardId, lightForward);
            slot.Properties.SetVector(LightConeId, cone);
            Vector2 middle = (min + max) * 0.5f;
            Vector2 size = max - min;
            var center = new Vector3(middle.x, height + DepthOffset, middle.y);
            var draw = new RenderParams(material)
            {
                matProps = slot.Properties,
                worldBounds = new Bounds(center, new Vector3(size.x, 0.01f, size.y)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                layer = receiver.gameObject.layer
            };
            var matrix = Matrix4x4.TRS(center, Quaternion.identity, new Vector3(size.x, 1, size.y));
            foreach (Camera camera in cameras)
            {
                if (!camera || !camera.isActiveAndEnabled)
                    continue;
                if ((camera.cullingMask & sourceLayerMask) == 0 || (camera.cullingMask & receiverLayerMask) == 0)
                    continue;
                draw.camera = camera;
                Graphics.RenderMesh(draw, quad, 0, matrix);
            }
        }

        private void OnDisable()
        {
            RestoreProxies();
            sum?.Dispose();
            sum = null;
            foreach (var slot in slots)
            {
                if (slot == null || !slot.Texture)
                    continue;
                slot.Texture.Release();
                Destroy(slot.Texture);
                slot.Texture = null;
            }
            if (quad)
                Destroy(quad);
            if (material)
                Destroy(material);
        }
    }
}
