using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    internal sealed partial class CoinMapSceneTool
    {
        private readonly CoinMapPropEditService propService = new();
        private readonly List<CoinMapProp> propSelection = new();
        private bool editingProps;
        private float propOffset;
        private Vector3 propEuler;
        private Vector3 propAnchor;
        private Vector2 guiAnchor;
        private static readonly int PropControlHint = "CoinFlick.Map.SceneProps".GetHashCode();

        internal void ConfigureProps(CoinMapFloor nextFloor, GameObject nextPrefab, float height,
            Vector3 euler, MapToolMode nextMode, bool armed)
        {
            CancelGesture();
            ClearPrefabDrag();
            if (floor != nextFloor || !armed || !editingProps) { selection.Clear(); propSelection.Clear(); }
            editingProps = true;
            floor = nextFloor;
            prefab = nextPrefab;
            propOffset = height;
            propEuler = euler;
            mode = nextMode;
            Armed = armed;
            SceneView.RepaintAll();
        }

        private static Pose PropPose(CoinMapFloor target, Vector3 point, float height, Vector3 euler) =>
            new(point + target.transform.up * height, target.transform.rotation * Quaternion.Euler(euler));

        internal static MapEditResult ResolvePropDrop(CoinMapPropEditService edit, CoinMapFloor target,
            GameObject asset, Ray ray, float height, Vector3 euler, bool perform, System.Action<GameObject> onPlaced = null)
        {
            if (!edit.TryProject(target, ray, out var point))
                return new MapEditResult(MapEditStatus.InvalidTransform, "The drop has no valid floor intersection.");
            var pose = PropPose(target, point, height, euler);
            if (!perform) return edit.EvaluatePlacement(target, asset, pose);
            var result = edit.TryPlace(target, asset, pose, out _);
            if (result.Status != MapEditStatus.Ok) return result;
            onPlaced?.Invoke(asset);
            return new MapEditResult(MapEditStatus.Ok, $"Placed {asset.name} on floor {target.FloorIndex}.");
        }

        private void OnPropGui(SceneView view, Event evt)
        {
            int control = GUIUtility.GetControlID(PropControlHint, FocusType.Passive);
            if (owner == view && capturedControl != GUIUtility.hotControl) CancelGesture();
            if (evt.type == EventType.MouseLeaveWindow || evt.type == EventType.DragExited)
            {
                if (owner == view) CancelGesture();
                if (prefabDragView == view) ClearPrefabDrag();
                view.Repaint();
                return;
            }
            Vector3 point = default;
            bool hasPoint = EditorWindow.mouseOverWindow == view && !evt.alt && propService.TryProject(floor,
                HandleUtility.GUIPointToWorldRay(evt.mousePosition), out point);
            bool selecting = mode == MapToolMode.SelectMove || evt.shift;
            bool unmodified = (evt.modifiers & ~EventModifiers.Shift) == EventModifiers.None;
            bool canStart = hasPoint && unmodified && (selecting || prefab != null);
            switch (evt.GetTypeForControl(control))
            {
                case EventType.Layout:
                    if (canStart && GUIUtility.hotControl == 0) HandleUtility.AddDefaultControl(control);
                    break;
                case EventType.MouseMove:
                    view.Repaint();
                    break;
                case EventType.Repaint:
                    DrawProps(view, evt.mousePosition, point, hasPoint, selecting);
                    break;
                case EventType.MouseDown:
                    if (!canStart || evt.button != 0 || GUIUtility.hotControl != 0 || HandleUtility.nearestControl != control) return;
                    propAnchor = point;
                    guiAnchor = evt.mousePosition;
                    action = DragAction.Place;
                    if (selecting)
                    {
                        var hit = PickProp(view, evt.mousePosition);
                        action = hit == null ? DragAction.Box : DragAction.Move;
                        if (hit != null && !propSelection.Contains(hit)) { propSelection.Clear(); propSelection.Add(hit); }
                    }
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
                    var release = gesture.End(capturedControl, evt.mousePosition, hasPoint && unmodified);
                    CancelGesture();
                    if (release != PlacementRelease.Cancelled) CommitProp(view, point, evt.mousePosition, release);
                    evt.Use();
                    view.Repaint();
                    break;
            }
        }

        private void CommitProp(SceneView view, Vector3 point, Vector2 mouse, PlacementRelease release)
        {
            if (action == DragAction.Box)
            {
                propSelection.Clear();
                if (release == PlacementRelease.Drag)
                {
                    Rect rectangle = SelectionRect(guiAnchor, mouse);
                    foreach (var prop in propService.EnumerateProps(floor))
                        if (IsInFront(view, prop.transform.position) && rectangle.Contains(HandleUtility.WorldToGUIPoint(prop.transform.position)))
                            propSelection.Add(prop);
                }
                report($"Selected {propSelection.Count} prop(s).", false);
                return;
            }
            if (action == DragAction.Move)
            {
                if (release != PlacementRelease.Drag) return;
                var moved = propService.TryMove(floor, propSelection, point - propAnchor);
                if (moved.Status != MapEditStatus.NoChange)
                    report(moved.Status == MapEditStatus.Ok ? $"Moved {propSelection.Count} prop(s)." : moved.Message, moved.Status != MapEditStatus.Ok);
                return;
            }
            var result = propService.TryPlace(floor, prefab, PropPose(floor, point, propOffset, propEuler), out _);
            report(result.Status == MapEditStatus.Ok ? $"Placed {prefab.name}." : result.Message, result.Status != MapEditStatus.Ok);
        }

        private CoinMapProp PickProp(SceneView view, Vector2 mouse)
        {
            CoinMapProp picked = null;
            float best = float.PositiveInfinity;
            var ray = HandleUtility.GUIPointToWorldRay(mouse);
            foreach (var prop in propService.EnumerateProps(floor))
            {
                var position = prop.transform.position;
                if (!IsInFront(view, position)) continue;
                float score = (HandleUtility.WorldToGUIPoint(position) - mouse).sqrMagnitude;
                if (score > 18f * 18f)
                {
                    if (!TryBounds(prop.gameObject, out var b)) continue;
                    var localRay = new Ray(prop.transform.InverseTransformPoint(ray.origin), prop.transform.InverseTransformVector(ray.direction));
                    if (!b.IntersectRay(localRay)) continue;
                }
                if (score < best) { picked = prop; best = score; }
            }
            return picked;
        }

        private void DrawProps(SceneView view, Vector2 mouse, Vector3 point, bool hasPoint, bool selecting)
        {
            foreach (var prop in propSelection)
                if (prop != null) DrawOutline(prop.gameObject, new Pose(prop.transform.position, prop.transform.rotation), Selected);
            if (!hasPoint) return;
            if (owner == view && action == DragAction.Box)
            {
                Handles.BeginGUI();
                EditorGUI.DrawRect(SelectionRect(guiAnchor, mouse), new Color(.23f, .72f, 1f, .16f));
                Handles.EndGUI();
            }
            else if (owner == view && action == DragAction.Move)
            {
                var delta = point - propAnchor;
                var status = propService.EvaluateMove(floor, propSelection, delta).Status;
                foreach (var prop in propSelection)
                    if (prop != null) DrawOutline(prop.gameObject, new Pose(prop.transform.position + delta, prop.transform.rotation),
                        status == MapEditStatus.Ok ? Available : status == MapEditStatus.NoChange ? Selected : Rejected);
            }
            else if (!selecting || owner == view)
            {
                if (prefab != null) DrawPropPreview(prefab, point);
            }
        }

        private void DrawPropPreview(GameObject asset, Vector3 point)
        {
            var pose = PropPose(floor, point, propOffset, propEuler);
            var status = propService.EvaluatePlacement(floor, asset, pose).Status;
            var color = status == MapEditStatus.Ok ? Available : Rejected;
            DrawOutline(asset, pose, color);
            using (new Handles.DrawingScope(color))
            {
                var marker = point + floor.transform.up * .0005f;
                Handles.DrawWireDisc(marker, floor.transform.up, .006f);
                if (Mathf.Abs(propOffset) > .001f) Handles.DrawDottedLine(marker, pose.position, 3f);
            }
        }

        private static Rect SelectionRect(Vector2 a, Vector2 b) => Rect.MinMaxRect(Mathf.Min(a.x, b.x),
            Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

        private static bool IsInFront(SceneView view, Vector3 point) => view.camera != null && view.camera.WorldToViewportPoint(point).z > 0f;

        private static void DrawOutline(GameObject target, Pose pose, Color color)
        {
            if (!TryBounds(target, out var bounds)) bounds = new Bounds(Vector3.zero, Vector3.one * .02f);
            using (new Handles.DrawingScope(color, Matrix4x4.TRS(pose.position, pose.rotation, target.transform.localScale)))
                Handles.DrawWireCube(bounds.center, bounds.size);
        }

        private static bool TryBounds(GameObject target, out Bounds result)
        {
            result = default;
            bool any = false;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>())
            {
                var toRoot = target.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
                var b = renderer.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var local = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z);
                    var point = toRoot.MultiplyPoint3x4(local);
                    if (!any) { result = new Bounds(point, Vector3.zero); any = true; }
                    else result.Encapsulate(point);
                }
            }
            return any;
        }
    }
}
