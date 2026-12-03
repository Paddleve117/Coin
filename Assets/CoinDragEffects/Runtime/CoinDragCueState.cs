using System;
using System.Collections.Generic;
using UnityEngine;

namespace Coin.DragEffects
{
    /// <summary>
    /// Pure visual input payload consumed by <see cref="CoinDragVisuals"/>.
    /// Contains no physics solver or input-handling state.
    /// </summary>
    [Serializable]
    public struct CoinDragCueState
    {
        [Tooltip("Whether the coin is currently selected or hovered (controls outer selection ring).")]
        public bool IsSelected;

        [Tooltip("Whether a drag-slingshot interaction is currently active.")]
        public bool IsDragging;

        [Tooltip("World-space center of the coin. If zero and UseCoinTransformWhenUnset is true, uses target transform.")]
        public Vector3 CoinCenterWS;

        [Tooltip("World-space up normal of the tabletop/coin surface (defaults to Vector3.up when zero).")]
        public Vector3 SurfaceNormalWS;

        [Tooltip("Outer radius of the coin in world units (<= 0 falls back to auto/style radius).")]
        public float CoinRadius;

        [Tooltip("Optional explicit tabletop plane height along SurfaceNormalWS.")]
        public bool HasTablePlanePoint;

        [Tooltip("A world-space point lying on the tabletop plane (used for outer selection ring placement).")]
        public Vector3 TablePlanePointWS;

        [Tooltip("World-space click point P on the coin top surface.")]
        public Vector3 ClickPointWS;

        [Tooltip("World-space trailing-edge force application point E_back.")]
        public Vector3 BackEdgePointWS;

        [Tooltip("Whether BackEdgePointWS should be displayed.")]
        public bool HasBackEdgePoint;

        [Tooltip("Normalized world-space pullback direction on the surface plane (from P toward cursor).")]
        public Vector3 PullDirectionWS;

        [Tooltip("Normalized charge/pullback ratio in [0, 1].")]
        [Range(0f, 1f)]
        public float ChargeRatio;

        [Tooltip("Current distance in world units from deadzone center to cursor on the drag plane.")]
        public float DeadzoneDistance;

        [Tooltip("Configured deadzone radius in world units (<= 0 hides the deadzone ring).")]
        public float DeadzoneRadius;

        [Tooltip("Optional override center for the deadzone ring (defaults to ClickPointWS when false).")]
        public bool HasCustomDeadzoneCenter;

        [Tooltip("Custom world-space deadzone center when HasCustomDeadzoneCenter is true.")]
        public Vector3 DeadzoneCenterWS;

        /// <summary>External predicted trajectory polyline (already truncated to 1/3 arc length or first collision).</summary>
        [NonSerialized]
        public IReadOnlyList<Vector3> PredictionPointsWS;

        [Tooltip("Whether the external 1/3 prediction polyline ended due to an obstacle/coin impact.")]
        public bool PredictionTruncatedByCollision;
    }
}
