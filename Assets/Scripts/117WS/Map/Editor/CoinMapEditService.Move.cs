using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    public sealed partial class CoinMapEditService
    {
        private const string MoveUndoLabel = "Move Coin Map Tiles";

        public MapEditResult EvaluateMove(CoinMapFloor floor, IReadOnlyList<CoinMapTile> tiles, Vector2Int delta)
        {
            var result = CoinMapEditContext.EvaluateFloor(floor);
            if (result.Status != MapEditStatus.Ok) return result;
            if (tiles == null || tiles.Count == 0)
                return new MapEditResult(MapEditStatus.InvalidHierarchy, "Select tiles on the current floor.");

            var selected = new HashSet<CoinMapTile>();
            var origins = new Dictionary<Vector2Int, int>();
            var destinations = new Dictionary<Vector2Int, int>();
            foreach (var tile in tiles)
            {
                if (tile == null || tile.Floor != floor || !tile.isActiveAndEnabled || !selected.Add(tile) ||
                    CoinMapEditContext.IsNotEditable(tile.transform))
                    return new MapEditResult(MapEditStatus.InvalidHierarchy, "Every selected tile must be editable and on the current floor.");
                int mask = CoinTileFootprint.Mask(tile.Shape, tile.QuarterTurns);
                origins.TryGetValue(tile.Cell, out int originMask);
                if (mask == 0 || (originMask & mask) != 0)
                    return new MapEditResult(MapEditStatus.ConflictingCell, "Selected tiles overlap at their starting cell.");
                if (!CoinMapSelection.TryOffset(tile.Cell, delta, out var cell))
                    return new MapEditResult(MapEditStatus.InvalidTransform, "Destination is outside the grid range.");
                origins[tile.Cell] = originMask | mask;
                destinations.TryGetValue(cell, out int destinationMask);
                destinations[cell] = destinationMask | mask;
            }

            if (delta == Vector2Int.zero) return new MapEditResult(MapEditStatus.NoChange, string.Empty);
            foreach (var tile in floor.EnumerateTiles())
            {
                if (selected.Contains(tile)) continue;
                int mask = CoinTileFootprint.Mask(tile.Shape, tile.QuarterTurns);
                if (origins.TryGetValue(tile.Cell, out var origin) && (mask == 0 || (origin & mask) != 0))
                    return new MapEditResult(MapEditStatus.ConflictingCell, $"Starting cell {tile.Cell} contains overlapping tiles.");
                if (destinations.TryGetValue(tile.Cell, out var destination) && (mask == 0 || (destination & mask) != 0 ||
                    floor.GetCellCoverage(tile.Cell, out _) == CellState.Conflict))
                    return new MapEditResult(MapEditStatus.Occupied, $"Destination cell {tile.Cell} is already occupied.");
            }
            return new MapEditResult(MapEditStatus.Ok, string.Empty);
        }

        public MapEditResult TryMoveTiles(CoinMapFloor floor, IReadOnlyList<CoinMapTile> tiles, Vector2Int delta)
        {
            var verdict = EvaluateMove(floor, tiles, delta);
            if (verdict.Status != MapEditStatus.Ok) return verdict;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(MoveUndoLabel);
            try
            {
                var undoTargets = new List<UnityEngine.Object>();
                foreach (var tile in tiles)
                {
                    undoTargets.Add(tile);
                    undoTargets.Add(tile.transform);
                }
                Undo.RegisterCompleteObjectUndo(undoTargets.ToArray(), MoveUndoLabel);
                foreach (var tile in tiles)
                {
                    if (!CoinMapSelection.TryOffset(tile.Cell, delta, out var cell))
                        throw new InvalidOperationException("Destination is outside the grid range.");
                    using (var serialized = new SerializedObject(tile))
                    {
                        serialized.FindProperty("_cell").vector2IntValue = cell;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                    tile.transform.SetLocalPositionAndRotation(CoinGridMath.CellToLocal(cell),
                        CoinGridMath.QuarterTurnsToLocalRotation(tile.QuarterTurns));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(tile);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(tile.transform);
                }
                EditorSceneManager.MarkSceneDirty(floor.gameObject.scene);
                Undo.CollapseUndoOperations(group);
                Undo.IncrementCurrentGroup();
                CoinZoneOutlineRefresh.Queue();
                return verdict;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                return new MapEditResult(MapEditStatus.Failed, $"Move was rolled back: {exception.Message}");
            }
        }
    }
}
