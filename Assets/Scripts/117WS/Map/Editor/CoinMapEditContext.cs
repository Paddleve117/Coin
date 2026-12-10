using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    // Both placement modes validate the same editable floor and project onto the same plane.
    internal static class CoinMapEditContext
    {
        internal static MapEditResult EvaluateFloor(CoinMapFloor floor)
        {
            if (floor == null || EditorApplication.isPlayingOrWillChangePlaymode || EditorUtility.IsPersistent(floor) ||
                PrefabStageUtility.GetCurrentPrefabStage() != null)
                return new MapEditResult(MapEditStatus.InvalidContext, "Select a scene floor in Edit Mode.");

            var scene = floor.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene) ||
                (!string.IsNullOrEmpty(scene.path) && !AssetDatabase.IsOpenForEdit(scene.path)))
                return new MapEditResult(MapEditStatus.InvalidContext, "The floor must be in an editable, loaded scene.");

            var root = floor.Root;
            if (!floor.isActiveAndEnabled || root == null || !root.isActiveAndEnabled ||
                !root.TryGetFloor(floor.FloorIndex, out var unique) || unique != floor ||
                PrefabUtility.IsPartOfPrefabInstance(floor.gameObject))
                return new MapEditResult(MapEditStatus.InvalidHierarchy,
                    "Use an active floor with a unique index directly under an active map root, outside prefab instances.");
            for (var current = floor.transform; current != null; current = current.parent)
                if (IsNotEditable(current))
                    return new MapEditResult(MapEditStatus.InvalidContext, "The floor or an ancestor is not editable.");
            if (!HasPlacementGeometry(floor))
                return new MapEditResult(MapEditStatus.InvalidTransform, "The floor hierarchy must be finite, horizontal, and unscaled.");
            return new MapEditResult(MapEditStatus.Ok, string.Empty);
        }

        internal static bool HasPlacementGeometry(CoinMapFloor floor)
        {
            if (floor == null || !IsFinite(floor.transform.position)) return false;
            // Check local transforms separately so opposite scale or tilt cannot cancel in ancestors.
            for (var current = floor.transform; current != null; current = current.parent)
                if (current.localScale != Vector3.one || current.localRotation * Vector3.up != Vector3.up) return false;
            return true;
        }

        internal static bool TryProject(Plane plane, Ray ray, out Vector3 point)
        {
            point = default;
            if (!IsFinite(ray.origin) || !IsFinite(ray.direction)) return false;
            float approach = Vector3.Dot(plane.normal, ray.direction);
            if (!float.IsFinite(approach) || Mathf.Abs(approach) < 1e-5f) return false;
            float distance = -plane.GetDistanceToPoint(ray.origin) / approach;
            if (!float.IsFinite(distance) || distance < 0f) return false;
            point = ray.GetPoint(distance);
            return IsFinite(point);
        }

        internal static bool IsNotEditable(Transform transform) =>
            ((transform.hideFlags | transform.gameObject.hideFlags) & HideFlags.NotEditable) != 0;

        internal static bool IsFinite(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
