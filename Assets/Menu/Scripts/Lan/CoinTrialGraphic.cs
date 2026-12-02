using UnityEngine;
using UnityEngine.UI;

namespace Coin.Menu.Lan
{
    internal sealed class CoinTrialGraphic : MaskableGraphic
    {
        private CoinFrame frame;
        private Color32 leftColor;
        private Color32 rightColor;

        internal void Show(CoinFrame next, Color32 left, Color32 right)
        {
            if (frame == next && leftColor.Equals(left) && rightColor.Equals(right))
                return;
            frame = next;
            leftColor = left;
            rightColor = right;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (frame == null)
                return;
            Draw(mesh, frame.left, leftColor);
            Draw(mesh, frame.right, rightColor);
        }

        private void Draw(VertexHelper mesh, CoinBody coin, Color32 color)
        {
            Vector2 center = rectTransform.rect.center + new Vector2(coin.position.x, coin.position.z) * 33;
            Disk(mesh, center, 16f, new Color32(46, 49, 42, 255));
            Disk(mesh, center, 14f, color);
            Disk(mesh, center, 10f, (Color32)Color.Lerp(color, Color.white, .18f));
            var facing = coin.rotation * Vector3.forward;
            Disk(mesh, center + new Vector2(facing.x, facing.z) * 7.5f, 2.2f, new Color32(248, 245, 235, 255));
        }

        private static void Disk(VertexHelper mesh, Vector2 center, float radius, Color32 color)
        {
            const int sides = 30;
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i < sides; i++)
            {
                float angle = i * (2 * Mathf.PI / sides);
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius,
                    color, Vector2.zero);
            }
            for (int i = 0; i < sides; i++)
                mesh.AddTriangle(first, first + 1 + (i + 1) % sides, first + 1 + i);
        }
    }
}
