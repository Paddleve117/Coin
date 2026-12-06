using System;
using UnityEngine;

namespace CoinFlick.Map
{
    public static class CoinGridMath
    {
        public const float CellSizeMeters = 0.05f;

        public static Vector3 CellToLocal(Vector2Int cell) =>
            new Vector3(cell.x * CellSizeMeters, 0f, cell.y * CellSizeMeters);

        public static Quaternion QuarterTurnsToLocalRotation(int quarterTurns) =>
            Quaternion.Euler(0f, (((quarterTurns % 4) + 4) % 4) * 90f, 0f);

        public static bool TryLocalToCell(Vector3 localPoint, out Vector2Int cell)
        {
            cell = default;
            if (!float.IsFinite(localPoint.y) || !TrySnap(localPoint.x, out int x) || !TrySnap(localPoint.z, out int z))
                return false;
            cell = new Vector2Int(x, z);
            return true;
        }

        private static bool TrySnap(float position, out int index)
        {
            index = default;
            if (!float.IsFinite(position)) return false;
            double snapped = Math.Floor((double)position / CellSizeMeters + 0.5d);
            if (snapped < int.MinValue || snapped > int.MaxValue) return false;
            index = (int)snapped;
            return true;
        }
    }
}
