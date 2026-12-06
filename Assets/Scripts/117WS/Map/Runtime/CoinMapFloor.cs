using System.Collections.Generic;
using UnityEngine;

namespace CoinFlick.Map
{
    public enum CellState { Empty, Occupied, Conflict }

    [DisallowMultipleComponent]
    public sealed class CoinMapFloor : MonoBehaviour
    {
        [SerializeField, Min(0)] private int _floorIndex = 0;
        public int FloorIndex => _floorIndex;
        public CoinMapRoot Root => transform.parent != null ? transform.parent.GetComponent<CoinMapRoot>() : null;
        public Plane SurfacePlane => new Plane(transform.up, transform.position);

        public Pose GetCellWorldPose(Vector2Int cell, int quarterTurns = 0) => new Pose(
            transform.TransformPoint(CoinGridMath.CellToLocal(cell)),
            transform.rotation * CoinGridMath.QuarterTurnsToLocalRotation(quarterTurns));

        public bool TryWorldToCell(Vector3 worldPoint, out Vector2Int cell) =>
            CoinGridMath.TryLocalToCell(transform.InverseTransformPoint(worldPoint), out cell);

        public float GetHeightAbovePlane(Vector3 worldPoint) => SurfacePlane.GetDistanceToPoint(worldPoint);

        public CellState GetCellCoverage(Vector2Int cell, out int mask) => GetCellCoverage(cell, out mask, out _);

        // Multiple complementary tiles are Occupied, but have no single tile to return.
        public CellState GetCellState(Vector2Int cell, out CoinMapTile tile) => GetCellCoverage(cell, out _, out tile);

        private CellState GetCellCoverage(Vector2Int cell, out int mask, out CoinMapTile single)
        {
            mask = 0;
            single = null;
            foreach (var candidate in EnumerateTiles())
            {
                if (candidate.Cell != cell) continue;
                int next = CoinTileFootprint.Mask(candidate.Shape, candidate.QuarterTurns);
                if (next == 0 || (mask & next) != 0)
                {
                    mask = 0;
                    single = null;
                    return CellState.Conflict;
                }
                single = mask == 0 ? candidate : null;
                mask |= next;
            }
            return mask == 0 ? CellState.Empty : CellState.Occupied;
        }

        public bool TryGetTileAtWorldPoint(Vector3 worldPoint, out CoinMapTile tile)
        {
            tile = null;
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            if (!CoinGridMath.TryLocalToCell(local, out var cell) || GetCellCoverage(cell, out _) != CellState.Occupied)
                return false;
            var offset = local - CoinGridMath.CellToLocal(cell);
            int sectors = CoinTileFootprint.SectorsAt(new Vector2(offset.x, offset.z));
            int best = int.MaxValue;
            // Inactive tiles still reserve authored coverage. At a shared diagonal the smaller mask wins.
            foreach (var candidate in EnumerateTiles())
            {
                if (candidate.Cell != cell) continue;
                int mask = CoinTileFootprint.Mask(candidate.Shape, candidate.QuarterTurns);
                if ((mask & sectors) == 0 || mask >= best) continue;
                tile = candidate;
                best = mask;
            }
            return tile != null;
        }

        public bool TryGetZoneAtWorldPoint(Vector3 worldPoint, out TileZone zone)
        {
            zone = default;
            if (!TryGetTileAtWorldPoint(worldPoint, out var tile)) return false;
            zone = tile.Zone;
            return true;
        }

        public IEnumerable<CoinMapTile> EnumerateTiles()
        {
            for (int i = 0; i < transform.childCount; i++)
                if (transform.GetChild(i).TryGetComponent(out CoinMapTile tile))
                    yield return tile;
        }
    }
}
