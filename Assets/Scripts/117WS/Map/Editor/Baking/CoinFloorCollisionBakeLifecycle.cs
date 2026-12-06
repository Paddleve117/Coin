using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CoinFlick.Map.Editor
{
    [InitializeOnLoad]
    internal sealed class CoinFloorCollisionBakeLifecycle : IProcessSceneWithReport
    {
        private static bool queued;

        static CoinFloorCollisionBakeLifecycle()
        {
            ObjectChangeEvents.changesPublished += Changed;
            EditorApplication.hierarchyChanged += Queue;
            Undo.undoRedoPerformed += Queue;
            EditorSceneManager.sceneOpened += (_, _) => Queue();
            EditorSceneManager.sceneSaving += (scene, _) => Validate(scene);
            EditorApplication.playModeStateChanged += PlayModeChanged;
            Queue();
        }

        private static void Changed(ref ObjectChangeEventStream _) => Queue();

        private static void Queue()
        {
            if (queued) return;
            queued = true;
            EditorApplication.update += Flush;
        }

        private static void Flush()
        {
            EditorApplication.update -= Flush;
            queued = false;
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !BuildPipeline.isBuildingPlayer) ValidateOpenScenes();
        }

        private static void PlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode && !ValidateOpenScenes())
            {
                EditorApplication.isPlaying = false;
                Debug.LogError("Coin Map could not restore stale floor collision. Clear or repair the bake before entering Play Mode.");
            }
            if (change == PlayModeStateChange.EnteredEditMode) Queue();
        }

        private static bool ValidateOpenScenes()
        {
            bool safe = true;
            for (int i = 0; i < SceneManager.sceneCount; i++) safe &= Validate(SceneManager.GetSceneAt(i));
            return safe;
        }

        private static bool Validate(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene)) return true;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var bake in root.GetComponentsInChildren<CoinFloorCollisionBake>(true))
            {
                if (PrefabStageUtility.GetPrefabStage(bake.gameObject) != null) continue;
                if (CoinFloorCollisionBakeService.RestoreIfStale(bake, out string message))
                    Debug.LogWarning($"Coin Map '{bake.name}': returned to tile colliders. {message}", bake);
                if (bake.IsStale && bake.Output != null && bake.Output.enabled) return false;
            }
            return true;
        }

        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report != null && !Validate(scene))
                throw new BuildFailedException($"Coin Map could not restore stale floor collision in '{scene.path}'.");
        }
    }
}
