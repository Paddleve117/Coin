using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("Coin.Drag.EditModeTests")]

namespace Coin.Drag
{
    /// <summary>A world-space aim snapshot. Distances are in Unity units.</summary>
    public readonly struct CoinDragAim
    {
        public Vector3 HitPoint { get; }
        public Vector3 PlaneNormal { get; }
        public Vector3 PullVector { get; }
        public Vector3 LaunchDirection { get; }
        public float DragDistance { get; }
        public float DeadZoneRadius { get; }
        public float Pull01 { get; }
        public bool IsInDeadZone => DragDistance <= DeadZoneRadius;

        internal CoinDragAim(Vector3 hitPoint, Vector3 planeNormal, Vector3 dragVector,
            float deadZoneRadius, float maxPullDistance)
        {
            HitPoint = hitPoint;
            PlaneNormal = planeNormal;
            DragDistance = dragVector.magnitude;
            DeadZoneRadius = Mathf.Max(0f, deadZoneRadius);

            float maxPull = Mathf.Max(0.0001f, maxPullDistance);
            Vector3 pullDirection = DragDistance > 0f ? dragVector / DragDistance : Vector3.zero;
            PullVector = pullDirection * Mathf.Min(DragDistance, maxPull);
            LaunchDirection = -pullDirection;
            Pull01 = Mathf.Clamp01(DragDistance / maxPull);
        }
    }
}
