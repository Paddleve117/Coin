using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    [InitializeOnLoad]
    internal static class CoinZoneOutlineRefresh
    {
        internal const string MaterialPath = "Assets/Scripts/117WS/Map/Visuals/ZoneFX/CoinZoneFX.mat";
        private static bool queued;

        static CoinZoneOutlineRefresh()
        {
            ObjectChangeEvents.changesPublished += Changed;
            Undo.undoRedoPerformed += Queue;
            EditorSceneManager.sceneOpened += (_, _) => Queue();
            EditorApplication.playModeStateChanged += _ => Queue();
            Queue();
        }

        private static void Changed(ref ObjectChangeEventStream stream) => Queue();

        internal static void Queue()
        {
            if (queued) return;
            queued = true;
            EditorApplication.update += Flush;
        }

        private static void Flush()
        {
            EditorApplication.update -= Flush;
            queued = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (var outline in Object.FindObjectsByType<CoinZoneOutline>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var scene = outline.gameObject.scene;
                if (outline.isActiveAndEnabled && scene.IsValid() && scene.isLoaded && !EditorSceneManager.IsPreviewScene(scene) &&
                    PrefabStageUtility.GetPrefabStage(outline.gameObject) == null)
                    outline.Rebuild();
            }
            InternalEditorUtility.RepaintAllViews();
        }

        [MenuItem("Tools/Coin Map/Enable Zone FX on Selected Floor", true)]
        private static bool CanEnable() => !EditorApplication.isPlayingOrWillChangePlaymode && Selection.activeGameObject != null &&
            !EditorUtility.IsPersistent(Selection.activeGameObject) && PrefabStageUtility.GetCurrentPrefabStage() == null &&
            Selection.activeGameObject.GetComponentInParent<CoinMapFloor>() != null;

        [MenuItem("Tools/Coin Map/Enable Zone FX on Selected Floor")]
        private static void Enable()
        {
            if (!CanEnable()) return;
            var floor = Selection.activeGameObject.GetComponentInParent<CoinMapFloor>();
            if (!floor.TryGetComponent<CoinZoneOutline>(out var outline))
                outline = Undo.AddComponent<CoinZoneOutline>(floor.gameObject);
            using var data = new SerializedObject(outline);
            var property = data.FindProperty("material");
            if (property.objectReferenceValue == null)
            {
                property.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
                data.ApplyModifiedProperties();
            }
            Selection.activeGameObject = floor.gameObject;
            Queue();
        }
    }
}
