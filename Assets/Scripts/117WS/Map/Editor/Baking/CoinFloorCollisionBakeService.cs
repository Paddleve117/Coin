using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoinFlick.Map.Editor
{
    public enum CoinFloorCollisionBakeStatus { Unbaked, BakedStaticMesh, Stale, Error }

    public static class CoinFloorCollisionBakeService
    {
        private const string AssetRoot = "Assets/Scripts/117WS/Map/Generated/Collision";
        private const string OutputName = "BakedCollision";
        private const MeshColliderCookingOptions Cooking = MeshColliderCookingOptions.CookForFasterSimulation |
            MeshColliderCookingOptions.EnableMeshCleaning | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.UseFastMidphase;

        public static CoinFloorCollisionBakeStatus GetStatus(CoinMapFloor floor, out string message)
        {
            message = null;
            if (floor == null) { message = "Select a map floor."; return CoinFloorCollisionBakeStatus.Error; }
            if (!floor.TryGetComponent<CoinFloorCollisionBake>(out var bake)) return CoinFloorCollisionBakeStatus.Unbaked;
            if (!IsCurrent(floor, bake, out message)) return CoinFloorCollisionBakeStatus.Stale;
            return CoinFloorCollisionBakeStatus.BakedStaticMesh;
        }

        public static bool Bake(CoinMapFloor floor, out string message)
        {
            if (!CanEdit(floor, out message)) return false;
            floor.TryGetComponent<CoinFloorCollisionBake>(out var previous);
            Mesh mesh;
            CoinFloorCollisionSources sources;
            try
            {
                sources = CoinFloorCollisionSources.Analyze(floor, previous);
                if (sources.Colliders.Count == 0)
                {
                    if (previous != null && !Clear(floor, out message)) return false;
                    message = "No Geometry: no active bearing tile colliders.";
                    return true;
                }
                if (previous != null && IsCurrent(floor, previous, sources, out _))
                {
                    message = "Baked (Static Mesh).";
                    return true;
                }
                mesh = LoadOrCreateMesh(floor, sources);
            }
            catch (Exception error)
            {
                message = error.Message;
                return false;
            }

            int group = BeginUndo("Bake Floor Collision");
            try
            {
                if (previous != null) Restore(previous, true);
                RemoveOutput(previous);

                var bake = previous != null ? previous : Undo.AddComponent<CoinFloorCollisionBake>(floor.gameObject);
                var node = new GameObject(OutputName);
                Undo.RegisterCreatedObjectUndo(node, "Create Floor Collision");
                Undo.SetTransformParent(node.transform, floor.transform, false, "Parent Floor Collision");
                Undo.RegisterCompleteObjectUndo(node, "Configure Floor Collision");
                var profile = sources.Profile;
                node.layer = profile.gameObject.layer;
                var output = Undo.AddComponent<MeshCollider>(node);
                Undo.RegisterCompleteObjectUndo(output, "Configure Floor Collision");
                output.enabled = false;
                output.convex = false;
                output.cookingOptions = Cooking;
                output.sharedMaterial = profile.sharedMaterial;
                output.contactOffset = profile.contactOffset;
                output.includeLayers = profile.includeLayers;
                output.excludeLayers = profile.excludeLayers;
                output.layerOverridePriority = profile.layerOverridePriority;
                output.providesContacts = profile.providesContacts;
                output.sharedMesh = mesh;

                var states = sources.Colliders.Select(c => new CoinFloorCollisionBake.SourceState { Collider = c, Enabled = c.enabled }).ToArray();
                foreach (var state in states) SetEnabled(state.Collider, false, true);
                SetEnabled(output, true, true);
                Undo.RegisterCompleteObjectUndo(bake, "Record Floor Collision Bake");
                bake.SetBake(output, mesh, sources.Signature, states);
                Record(bake);
                Undo.CollapseUndoOperations(group);
                message = "Baked (Static Mesh).";
                return true;
            }
            catch (Exception error)
            {
                Undo.RevertAllDownToGroup(group);
                message = error.Message;
                return false;
            }
        }

        public static bool Clear(CoinMapFloor floor, out string message)
        {
            if (!CanEdit(floor, out message)) return false;
            if (!floor.TryGetComponent<CoinFloorCollisionBake>(out var bake)) { message = "Unbaked."; return true; }
            int group = BeginUndo("Clear Floor Collision Bake");
            try
            {
                Restore(bake, true);
                RemoveOutput(bake);
                Undo.DestroyObjectImmediate(bake);
                EditorSceneManager.MarkSceneDirty(floor.gameObject.scene);
                Undo.CollapseUndoOperations(group);
                message = "Unbaked.";
                return true;
            }
            catch (Exception error)
            {
                Undo.RevertAllDownToGroup(group);
                message = error.Message;
                return false;
            }
        }

        private static bool CanEdit(CoinMapFloor floor, out string message)
        {
            var scene = floor == null ? default : floor.gameObject.scene;
            if (EditorApplication.isPlayingOrWillChangePlaymode || !scene.IsValid() || !scene.isLoaded ||
                EditorSceneManager.IsPreviewScene(scene) || PrefabStageUtility.GetPrefabStage(floor.gameObject) != null)
                message = "Select an editable map floor in a scene outside Play Mode.";
            else if (string.IsNullOrEmpty(scene.path) || !scene.path.StartsWith("Assets/", StringComparison.Ordinal) || !AssetDatabase.IsOpenForEdit(scene.path))
                message = "Save the map scene under Assets and make it editable first.";
            else { message = null; return true; }
            return false;
        }

        private static Mesh LoadOrCreateMesh(CoinMapFloor floor, CoinFloorCollisionSources sources)
        {
            string sceneGuid = AssetDatabase.AssetPathToGUID(floor.gameObject.scene.path);
            var floorId = GlobalObjectId.GetGlobalObjectIdSlow(floor);
            if (string.IsNullOrEmpty(sceneGuid) || floorId.targetObjectId == 0 || floorId.assetGUID.ToString() != sceneGuid)
                throw new InvalidOperationException("Save this floor in the scene before baking.");
            string folder = $"{AssetRoot}/{sceneGuid}";
            string path = $"{folder}/{Hash128.Compute(floorId.ToString())}_{sources.Signature}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool temporary = mesh == null;
            try
            {
                if (temporary) mesh = CoinFloorCollisionMeshBuilder.Build(sources.Coverage, sources.Thickness);
                string cookError = null;
                void Capture(string text, string _, LogType level)
                {
                    if (level == LogType.Error || level == LogType.Exception || level == LogType.Assert) cookError ??= text;
                }
                Application.logMessageReceived += Capture;
                try { Physics.BakeMesh(mesh.GetEntityId(), false, Cooking); }
                finally { Application.logMessageReceived -= Capture; }
                if (cookError != null) throw new InvalidOperationException($"Mesh cooking failed: {cookError}");
                if (temporary)
                {
                    EnsureFolder(folder);
                    if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                        throw new InvalidOperationException("The generated mesh asset path is occupied by another asset.");
                    AssetDatabase.CreateAsset(mesh, path);
                    if (!AssetDatabase.Contains(mesh)) throw new InvalidOperationException("Could not persist the generated collision mesh.");
                    AssetDatabase.SaveAssetIfDirty(mesh);
                }
                return mesh;
            }
            catch
            {
                if (temporary && mesh != null && !AssetDatabase.Contains(mesh)) Object.DestroyImmediate(mesh);
                throw;
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            int slash = folder.LastIndexOf('/');
            var parent = folder.Substring(0, slash);
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, folder.Substring(slash + 1))))
                throw new InvalidOperationException($"Could not create folder {folder}.");
        }

        private static int BeginUndo(string label)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(label);
            return group;
        }

        private static void SetEnabled(Collider collider, bool enabled, bool undo)
        {
            if (collider == null || collider.enabled == enabled) return;
            if (undo) Undo.RegisterCompleteObjectUndo(collider, "Switch Floor Colliders");
            collider.enabled = enabled;
            Record(collider);
        }

        private static void Record(Component component)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            EditorUtility.SetDirty(component);
            if (component.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(component.gameObject.scene);
        }

        private static void Restore(CoinFloorCollisionBake bake, bool undo)
        {
            SetEnabled(bake.Output, false, undo);
            if (bake.IsStale) return; // Sources were already returned to the author.
            foreach (var source in bake.Sources) SetEnabled(source.Collider, source.Enabled, undo);
        }

        private static void RemoveOutput(CoinFloorCollisionBake bake)
        {
            if (bake == null || bake.Output == null) return;
            var output = bake.Output;
            if (output.transform.parent == bake.transform && output.name == OutputName && output.transform.childCount == 0 &&
                output.GetComponents<Component>().Length == 2)
                Undo.DestroyObjectImmediate(output.gameObject);
            else Undo.DestroyObjectImmediate(output); // Preserve any additional authored objects/components.
        }

        internal static bool IsCurrent(CoinMapFloor floor, CoinFloorCollisionBake bake, out string message)
        {
            if (bake.IsStale) { message = "Stale: sources restored; rebake or clear."; return false; }
            try { return IsCurrent(floor, bake, CoinFloorCollisionSources.Analyze(floor, bake), out message); }
            catch (Exception error) { message = error.Message; return false; }
        }

        private static bool IsCurrent(CoinMapFloor floor, CoinFloorCollisionBake bake, CoinFloorCollisionSources sources, out string message)
        {
            message = "Stale: bearing coverage or collider configuration changed; rebake or clear.";
            if (bake.IsStale || bake.SourceSignature != sources.Signature || sources.Colliders.Count == 0 ||
                sources.Colliders.Count != bake.Sources.Count) return false;
            var recorded = bake.Sources.Select(s => s.Collider).ToHashSet();
            if (recorded.Count != sources.Colliders.Count || sources.Colliders.Any(c => c.enabled || !recorded.Contains(c))) return false;
            message = "Stale: generated collider was modified or is missing; rebake or clear.";
            var output = bake.Output;
            if (output == null || bake.Mesh == null || output.sharedMesh != bake.Mesh || !output.enabled || output.convex || output.isTrigger ||
                !output.gameObject.activeSelf || output.transform.parent != floor.transform || output.attachedRigidbody != null ||
                output.attachedArticulationBody != null || output.cookingOptions != Cooking ||
                output.transform.localPosition != Vector3.zero || output.transform.localScale != Vector3.one ||
                output.transform.localRotation != Quaternion.identity || !CoinFloorCollisionSources.SettingsMatch(output, sources.Profile)) return false;
            message = "Baked (Static Mesh).";
            return true;
        }

        internal static bool RestoreIfStale(CoinFloorCollisionBake bake, out string message)
        {
            var floor = bake.GetComponent<CoinMapFloor>();
            if (IsCurrent(floor, bake, out message)) return false;
            if (bake.IsStale && (bake.Output == null || !bake.Output.enabled)) return false;
            Restore(bake, false);
            bake.MarkStale();
            Record(bake);
            return true;
        }
    }
}
