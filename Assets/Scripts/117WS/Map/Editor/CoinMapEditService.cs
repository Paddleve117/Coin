using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    public enum MapEditStatus
    {
        InvalidContext, InvalidHierarchy, InvalidTransform, InvalidPrefab,
        Occupied, ConflictingCell, Failed, Ok, NoChange
    }

    public readonly struct MapEditResult
    {
        internal MapEditResult(MapEditStatus status, string message)
        {
            Status = status;
            Message = message;
        }

        public MapEditStatus Status { get; }
        public string Message { get; }
    }

    public readonly struct TilePlacementRequest
    {
        public TilePlacementRequest(CoinMapFloor floor, GameObject prefabAsset, Vector2Int cell, int quarterTurns = 0)
        {
            Floor = floor;
            PrefabAsset = prefabAsset;
            Cell = cell;
            QuarterTurns = quarterTurns;
        }

        public CoinMapFloor Floor { get; }
        public GameObject PrefabAsset { get; }
        public Vector2Int Cell { get; }
        public int QuarterTurns { get; }
    }

    public sealed partial class CoinMapEditService
    {
        private const string UndoLabel = "Place Coin Map Tile";

        public MapEditResult EvaluatePlacement(in TilePlacementRequest request)
        {
            var floor = request.Floor;
            var verdict = CoinMapEditContext.EvaluateFloor(floor);
            if (verdict.Status != MapEditStatus.Ok) return verdict;
            var prefab = request.PrefabAsset;
            if (prefab == null || !PrefabUtility.IsPartOfPrefabAsset(prefab) ||
                prefab.transform.parent != null || !prefab.activeSelf || prefab.transform.localScale != Vector3.one ||
                !prefab.TryGetComponent<CoinMapTile>(out var template) || !template.enabled || template.SizeInCells != Vector2Int.one ||
                CoinTileFootprint.Mask(template.Shape, request.QuarterTurns) == 0)
                return new MapEditResult(MapEditStatus.InvalidPrefab, "Use an active, unit-scale prefab asset with an enabled CoinMapTile on its root.");

            int requested = CoinTileFootprint.Mask(template.Shape, request.QuarterTurns);
            return floor.GetCellCoverage(request.Cell, out int existing) switch
            {
                CellState.Occupied when (existing & requested) != 0 => new MapEditResult(MapEditStatus.Occupied, $"Cell {request.Cell} is already occupied."),
                CellState.Conflict => new MapEditResult(MapEditStatus.ConflictingCell, $"Cell {request.Cell} has overlapping tiles."),
                _ => new MapEditResult(MapEditStatus.Ok, string.Empty)
            };
        }

        public MapEditResult TryPlaceTile(in TilePlacementRequest request, out CoinMapTile tile)
        {
            tile = null;
            var verdict = EvaluatePlacement(request);
            if (verdict.Status != MapEditStatus.Ok) return verdict;

            var floor = request.Floor;
            var scene = floor.gameObject.scene;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoLabel);
            GameObject instance = null;
            bool registered = false;
            try
            {
                instance = PrefabUtility.InstantiatePrefab(request.PrefabAsset, scene) as GameObject;
                if (instance == null) throw new InvalidOperationException("Prefab instantiation returned no object.");
                Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
                registered = true;

                var placed = instance.GetComponent<CoinMapTile>();
                Undo.SetTransformParent(instance.transform, floor.transform, UndoLabel);
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { placed, instance.transform }, UndoLabel);
                int turns = ((request.QuarterTurns % 4) + 4) % 4;
                using (var serialized = new SerializedObject(placed))
                {
                    serialized.FindProperty("_cell").vector2IntValue = request.Cell;
                    serialized.FindProperty("_quarterTurns").intValue = turns;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                instance.transform.SetLocalPositionAndRotation(CoinGridMath.CellToLocal(request.Cell),
                    CoinGridMath.QuarterTurnsToLocalRotation(turns));
                instance.transform.localScale = Vector3.one;
                PrefabUtility.RecordPrefabInstancePropertyModifications(placed);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                EditorSceneManager.MarkSceneDirty(scene);
                Undo.CollapseUndoOperations(group);
                Undo.IncrementCurrentGroup();
                CoinZoneOutlineRefresh.Queue();
                tile = placed;
                return verdict;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                if (!registered && instance != null) UnityEngine.Object.DestroyImmediate(instance);
                return new MapEditResult(MapEditStatus.Failed, $"Placement was rolled back: {exception.Message}");
            }
        }
    }
}
