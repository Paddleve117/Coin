using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Coin.Playground.Fracture.Editor
{
    internal static class FracturePlaygroundEditor
    {
        private const string ScenePath = "Assets/Playground/Playground.unity";

        [MenuItem("Tools/Coin/Build Linux Runtime Fracture Playground")]
        public static void BuildLinux()
        {
            string path = Environment.GetEnvironmentVariable("COIN_FRACTURE_PLAYER");
            if (string.IsNullOrEmpty(path))
                path = Path.GetFullPath("Builds/Fracture/Fracture.x86_64");
            string scenePath = Environment.GetEnvironmentVariable("COIN_FRACTURE_SCENE");
            if (string.IsNullOrEmpty(scenePath))
            {
                Scene active = SceneManager.GetActiveScene();
                scenePath = active.IsValid() && !string.IsNullOrEmpty(active.path) &&
                    active.GetRootGameObjects().Any(root => root.GetComponentInChildren<FracturePlayground>(true))
                    ? active.path : ScenePath;
            }

            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath))
                throw new ArgumentException($"Set COIN_FRACTURE_SCENE to a Playground scene asset. Scene missing: {scenePath}.");

            Debug.Log($"Fracture Player scene: {scenePath}");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = path,
                target = BuildTarget.StandaloneLinux64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Fracture Player build {report.summary.result}");
        }
    }
}
