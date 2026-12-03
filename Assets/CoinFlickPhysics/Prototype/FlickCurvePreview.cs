using UnityEngine;

namespace Coin.FlickPhysics.Prototype
{
    public sealed class FlickCurvePreview : MonoBehaviour
    {
        [SerializeField] private Shader previewShader;

        private static readonly string[] Modes = { "Natural", "Coupled" };
        private static readonly string[] Frictions = { "Smooth 0.15", "Rough 0.55" };
        private static readonly string[] Targets = { "Open table", "Target coin" };
        private static readonly string[] Offsets = { "Left", "Center", "Right" };
        private readonly LineRenderer[] paths = new LineRenderer[2];
        private readonly Material[] pathMaterials = new Material[2];
        private static readonly Color NaturalColor = new(0.36f, 0.83f, 1f);
        private static readonly Color CoupledColor = new(1f, 0.61f, 0.26f);

        private Material shotMaterial, targetMaterial, headingMaterial;
        private SlideTrial trial;
        private int mode, friction, target, offset;
        private int remaining;
        private int activeMode;
        private string result = "Ready";

        private void Start()
        {
            var camera = new GameObject("Top view").AddComponent<Camera>();
            camera.transform.SetParent(transform);
            camera.transform.SetPositionAndRotation(new Vector3(0f, 4f, 0.97f), Quaternion.Euler(90f, 0f, 0f));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.14f, 0.18f);
            camera.orthographic = true;
            camera.orthographicSize = 1.23f;
            camera.rect = new Rect(0.33f, 0f, 0.67f, 1f);

            shotMaterial = MakeMaterial(Color.white);
            targetMaterial = MakeMaterial(new Color(0.55f, 0.74f, 0.64f));
            headingMaterial = MakeMaterial(new Color(0.12f, 0.16f, 0.20f));
            pathMaterials[0] = MakeMaterial(NaturalColor);
            pathMaterials[1] = MakeMaterial(CoupledColor);
            for (int index = 0; index < paths.Length; index++)
                paths[index] = NewLine("Measured path " + index, transform, pathMaterials[index], 0.010f, true);
            LoadTrial();
        }

        private Material MakeMaterial(Color color)
        {
            var material = new Material(previewShader);
            material.color = color;
            return material;
        }

        private static LineRenderer NewLine(string name, Transform parent, Material material, float width, bool worldSpace)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.useWorldSpace = worldSpace;
            line.positionCount = 0;
            return line;
        }

        private void ShowCoin(Rigidbody body, Material material)
        {
            body.gameObject.AddComponent<MeshFilter>().sharedMesh = body.GetComponent<MeshCollider>().sharedMesh;
            body.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            var heading = NewLine("Spin marker", body.transform, headingMaterial, 0.012f, false);
            heading.positionCount = 2;
            heading.SetPosition(0, new Vector3(0f, SlideTrial.HalfThickness + 0.003f, 0.03f));
            heading.SetPosition(1, new Vector3(0f, SlideTrial.HalfThickness + 0.003f, 0.10f));
        }

        private void LoadTrial()
        {
            // Hide the outgoing visual objects before their local scene unloads at the end of the frame.
            if (trial != null)
            {
                trial.Coin.gameObject.SetActive(false);
                if (trial.Target != null)
                    trial.Target.gameObject.SetActive(false);
                trial.Dispose();
            }
            remaining = 0;
            trial = new SlideTrial(friction == 0 ? 0.15f : 0.55f, 0f, target == 1);
            ShowCoin(trial.Coin, shotMaterial);
            if (trial.Target != null)
                ShowCoin(trial.Target, targetMaterial);
        }

        private void Launch()
        {
            LoadTrial();
            activeMode = mode;
            var path = paths[activeMode];
            path.positionCount = 0;
            AppendPosition(path);
            trial.Launch((offset - 1) * 0.5f * SlideTrial.Radius);
            remaining = SlideTrial.SampleSteps;
            result = "Sliding";
            Debug.Log($"[Curve preview] launch mode={Modes[activeMode]} friction={Frictions[friction]} target={Targets[target]} offset={Offsets[offset]}");
        }

        private void FixedUpdate()
        {
            if (remaining == 0)
                return;

            trial.Advance(activeMode == 1);
            AppendPosition(paths[activeMode]);
            remaining--;
            if (remaining == 0 || trial.Coin.IsSleeping())
            {
                remaining = 0;
                var delta = trial.Coin.position - trial.Start;
                result = $"Stopped   X {delta.x * 1000f:+0.0;-0.0;0.0} mm";
                Debug.Log($"[Curve preview] {Modes[activeMode]} {result}, hit={trial.Contact.HitTarget}");
            }
        }

        private void AppendPosition(LineRenderer path)
        {
            var position = trial.Coin.position;
            position.y = 0.006f + activeMode * 0.001f;
            path.positionCount++;
            path.SetPosition(path.positionCount - 1, position);
        }

        private void OnGUI()
        {
            if (trial == null)
                return;

            GUILayout.BeginArea(new Rect(18f, 20f, Screen.width * 0.33f - 36f, Screen.height - 40f), GUI.skin.box);
            GUILayout.Label("Coin slide comparison", GUI.skin.box);
            GUILayout.Space(12f);
            GUILayout.Label("Motion model");
            mode = GUILayout.SelectionGrid(mode, Modes, 2);
            GUILayout.Space(10f);
            GUILayout.Label("Table friction");
            int nextFriction = GUILayout.SelectionGrid(friction, Frictions, 2);
            GUILayout.Space(10f);
            GUILayout.Label("Collision");
            int nextTarget = GUILayout.SelectionGrid(target, Targets, 2);
            GUILayout.Space(10f);
            GUILayout.Label("Launch offset");
            int nextOffset = GUILayout.SelectionGrid(offset, Offsets, 3);
            if (nextFriction != friction || nextTarget != target || nextOffset != offset)
            {
                friction = nextFriction;
                target = nextTarget;
                offset = nextOffset;
                foreach (var path in paths)
                    path.positionCount = 0;
                LoadTrial();
                result = "Ready";
            }

            GUILayout.Space(14f);
            if (GUILayout.Button("Launch", GUILayout.Height(34f)))
                Launch();
            GUILayout.Space(8f);
            GUILayout.Label(result);
            GUI.contentColor = NaturalColor;
            GUILayout.Label("Natural path");
            GUI.contentColor = CoupledColor;
            GUILayout.Label("Coupled path");
            GUI.contentColor = Color.white;
            GUILayout.EndArea();
        }

        private void OnDestroy()
        {
            trial?.Dispose();
            Destroy(shotMaterial);
            Destroy(targetMaterial);
            Destroy(headingMaterial);
            foreach (var material in pathMaterials)
                Destroy(material);
        }
    }
}
