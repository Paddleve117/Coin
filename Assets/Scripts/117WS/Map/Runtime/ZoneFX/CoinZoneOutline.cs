using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CoinFlick.Map
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(CoinMapFloor))]
    public sealed class CoinZoneOutline : MonoBehaviour
    {
        [SerializeField] private Material material;
        [SerializeField, ColorUsage(true, true)] private Color red = new Color(1.8f, .09f, .05f, 1f);
        [SerializeField, ColorUsage(true, true)] private Color deployment = new Color(.08f, .65f, 1.8f, 1f);
        [SerializeField, Range(0f, .2f)] private float insetInCells = .025f;
        [SerializeField, Range(.01f, .2f)] private float widthInCells = .055f;
        [SerializeField, Min(.0001f)] private float surfaceLift = .0005f;
        [SerializeField, Range(0f, 1f)] private float riseInCells = .28f;
        [SerializeField, Range(0f, 1f)] private float glowOpacity = .24f;

        private readonly List<ZoneCell> cells = new();
        private readonly List<ZoneCell> snapshot = new();
        private GameObject visual;
        private Mesh mesh;
        private MeshRenderer visualRenderer;
        private Material fallback;
        private (Material, Color, Color, float, float, float, float, float)? lastStyle;

        private void OnEnable()
        {
            if (Application.IsPlaying(gameObject)) Rebuild();
        }

        private void OnDisable() => Release();

        [ContextMenu("Rebuild Zone FX")]
        public void Rebuild()
        {
            if (!isActiveAndEnabled || !gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;
            var floor = GetComponent<CoinMapFloor>();
            if (!floor.isActiveAndEnabled) { Release(); return; }
            cells.Clear();
            foreach (var tile in floor.EnumerateTiles())
                if (tile.isActiveAndEnabled) cells.Add(new ZoneCell(tile.Cell, tile.Zone, tile.DeploymentGroupId, tile.Shape, tile.QuarterTurns));
            var style = (material, red, deployment, insetInCells, widthInCells, surfaceLift, riseInCells, glowOpacity);
            if (lastStyle.HasValue && lastStyle.Value.Equals(style) && SameCells()) return;
            var loops = CoinZoneContourBuilder.Build(cells);
            if (loops.Count == 0)
            {
                Release();
            }
            else
            {
                var resolved = ResolveMaterial();
                if (resolved == null) return;
                EnsureVisual();
                visualRenderer.sharedMaterial = resolved;
                const float step = CoinGridMath.CellSizeMeters;
                CoinZoneOutlineMesh.Fill(mesh, loops, red, deployment, Mathf.Clamp(insetInCells, 0f, .2f) * step,
                    Mathf.Clamp(widthInCells, .01f, .2f) * step, Mathf.Max(.0001f, surfaceLift),
                    Mathf.Clamp01(riseInCells) * step, Mathf.Clamp01(glowOpacity));
            }
            snapshot.Clear();
            snapshot.AddRange(cells);
            lastStyle = style;
        }

        private bool SameCells()
        {
            if (cells.Count != snapshot.Count) return false;
            for (int i = 0; i < cells.Count; i++)
            {
                var a = cells[i]; var b = snapshot[i];
                if (a.Cell != b.Cell || a.Zone != b.Zone || a.Group != b.Group || a.Mask != b.Mask) return false;
            }
            return true;
        }

        private Material ResolveMaterial()
        {
            if (material != null) return material;
            if (fallback != null) return fallback;
            var shader = Shader.Find("CoinFlick/ZoneFX");
            if (shader == null) return null;
            return fallback = new Material(shader) { name = "ZoneFX (preview)", hideFlags = HideFlags.HideAndDontSave };
        }

        private void EnsureVisual()
        {
            if (visual != null && mesh != null) return;
            visual = new GameObject("ZoneFX", typeof(MeshFilter), typeof(MeshRenderer));
            visual.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild | HideFlags.NotEditable;
            visual.transform.SetParent(transform, false);
            visual.layer = gameObject.layer;
            mesh = new Mesh { name = "Coin zone strips", hideFlags = HideFlags.HideAndDontSave };
            visual.GetComponent<MeshFilter>().sharedMesh = mesh;
            visualRenderer = visual.GetComponent<MeshRenderer>();
            visualRenderer.shadowCastingMode = ShadowCastingMode.Off;
            visualRenderer.receiveShadows = false;
            visualRenderer.lightProbeUsage = LightProbeUsage.Off;
            visualRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private void Release()
        {
            DisposeVisual(visual);
            DisposeVisual(mesh);
            DisposeVisual(fallback);
            visual = null;
            mesh = null;
            fallback = null;
            lastStyle = null;
        }

        private void DisposeVisual(Object obj)
        {
            if (obj == null) return;
            if (Application.IsPlaying(gameObject)) Destroy(obj); else DestroyImmediate(obj);
        }
    }
}
