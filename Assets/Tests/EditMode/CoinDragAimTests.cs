using Coin.Drag;
using NUnit.Framework;
using UnityEngine;

public sealed class CoinDragAimTests
{
    [TestCase(0f, true)]
    [TestCase(0.125f, true)]
    [TestCase(0.25f, true)]
    [TestCase(0.375f, false)]
    public void DeadZoneIncludesItsBoundary(float distance, bool inside)
    {
        var aim = new CoinDragAim(Vector3.zero, Vector3.up, Vector3.right * distance, 0.25f, 1f);

        Assert.That(aim.IsInDeadZone, Is.EqualTo(inside));
        Assert.That(aim.DragDistance, Is.EqualTo(distance));
        Assert.That(aim.DeadZoneRadius, Is.EqualTo(0.25f));
    }

    [TestCase(0.5f, 0.5f)]
    [TestCase(1f, 1f)]
    [TestCase(2f, 1f)]
    public void PullClampsWithoutChangingDirectionOrRawDistance(float distance, float expected)
    {
        var aim = new CoinDragAim(Vector3.one, Vector3.up, Vector3.left * distance, 0.25f, 1f);

        Assert.That(aim.HitPoint, Is.EqualTo(Vector3.one));
        Assert.That(aim.PlaneNormal, Is.EqualTo(Vector3.up));
        Assert.That(aim.PullVector, Is.EqualTo(Vector3.left * expected));
        Assert.That(aim.LaunchDirection, Is.EqualTo(Vector3.right));
        Assert.That(aim.Pull01, Is.EqualTo(expected));
        Assert.That(aim.DragDistance, Is.EqualTo(distance));
    }
}
