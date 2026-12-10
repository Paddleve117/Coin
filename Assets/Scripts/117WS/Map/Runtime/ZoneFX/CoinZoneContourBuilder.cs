using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoinFlick.Map
{
    public readonly struct ZoneCell
    {
        public readonly Vector2Int Cell;
        public readonly TileZone Zone;
        public readonly int Group;
        public readonly int Mask;
        public ZoneCell(Vector2Int cell, TileZone zone, int group = -1, TileShape shape = TileShape.Square, int turns = 0)
        { Cell = cell; Zone = zone; Group = zone == TileZone.Deployment ? group : -1; Mask = CoinTileFootprint.Mask(shape, turns); }
    }

    public sealed class ZoneContourLoop
    {
        public TileZone Zone { get; }
        // Integer corners in half-cell units relative to the cell-zero center.
        public IReadOnlyList<(long X, long Z)> Corners { get; }
        internal ZoneContourLoop(TileZone zone, List<(long X, long Z)> corners) { Zone = zone; Corners = corners; }
    }

    public static class CoinZoneContourBuilder
    {
        public static IReadOnlyList<ZoneContourLoop> Build(IEnumerable<ZoneCell> cells)
        {
            var occupied = new Dictionary<Vector2Int, int>();
            var conflicts = new HashSet<Vector2Int>();
            var input = new List<ZoneCell>(cells);
            foreach (var tile in input)
            {
                occupied.TryGetValue(tile.Cell, out int mask);
                if (tile.Mask == 0 || (tile.Mask & mask) != 0) conflicts.Add(tile.Cell);
                occupied[tile.Cell] = tile.Mask | mask;
            }
            var boundaries = new Dictionary<(TileZone Zone, int Group), HashSet<(Point A, Point B)>>();
            foreach (var tile in input)
            {
                if (tile.Zone is not (TileZone.Red or TileZone.Deployment) || conflicts.Contains(tile.Cell)) continue;
                var center = new Point(2L * tile.Cell.x, 2L * tile.Cell.y);
                var key = (tile.Zone, tile.Group);
                if (!boundaries.TryGetValue(key, out var edges)) boundaries.Add(key, edges = new());
                for (int i = 0; i < 4; i++)
                {
                    if ((tile.Mask & (1 << i)) == 0) continue;
                    var a = Corner(i + 1); var b = Corner(i);
                    Toggle(edges, center, a); Toggle(edges, a, b); Toggle(edges, b, center);
                }
                Point Corner(int i)
                {
                    var p = CoinTileFootprint.Corner(i);
                    return new Point(center.X + p.x, center.Z + p.y);
                }
            }
            var result = new List<ZoneContourLoop>();
            foreach (var region in boundaries) Trace(region.Key.Zone, region.Value, result);
            return result;
        }

        private readonly struct Point : IEquatable<Point>
        {
            public readonly long X, Z;
            public Point(long x, long z) { X = x; Z = z; }
            public bool Equals(Point other) => X == other.X && Z == other.Z;
            public override bool Equals(object other) => other is Point p && Equals(p);
            public override int GetHashCode() => HashCode.Combine(X, Z);
        }

        private static void Toggle(HashSet<(Point A, Point B)> edges, Point a, Point b)
        { if (!edges.Remove((b, a))) edges.Add((a, b)); }

        private static void Trace(TileZone zone, HashSet<(Point A, Point B)> edges, List<ZoneContourLoop> result)
        {
            var outgoing = new Dictionary<Point, List<Point>>();
            foreach (var edge in edges)
            {
                if (!outgoing.TryGetValue(edge.A, out var next)) outgoing.Add(edge.A, next = new());
                next.Add(edge.B);
            }
            var visited = new HashSet<(Point, Point)>();
            foreach (var start in edges)
            {
                if (visited.Contains(start)) continue;
                var edge = start;
                var corners = new List<(long, long)>();
                do
                {
                    if (!visited.Add(edge)) throw new InvalidOperationException("Invalid directed contour cycle.");
                    long x = edge.B.X - edge.A.X, z = edge.B.Z - edge.A.Z;
                    Point best = default;
                    double angle = double.NegativeInfinity;
                    foreach (var candidate in outgoing[edge.B])
                    {
                        long nx = candidate.X - edge.B.X, nz = candidate.Z - edge.B.Z;
                        double turn = Math.Atan2(x * nz - z * nx, x * nx + z * nz);
                        if (turn > angle) { angle = turn; best = candidate; }
                    }
                    if (angle != 0) corners.Add((edge.B.X, edge.B.Z));
                    edge = (edge.B, best);
                } while (!edge.Equals(start));
                result.Add(new ZoneContourLoop(zone, corners));
            }
        }
    }
}
