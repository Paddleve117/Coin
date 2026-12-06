using System.Collections.Generic;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    internal static class CoinMapSelection
    {
        internal static List<CoinMapTile> InCellRectangle(CoinMapFloor floor, Vector2Int a, Vector2Int b)
        {
            var result = new List<CoinMapTile>();
            if (floor == null) return result;
            var min = Vector2Int.Min(a, b);
            var max = Vector2Int.Max(a, b);
            foreach (var tile in floor.EnumerateTiles())
            {
                var cell = tile.Cell;
                if (tile.isActiveAndEnabled && cell.x >= min.x && cell.x <= max.x && cell.y >= min.y && cell.y <= max.y)
                    result.Add(tile);
            }
            return result;
        }

        internal static bool TryOffset(Vector2Int cell, Vector2Int delta, out Vector2Int result) =>
            TryVector((long)cell.x + delta.x, (long)cell.y + delta.y, out result);

        internal static bool TryDelta(Vector2Int from, Vector2Int to, out Vector2Int result) =>
            TryVector((long)to.x - from.x, (long)to.y - from.y, out result);

        private static bool TryVector(long x, long y, out Vector2Int result)
        {
            result = default;
            if (x < int.MinValue || x > int.MaxValue || y < int.MinValue || y > int.MaxValue) return false;
            result = new Vector2Int((int)x, (int)y);
            return true;
        }
    }
}
