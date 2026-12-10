using CoinFlick.Map.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace CoinFlick.Map.Tests
{
    public sealed class MapSceneToolTests
    {
        [Test]
        public void OnlyPlainLeftMouseStartsPlacement()
        {
            Assert.That(PlacementGesture.CanStart(0, EventModifiers.None, true), Is.True);
            Assert.That(PlacementGesture.CanStart(0, EventModifiers.Alt, true), Is.False);
            Assert.That(PlacementGesture.CanStart(0, EventModifiers.Control, true), Is.False);
            Assert.That(PlacementGesture.CanStart(1, EventModifiers.None, true), Is.False);
            Assert.That(PlacementGesture.CanStart(2, EventModifiers.None, true), Is.False);
            Assert.That(PlacementGesture.CanStart(0, EventModifiers.None, false), Is.False);
        }

        [Test]
        public void ReleaseDistinguishesClickAndDragInTheSameView()
        {
            var gesture = new PlacementGesture();
            var start = new Vector2(100, 200);
            Assert.That(gesture.End(1, start, true), Is.EqualTo(PlacementRelease.Cancelled));
            gesture.Begin(1, start);
            Assert.That(gesture.End(2, start, true), Is.EqualTo(PlacementRelease.Cancelled));
            Assert.That(gesture.End(1, start + Vector2.one, true), Is.EqualTo(PlacementRelease.Click));
            Assert.That(gesture.End(1, start, true), Is.EqualTo(PlacementRelease.Cancelled));

            gesture.Begin(1, start);
            gesture.Drag(1, start + new Vector2(20, 0));
            Assert.That(gesture.End(1, start, true), Is.EqualTo(PlacementRelease.Drag));
        }

        [Test]
        public void PlacementWheelConsumesInputAndWrapsTileOrientation()
        {
            var tile = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/117WS/Map/Tiles/CoinTile_Sandbox.prefab");
            Assert.That(tile, Is.Not.Null);
            var obj = new GameObject("Wheel test floor", typeof(CoinMapFloor));
            try
            {
                int orientation = -1;
                using var tool = new CoinMapSceneTool((_, _) => { }, null, (turns, _) => orientation = turns);
                tool.Configure(obj.GetComponent<CoinMapFloor>(), tile, 3, MapToolMode.Place, true);
                Assert.That(tool.Badge, Is.EqualTo(PlacementBadge.On));
                var forward = Wheel(-3f);
                Assert.That(tool.HandlePlacementScroll(forward, true), Is.True);
                Assert.That(forward.type, Is.EqualTo(EventType.Used));
                Assert.That(orientation, Is.Zero);
                Assert.That(tool.HandlePlacementScroll(Wheel(3f), true), Is.True);
                Assert.That(orientation, Is.EqualTo(3));
            }
            finally { Object.DestroyImmediate(obj); }
        }

        [Test]
        public void PlacementWheelChangesOnlyPropYawAndLeavesOtherSceneScrollAlone()
        {
            var prop = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/117WS/Map/Props/MapProp_WoodFence.prefab");
            Assert.That(prop, Is.Not.Null);
            var obj = new GameObject("Wheel test floor", typeof(CoinMapFloor));
            try
            {
                var floor = obj.GetComponent<CoinMapFloor>();
                var start = new Vector3(11f, 37f, -6f);
                Vector3 angles = default;
                using var tool = new CoinMapSceneTool((_, _) => { }, null, (_, euler) => angles = euler);
                tool.ConfigureProps(floor, prop, .014f, start, MapToolMode.Place, true);
                Assert.That(tool.HandlePlacementScroll(Wheel(-3f), true), Is.True);
                Assert.That(angles, Is.EqualTo(new Vector3(11f, 52f, -6f)));
                foreach (var mod in new[] { EventModifiers.Alt, EventModifiers.Shift, EventModifiers.Control })
                {
                    var modified = Wheel(-3f, mod);
                    Assert.That(tool.HandlePlacementScroll(modified, true), Is.False);
                    Assert.That(modified.type, Is.EqualTo(EventType.ScrollWheel));
                }
                Assert.That(tool.HandlePlacementScroll(Wheel(-3f), false), Is.False);
                tool.ConfigureProps(floor, prop, .014f, start, MapToolMode.SelectMove, true);
                Assert.That(tool.Badge, Is.EqualTo(PlacementBadge.SelectMove));
                Assert.That(tool.HandlePlacementScroll(Wheel(-3f), true), Is.False);
                tool.ConfigureProps(floor, prop, .014f, start, MapToolMode.Place, false);
                Assert.That(tool.Badge, Is.EqualTo(PlacementBadge.Off));
                Assert.That(tool.HandlePlacementScroll(Wheel(-3f), true), Is.False);
                tool.ConfigureProps(floor, null, 0f, start, MapToolMode.Place, true);
                Assert.That(tool.Badge, Is.EqualTo(PlacementBadge.ChoosePrefab));
                Assert.That(tool.HandlePlacementScroll(Wheel(-3f), true), Is.False);
            }
            finally { Object.DestroyImmediate(obj); }
        }

        private static Event Wheel(float delta, EventModifiers modifiers = EventModifiers.None) =>
            new Event { type = EventType.ScrollWheel, delta = new Vector2(0f, delta), modifiers = modifiers };

        [Test]
        public void CancellationAndReleaseOutsideNeverCommit()
        {
            var gesture = new PlacementGesture();
            gesture.Begin(1, Vector2.zero);
            gesture.Cancel();
            Assert.That(gesture.End(1, Vector2.zero, true), Is.EqualTo(PlacementRelease.Cancelled));
            gesture.Begin(1, Vector2.zero);
            Assert.That(gesture.End(1, Vector2.zero, false), Is.EqualTo(PlacementRelease.Cancelled));
        }
    }
}
