using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Coin.Playground.Fracture.Editor
{
    internal static class FracturePlaygroundEditor
    {
        private const string GlassScene = "Assets/Playground/WiredFrostedGlass/Wired Frosted Glass.unity";
        private const string Folder = "Assets/Playground/RuntimeFracture";
        private const string ScenePath = Folder + "/Runtime Fracture.unity";
        private const float CoinDiameter = 0.91f;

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

        public static void CreateDemo()
        {
            Scene reference = EditorSceneManager.OpenScene(GlassScene);
            Transform authored = reference.GetRootGameObjects().Single(root => root.name == "Glass coins").transform.Find("20");
            var planchet = authored.GetComponentsInChildren<MeshFilter>().Single(filter => filter.name.StartsWith("Planchet"));
            Material[] outer = planchet.GetComponent<MeshRenderer>().sharedMaterials;
            Texture reflection = RenderSettings.customReflectionTexture;
            Bounds source = planchet.sharedMesh.bounds;
            float factor = CoinDiameter / Mathf.Max(source.size.x, source.size.z);
            var glassMaterials = new Material[outer.Length];
            for (int i = 0; i < outer.Length; i++)
            {
                var scaled = new Material(outer[i]) { name = outer[i].name + " - fracture scale" };
                scaled.SetFloat("_Diameter", outer[i].GetFloat("_Diameter") * factor);
                scaled.SetFloat("_Thickness", outer[i].GetFloat("_Thickness") * factor);
                scaled.SetVector("_Center", outer[i].GetVector("_Center") * factor);
                glassMaterials[i] = SaveAsset(scaled, "Glass surface " + i + ".mat");
            }

            Mesh coinMesh = SaveAsset(Prism("Glass planchet", 36, CoinDiameter / 2f,
                source.size.y * factor, 0.019f, 3), "Glass planchet.asset");
            Mesh ceramicMesh = SaveAsset(Prism("Ceramic hexagonal billet", 6, 0.49f, 0.61f, 0.058f, 1),
                "Ceramic billet.asset");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var objects = new GameObject("Runtime fracture Playground");
            FractureWorld world = objects.AddComponent<FractureWorld>();
            FracturePlayground demo = objects.AddComponent<FracturePlayground>();
            var templates = new GameObject("Inactive spawn templates");
            templates.SetActive(false);

            Material glassCut = Lit("Glass fracture face", new Color(0.23f, 0.77f, 0.68f), 0.49f, 0.23f);
            Material ceramic = Lit("Glazed ceramic", new Color(0.20f, 0.34f, 0.77f), 0.42f, 0.19f);
            Material clay = Lit("Exposed clay", new Color(0.86f, 0.62f, 0.34f), 0.22f, 0.04f);
            Material metal = Lit("Impact ram", new Color(0.76f, 0.43f, 0.16f), 0.47f, 0.42f);
            Material surface = Lit("Bench", new Color(0.10f, 0.15f, 0.18f), 0.27f, 0.1f);
            Material rails = Lit("Rails", new Color(0.22f, 0.30f, 0.35f), 0.35f, 0.12f);
            Material marks = Lit("Lane markings", new Color(0.53f, 0.74f, 0.69f), 0.29f, 0.11f);
            var contact = SaveAsset(new PhysicsMaterial("Bench contacts")
            {
                dynamicFriction = 0.24f, staticFriction = 0.30f, bounciness = 0.28f,
                bounceCombine = PhysicsMaterialCombine.Maximum
            }, "Bench contacts.physicMaterial");

            BreakableBody coin = Template("DEA-569 glass 20", coinMesh, glassMaterials, glassCut,
                Vector3.up, templates.transform, world, contact);
            foreach (MeshRenderer sourceRenderer in authored.GetComponentsInChildren<MeshRenderer>())
            {
                var visual = new GameObject(sourceRenderer.name);
                visual.transform.SetParent(coin.transform, false);
                visual.transform.localPosition = planchet.transform.InverseTransformPoint(sourceRenderer.transform.position) * factor;
                visual.transform.localRotation = Quaternion.Inverse(planchet.transform.rotation) * sourceRenderer.transform.rotation;
                visual.transform.localScale = Vector3.one * factor;
                visual.AddComponent<MeshFilter>().sharedMesh = sourceRenderer.GetComponent<MeshFilter>().sharedMesh;
                var renderer = visual.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = sourceRenderer.sharedMaterials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            var intact = new GameObject("DEA-569 original rendering");
            intact.transform.SetParent(coin.transform, false);
            foreach (Transform visual in coin.transform.Cast<Transform>().ToArray())
                if (visual != intact.transform)
                    visual.SetParent(intact.transform, false);
            var settings = new SerializedObject(coin);
            settings.FindProperty("intactVisual").objectReferenceValue = intact;
            settings.ApplyModifiedPropertiesWithoutUndo();

            BreakableBody billet = Template("Ceramic billet", ceramicMesh, new[] { ceramic }, clay,
                Vector3.zero, templates.transform, world, contact);

            Block("Workbench", new Vector3(0, -0.22f, -0.20f), new Vector3(9.5f, 0.44f, 5.2f), surface, contact);
            Block("Anvil base", new Vector3(0, 0.11f, 1.08f), new Vector3(8.8f, 0.22f, 0.72f), rails, null);
            for (int i = 0; i < 5; i++)
            {
                float x = (i - 2) * FracturePlayground.LaneSpacing;
                Block("Anvil " + (i + 1), new Vector3(x, 0.47f, 1.12f), new Vector3(1.24f, 0.94f, 0.42f), metal, contact);
                Block("Lane " + (i + 1), new Vector3(x, 0.002f, -1.95f), new Vector3(0.055f, 0.004f, 0.55f), marks, null);
                for (int j = 0; j < 4; j++)
                    Block("Depth tick", new Vector3(x - 0.50f, 0.002f, -1.42f + j * 0.51f),
                        new Vector3(0.13f, 0.004f, 0.028f), rails, null);
            }
            Block("Front trim", new Vector3(0, -0.02f, -2.81f), new Vector3(9.5f, 0.06f, 0.075f), marks, null);

            var camera = new GameObject("Bench camera").AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(new Vector3(0.17f, 5.9f, -8.4f),
                Quaternion.LookRotation(new Vector3(0, 0.15f, -0.45f) - new Vector3(0.17f, 5.9f, -8.4f)));
            camera.orthographic = true;
            camera.orthographicSize = 3.03f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.026f, 0.042f, 0.058f);
            camera.allowHDR = true;
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.requiresColorOption = CameraOverrideOption.On;
            cameraData.requiresDepthOption = CameraOverrideOption.On;
            var light = new GameObject("Key light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.90f, 0.96f, 1);
            light.intensity = 1.6f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(49, -27, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.59f, 0.62f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = reflection;

            var demoData = new SerializedObject(demo);
            demoData.FindProperty("world").objectReferenceValue = world;
            demoData.FindProperty("glassTemplate").objectReferenceValue = coin;
            demoData.FindProperty("ceramicTemplate").objectReferenceValue = billet;
            demoData.FindProperty("benchCamera").objectReferenceValue = camera;
            demoData.FindProperty("ramMaterial").objectReferenceValue = metal;
            demoData.FindProperty("contactMaterial").objectReferenceValue = contact;
            demoData.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.CloseScene(reference, true);
            AssetDatabase.SaveAssets();
        }

        private static BreakableBody Template(string name, Mesh mesh, Material[] surface, Material cut, Vector3 thin,
            Transform parent, FractureWorld world, PhysicsMaterial contact)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = surface;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var collider = root.AddComponent<MeshCollider>();
            collider.convex = true;
            collider.contactOffset = 0.002f;
            collider.sharedMaterial = contact;
            collider.sharedMesh = mesh;
            var rigid = root.AddComponent<Rigidbody>();
            rigid.mass = 1;
            rigid.useGravity = false;
            rigid.angularDamping = 0.10f;
            rigid.collisionDetectionMode = CollisionDetectionMode.Discrete;
            BreakableBody body = root.AddComponent<BreakableBody>();
            var props = new SerializedObject(body);
            props.FindProperty("fractureWorld").objectReferenceValue = world;
            props.FindProperty("cutMaterial").objectReferenceValue = cut;
            props.FindProperty("thinAxis").vector3Value = thin;
            props.ApplyModifiedPropertiesWithoutUndo();
            return body;
        }

        private static void Block(string name, Vector3 position, Vector3 size, Material material, PhysicsMaterial contact)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.transform.SetPositionAndRotation(position, Quaternion.identity);
            block.transform.localScale = size;
            block.GetComponent<MeshRenderer>().sharedMaterial = material;
            var collider = block.GetComponent<BoxCollider>();
            if (contact)
            {
                collider.sharedMaterial = contact;
                collider.contactOffset = 0.002f;
            }
            else
                UnityEngine.Object.DestroyImmediate(collider);
        }

        private static Material Lit(string name, Color color, float smoothness, float metal)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metal);
            return SaveAsset(material, name + ".mat");
        }

        private static T SaveAsset<T>(T asset, string path) where T : UnityEngine.Object
        {
            path = Folder + "/" + path;
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing)
            {
                EditorUtility.CopySerialized(asset, existing);
                UnityEngine.Object.DestroyImmediate(asset);
                return existing;
            }
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static Mesh Prism(string name, int sides, float radius, float thickness, float bevel, int slots)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var indices = new List<int>[slots];
            for (int i = 0; i < slots; i++)
                indices[i] = new List<int>();
            float half = thickness * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides;
                float b = 2 * Mathf.PI * (i + 1) / sides;
                Vector3 directionA = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 directionB = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                Vector3 innerA = directionA * (radius - bevel);
                Vector3 innerB = directionB * (radius - bevel);
                Vector3 outerA = directionA * radius;
                Vector3 outerB = directionB * radius;
                Vector3 hi = Vector3.up * half;
                Vector3 lo = -hi;
                Vector3 shoulder = Vector3.up * (half - bevel);
                Triangle(hi, innerB + hi, innerA + hi, 0);
                Triangle(lo, innerA + lo, innerB + lo, 0);
                Quad(innerA + hi, innerB + hi, outerB + shoulder, outerA + shoulder, Mathf.Min(1, slots - 1));
                Quad(outerA + shoulder, outerB + shoulder, outerB - shoulder, outerA - shoulder, slots - 1);
                Quad(outerA - shoulder, outerB - shoulder, innerB + lo, innerA + lo, Mathf.Min(1, slots - 1));
            }

            var mesh = new Mesh { name = name, subMeshCount = slots };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            for (int i = 0; i < slots; i++)
                mesh.SetTriangles(indices[i], i);
            return mesh;

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int slot)
            {
                Triangle(a, b, c, slot);
                Triangle(a, c, d, slot);
            }

            void Triangle(Vector3 a, Vector3 b, Vector3 c, int slot)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                foreach (Vector3 point in new[] { a, b, c })
                {
                    indices[slot].Add(vertices.Count);
                    vertices.Add(point);
                    normals.Add(normal);
                    uv.Add(new Vector2(point.x, point.z));
                }
            }
        }
    }
}
