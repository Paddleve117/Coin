using System.Collections;
using Coin.Drag;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class CoinDragLauncherTests
{
    private const ushort Left = 1;
    private const ushort Right = 2;
    private static readonly Vector3 Hit = new(0.2f, 0.1f, 0.1f);
    private static readonly Vector3 FarPull = Hit - Vector3.right;
    private Mouse mouse;
    private Keyboard keyboard;
    private InputSettings settings;
    private InputSettings.BackgroundBehavior previousBackground;
    private InputSettings.EditorInputBehaviorInPlayMode previousEditorBehavior;
    private Scene scene;
    private Camera camera;
    private Rigidbody body;
    private CoinDragLauncher launcher;
    private Rigidbody requestedBody;
    private CoinDragAim requestedAim;
    private int requests;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        Assert.That(Application.isPlaying, Is.True);
        requests = 0;
        settings = InputSystem.settings;
        previousBackground = settings.backgroundBehavior;
        previousEditorBehavior = settings.editorInputBehaviorInPlayMode;
        settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        mouse = InputSystem.AddDevice<Mouse>();
        keyboard = InputSystem.AddDevice<Keyboard>();

        scene = SceneManager.CreateScene("CoinDragInputTest", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        var view = new GameObject("Drag View");
        SceneManager.MoveGameObjectToScene(view, scene);
        view.transform.SetPositionAndRotation(Vector3.up * 3f, Quaternion.Euler(90f, 0f, 0f));
        camera = view.AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 2f;

        var coin = new GameObject("Coin");
        SceneManager.MoveGameObjectToScene(coin, scene);
        coin.AddComponent<BoxCollider>().size = new Vector3(1f, 0.2f, 1f);
        body = coin.AddComponent<Rigidbody>();
        body.useGravity = false;
        launcher = coin.AddComponent<CoinDragLauncher>();
        launcher.InputCamera = camera;
        launcher.LaunchRequested += (target, aim) =>
        {
            requests++;
            requestedBody = target;
            requestedAim = aim;
            Assert.That(launcher.TryGetAim(out _), Is.False, "Release clears aim before dispatch.");
        };
        scene.GetPhysicsScene().Simulate(Time.fixedDeltaTime);
        yield return null;
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (launcher != null)
            launcher.enabled = false;
        if (mouse != null && mouse.added)
            InputSystem.RemoveDevice(mouse);
        if (keyboard != null && keyboard.added)
            InputSystem.RemoveDevice(keyboard);
        settings.backgroundBehavior = previousBackground;
        settings.editorInputBehaviorInPlayMode = previousEditorBehavior;
        if (scene.IsValid())
            yield return SceneManager.UnloadSceneAsync(scene);
    }

    [UnityTest]
    public IEnumerator SurfacePressAndReleaseSubmitOneClampedRequestFromReleasePosition()
    {
        Assert.That(launcher.CanInteract, Is.True);
        yield return MouseAt(Hit, Left);
        Assert.That(launcher.TryGetAim(out var initial), Is.True);
        Assert.That(Vector3.Distance(initial.HitPoint, Hit), Is.LessThan(0.001f));
        Assert.That(initial.IsInDeadZone, Is.True);
        yield return MouseAt(FarPull);

        Assert.That(requests, Is.EqualTo(1));
        Assert.That(requestedBody, Is.SameAs(body));
        Assert.That(Vector3.Distance(requestedAim.LaunchDirection, Vector3.right), Is.LessThan(0.001f));
        Assert.That(requestedAim.Pull01, Is.EqualTo(1f));
        Assert.That(requestedAim.DragDistance, Is.EqualTo(1f).Within(0.001f));
        Assert.That(launcher.TryGetAim(out _), Is.False);
        yield return MouseAt(Hit);
        Assert.That(requests, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator ReleaseBackInsideDeadZoneClearsAimWithoutLaunching()
    {
        yield return Charge();
        yield return MouseAt(Hit + Vector3.right * 0.01f);
        AssertCancelled();
    }

    [UnityTest]
    public IEnumerator RightPressWinsOverLeftReleaseInTheSameMouseState()
    {
        yield return Charge();
        yield return MouseAt(FarPull, Right);
        AssertCancelled();
    }

    [UnityTest]
    public IEnumerator EscapeCancelsWhileLeftButtonIsStillHeld()
    {
        yield return Charge();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
        yield return null;
        Assert.That(launcher.TryGetAim(out _), Is.False);
        yield return MouseAt(FarPull);
        AssertCancelled();
    }

    [UnityTest]
    public IEnumerator ExternalDisableRequiresAFreshPressAfterReenable()
    {
        yield return Charge();
        launcher.SetInputEnabled(false);
        Assert.That(launcher.CanInteract, Is.False);
        Assert.That(launcher.TryGetAim(out _), Is.False);
        launcher.SetInputEnabled(true);
        yield return MouseAt(FarPull);
        AssertCancelled();
        yield return Charge();
        yield return MouseAt(FarPull);
        Assert.That(requests, Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator ExistingOccluderPreventsAHiddenCoinFromBeingSelected()
    {
        var blocker = new GameObject("Occluder");
        SceneManager.MoveGameObjectToScene(blocker, scene);
        blocker.transform.position = Hit + Vector3.up;
        blocker.AddComponent<BoxCollider>().size = Vector3.one * 0.5f;
        scene.GetPhysicsScene().Simulate(Time.fixedDeltaTime);
        yield return MouseAt(Hit, Left);
        Assert.That(launcher.TryGetAim(out _), Is.False);
        yield return MouseAt(FarPull);
        AssertCancelled();
    }

    [UnityTest]
    public IEnumerator RemovingTheDraggingMouseCancelsWithoutLaunching()
    {
        yield return Charge();
        InputSystem.RemoveDevice(mouse);
        yield return null;
        AssertCancelled();
    }

    private IEnumerator Charge()
    {
        yield return MouseAt(Hit, Left);
        yield return MouseAt(FarPull, Left);
        Assert.That(launcher.TryGetAim(out var aim), Is.True);
        Assert.That(aim.IsInDeadZone, Is.False);
        Assert.That(aim.Pull01, Is.EqualTo(1f));
    }

    private IEnumerator MouseAt(Vector3 point, ushort buttons = 0)
    {
        InputSystem.QueueStateEvent(mouse, new MouseState
        {
            position = camera.WorldToScreenPoint(point),
            buttons = buttons
        });
        yield return null;
    }

    private void AssertCancelled()
    {
        Assert.That(launcher.TryGetAim(out _), Is.False);
        Assert.That(requests, Is.Zero);
        scene.GetPhysicsScene().Simulate(Time.fixedDeltaTime);
        Assert.That(body.position, Is.EqualTo(Vector3.zero));
        Assert.That(body.rotation, Is.EqualTo(Quaternion.identity));
        Assert.That(body.linearVelocity, Is.EqualTo(Vector3.zero));
        Assert.That(body.angularVelocity, Is.EqualTo(Vector3.zero));
    }
}
