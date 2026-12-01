using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Coin.Playground.Editor
{
    internal static class WiredFrostedGlassCapture
    {
        internal const string ScenePath = "Assets/Playground/Playground.unity";
        internal const string ShaderName = "Coin/Playground/Wired Frosted Glass";

        internal static readonly string[] CameraNames =
        {
            "01 Five coins", "02 Coin 20 obverse", "03 Coin 20 reverse", "04 Coin 20 near edge"
        };

        [MenuItem("Tools/Coin/Export Wired Frosted Glass Renders")]
        private static void ExportFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            string folder = EditorUtility.OpenFolderPanel("Export Wired Frosted Glass Renders", "", "");
            if (!string.IsNullOrEmpty(folder))
                Export(folder);
        }

        // Also serves as the foreground -executeMethod entry point.
        public static void ExportBatch()
        {
            Export(Path.Combine("Logs", "WiredFrostedGlass"));
        }

        private static void Export(string folder)
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath);
            ValidateGlassBindings(scene);
            Directory.CreateDirectory(folder);
            Camera[] cameras = Gallery(scene).Find("Cameras")
                .GetComponentsInChildren<Camera>(true);

            for (int i = 0; i < CameraNames.Length; i++)
            {
                string name = CameraNames[i];
                Camera camera = cameras.Single(view => view.name == name);
                bool overview = i == 0;
                Capture(camera, Path.Combine(folder, name + ".png"),
                    overview ? 2560 : 1600, overview ? 960 : 1440);
            }

            Shader shader = Shader.Find(ShaderName);
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException($"Shader {ShaderName} is unavailable on {SystemInfo.graphicsDeviceType}.");

            var errors = ShaderUtil.GetShaderMessages(shader)
                .Where(message => message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                .Select(message => message.message);
            if (errors.Any())
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));

            Debug.Log($"Wired glass captures complete: {SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsDeviceName}");
        }

        private static void ValidateGlassBindings(Scene scene)
        {
            Transform coins = Gallery(scene).Find("Glass coins");
            foreach (Transform coin in coins)
            {
                int slotCount = 0;
                var renderers = coin.GetComponentsInChildren<MeshRenderer>()
                    .Where(renderer => renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly).ToArray();
                foreach (MeshRenderer renderer in renderers)
                {
                    Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    Material[] materials = renderer.sharedMaterials;
                    if (materials.Length != mesh.subMeshCount ||
                        materials.Any(material => material == null || material.shader.name != ShaderName))
                        throw new InvalidOperationException($"{coin.name}: missing glass slot on {renderer.name}.");

                    slotCount += materials.Length;
                }

                if (slotCount == 0)
                    throw new InvalidOperationException($"{coin.name}: no glass material slots.");

                Debug.Log($"Wired glass {coin.name}: {renderers.Length} renderers, {slotCount} glass slots.");
            }
        }

        private static Transform Gallery(Scene scene)
        {
            return scene.GetRootGameObjects().Single(root => root.name == "Glass gallery").transform;
        }

        private static void Capture(Camera camera, string path, int width, int height)
        {
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previousTarget = RenderTexture.active;
            bool wasActive = camera.gameObject.activeSelf;
            float previewSize = camera.orthographicSize;
            try
            {
                camera.gameObject.SetActive(true);
                // Preserve the horizontal framing of the 16:9 Game view in the wide overview.
                if (camera.orthographic)
                    camera.orthographicSize = previewSize * (16f / 9f) / ((float)width / height);
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                camera.orthographicSize = previewSize;
                camera.gameObject.SetActive(wasActive);
                RenderTexture.active = previousTarget;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
