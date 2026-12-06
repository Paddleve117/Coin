using UnityEngine;

namespace CoinFlick.Map.Editor
{
    public readonly struct PlacementPreview
    {
        internal PlacementPreview(Vector2Int cell, Pose worldPose, CellState state, Vector3 worldPoint)
        {
            Cell = cell;
            WorldPose = worldPose;
            State = state;
            WorldPoint = worldPoint;
        }

        public Vector2Int Cell { get; }
        public Pose WorldPose { get; }
        public CellState State { get; }
        public Vector3 WorldPoint { get; }
    }

    // Geometry and occupancy only: no SceneView input, prefab creation, or Undo.
    public static class CoinMapPlacementPreview
    {
        public static bool TryEvaluate(CoinMapFloor floor, Ray ray, int quarterTurns, out PlacementPreview preview)
        {
            preview = default;
            if (floor == null || !floor.isActiveAndEnabled) return false;
            var root = floor.Root;
            if (root == null || !root.isActiveAndEnabled || !root.TryGetFloor(floor.FloorIndex, out var uniqueFloor)
                || uniqueFloor != floor || !CoinMapEditContext.HasPlacementGeometry(floor)) return false;

            if (!CoinMapEditContext.TryProject(floor.SurfacePlane, ray, out var point) ||
                !floor.TryWorldToCell(point, out var cell)) return false;

            preview = new PlacementPreview(cell, floor.GetCellWorldPose(cell, quarterTurns), floor.GetCellState(cell, out _), point);
            return true;
        }
    }
}
