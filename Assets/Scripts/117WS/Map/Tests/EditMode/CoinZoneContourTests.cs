using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace CoinFlick.Map.Tests
{
    public sealed class CoinZoneContourTests
    {
        private static ZoneCell Cell(int x, int z, TileZone zone = TileZone.Red, int group = -1) =>
            new ZoneCell(new Vector2Int(x, z), zone, group);

        [Test]
        public void SingleSquareAndAdjacentSquaresProduceClosedRectangles()
        {
            var single = CoinZoneContourBuilder.Build(new[] { Cell(0, 0) }).Single();
            Assert.That(single.Corners.Count, Is.EqualTo(4));
            Assert.That(SignedArea(single.Corners), Is.EqualTo(1));
            var joined = CoinZoneContourBuilder.Build(new[] { Cell(0, 0), Cell(1, 0) }).Single();
            Assert.That(joined.Corners.Count, Is.EqualTo(4));
            Assert.That(SignedArea(joined.Corners), Is.EqualTo(2));
        }

        [Test]
        public void DiagonalContactKeepsSeparateLoops()
        {
            var loops = CoinZoneContourBuilder.Build(new[] { Cell(-1, -1), Cell(0, 0) });
            Assert.That(loops.Count, Is.EqualTo(2));
            Assert.That(loops.All(x => SignedArea(x.Corners) == 1), Is.True);
        }

        [Test]
        public void ConcaveAreaAndHoleKeepTheirTopology()
        {
            var elbow = CoinZoneContourBuilder.Build(new[] { Cell(0, 0), Cell(0, 1), Cell(1, 0) }).Single();
            Assert.That(elbow.Corners.Count, Is.EqualTo(6));
            Assert.That(SignedArea(elbow.Corners), Is.EqualTo(3));
            var ring = from x in Enumerable.Range(-1, 3) from z in Enumerable.Range(-1, 3)
                where x != 0 || z != 0 select Cell(x, z);
            var loops = CoinZoneContourBuilder.Build(ring);
            Assert.That(loops.Select(x => SignedArea(x.Corners)), Is.EquivalentTo(new[] { 9, -1 }));
        }

        [Test]
        public void SafeAndDuplicateCellsDoNotDrawAndDeploymentGroupsStaySeparate()
        {
            var input = new[] { Cell(0, 0, TileZone.Safe), Cell(1, 0, TileZone.Deployment, 1),
                Cell(2, 0, TileZone.Deployment, 2), Cell(3, 0, TileZone.Deployment, 2), Cell(4, 0), Cell(4, 0) };
            var loops = CoinZoneContourBuilder.Build(input);
            Assert.That(loops.Count, Is.EqualTo(2));
            Assert.That(loops.All(x => x.Zone == TileZone.Deployment), Is.True);
            Assert.That(loops.Select(x => SignedArea(x.Corners)), Is.EquivalentTo(new[] { 1, 2 }));
        }

        [Test]
        public void DiagonalBoundaryMergesOnlyWithinTheSameRegion()
        {
            ZoneCell Half(int turns, TileZone zone) => new ZoneCell(Vector2Int.zero, zone, -1, TileShape.RightTriangleHalf, turns);
            var single = CoinZoneContourBuilder.Build(new[] { Half(0, TileZone.Red) }).Single();
            Assert.That(single.Corners.Count, Is.EqualTo(3));
            Assert.That(SignedArea(single.Corners), Is.EqualTo(.5));
            Assert.That(CoinZoneContourBuilder.Build(new[] { Half(0, TileZone.Red), Half(2, TileZone.Red) }).Single().Corners.Count, Is.EqualTo(4));
            Assert.That(CoinZoneContourBuilder.Build(new[] { Half(0, TileZone.Red), Half(2, TileZone.Deployment) }).Select(x => SignedArea(x.Corners)), Is.EquivalentTo(new[] { .5, .5 }));
        }

        private static double SignedArea(IReadOnlyList<(long X, long Z)> p)
        {
            long sum = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i]; var b = p[(i + 1) % p.Count];
                sum += a.X * b.Z - a.Z * b.X;
            }
            return sum / 8d;
        }
    }
}
