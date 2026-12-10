using UnityEngine;

namespace CoinFlick.Map
{
    public static class CoinTileFootprint
    {
        public const int Full = 15;
        private static readonly int[] HalfMasks = { 12, 9, 3, 6 }; // SW, NW, NE, SE; N/E/S/W bits.
        private static readonly Vector2Int[] Corners = { new(-1, 1), new(1, 1), new(1, -1), new(-1, -1) };

        public static int Mask(TileShape shape, int quarterTurns) => shape switch
        {
            TileShape.Square => Full,
            TileShape.RightTriangleHalf => HalfMasks[quarterTurns & 3],
            _ => 0
        };

        // Corner i and i+1 bound sector i (N, E, S, W).
        public static Vector2Int Corner(int index) => Corners[index & 3];

        internal static int SectorsAt(Vector2 offset)
        {
            // Allow the same diagonal tie after a floor-local transform round trip.
            const float tolerance = 2e-7f;
            int result = 0;
            float x = Mathf.Abs(offset.x), z = Mathf.Abs(offset.y);
            if (offset.y >= -tolerance && offset.y + tolerance >= x) result |= 1;
            if (offset.x >= -tolerance && offset.x + tolerance >= z) result |= 2;
            if (-offset.y >= -tolerance && -offset.y + tolerance >= x) result |= 4;
            if (-offset.x >= -tolerance && -offset.x + tolerance >= z) result |= 8;
            return result;
        }
    }
}
