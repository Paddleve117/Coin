using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Coin.DragEffects.Editor
{
    internal static class CoinDragEffectsPreviewTools
    {
        private const string PackageRoot = "Assets/CoinDragEffects";
        private const string MaterialsDir = PackageRoot + "/Materials";
        private const string SettingsDir = PackageRoot + "/Settings";
        private const string PrefabsDir = PackageRoot + "/Prefabs";
        private const string SamplesDir = PackageRoot + "/Samples";

        internal const string StyleAssetPath = SettingsDir + "/DefaultCoinDragVisualStyle.asset";
        internal const string PrefabPath = PrefabsDir + "/CoinDragVisuals.prefab";
        internal const string PreviewScenePath = SamplesDir + "/CoinDragEffectsPreview.unity";

        private static readonly string[] RequiredShaders =
        {
            "Coin/DragEffects/SelectionRing",
            "Coin/DragEffects/GlowMarker",
            "Coin/DragEffects/DashedRing",
            "Coin/DragEffects/SegmentedLine",
            "Coin/DragEffects/PredictionRibbon"
        };

        [MenuItem("Tools/Coin/Drag Effects/Rebuild Assets & Isolated Preview")]
        public static void BuildAssetsAndSceneBatch()
        {
            EnsureFolders();
            ValidateShaders();

            Material selectionMat = CreateOrUpdateMaterial(
                MaterialsDir + "/Mat_CoinSelectionRing.mat",
                "Coin/DragEffects/SelectionRing",
                mat =>
                {
                    mat.SetColor("_Color", new Color(0.58f, 0.87f, 1.0f, 0.96f));
                    mat.SetColor("_GlowColor", new Color(0.24f, 0.68f, 1.0f, 0.58f));
                    mat.SetFloat("_Emission", 1.38f);
                    mat.SetFloat("_InnerRadius", 0.78f);
                    mat.SetFloat("_RingWidth", 0.032f);
                    mat.SetFloat("_GlowWidth", 0.14f);
                    mat.SetFloat("_InnerFillAlpha", 0.045f);
                    mat.SetFloat("_Alpha", 1.0f);
                });

            Material clickPointMat = CreateOrUpdateMaterial(
                MaterialsDir + "/Mat_CoinClickPointP.mat",
                "Coin/DragEffects/GlowMarker",
                mat =>
                {
                    mat.SetColor("_CoreColor", new Color(1.0f, 0.97f, 0.95f, 1.0f));
                    mat.SetColor("_MidColor", new Color(1.0f, 0.16f, 0.13f, 1.0f));
                    mat.SetColor("_GlowColor", new Color(1.0f, 0.10f, 0.08f, 0.78f));
                    mat.SetColor("_ContrastColor", new Color(0.15f, 0.04f, 0.04f, 0.9f));
                    mat.SetFloat("_CoreEmission", 2.05f);
                    mat.SetFloat("_MidEmission", 1.55f);
                    mat.SetFloat("_CoreRadius", 0.25f);
                    mat.SetFloat("_MidRadius", 0.50f);
                    mat.SetFloat("_HollowRing", 0.0f);
                    mat.SetFloat("_Alpha", 1.0f);
                });

            Material backEdgeMat = CreateOrUpdateMaterial(
                MaterialsDir + "/Mat_CoinBackEdgeMarker.mat",
                "Coin/DragEffects/GlowMarker",
                mat =>
                {
                    mat.SetColor("_CoreColor", new Color(1.0f, 0.96f, 0.85f, 1.0f));
                    mat.SetColor("_MidColor", new Color(1.0f, 0.62f, 0.12f, 1.0f));
                    mat.SetColor("_GlowColor", new Color(1.0f, 0.45f, 0.08f, 0.72f));
                    mat.SetColor("_ContrastColor", new Color(0.18f, 0.06f, 0.02f, 0.95f));
                    mat.SetFloat("_CoreEmission", 1.85f);
                    mat.SetFloat("_MidEmission", 1.50f);
                    mat.SetFloat("_CoreRadius", 0.24f);
                    mat.SetFloat("_MidRadius", 0.54f);
                    mat.SetFloat("_HollowRing", 1.0f);
                    mat.SetFloat("_Alpha", 1.0f);
                });

            Material pullbackMat = CreateOrUpdateMaterial(
                MaterialsDir + "/Mat_CoinPullbackLine.mat",
                "Coin/DragEffects/SegmentedLine",
                mat =>
                {
                    mat.SetColor("_Color", new Color(1.0f, 0.20f, 0.16f, 1.0f));
                    mat.SetColor("_GlowColor", new Color(1.0f, 0.10f, 0.08f, 0.55f));
                    mat.SetColor("_TailColor", new Color(1.0f, 0.92f, 0.90f, 1.0f));
                    mat.SetFloat("_Emission", 1.48f);
                    mat.SetFloat("_LineHalfWidth", 0.020f);
                    mat.SetFloat("_GlowWidth", 0.030f);
                    mat.SetFloat("_DashLength", 0.085f);
                    mat.SetFloat("_GapLength", 0.055f);
                    mat.SetFloat("_TailDotRadius", 0.044f);
                    mat.SetFloat("_StartOffset", 0.065f);
                    mat.SetFloat("_Alpha", 1.0f);
                });

            Material deadzoneMat = CreateOrUpdateMaterial(
                MaterialsDir + "/Mat_CoinDeadzoneRing.mat",
                "Coin/DragEffects/DashedRing",
                mat =>
                {
                    mat.SetColor("_Color", new Color(1.0f, 0.24f, 0.20f, 0.98f));
                    mat.SetColor("_GlowColor", new Color(1.0f, 0.12f, 0.10f, 0.50f));
                    mat.SetColor("_FillColor", new Color(1.0f, 0.15f, 0.14f, 0.10f));
                    mat.SetFloat("_Emission", 1.45f);
                    mat.SetFloat("_RingRadiusNorm", 0.86f);
                    mat.SetFloat("_RingHalfThickness", 0.0115f);
                    mat.SetFloat("_GlowWidth", 0.022f);
                    mat.SetFloat("_DashCount", 18f);
                    mat.SetFloat("_DashDuty", 0.56f);
                    mat.SetFloat("_Alpha", 1.0f);
                });

            Material predictionMat = CreateOrUpdateMaterial(
                MaterialsDir + "/Mat_CoinPredictionRibbon.mat",
                "Coin/DragEffects/PredictionRibbon",
                mat =>
                {
                    mat.SetColor("_Color", new Color(0.24f, 0.76f, 1.0f, 1.0f));
                    mat.SetColor("_GlowColor", new Color(0.10f, 0.54f, 1.0f, 0.56f));
                    mat.SetColor("_CoreColor", new Color(0.80f, 0.96f, 1.0f, 1.0f));
                    mat.SetFloat("_Emission", 1.45f);
                    mat.SetFloat("_LineHalfWidth", 0.021f);
                    mat.SetFloat("_GlowWidth", 0.032f);
                    mat.SetFloat("_DashLength", 0.115f);
                    mat.SetFloat("_GapLength", 0.065f);
                    mat.SetFloat("_ChevronSkew", 0.45f);
                    mat.SetFloat("_ScrollSpeed", 0.0f);
                    mat.SetFloat("_Alpha", 1.0f);
                });

            CoinDragVisualStyle style = CreateOrUpdateStyle(
                selectionMat, clickPointMat, backEdgeMat, pullbackMat, deadzoneMat, predictionMat);

            CreateOrUpdatePrefab(style);
            BuildIsolatedPreviewScene(style);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("CoinDragEffects: Assets, prefab, and isolated preview scene rebuilt.");
        }

        [MenuItem("Tools/Coin/Drag Effects/Capture Isolated Verification Frames")]
        public static void CaptureVerificationFramesBatch()
        {
            BuildAssetsAndSceneBatch();

            Scene scene = EditorSceneManager.OpenScene(PreviewScenePath, OpenSceneMode.Single);
            CoinDragVisuals visuals = UnityEngine.Object.FindAnyObjectByType<CoinDragVisuals>();
            if (!visuals)
                throw new InvalidOperationException("CoinDragVisuals missing in isolated preview scene.");

            Camera[] sceneCameras = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Camera>(true))
                .ToArray();
            Camera mainCam = sceneCameras.FirstOrDefault(c => c.name == "Preview Camera");
            Camera closeCam = sceneCameras.FirstOrDefault(c => c.name == "CloseUp Camera");
            if (!mainCam || !closeCam)
                throw new InvalidOperationException("Preview Camera or CloseUp Camera missing in isolated preview scene.");

            Transform coinTransform = visuals.transform;
            Vector3 coinCenter = coinTransform.position;
            float coinRadius = 0.46f;
            float coinTopY = coinCenter.y + 0.09f;

            // Off-center click point P on the coin top surface (left-rear quadrant).
            Vector3 clickP = new Vector3(coinCenter.x - 0.19f, coinTopY, coinCenter.z - 0.07f);
            float deadzoneRadius = 0.34f;

            string outputDir = Path.GetFullPath(Path.Combine("Logs", "CoinDragEffects"));
            Directory.CreateDirectory(outputDir);

            // Warm up one camera frame so custom cubemap reflections settle identically across Frame 1 and Frame 2.
            WarmUpCamera(mainCam);

            // Frame 1: Inside deadzone (mouse pulled slightly, distance < deadzoneRadius -> max-radius red dashed ring, P dot, selection ring).
            var insideDeadzone = new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = true,
                CoinCenterWS = coinCenter,
                SurfaceNormalWS = Vector3.up,
                CoinRadius = coinRadius,
                HasTablePlanePoint = true,
                TablePlanePointWS = Vector3.zero,
                ClickPointWS = clickP,
                HasBackEdgePoint = false,
                PullDirectionWS = new Vector3(-0.24f, 0f, -0.97f).normalized,
                ChargeRatio = 0f,
                DeadzoneDistance = 0.15f,
                DeadzoneRadius = deadzoneRadius,
                PredictionPointsWS = null
            };
            visuals.ApplyState(in insideDeadzone);
            CaptureCamera(mainCam, Path.Combine(outputDir, "01_InsideDeadzone.png"), 1920, 1080);

            // Frame 2: Outside deadzone, approaching threshold so all 6 cues are clearly visible at once.
            Vector3 pullDir = new Vector3(-0.26f, 0f, -0.965f).normalized;
            Vector3 pushDir = -pullDir;
            Vector3 backEdge = ComputeTrailingEdgeIntersection(coinCenter, coinRadius, clickP, pushDir, coinTopY);
            List<Vector3> sampleArc = BuildSamplePredictionArc(coinCenter, pushDir, coinRadius, 1.55f, 0.34f, 0.01f, 24);

            var outsideDeadzone = new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = true,
                CoinCenterWS = coinCenter,
                SurfaceNormalWS = Vector3.up,
                CoinRadius = coinRadius,
                HasTablePlanePoint = true,
                TablePlanePointWS = Vector3.zero,
                ClickPointWS = clickP,
                BackEdgePointWS = backEdge,
                HasBackEdgePoint = true,
                PullDirectionWS = pullDir,
                ChargeRatio = 0.58f,
                DeadzoneDistance = 0.56f, // within reveal radius (0.34 * 2.6 = 0.884), showing dynamic shrinking/growing ring
                DeadzoneRadius = deadzoneRadius,
                PredictionPointsWS = sampleArc,
                PredictionTruncatedByCollision = false
            };
            visuals.ApplyState(in outsideDeadzone);
            CaptureCamera(mainCam, Path.Combine(outputDir, "02_OutsideDeadzone_CurvedArc.png"), 1920, 1080);
            CaptureCamera(closeCam, Path.Combine(outputDir, "03_OutsideDeadzone_CloseUp.png"), 1600, 1080);

            visuals.Clear();
            ValidateShaders();
            Debug.Log($"CoinDragEffects verification renders exported to {outputDir} on {SystemInfo.graphicsDeviceType}.");
        }

        private static void EnsureFolders()
        {
            CreateFolderIfNeeded("Assets", "CoinDragEffects");
            CreateFolderIfNeeded(PackageRoot, "Materials");
            CreateFolderIfNeeded(PackageRoot, "Settings");
            CreateFolderIfNeeded(PackageRoot, "Prefabs");
            CreateFolderIfNeeded(PackageRoot, "Samples");
        }

        private static void CreateFolderIfNeeded(string parent, string child)
        {
            string full = $"{parent}/{child}";
            if (!AssetDatabase.IsValidFolder(full))
                AssetDatabase.CreateFolder(parent, child);
        }

        internal static void ValidateShaders()
        {
            foreach (string shaderName in RequiredShaders)
            {
                Shader shader = Shader.Find(shaderName);
                if (!shader || !shader.isSupported)
                    throw new InvalidOperationException($"Shader unavailable or unsupported: {shaderName}");

                var errors = ShaderUtil.GetShaderMessages(shader)
                    .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    .Select(m => m.message)
                    .ToArray();
                if (errors.Length > 0)
                    throw new InvalidOperationException($"{shaderName} shader errors:{Environment.NewLine}{string.Join(Environment.NewLine, errors)}");
            }
        }

        private static Material CreateOrUpdateMaterial(string assetPath, string shaderName, Action<Material> configure)
        {
            Shader shader = Shader.Find(shaderName);
            if (!shader)
                throw new InvalidOperationException($"Missing shader {shaderName}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            configure(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static CoinDragVisualStyle CreateOrUpdateStyle(
            Material selection,
            Material clickPoint,
            Material backEdge,
            Material pullback,
            Material deadzone,
            Material prediction)
        {
            CoinDragVisualStyle style = AssetDatabase.LoadAssetAtPath<CoinDragVisualStyle>(StyleAssetPath);
            if (!style)
            {
                style = ScriptableObject.CreateInstance<CoinDragVisualStyle>();
                AssetDatabase.CreateAsset(style, StyleAssetPath);
            }

            style.selectionRingMaterial = selection;
            style.clickPointMaterial = clickPoint;
            style.backEdgeMarkerMaterial = backEdge;
            style.pullbackLineMaterial = pullback;
            style.deadzoneRingMaterial = deadzone;
            style.predictionRibbonMaterial = prediction;
            style.defaultCoinRadius = 0.46f;
            style.defaultCoinHalfHeight = 0.09f;

            EditorUtility.SetDirty(style);
            return style;
        }

        private static void CreateOrUpdatePrefab(CoinDragVisualStyle style)
        {
            GameObject temp = new GameObject("CoinDragVisuals");
            try
            {
                var visuals = temp.AddComponent<CoinDragVisuals>();
                visuals.Style = style;
                PrefabUtility.SaveAsPrefabAsset(temp, PrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }
        }

        private static void BuildIsolatedPreviewScene(CoinDragVisualStyle style)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Match Playground ambient & studio reflection cubemap.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.335f, 0.36f, 1f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0.55f;
            Cubemap studioRef = AssetDatabase.LoadAssetAtPath<Cubemap>("Assets/Playground/WiredFrostedGlass/Studio Reflections.cubemap");
            if (studioRef)
                RenderSettings.customReflectionTexture = studioRef;

            // Lighting matching Playground bench + neutral grading Volume.
            GameObject rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Playground/Stage/Playground Lighting Rig.prefab");
            if (rigPrefab)
            {
                GameObject rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
                rig.transform.position = Vector3.zero;
            }
            else
            {
                var lightGo = new GameObject("Key Light");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 2.0f;
                lightGo.transform.rotation = Quaternion.Euler(48f, -25f, 0f);
            }

            VolumeProfile gradeProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Playground/Stage/Playground Grade.asset");
            if (gradeProfile)
            {
                var volGo = new GameObject("Preview Grade Volume");
                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = gradeProfile;
            }

            // Tabletop surface using Bench material.
            GameObject table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "Tabletop";
            table.transform.position = new Vector3(0f, -0.1f, 0.8f);
            table.transform.localScale = new Vector3(12f, 0.2f, 12f);
            Material benchMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Playground/RuntimeFracture/Bench.mat");
            if (benchMat)
                table.GetComponent<MeshRenderer>().sharedMaterial = benchMat;

            // Isolated sample coin seated cleanly on tabletop y=0 (CoinWorld scale: radius 0.46, height 0.18).
            GameObject sampleCoin = BuildVisualCoin("SamplePlayerCoin", new Vector3(0f, 0.09f, 0f), 0.46f, 0.18f,
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Menu/Coin/Polished Gold.mat"));
            var visuals = sampleCoin.AddComponent<CoinDragVisuals>();
            visuals.Style = style;

            // Sample target coin further downrange along curved path (beyond the 1/3 prediction segment).
            Vector3 targetPos = new Vector3(1.25f, 0.09f, 2.85f);
            BuildVisualCoin("SampleTargetCoin", targetPos, 0.46f, 0.18f,
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Menu/Coin/Bright Silver.mat"));

            // Main angled tabletop camera (matching desktop gameplay viewing angle).
            var mainCamGo = new GameObject("Preview Camera");
            var mainCam = mainCamGo.AddComponent<Camera>();
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.041f, 0.047f, 0.057f, 1f);
            mainCam.fieldOfView = 38f;
            mainCam.transform.position = new Vector3(0.24f, 3.35f, -3.15f);
            mainCam.transform.LookAt(new Vector3(0.22f, 0.08f, 0.42f));
            ConfigureUrpCamera(mainCam);

            // Close-up grazing camera to verify surface adhesion and zero z-fighting.
            var closeCamGo = new GameObject("CloseUp Camera");
            var closeCam = closeCamGo.AddComponent<Camera>();
            closeCam.clearFlags = CameraClearFlags.SolidColor;
            closeCam.backgroundColor = new Color(0.041f, 0.047f, 0.057f, 1f);
            closeCam.fieldOfView = 32f;
            closeCam.transform.position = new Vector3(-0.62f, 0.92f, -1.55f);
            closeCam.transform.LookAt(new Vector3(-0.02f, 0.12f, 0.06f));
            closeCamGo.SetActive(false);
            ConfigureUrpCamera(closeCam);

            EditorSceneManager.SaveScene(scene, PreviewScenePath);
        }

        private static GameObject BuildVisualCoin(string name, Vector3 position, float radius, float height, Material mat)
        {
            GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coin.name = name;
            coin.transform.position = position;
            coin.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
            if (mat)
                coin.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return coin;
        }

        private static void ConfigureUrpCamera(Camera cam)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.renderShadows = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
        }

        private static Vector3 ComputeTrailingEdgeIntersection(
            Vector3 coinCenter, float radius, Vector3 clickP, Vector3 pushDir, float yHeight)
        {
            Vector2 c = new Vector2(coinCenter.x, coinCenter.z);
            Vector2 p = new Vector2(clickP.x, clickP.z) - c;
            Vector2 d = new Vector2(pushDir.x, pushDir.z).normalized;

            // Solve ||p + t * d||^2 = radius^2, taking the backward (trailing) root t <= 0.
            float b = Vector2.Dot(p, d);
            float cTerm = Vector2.Dot(p, p) - radius * radius;
            float disc = Mathf.Max(0f, b * b - cTerm);
            float tBack = -b - Mathf.Sqrt(disc);
            Vector2 edge2 = c + p + tBack * d;
            return new Vector3(edge2.x, yHeight, edge2.y);
        }

        private static List<Vector3> BuildSamplePredictionArc(
            Vector3 coinCenter, Vector3 initialDir, float coinRadius, float arcLength, float curveLateralShift, float y, int steps)
        {
            var pts = new List<Vector3>(steps);
            Vector3 fwd = initialDir.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 start = new Vector3(coinCenter.x, y, coinCenter.z) + fwd * (coinRadius * 1.03f);

            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)(steps - 1);
                float forwardDist = arcLength * t;
                float lateral = curveLateralShift * (t * t);
                pts.Add(start + fwd * forwardDist + right * lateral);
            }
            return pts;
        }

        private static void WarmUpCamera(Camera camera)
        {
            var target = RenderTexture.GetTemporary(256, 256, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(camera, request);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static void CaptureCamera(Camera camera, string path, int width, int height)
        {
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            bool wasActive = camera.gameObject.activeSelf;

            try
            {
                camera.gameObject.SetActive(true);
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                RenderPipeline.SubmitRenderRequest(camera, request);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                camera.gameObject.SetActive(wasActive);
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
