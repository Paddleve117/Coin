using System;
using System.IO;
using Coin.FlickPhysics.Prototype;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Coin.FlickPhysics.Editor
{
    public static class FlickCurvePreviewEditor
    {
        [MenuItem("Tools/Coin/Play Flick Curve Preview")]
        public static void Play()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            CreatePreview(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single));
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Tools/Coin/Build Linux Flick Curve Preview")]
        public static void BuildLinux()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var original = SceneManager.GetActiveScene();
            bool originalIsUntitled = string.IsNullOrEmpty(original.path);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                originalIsUntitled ? NewSceneMode.Single : NewSceneMode.Additive);
            string scenePath = $"Assets/InitTestSceneFlickCurve{Guid.NewGuid():N}.unity";
            try
            {
                CreatePreview(scene);
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                    throw new InvalidOperationException("The temporary preview scene could not be saved.");

                const string output = "Builds/FlickCurve/FlickCurve.x86_64";
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { scenePath },
                    locationPathName = output,
                    target = BuildTarget.StandaloneLinux64,
                    options = BuildOptions.None
                });
                if (report.summary.result != BuildResult.Succeeded)
                    throw new InvalidOperationException($"Flick curve preview build ended with {report.summary.result}.");
            }
            finally
            {
                if (originalIsUntitled)
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                else
                {
                    EditorSceneManager.CloseScene(scene, true);
                    SceneManager.SetActiveScene(original);
                }
                AssetDatabase.DeleteAsset(scenePath);
            }
        }

        private static void CreatePreview(Scene scene)
        {
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var shader = Shader.Find(pipeline == null ? "Unlit/Color" : "Universal Render Pipeline/Unlit");
            if (shader == null)
                throw new InvalidOperationException("Preview unlit shader is missing.");

            var root = new GameObject("Coin slide comparison");
            SceneManager.MoveGameObjectToScene(root, scene);
            var serialized = new SerializedObject(root.AddComponent<FlickCurvePreview>());
            serialized.FindProperty("previewShader").objectReferenceValue = shader;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
