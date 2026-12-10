using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CoinFlick.Map.Editor
{
    /// <summary>Edits free poses on one floor. Preview methods do not create objects or record Undo.</summary>
    public sealed class CoinMapPropEditService
    {
        private const string OrganizerName = "MapProps";
        private const string PlaceLabel = "Place Coin Map Prop";
        private const string MoveLabel = "Move Coin Map Props";
        private static readonly MapEditResult Ok = new MapEditResult(MapEditStatus.Ok, string.Empty);

        /// <summary>Projects onto the selected floor's mathematical surface, without snapping or Physics queries.</summary>
        public bool TryProject(CoinMapFloor floor, Ray ray, out Vector3 world)
        {
            world = default;
            return CoinMapEditContext.EvaluateFloor(floor).Status == MapEditStatus.Ok &&
                CoinMapEditContext.TryProject(floor.SurfacePlane, ray, out world);
        }

        /// <summary>Validates a world-space pose, independent of tile coverage and other props.</summary>
        public MapEditResult EvaluatePlacement(CoinMapFloor floor, GameObject prefabAsset, Pose worldPose) =>
            PreparePlacement(floor, prefabAsset, worldPose, out _, out _);

        /// <summary>Places a connected prefab and preserves the asset's authored root scale.</summary>
        public MapEditResult TryPlace(CoinMapFloor floor, GameObject prefabAsset, Pose worldPose, out CoinMapProp prop)
        {
            prop = null;
            var result = PreparePlacement(floor, prefabAsset, worldPose, out var organizer, out var localPose);
            if (result.Status != MapEditStatus.Ok) return result;

            var scene = floor.gameObject.scene;
            int group = BeginUndo(PlaceLabel);
            GameObject createdOrganizer = null;
            GameObject instance = null;
            try
            {
                if (organizer == null)
                {
                    createdOrganizer = new GameObject(OrganizerName);
                    SceneManager.MoveGameObjectToScene(createdOrganizer, scene);
                    organizer = createdOrganizer.transform;
                    organizer.SetParent(floor.transform, false);
                    Undo.RegisterCreatedObjectUndo(createdOrganizer, PlaceLabel);
                }

                instance = PrefabUtility.InstantiatePrefab(prefabAsset, organizer) as GameObject;
                if (instance == null) throw new InvalidOperationException("Prefab instantiation returned no object.");
                Undo.RegisterCreatedObjectUndo(instance, PlaceLabel);
                var placed = instance.GetComponent<CoinMapProp>();
                var instanceTransform = instance.transform;
                Undo.RegisterCompleteObjectUndo(instanceTransform, PlaceLabel);
                instanceTransform.SetLocalPositionAndRotation(localPose.position, localPose.rotation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(instanceTransform);
                CompleteUndo(scene, group);
                prop = placed;
                return Ok;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                // Clean up even if a failure occurred before registering creation.
                if (instance != null) Object.DestroyImmediate(instance);
                if (createdOrganizer != null) Object.DestroyImmediate(createdOrganizer);
                return new MapEditResult(MapEditStatus.Failed, $"Prop placement was rolled back: {exception.Message}");
            }
        }

        /// <summary>Enumerates editable prop roots directly under this floor's MapProps organizer.</summary>
        public IEnumerable<CoinMapProp> EnumerateProps(CoinMapFloor floor)
        {
            if (FindOrganizer(floor, out var organizer).Status != MapEditStatus.Ok || organizer == null)
                yield break;
            for (int i = 0; i < organizer.childCount; i++)
            {
                var child = organizer.GetChild(i);
                if (child.TryGetComponent<CoinMapProp>(out var prop) && IsEditableProp(prop, organizer))
                    yield return prop;
            }
        }

        /// <summary>Validates a world-space translation of prop roots on the same floor.</summary>
        public MapEditResult EvaluateMove(CoinMapFloor floor, IReadOnlyList<CoinMapProp> props, Vector3 worldDelta) =>
            PrepareMove(floor, props, worldDelta, out _, out _);

        /// <summary>Translates all props as one Undo operation without changing rotations, scales, or parents.</summary>
        public MapEditResult TryMove(CoinMapFloor floor, IReadOnlyList<CoinMapProp> props, Vector3 worldDelta)
        {
            var result = PrepareMove(floor, props, worldDelta, out var targets, out var destinations);
            if (result.Status != MapEditStatus.Ok) return result;

            int group = BeginUndo(MoveLabel);
            try
            {
                Undo.RegisterCompleteObjectUndo(targets, MoveLabel);
                for (int i = 0; i < targets.Length; i++)
                {
                    var target = (Transform)targets[i];
                    target.localPosition = destinations[i];
                    if (PrefabUtility.IsPartOfPrefabInstance(target))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                }
                CompleteUndo(floor.gameObject.scene, group);
                return Ok;
            }
            catch (Exception exception)
            {
                Undo.RevertAllDownToGroup(group);
                return new MapEditResult(MapEditStatus.Failed, $"Prop move was rolled back: {exception.Message}");
            }
        }

        private static MapEditResult PreparePlacement(CoinMapFloor floor, GameObject prefab, Pose worldPose,
            out Transform organizer, out Pose localPose)
        {
            localPose = default;
            var result = FindOrganizer(floor, out organizer);
            if (result.Status != MapEditStatus.Ok) return result;
            if (prefab == null || !PrefabUtility.IsPartOfPrefabAsset(prefab) || prefab.transform.parent != null ||
                !prefab.activeSelf || !prefab.TryGetComponent<CoinMapProp>(out var template) || !template.enabled ||
                prefab.TryGetComponent<CoinMapTile>(out _))
                return new MapEditResult(MapEditStatus.InvalidPrefab, "Use an active prefab asset with an enabled CoinMapProp on its root.");
            var rotation = worldPose.rotation;
            float rotationLengthSquared = Quaternion.Dot(rotation, rotation);
            if (!CoinMapEditContext.IsFinite(worldPose.position) || !float.IsFinite(rotationLengthSquared) ||
                Mathf.Abs(rotationLengthSquared - 1f) > 1e-4f)
                return new MapEditResult(MapEditStatus.InvalidTransform, "The prop pose needs a finite position and a unit rotation.");

            localPose = new Pose(floor.transform.InverseTransformPoint(worldPose.position),
                Quaternion.Inverse(floor.transform.rotation) * rotation);
            return CoinMapEditContext.IsFinite(localPose.position) ? Ok : InvalidDestination();
        }

        private static MapEditResult PrepareMove(CoinMapFloor floor, IReadOnlyList<CoinMapProp> props, Vector3 worldDelta,
            out Object[] targets, out Vector3[] destinations)
        {
            targets = null;
            destinations = null;
            var result = FindOrganizer(floor, out var organizer);
            if (result.Status != MapEditStatus.Ok) return result;
            if (organizer == null || props == null || props.Count == 0)
                return new MapEditResult(MapEditStatus.InvalidHierarchy, "Select props on the current floor.");
            if (!CoinMapEditContext.IsFinite(worldDelta)) return InvalidDestination();
            var localDelta = organizer.InverseTransformVector(worldDelta);
            if (!CoinMapEditContext.IsFinite(localDelta)) return InvalidDestination();

            var seen = new HashSet<CoinMapProp>();
            targets = new Object[props.Count];
            destinations = new Vector3[props.Count];
            bool changed = false;
            for (int i = 0; i < targets.Length; i++)
            {
                var prop = props[i];
                if (!IsEditableProp(prop, organizer) || !seen.Add(prop))
                    return new MapEditResult(MapEditStatus.InvalidHierarchy,
                        "Every selected prop must be editable, unique, and on the current floor.");
                var target = prop.transform;
                var start = target.localPosition;
                var end = start + localDelta;
                if (!CoinMapEditContext.IsFinite(end) || !CoinMapEditContext.IsFinite(organizer.TransformPoint(end))) return InvalidDestination();
                targets[i] = target;
                destinations[i] = end;
                changed |= !start.Equals(end);
            }

            return changed ? Ok : new MapEditResult(MapEditStatus.NoChange, string.Empty);
        }

        private static MapEditResult FindOrganizer(CoinMapFloor floor, out Transform organizer)
        {
            organizer = null;
            var result = CoinMapEditContext.EvaluateFloor(floor);
            if (result.Status != MapEditStatus.Ok) return result;
            var parent = floor.transform;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name != OrganizerName) continue;
                var rotation = child.localRotation;
                if (organizer != null || !child.gameObject.activeSelf || CoinMapEditContext.IsNotEditable(child) ||
                    PrefabUtility.IsPartOfPrefabInstance(child) || child.TryGetComponent<CoinMapProp>(out _) ||
                    child.TryGetComponent<CoinMapTile>(out _) || child.TryGetComponent<CoinMapFloor>(out _) ||
                    !child.localPosition.Equals(Vector3.zero) || !child.localScale.Equals(Vector3.one) ||
                    rotation.x != 0f || rotation.y != 0f || rotation.z != 0f || Mathf.Abs(rotation.w) != 1f)
                    return new MapEditResult(MapEditStatus.InvalidHierarchy,
                        "Use a single editable MapProps organizer with an identity local transform.");
                organizer = child;
            }
            return Ok;
        }

        private static bool IsEditableProp(CoinMapProp prop, Transform organizer) =>
            prop != null && prop.isActiveAndEnabled && prop.transform.parent == organizer && !CoinMapEditContext.IsNotEditable(prop.transform) &&
            (prop.hideFlags & HideFlags.NotEditable) == 0 && !prop.TryGetComponent<CoinMapTile>(out _) &&
            (!PrefabUtility.IsPartOfPrefabInstance(prop) || PrefabUtility.IsOutermostPrefabInstanceRoot(prop.gameObject));

        private static MapEditResult InvalidDestination() =>
            new MapEditResult(MapEditStatus.InvalidTransform, "The prop destination must be finite.");

        private static int BeginUndo(string label)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(label);
            return Undo.GetCurrentGroup();
        }

        private static void CompleteUndo(Scene scene, int group)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
            Undo.IncrementCurrentGroup();
        }
    }
}
