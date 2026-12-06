using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    internal enum PlacementRelease { Cancelled, Click, Drag }
    internal enum MapToolMode { Place, SelectMove }
    internal enum MapPrefabKind { None, Tile, Prop }
    internal enum PlacementBadge { Off, SelectMove, ChoosePrefab, On }

    internal sealed class PlacementGesture
    {
        private int? view;
        private Vector2 start;
        private bool dragged;
        private const float DragThreshold = 4f;

        internal static bool CanStart(int button, EventModifiers modifiers, bool hasCandidate) =>
            button == 0 && modifiers == EventModifiers.None && hasCandidate;

        internal void Begin(int viewId, Vector2 position)
        {
            view = viewId;
            start = position;
            dragged = false;
        }

        internal void Drag(int viewId, Vector2 position)
        {
            if (view == viewId && (position - start).sqrMagnitude > DragThreshold * DragThreshold)
                dragged = true;
        }

        internal PlacementRelease End(int viewId, Vector2 position, bool eligible)
        {
            if (view != viewId) return PlacementRelease.Cancelled;
            Drag(viewId, position);
            var release = !eligible ? PlacementRelease.Cancelled : dragged ? PlacementRelease.Drag : PlacementRelease.Click;
            Cancel();
            return release;
        }

        internal void Cancel() => view = null;
    }

    internal sealed partial class CoinMapSceneTool : IDisposable
    {
        private enum DragAction { Place, Box, Move }
        private static readonly int ControlHint = "CoinFlick.Map.ScenePlacement".GetHashCode();
        private static readonly Color Available = new Color(.23f, 1f, .44f);
        private static readonly Color Rejected = new Color(1f, .25f, .21f);
        private static readonly Color Selected = new Color(.23f, .72f, 1f);
        private readonly CoinMapEditService service = new CoinMapEditService();
        private readonly PlacementGesture gesture = new PlacementGesture();
        private readonly List<CoinMapTile> selection = new List<CoinMapTile>();
        private readonly Action<string, bool> report;
        private readonly Action<GameObject> prefabChanged;
        private readonly Action<int, Vector3> rotationChanged;
        private const float PropYawStep = 15f;
        private static GUIStyle badgeStyle;
        private SceneView owner;
        private int capturedControl;
        private DragAction action;
        private Vector2Int anchor;
        private CoinMapFloor floor;
        private GameObject prefab;
        private int turns;
        private MapToolMode mode;
        private GameObject draggedPrefab;
        private SceneView prefabDragView;
        private Ray prefabDragRay;

        internal bool Armed { get; private set; }

        internal PlacementBadge Badge
        {
            get
            {
                if (!Armed || floor == null || EditorApplication.isPlayingOrWillChangePlaymode ||
                    PrefabStageUtility.GetCurrentPrefabStage() != null) return PlacementBadge.Off;
                if (mode != MapToolMode.Place) return PlacementBadge.SelectMove;
                return GetPrefabKind(draggedPrefab != null ? draggedPrefab : prefab) == MapPrefabKind.None
                    ? PlacementBadge.ChoosePrefab : PlacementBadge.On;
            }
        }

        internal bool HandlePlacementScroll(Event evt, bool overScene)
        {
            if (!overScene || evt.type != EventType.ScrollWheel || evt.modifiers != EventModifiers.None ||
                !float.IsFinite(evt.delta.y) || evt.delta.y == 0f || Badge != PlacementBadge.On) return false;
            var kind = GetPrefabKind(draggedPrefab != null ? draggedPrefab : prefab);
            int step = evt.delta.y < 0f ? 1 : -1;
            if (kind == MapPrefabKind.Prop)
                propEuler.y = Mathf.Repeat(propEuler.y + PropYawStep * step, 360f);
            else
                turns = (turns + step) & 3;
            evt.Use(); // Runs before SceneView motion; handled wheel events do not zoom.
            rotationChanged?.Invoke(turns, propEuler);
            return true;
        }

        internal static void DrawPlacementBadge(Rect rect, PlacementBadge state)
        {
            if (Event.current.type != EventType.Repaint) return;
            var (label, fill, stripe) = state switch
            {
                PlacementBadge.On => ("PLACEMENT ON  ·  WHEEL ROTATES", new Color(.04f, .33f, .21f, .97f), Available),
                PlacementBadge.ChoosePrefab => ("PLACEMENT ON  ·  CHOOSE A PREFAB", new Color(.30f, .20f, .05f, .97f), new Color(1f, .74f, .2f)),
                PlacementBadge.SelectMove => ("SELECT / MOVE  ·  WHEEL ZOOMS", new Color(.07f, .25f, .39f, .97f), Selected),
                _ => ("PLACEMENT OFF  ·  WHEEL ZOOMS", new Color(.16f, .17f, .20f, .97f), new Color(.59f, .64f, .71f))
            };
            badgeStyle ??= new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip, normal = { textColor = Color.white }
            };
            EditorGUI.DrawRect(rect, fill);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 4f, rect.height), stripe);
            GUI.Label(rect, label, badgeStyle);
        }

        internal CoinMapSceneTool(Action<string, bool> report, Action<GameObject> prefabChanged, Action<int, Vector3> rotationChanged = null)
        {
            this.report = report;
            this.prefabChanged = prefabChanged;
            this.rotationChanged = rotationChanged;
            SceneView.duringSceneGui += OnSceneGui;
            DragAndDrop.AddDropHandlerV2(HandlePrefabDrop);
            Undo.undoRedoPerformed += OnUndo;
        }

        internal void Configure(CoinMapFloor nextFloor, GameObject nextPrefab, int nextTurns, MapToolMode nextMode, bool armed)
        {
            CancelGesture();
            ClearPrefabDrag();
            if (floor != nextFloor || !armed || editingProps) { selection.Clear(); propSelection.Clear(); }
            editingProps = false;
            floor = nextFloor;
            prefab = nextPrefab;
            turns = nextTurns;
            mode = nextMode;
            Armed = armed;
            SceneView.RepaintAll();
        }

        public void Dispose()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            DragAndDrop.RemoveDropHandlerV2(HandlePrefabDrop);
            Undo.undoRedoPerformed -= OnUndo;
            CancelGesture();
            ClearPrefabDrag();
            SceneView.RepaintAll();
        }

        private void OnUndo()
        {
            CancelGesture();
            ClearPrefabDrag();
            selection.RemoveAll(tile => tile == null || tile.Floor != floor);
            propSelection.RemoveAll(prop => prop == null || prop.transform.parent?.parent != floor?.transform);
            SceneView.RepaintAll();
        }

        private void CancelGesture()
        {
            if (capturedControl != 0 && GUIUtility.hotControl == capturedControl) GUIUtility.hotControl = 0;
            capturedControl = 0;
            owner = null;
            gesture.Cancel();
        }

        private void ClearPrefabDrag()
        {
            draggedPrefab = null;
            prefabDragView = null;
        }

        private void OnSceneGui(SceneView view)
        {
            var evt = Event.current;
            if (evt.type == EventType.Repaint)
            {
                float width = Mathf.Min(310f, Mathf.Max(1f, view.position.width - 24f));
                Handles.BeginGUI();
                try { DrawPlacementBadge(new Rect((view.position.width - width) * .5f, 12f, width, 25f), Badge); }
                finally { Handles.EndGUI(); }
            }
            if (!Armed) return;
            if (floor == null || EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                Pause();
                return;
            }

            if (HandlePlacementScroll(evt, EditorWindow.mouseOverWindow == view))
            {
                view.Repaint();
                return;
            }
            if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape)
            {
                Pause();
                evt.Use();
                return;
            }

            if (evt.type == EventType.Repaint && prefabDragView == view && draggedPrefab != null)
            {
                DrawPendingPrefab(draggedPrefab, prefabDragRay);
                return;
            }
            if (editingProps) { OnPropGui(view, evt); return; }
            int control = GUIUtility.GetControlID(ControlHint, FocusType.Passive);
            if (owner == view && capturedControl != GUIUtility.hotControl) CancelGesture();
            if (evt.type == EventType.MouseLeaveWindow || evt.type == EventType.DragExited)
            {
                if (owner == view) CancelGesture();
                if (prefabDragView == view) ClearPrefabDrag();
                view.Repaint();
                return;
            }

            bool overView = EditorWindow.mouseOverWindow == view;
            var placement = default(PlacementPreview);
            bool hasCandidate = overView && !evt.alt && CoinMapPlacementPreview.TryEvaluate(floor,
                HandleUtility.GUIPointToWorldRay(evt.mousePosition), turns, out placement);

            bool selecting = mode == MapToolMode.SelectMove || evt.shift;
            bool canStart = hasCandidate && (selecting || prefab != null) &&
                (evt.modifiers == EventModifiers.None || evt.modifiers == EventModifiers.Shift);
            switch (evt.GetTypeForControl(control))
            {
                case EventType.Layout:
                    if (canStart && GUIUtility.hotControl == 0) HandleUtility.AddDefaultControl(control);
                    break;
                case EventType.MouseMove:
                    view.Repaint();
                    break;
                case EventType.Repaint:
                    Draw(view, hasCandidate, placement, selecting);
                    break;
                case EventType.MouseDown:
                    if (GUIUtility.hotControl != 0 || HandleUtility.nearestControl != control ||
                        !PlacementGesture.CanStart(evt.button, evt.modifiers & ~EventModifiers.Shift, canStart)) return;
                    BeginAction(selecting, placement);
                    owner = view;
                    capturedControl = control;
                    GUIUtility.hotControl = control;
                    gesture.Begin(control, evt.mousePosition);
                    evt.Use();
                    break;
                case EventType.MouseDrag:
                    if (owner != view) return;
                    gesture.Drag(capturedControl, evt.mousePosition);
                    view.Repaint();
                    evt.Use();
                    break;
                case EventType.MouseUp:
                    if (owner != view || evt.button != 0) return;
                    bool eligible = hasCandidate && (evt.modifiers & ~EventModifiers.Shift) == EventModifiers.None;
                    var release = gesture.End(capturedControl, evt.mousePosition, eligible);
                    CancelGesture();
                    if (release != PlacementRelease.Cancelled) Commit(placement.Cell, release);
                    view.Repaint();
                    evt.Use();
                    break;
            }
        }

        // A supported Project asset determines which placement service to use, not the active tab.
        private DragAndDropVisualMode HandlePrefabDrop(UnityEngine.Object dropUpon, Vector3 worldPosition,
            Vector2 viewportPosition, Transform parent, bool perform)
        {
            var view = SceneView.currentDrawingSceneView;
            if (view == null || !CanDropPrefab()) return DragAndDropVisualMode.None;
            var assets = DragAndDrop.objectReferences;
            if (assets.Length != 1 || assets[0] is not GameObject asset || GetPrefabKind(asset) == MapPrefabKind.None)
            {
                ClearPrefabDrag();
                return DragAndDropVisualMode.None;
            }

            draggedPrefab = asset;
            prefabDragView = view;
            prefabDragRay = HandleUtility.GUIPointToWorldRay(viewportPosition);
            var result = RoutePrefabDrop(asset, prefabDragRay, perform);
            if (perform) ClearPrefabDrag();
            view.Repaint();
            return result; // SceneView calls AcceptDrag for accepted native drops.
        }

        internal static MapPrefabKind GetPrefabKind(GameObject asset)
        {
            if (asset == null || !PrefabUtility.IsPartOfPrefabAsset(asset)) return MapPrefabKind.None;
            if (asset.TryGetComponent<CoinMapProp>(out _)) return MapPrefabKind.Prop;
            return asset.TryGetComponent<CoinMapTile>(out _) ? MapPrefabKind.Tile : MapPrefabKind.None;
        }

        private bool CanDropPrefab() => Armed && floor != null && !EditorApplication.isPlayingOrWillChangePlaymode &&
            PrefabStageUtility.GetCurrentPrefabStage() == null;

        internal DragAndDropVisualMode RoutePrefabDrop(GameObject asset, Ray ray, bool perform)
        {
            var kind = GetPrefabKind(asset);
            if (!CanDropPrefab() || kind == MapPrefabKind.None) return DragAndDropVisualMode.None;
            var outcome = kind == MapPrefabKind.Prop
                ? ResolvePropDrop(propService, floor, asset, ray, propOffset, propEuler, perform)
                : ResolvePrefabDrop(service, floor, asset, ray, turns, perform);
            if (perform)
            {
                if (outcome.Status == MapEditStatus.Ok)
                {
                    if (kind == MapPrefabKind.Prop) ConfigureProps(floor, asset, propOffset, propEuler, MapToolMode.Place, true);
                    else Configure(floor, asset, turns, MapToolMode.Place, true);
                    prefabChanged?.Invoke(asset);
                }
                report(outcome.Message, outcome.Status != MapEditStatus.Ok);
            }
            return outcome.Status == MapEditStatus.Ok ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
        }

        private void DrawPendingPrefab(GameObject asset, Ray ray)
        {
            if (GetPrefabKind(asset) == MapPrefabKind.Prop)
            {
                if (propService.TryProject(floor, ray, out var point)) DrawPropPreview(asset, point);
            }
            else if (CoinMapPlacementPreview.TryEvaluate(floor, ray, turns, out var tile)) DrawTilePreview(asset, tile);
        }

        internal static MapEditResult ResolvePrefabDrop(CoinMapEditService editService, CoinMapFloor floor,
            GameObject asset, Ray ray, int turns, bool perform, Action<GameObject> onPlaced = null)
        {
            if (!CoinMapPlacementPreview.TryEvaluate(floor, ray, turns, out var preview))
                return new MapEditResult(MapEditStatus.InvalidTransform, "The drop has no valid floor intersection.");
            var request = new TilePlacementRequest(floor, asset, preview.Cell, turns);
            if (!perform) return editService.EvaluatePlacement(request);
            var result = editService.TryPlaceTile(request, out _);
            if (result.Status != MapEditStatus.Ok) return result;
            onPlaced?.Invoke(asset);
            return new MapEditResult(MapEditStatus.Ok, $"Placed cell {preview.Cell} on floor {floor.FloorIndex}.");
        }

        private void BeginAction(bool selecting, PlacementPreview placement)
        {
            anchor = placement.Cell;
            action = DragAction.Place;
            if (!selecting) return;
            action = DragAction.Box;
            if (!floor.TryGetTileAtWorldPoint(placement.WorldPoint, out var tile) || !tile.isActiveAndEnabled) return;
            selection.RemoveAll(item => item == null || item.Floor != floor);
            if (!selection.Contains(tile))
            {
                selection.Clear();
                selection.Add(tile);
            }
            action = DragAction.Move;
        }

        private void Commit(Vector2Int cell, PlacementRelease release)
        {
            if (action == DragAction.Place)
            {
                CommitPlacement(prefab, cell);
            }
            else if (action == DragAction.Box)
            {
                selection.Clear();
                if (release == PlacementRelease.Drag) selection.AddRange(CoinMapSelection.InCellRectangle(floor, anchor, cell));
                report($"Selected {selection.Count} tile(s) on floor {floor.FloorIndex}.", false);
            }
            else if (CoinMapSelection.TryDelta(anchor, cell, out var delta) && delta != Vector2Int.zero)
            {
                var result = service.TryMoveTiles(floor, selection, delta);
                bool ok = result.Status == MapEditStatus.Ok;
                report(ok ? $"Moved {selection.Count} tile(s) by {delta}." : result.Message, !ok);
            }
        }

        private void CommitPlacement(GameObject asset, Vector2Int cell)
        {
            var request = new TilePlacementRequest(floor, asset, cell, turns);
            var result = service.TryPlaceTile(request, out _);
            bool ok = result.Status == MapEditStatus.Ok;
            report(ok ? $"Placed cell {cell} on floor {floor.FloorIndex}." : result.Message, !ok);
        }

        private void Draw(SceneView view, bool hasCandidate, PlacementPreview placement, bool selecting)
        {
            foreach (var tile in selection)
                if (tile != null && tile.Floor == floor) DrawCell(floor.GetCellWorldPose(tile.Cell, tile.QuarterTurns), tile.Shape, Selected, .10f);
            if (!hasCandidate) return;
            if (owner == view && action == DragAction.Box)
            {
                DrawRectangle(anchor, placement.Cell);
            }
            else if (owner == view && action == DragAction.Move)
            {
                if (!CoinMapSelection.TryDelta(anchor, placement.Cell, out var delta)) return;
                var status = service.EvaluateMove(floor, selection, delta).Status;
                Color color = status == MapEditStatus.NoChange ? Selected : status == MapEditStatus.Ok ? Available : Rejected;
                foreach (var tile in selection)
                    if (tile != null && CoinMapSelection.TryOffset(tile.Cell, delta, out var target))
                        DrawCell(floor.GetCellWorldPose(target, tile.QuarterTurns), tile.Shape, color, .22f);
            }
            else if (!selecting || (owner == view && action == DragAction.Place))
            {
                if (prefab != null) DrawTilePreview(prefab, placement);
            }
        }

        private void DrawTilePreview(GameObject asset, PlacementPreview placement)
        {
            var request = new TilePlacementRequest(floor, asset, placement.Cell, turns);
            var shape = asset.TryGetComponent<CoinMapTile>(out var template) ? template.Shape : TileShape.Square;
            var status = service.EvaluatePlacement(request).Status;
            DrawCell(placement.WorldPose, shape, status == MapEditStatus.Ok ? Available : Rejected, .15f);
        }

        private void Pause()
        {
            if (editingProps) ConfigureProps(floor, prefab, propOffset, propEuler, mode, false);
            else Configure(floor, prefab, turns, mode, false);
            report("Placement paused.", false);
        }

        private void DrawRectangle(Vector2Int a, Vector2Int b)
        {
            var min = Vector2Int.Min(a, b);
            var max = Vector2Int.Max(a, b);
            const float step = CoinGridMath.CellSizeMeters;
            float x0 = (min.x - .5f) * step, x1 = (max.x + .5f) * step;
            float z0 = (min.y - .5f) * step, z1 = (max.y + .5f) * step;
            Vector3 Corner(float x, float z) => floor.transform.TransformPoint(x, .0007f, z);
            DrawQuad(new[] { Corner(x0, z0), Corner(x1, z0), Corner(x1, z1), Corner(x0, z1) }, Selected, .16f);
        }

        private static void DrawCell(Pose pose, TileShape shape, Color color, float opacity)
        {
            float h = CoinGridMath.CellSizeMeters * .5f;
            Vector3 Corner(float x, float z) => pose.position + pose.rotation * new Vector3(x, .0005f, z);
            if (shape == TileShape.RightTriangleHalf)
            {
                var outline = new[] { Corner(-h, h), Corner(-h, -h), Corner(h, -h), Corner(-h, h) };
                using (new Handles.DrawingScope(new Color(color.r, color.g, color.b, opacity)))
                    Handles.DrawAAConvexPolygon(outline[0], outline[1], outline[2]);
                using (new Handles.DrawingScope(color)) Handles.DrawAAPolyLine(2f, outline);
                return;
            }
            DrawQuad(new[] { Corner(-h, -h), Corner(h, -h), Corner(h, h), Corner(-h, h) }, color, opacity);
        }

        private static void DrawQuad(Vector3[] quad, Color color, float opacity) =>
            Handles.DrawSolidRectangleWithOutline(quad, new Color(color.r, color.g, color.b, opacity), color);
    }
}
