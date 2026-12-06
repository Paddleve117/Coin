#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CoinFlick.Map.Tests
{
    public sealed class MapPropPhysicsTests
    {
        private const string PropDirectory = "Assets/Scripts/117WS/Map/Props/";
        private GameObject _testObjects;
        private Scene _physicsScene;
        private static readonly Vector3 Origin = new(20f, 20f, 20f);

        [SetUp]
        public void SetUp() => _testObjects = new GameObject(nameof(MapPropPhysicsTests));

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(_testObjects);
            if (_physicsScene.IsValid() && _physicsScene.isLoaded)
                yield return SceneManager.UnloadSceneAsync(_physicsScene);
            _physicsScene = default;
            yield return null;
        }

        [UnityTest]
        public IEnumerator PushBlockMovesWhenStruck()
        {
            CreateFloor();
            var block = Spawn("PushBlock", Origin);
            var body = block.GetComponent<Rigidbody>();
            Assert.That(body, Is.Not.Null);
            Assert.That(body.isKinematic, Is.False);
            CreateStriker(Origin + new Vector3(-0.23f, 0.035f, 0f));

            yield return WaitSteps(12);

            Assert.That(block.transform.position.x, Is.GreaterThan(Origin.x + 0.015f));
        }

        [UnityTest]
        public IEnumerator HouseCollisionPublishesSnapshotWithoutMoving()
        {
            var house = Spawn("House", Origin);
            var prop = house.GetComponent<CoinMapProp>();
            Assert.That(prop.Movable, Is.False);
            Assert.That(house.GetComponent<Rigidbody>(), Is.Null);
            MapPropCollision? last = null;
            prop.Collided += collision => last = collision;
            var body = CreateStriker(Origin + new Vector3(-0.24f, StrikeHeight(house), 0f));

            yield return WaitSteps(12);

            Assert.That(house.transform.position, Is.EqualTo(Origin));
            Assert.That(last.HasValue, Is.True);
            Assert.That(last.Value.OtherBody, Is.SameAs(body));
            Assert.That(last.Value.OtherObject, Is.SameAs(body.gameObject));
            // Contact-enter can precede the solver response for a small collider. Verify the snapshot and actual stop separately.
            Assert.That(last.Value.NormalApproachSpeed, Is.Positive);
            Assert.That(body.position.x, Is.LessThan(Origin.x), "The house must physically block the striker.");
            Assert.That(last.Value.Normal.sqrMagnitude, Is.EqualTo(1f).Within(0.01f));
            Assert.That(Vector3.Distance(last.Value.Point, Origin), Is.LessThan(0.15f));
        }

        [UnityTest]
        public IEnumerator WoodenFenceBreaksFromAnImpactAndStopsBlocking()
        {
            var fence = Spawn("WoodFence", Origin);
            var prop = fence.GetComponent<CoinMapProp>();
            int broken = 0;
            prop.Broken += _ => broken++;
            var striker = CreateStriker(Origin + new Vector3(0, StrikeHeight(fence), -.15f));
            striker.linearVelocity = Vector3.forward * 2f;
            yield return WaitSteps(18);
            Assert.That(broken, Is.EqualTo(1));
            Assert.That(fence.GetComponent<BoxCollider>().enabled, Is.False);
            // The first striker may spend its momentum resolving the collision that broke the fence.
            Object.Destroy(striker.gameObject);
            yield return null;
            var followUp = CreateStriker(Origin + new Vector3(0, StrikeHeight(fence), -.15f));
            followUp.linearVelocity = Vector3.forward * 2f;
            yield return WaitSteps(12);
            Assert.That(followUp.position.z, Is.GreaterThan(Origin.z + .03f));
            Assert.That(broken, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator CrateBreaksOnceAfterValidDamageAndStopsBlocking()
        {
            var crate = Spawn("Crate", Origin);
            var prop = crate.GetComponent<CoinMapProp>();
            Assert.That(prop.Movable && prop.Destructible, Is.True);
            Assert.That(prop.CurrentHealth, Is.EqualTo(prop.MaxHealth));
            Assert.That(prop.TryApplyDamage(new MapPropDamage(float.NaN)), Is.False);
            Assert.That(prop.TryApplyDamage(new MapPropDamage(-1f)), Is.False);
            var count = 0;
            prop.Broken += damage =>
            {
                count++;
                Assert.That(damage.Source, Is.SameAs(_testObjects));
                Assert.That(prop.IsBroken, Is.True);
                Assert.That(prop.CurrentHealth, Is.Zero);
                Assert.That(crate.GetComponent<Collider>().enabled, Is.False);
                Assert.That(prop.TryApplyDamage(new MapPropDamage(1f)), Is.False);
            };

            Assert.That(prop.TryApplyDamage(new MapPropDamage(prop.MaxHealth * 0.5f)), Is.True);
            Assert.That(prop.CurrentHealth, Is.EqualTo(prop.MaxHealth * 0.5f));
            Assert.That(prop.IsBroken, Is.False);
            Assert.That(prop.TryApplyDamage(new MapPropDamage(prop.MaxHealth * 2f, _testObjects)), Is.True);
            Assert.That(prop.TryApplyDamage(new MapPropDamage(1f)), Is.False);
            Assert.That(count, Is.EqualTo(1));
            var striker = CreateStriker(Origin + new Vector3(-0.23f, 0.035f, 0f));
            yield return WaitSteps(12);
            Assert.That(striker.position.x, Is.GreaterThan(Origin.x + 0.1f));
        }

        [UnityTest]
        public IEnumerator CrateIgnoresStaticFloorButBreaksOnDynamicImpact()
        {
            CreateFloor();
            var crate = Spawn("Crate", Origin + Vector3.up * 0.25f);
            var prop = crate.GetComponent<CoinMapProp>();
            var breaks = 0;
            prop.Broken += _ => breaks++;

            yield return WaitSteps(28);
            Assert.That(prop.CurrentHealth, Is.EqualTo(prop.MaxHealth));
            CreateStriker(crate.transform.position + new Vector3(-0.22f, StrikeHeight(crate), 0f));
            yield return WaitSteps(20);
            Assert.That(breaks, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator CrateDamageScalesWithMassAndSpeedSquared()
        {
            CoinMapProp Hit(float z, float mass, float speed)
            {
                var at = Origin + new Vector3(0f, 0f, z);
                var crate = Spawn("Crate", at);
                var receiver = crate.GetComponent<Rigidbody>();
                receiver.useGravity = false;
                receiver.constraints = RigidbodyConstraints.FreezeAll;
                var striker = CreateStriker(at + new Vector3(-0.14f, StrikeHeight(crate), 0f));
                striker.mass = mass;
                striker.linearVelocity = Vector3.right * speed;
                return crate.GetComponent<CoinMapProp>();
            }

            var slow = Hit(0f, 1f, .5f);
            var fast = Hit(1f, 1f, 1f);
            var heavy = Hit(2f, 2f, .5f);
            yield return WaitSteps(22);
            float Loss(CoinMapProp prop) => prop.MaxHealth - prop.CurrentHealth;
            Assert.That(Loss(slow), Is.GreaterThan(.05f));
            Assert.That(fast.IsBroken || heavy.IsBroken, Is.False, "Use non-lethal hits to compare slopes.");
            Assert.That(Loss(fast) / Loss(slow), Is.EqualTo(4f).Within(.08f));
            Assert.That(Loss(heavy) / Loss(slow), Is.EqualTo(2f).Within(.08f));
        }

        [UnityTest]
        public IEnumerator TimedMineIgnoresUnmarkedBodiesThenArmsAndDetonatesOnceAtItsNewPosition()
        {
            var mine = Spawn("TimedMine", Origin);
            var mineBody = mine.GetComponent<Rigidbody>();
            mineBody.useGravity = false;
            mineBody.constraints = RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionY;
            var timer = mine.GetComponent<CoinMapTimedMine>();
            float strikeHeight = mine.GetComponent<BoxCollider>().center.y;
            var prop = mine.GetComponent<CoinMapProp>();
            Assert.That(prop.Movable, Is.True);
            Assert.That(prop.Destructible, Is.False);
            Assert.That(prop.TryApplyDamage(new MapPropDamage(1f)), Is.False);
            var armed = 0;
            var detonated = 0;
            var armedAt = 0f;
            var armedPosition = Vector3.zero;
            timer.Armed += _ =>
            {
                armed++;
                armedAt = Time.fixedTime;
                armedPosition = mine.GetComponent<Rigidbody>().position;
                Assert.That(timer.State, Is.EqualTo(MapPropMineState.Armed));
            };
            timer.Detonated += point =>
            {
                detonated++;
                Assert.That(timer.State, Is.EqualTo(MapPropMineState.Detonated));
                Assert.That(timer.RemainingSeconds, Is.Zero);
                Assert.That(Time.fixedTime - armedAt, Is.GreaterThanOrEqualTo(timer.DelaySeconds - 0.001f));
                Assert.That(point, Is.EqualTo(mine.GetComponent<Rigidbody>().position));
                // This tests where the effect fires, not the exact travel distance of the tuned prefab.
                Assert.That(Vector3.Distance(point, armedPosition), Is.GreaterThan(0.005f));
            };
            var unmarked = CreateStriker(Origin + new Vector3(-0.22f, strikeHeight, 0f));
            yield return WaitSteps(12);
            Assert.That(timer.State, Is.EqualTo(MapPropMineState.Idle));
            Assert.That(mineBody.position.x, Is.GreaterThan(Origin.x + .015f));
            Object.Destroy(unmarked.gameObject);
            mineBody.position = Origin;
            mineBody.linearVelocity = Vector3.zero;
            var marked = CreateStriker(mine.transform.position + new Vector3(-0.22f, strikeHeight, 0f));
            marked.gameObject.AddComponent<CoinMapPropActivator>();

            for (var i = 0; i < 15 && armed == 0; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(armed, Is.EqualTo(1));
            Assert.That(detonated, Is.Zero);
            Assert.That(timer.RemainingSeconds, Is.Positive);
            yield return WaitSteps(Mathf.CeilToInt(timer.DelaySeconds / Time.fixedDeltaTime) + 10);
            Assert.That(detonated, Is.EqualTo(1));
            var again = CreateStriker(mine.transform.position + new Vector3(-0.18f, strikeHeight, 0f));
            again.gameObject.AddComponent<CoinMapPropActivator>();
            yield return WaitSteps(12);
            Assert.That(armed, Is.EqualTo(1));
            Assert.That(detonated, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator MineEffectDeduplicatesCollidersAndStaysInItsPhysicsScene()
        {
            var scene = SceneManager.CreateScene("Map Prop Isolated Physics", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            _physicsScene = scene;
            var physics = scene.GetPhysicsScene();
            var mine = Spawn("TimedMine", Origin);
            MoveToScene(mine, scene);
            var mineBody = mine.GetComponent<Rigidbody>();
            mineBody.useGravity = false;
            mineBody.constraints = RigidbodyConstraints.FreezeAll;

            var stranger = CreateReceiver(Origin + Vector3.forward * 0.12f);
            var recipient = CreateReceiver(stranger.position);
            MoveToScene(recipient.gameObject, scene);
            var trigger = CreateReceiver(Origin - Vector3.forward * 0.12f, true);
            MoveToScene(trigger.gameObject, scene);
            var crate = Spawn("Crate", Origin + new Vector3(0.105f, 0f, -0.105f));
            crate.AddComponent<BoxCollider>().size = new Vector3(0.03f, 0.03f, 0.03f);
            MoveToScene(crate, scene);
            crate.GetComponent<Rigidbody>().useGravity = false;
            var otherMine = Spawn("TimedMine", Origin + new Vector3(0.105f, 0f, 0.105f));
            MoveToScene(otherMine, scene);
            otherMine.AddComponent<CoinMapPropActivator>();
            otherMine.GetComponent<Rigidbody>().useGravity = false;
            var striker = CreateStriker(Origin + new Vector3(-0.18f, 0.025f, 0f));
            MoveToScene(striker.gameObject, scene);
            striker.gameObject.AddComponent<CoinMapPropActivator>();

            var timer = mine.GetComponent<CoinMapTimedMine>();
            var received = false;
            timer.Detonated += _ => received = true;
            for (var i = 0; i < 50 && !received; i++)
            {
                yield return new WaitForFixedUpdate();
                physics.Simulate(Time.fixedDeltaTime);
            }

            Assert.That(received, Is.True);
            float closest = Mathf.Sqrt(.003f * .003f + .11f * .11f); // Gap to the closest solid collider, not the body's center.
            float expectedImpulse = .15f * (1f - closest / .18f);
            Assert.That(recipient.linearVelocity.z, Is.EqualTo(expectedImpulse).Within(.005f));
            Assert.That(stranger.linearVelocity, Is.EqualTo(Vector3.zero));
            Assert.That(trigger.linearVelocity, Is.EqualTo(Vector3.zero));
            Assert.That(crate.GetComponent<CoinMapProp>().CurrentHealth, Is.InRange(1.05f, 1.99f));
            Assert.That(otherMine.GetComponent<CoinMapTimedMine>().State, Is.EqualTo(MapPropMineState.Idle));
            Assert.That(otherMine.GetComponent<Rigidbody>().linearVelocity, Is.EqualTo(Vector3.zero));
        }

        [UnityTest]
        public IEnumerator MinePushAndDamageUseIndependentInspectorProfiles()
        {
            var scene = SceneManager.CreateScene("Map Prop Separate Radial Profiles", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            _physicsScene = scene;
            var physics = scene.GetPhysicsScene();
            var mine = Spawn("TimedMine", Origin);
            MoveToScene(mine, scene);
            var mineBody = mine.GetComponent<Rigidbody>();
            mineBody.useGravity = false;
            mineBody.constraints = RigidbodyConstraints.FreezeAll;
            var timer = mine.GetComponent<CoinMapTimedMine>();
            using (var settings = new SerializedObject(timer))
            {
                settings.FindProperty("_pushRadiusOverride").floatValue = .14f;
                settings.FindProperty("_damageRadiusOverride").floatValue = .28f;
                settings.FindProperty("_pushFalloff").animationCurveValue = AnimationCurve.Linear(0f, .5f, 1f, .5f);
                settings.FindProperty("_damage").floatValue = 1.5f;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }

            var nearby = Spawn("PushBlock", Origin + Vector3.forward * .095f);
            var nearProp = nearby.GetComponent<CoinMapProp>();
            var nearBody = nearby.GetComponent<Rigidbody>();
            nearBody.useGravity = false;
            // Remove the prefab's elevated center of mass and damping from this impulse-only assertion.
            nearBody.centerOfMass = Vector3.zero;
            nearBody.linearDamping = 0f;
            MoveToScene(nearby, scene);

            var distant = Spawn("Crate", Origin + Vector3.back * .22f);
            var farProp = distant.GetComponent<CoinMapProp>();
            var farBody = distant.GetComponent<Rigidbody>();
            farBody.useGravity = false;
            MoveToScene(distant, scene);

            var striker = CreateStriker(Origin + new Vector3(-.18f, .025f, 0f));
            MoveToScene(striker.gameObject, scene);
            striker.gameObject.AddComponent<CoinMapPropActivator>();

            for (int i = 0; i < 50 && timer.State != MapPropMineState.Detonated; i++)
            {
                yield return new WaitForFixedUpdate();
                physics.Simulate(Time.fixedDeltaTime);
            }
            Assert.That(timer.State, Is.EqualTo(MapPropMineState.Detonated));
            Assert.That(nearBody.linearVelocity.z, Is.EqualTo(.15f * .5f / nearBody.mass).Within(.01f));
            Assert.That(nearProp.TryApplyDamage(new MapPropDamage(10f)), Is.False);
            Assert.That(nearProp.CurrentHealth, Is.EqualTo(nearProp.MaxHealth));
            Assert.That(farBody.linearVelocity, Is.EqualTo(Vector3.zero));
            Assert.That(farProp.CurrentHealth, Is.InRange(1.05f, 1.95f));
        }

        private Rigidbody CreateReceiver(Vector3 position, bool isTrigger = false)
        {
            var target = new GameObject("Compound effect target");
            target.transform.SetParent(_testObjects.transform);
            target.transform.position = position;
            for (var i = -1; i <= 1; i += 2)
            {
                var collider = target.AddComponent<BoxCollider>();
                collider.center = Vector3.right * i * 0.013f;
                collider.size = Vector3.one * 0.02f;
                collider.isTrigger = isTrigger;
            }
            var body = target.AddComponent<Rigidbody>();
            body.useGravity = false;
            return body;
        }

        private static void MoveToScene(GameObject target, Scene scene)
        {
            target.transform.SetParent(null);
            SceneManager.MoveGameObjectToScene(target, scene);
        }

        private void CreateFloor()
        {
            var floor = new GameObject("Static flat support");
            floor.transform.SetParent(_testObjects.transform);
            floor.transform.position = Origin - Vector3.up * 0.05f;
            floor.AddComponent<BoxCollider>().size = new Vector3(4f, 0.1f, 4f);
        }

        private GameObject Spawn(string name, Vector3 position)
        {
            var path = $"{PropDirectory}MapProp_{name}.prefab";
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(asset, Is.Not.Null, $"Missing prefab asset: {path}");
            return Object.Instantiate(asset, position, Quaternion.identity, _testObjects.transform);
        }

        private static float StrikeHeight(GameObject target) => target.GetComponent<BoxCollider>().center.y;

        private Rigidbody CreateStriker(Vector3 position)
        {
            var striker = new GameObject("Test striker");
            striker.transform.SetParent(_testObjects.transform);
            striker.transform.position = position;
            striker.AddComponent<SphereCollider>().radius = 0.025f;
            var body = striker.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = Vector3.right * 2f;
            return body;
        }

        private static IEnumerator WaitSteps(int steps)
        {
            for (var i = 0; i < steps; i++)
                yield return new WaitForFixedUpdate();
        }
    }
}
#endif
