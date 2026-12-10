using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CoinFlick.Map.Editor
{
    internal sealed class CoinFloorCollisionSources
    {
        private const float Epsilon = 0.000002f;
        private const string Algorithm = "static-floor-sectors-v1";
        internal readonly Dictionary<Vector2Int, int> Coverage = new();
        internal readonly List<Collider> Colliders = new();
        internal Collider Profile => Colliders.Count == 0 ? null : Colliders[0];
        internal float Thickness { get; private set; }
        internal string Signature { get; private set; }

        internal static CoinFloorCollisionSources Analyze(CoinMapFloor floor, CoinFloorCollisionBake previous)
        {
            var result = new CoinFloorCollisionSources();
            var suppressed = new HashSet<Collider>();
            if (previous != null && !previous.IsStale)
                foreach (var source in previous.Sources)
                    if (source.Enabled && source.Collider != null) suppressed.Add(source.Collider);

            for (var t = floor.transform; t != null; t = t.parent)
            {
                if (!Near(t.localScale, Vector3.one)) throw Failure(t, "Floor and ancestors must have unit scale.");
                if (t.TryGetComponent<Rigidbody>(out _) || t.TryGetComponent<ArticulationBody>(out _))
                    throw Failure(t, "A floor must not attach to a physics body.");
            }
            var authored = new Dictionary<Vector2Int, int>();
            foreach (var tile in floor.EnumerateTiles().OrderBy(t => t.Cell.x).ThenBy(t => t.Cell.y).ThenBy(t => t.QuarterTurns))
            {
                int mask = CoinTileFootprint.Mask(tile.Shape, tile.QuarterTurns);
                if (mask == 0 || tile.SizeInCells != Vector2Int.one) throw Failure(tile, "Unsupported bearing footprint.");
                authored.TryGetValue(tile.Cell, out int other);
                if ((other & mask) != 0) throw Failure(tile, $"Overlapping authored coverage in cell {tile.Cell}.");
                authored[tile.Cell] = other | mask;

                // Ignore inactive shapes and triggers. A disabled metadata component does NOT disable Unity collision.
                var solids = tile.GetComponentsInChildren<Collider>(true).Where(c => c.gameObject.activeInHierarchy &&
                    !c.isTrigger && (c.enabled || suppressed.Contains(c))).ToArray();
                if (solids.Length == 0) continue;
                if (!tile.isActiveAndEnabled || solids.Length != 1) throw Failure(tile, "Expected one active solid bearing collider on an enabled tile.");
                if (!Near(tile.transform.localPosition, CoinGridMath.CellToLocal(tile.Cell)) || !Near(tile.transform.localScale, Vector3.one) ||
                    !(Quaternion.Angle(tile.transform.localRotation, CoinGridMath.QuarterTurnsToLocalRotation(tile.QuarterTurns)) <= 0.01f))
                    throw Failure(tile, "Tile Transform does not match its authored cell/rotation or unit scale.");

                var c = solids[0];
                if (c.attachedRigidbody != null || c.attachedArticulationBody != null || c.GetComponentInParent<CoinMapTile>() != tile)
                    throw Failure(c, "Bearing collider is not statically owned by this tile.");
                float thickness = ValidatePrism(tile, c);
                if (result.Profile != null && (!SettingsMatch(result.Profile, c) || !Near(result.Thickness, thickness)))
                    throw Failure(c, "Bearing thickness, material, layer or collider settings differ within the floor.");
                if (result.Profile == null) result.Thickness = thickness;
                result.Colliders.Add(c);
                result.Coverage.TryGetValue(tile.Cell, out int occupied);
                result.Coverage[tile.Cell] = occupied | mask;
            }

            var text = new StringBuilder(Algorithm);
            if (result.Profile != null)
            {
                var c = result.Profile;
                text.Append(FormattableString.Invariant($"|{result.Thickness:R}|{c.gameObject.layer}|{c.contactOffset:R}|{c.includeLayers.value}|{c.excludeLayers.value}|{c.layerOverridePriority}|{c.providesContacts}"));
                if (c.sharedMaterial != null)
                {
                    if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(c.sharedMaterial, out string guid, out long id))
                        throw Failure(c, "Save the physics material as an asset first.");
                    text.Append(FormattableString.Invariant($"|{guid}:{id}"));
                }
                foreach (var e in result.Coverage.OrderBy(e => e.Key.x).ThenBy(e => e.Key.y))
                    text.Append(FormattableString.Invariant($"|{e.Key.x},{e.Key.y},{e.Value}"));
            }
            result.Signature = Hash128.Compute(text.ToString()).ToString();
            return result;
        }

        internal static bool SettingsMatch(Collider a, Collider b) =>
            a.sharedMaterial == b.sharedMaterial && a.gameObject.layer == b.gameObject.layer &&
            a.contactOffset == b.contactOffset && a.includeLayers.value == b.includeLayers.value &&
            a.excludeLayers.value == b.excludeLayers.value && a.layerOverridePriority == b.layerOverridePriority &&
            a.providesContacts == b.providesContacts;

        internal static Exception Failure(Component c, string message) => new InvalidOperationException($"{c.name}: {message}");
        internal static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= Epsilon * Epsilon;
        private static bool Near(float a, float b) => Mathf.Abs(a - b) <= Epsilon;

        private static float ValidatePrism(CoinMapTile tile, Collider c)
        {
            var matrix = Matrix4x4.identity;
            for (var t = c.transform; t != tile.transform; t = t.parent)
            {
                if (t.localScale.x <= 0 || t.localScale.y <= 0 || t.localScale.z <= 0)
                    throw Failure(c, "Bearing collider transform has nonpositive scale.");
                matrix = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * matrix;
            }

            float half = CoinGridMath.CellSizeMeters / 2f;
            bool triangle = tile.Shape == TileShape.RightTriangleHalf;
            var points = new List<Vector3>();
            if (!triangle && c is BoxCollider box)
            {
                if (box.size.x <= 0 || box.size.y <= 0 || box.size.z <= 0) throw Failure(c, "Invalid box dimensions.");
                for (int i = 0; i < 8; i++)
                {
                    var signs = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    points.Add(matrix.MultiplyPoint3x4(box.center + Vector3.Scale(signs, box.size * 0.5f)));
                }
            }
            else if (triangle && c is MeshCollider mesh && mesh.convex && mesh.sharedMesh != null)
            {
                var vertices = mesh.sharedMesh.vertices;
                var indices = mesh.sharedMesh.triangles;
                foreach (int i in indices.Distinct()) points.Add(matrix.MultiplyPoint3x4(vertices[i]));
            }
            else throw Failure(c, triangle ? "Expected a convex triangular prism MeshCollider." : "Expected one square BoxCollider.");

            if (points.Count == 0 || points.Any(p => !float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z)))
                throw Failure(c, "Bearing collider has missing or non-finite geometry.");
            float top = points.Max(p => p.y), bottom = points.Min(p => p.y);
            if (!Near(top, 0) || bottom >= -Epsilon) throw Failure(c, "Bearing collider must meet the floor plane from below.");
            foreach (var p in points)
                if (Mathf.Abs(p.x) > half + Epsilon || Mathf.Abs(p.z) > half + Epsilon || (triangle && p.x + p.z > Epsilon))
                    throw Failure(c, "Bearing collider exceeds its footprint.");
            // All extreme vertices must occur: the box/convex collider must be exactly the canonical prism.
            for (int i = 0; i < 4; i++)
            {
                if (triangle && i == 1) continue; // Missing NE corner in the unrotated tile's local space.
                var corner = CoinTileFootprint.Corner(i);
                foreach (float y in new[] { top, bottom })
                {
                    var expected = new Vector3(corner.x * half, y, corner.y * half);
                    if (!points.Any(p => Near(p, expected))) throw Failure(c, "Bearing collider does not reach the expected prism corners.");
                }
            }
            return -bottom;
        }
    }
}
