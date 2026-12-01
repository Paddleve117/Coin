using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class StartupMenuTests
{
    [UnitySetUp]
    public IEnumerator LoadStartupScene()
    {
        Assert.That(Application.isPlaying, Is.True);
        yield return SceneManager.LoadSceneAsync(0);
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Menu"),
            "The first enabled build scene is the player's startup scene.");
        yield return null;
    }

    [UnityTest]
    public IEnumerator AllFourOptionsHighlightExclusivelyAndSinglePlayerCannotActivate()
    {
        var options = new[]
        {
            GameObject.Find("Single Player").GetComponent<Selectable>(),
            GameObject.Find("Multiplayer").GetComponent<Selectable>(),
            GameObject.Find("Settings").GetComponent<Selectable>(),
            GameObject.Find("Exit").GetComponent<Selectable>()
        };
        var singleText = options[0].transform.Find("Label").GetComponent<Text>();
        var disabledColor = singleText.color;
        int[] activations = new int[options.Length];
        Assert.That(options[0].GetComponent<Button>(), Is.Null);
        for (int i = 1; i < options.Length; i++)
        {
            int index = i;
            options[i].GetComponent<Button>().onClick.AddListener(() => activations[index]++);
        }

        Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(options[1].gameObject));
        AssertHighlight(options, -1);

        Canvas.ForceUpdateCanvases();
        var inputSettings = InputSystem.settings;
        var originalBackgroundBehavior = inputSettings.backgroundBehavior;
        var originalEditorInputBehavior = inputSettings.editorInputBehaviorInPlayMode;
        // The command-line Editor has no focused Game view for the virtual devices.
        inputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        inputSettings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var mouse = InputSystem.AddDevice<Mouse>();
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var gamepad = InputSystem.AddDevice<Gamepad>();
        try
        {
            for (int i = 0; i < options.Length; i++)
            {
                var center = RectTransformUtility.WorldToScreenPoint(null, options[i].transform.position);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = center });
                yield return null;
                AssertHighlight(options, i);
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(options[1].gameObject));
                Assert.That(singleText.color, Is.EqualTo(disabledColor));
            }

            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one });
            yield return null;
            AssertHighlight(options, -1);

            var exitCenter = RectTransformUtility.WorldToScreenPoint(null, options[3].transform.position);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = exitCenter });
            yield return null;
            AssertHighlight(options, 3);
            yield return Press(keyboard, Key.RightArrow);
            AssertFocus(options, 1);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = exitCenter + Vector2.right });
            yield return null;
            AssertHighlight(options, 3);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = Vector2.one });
            yield return null;
            AssertHighlight(options, -1);

            yield return Press(keyboard, Key.UpArrow);
            AssertFocus(options, 0);
            Assert.That(singleText.color, Is.EqualTo(disabledColor));
            yield return Press(keyboard, Key.Enter);
            yield return Click(mouse, options[0]);
            AssertFocus(options, 0);
            Assert.That(SceneManager.GetActiveScene().buildIndex, Is.Zero);

            for (int i = 1; i < options.Length; i++)
            {
                yield return Press(keyboard, Key.DownArrow);
                AssertFocus(options, i);
                yield return Press(keyboard, Key.Enter);
                Assert.That(activations[i], Is.EqualTo(1));
                if (i == 1)
                {
                    yield return new WaitForSecondsRealtime(0.8f);
                    var back = GameObject.Find("Back").GetComponent<Selectable>();
                    var backRect = (RectTransform)back.transform;
                    yield return Click(mouse, RectTransformUtility.WorldToScreenPoint(null,
                        backRect.TransformPoint(backRect.rect.center)));
                    yield return new WaitForSecondsRealtime(0.8f);
                    Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(options[i].gameObject));
                }
            }

            var settingsCenter = RectTransformUtility.WorldToScreenPoint(null, options[2].transform.position);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = settingsCenter, buttons = 1 });
            yield return null;
            yield return new WaitForSecondsRealtime(0.08f);
            AssertPressed(options[2]);
            Assert.That(activations[2], Is.EqualTo(1));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = settingsCenter });
            yield return null;
            Assert.That(activations[2], Is.EqualTo(2));
            yield return new WaitForSecondsRealtime(0.12f);
            AssertReleased(options[2]);
            AssertHighlight(options, 2);

            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return null;
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            yield return null;
            AssertFocus(options, 3);
            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.South));
            yield return null;
            yield return new WaitForSecondsRealtime(0.08f);
            AssertPressed(options[3]);
            Assert.That(activations[3], Is.EqualTo(2));
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            yield return null;
            yield return new WaitForSecondsRealtime(0.12f);
            AssertReleased(options[3]);
            AssertFocus(options, 3);
            Assert.That(SceneManager.GetActiveScene().buildIndex, Is.Zero);
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(gamepad);
            inputSettings.backgroundBehavior = originalBackgroundBehavior;
            inputSettings.editorInputBehaviorInPlayMode = originalEditorInputBehavior;
        }
    }

    private static IEnumerator Press(Keyboard keyboard, Key key)
    {
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
        yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return null;
    }

    private static IEnumerator Click(Mouse mouse, Selectable option) =>
        Click(mouse, RectTransformUtility.WorldToScreenPoint(null, option.transform.position));

    private static IEnumerator Click(Mouse mouse, Vector2 center)
    {
        InputSystem.QueueStateEvent(mouse, new MouseState { position = center, buttons = 1 });
        yield return null;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = center });
        yield return null;
    }

    private static void AssertFocus(Selectable[] options, int expected)
    {
        Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(options[expected].gameObject));
        AssertHighlight(options, expected);
    }

    private static void AssertHighlight(Selectable[] options, int expected)
    {
        for (int i = 0; i < options.Length; i++)
        {
            var highlight = options[i].transform.Find("Highlight").GetComponent<Image>();
            Assert.That(highlight.enabled, Is.EqualTo(i == expected), options[i].name);
        }
    }

    private static void AssertPressed(Selectable option) =>
        Assert.That(option.transform.Find("Highlight").localScale.x, Is.LessThan(0.99f), option.name);

    private static void AssertReleased(Selectable option) =>
        Assert.That(option.transform.Find("Highlight").localScale.x, Is.EqualTo(1f).Within(0.001f), option.name);

    [UnityTest]
    public IEnumerator ShowcaseTurnsTwiceThenSlidesOutBeforeTheOtherModelEnters()
    {
        const float degreesPerSecond = 36f;
        var stage = GameObject.Find("Showcase").transform;
        var spin = stage.Find("Spin");
        var models = spin.Cast<Transform>().ToArray();
        Assert.That(models.Select(model => model.name), Is.EquivalentTo(new[]
        {
            "DEA-563 Main Castle", "DEA-561 Coin 1", "DEA-561 Coin 5",
            "DEA-561 Coin 10", "DEA-561 Coin 20", "DEA-561 Gold Coin"
        }));
        foreach (var model in models)
        {
            var mesh = model.GetComponentInChildren<MeshFilter>(true);
            Assert.That(mesh, Is.Not.Null, model.name);
            Assert.That(mesh.sharedMesh, Is.Not.Null, model.name);
        }

        var first = VisibleModel(spin);
        var previousYaw = spin.localEulerAngles.y;
        // The showcase can advance before UnitySetUp returns on a cold scene load.
        Assert.That(previousYaw, Is.LessThan(180f), "The first sample must be in the first half turn.");
        var start = Time.unscaledTimeAsDouble - previousYaw / degreesPerSecond;
        float traveledDegrees = previousYaw;
        TestContext.WriteLine($"First showcase sample was at {previousYaw:F1}°.");
        var home = stage.position;
        var sceneCamera = Camera.main;

        while (Time.unscaledTimeAsDouble - start < 2.5)
        {
            yield return null;
            MeasureTurn(spin, ref previousYaw, ref traveledDegrees);
        }

        var elapsed = (float)(Time.unscaledTimeAsDouble - start);
        Assert.That(traveledDegrees, Is.EqualTo(elapsed * degreesPerSecond).Within(2.5f));
        Assert.That(stage.position, Is.EqualTo(home));

        while (Time.unscaledTimeAsDouble - start < 19.7)
        {
            yield return null;
            MeasureTurn(spin, ref previousYaw, ref traveledDegrees);
        }

        Assert.That(VisibleModel(spin), Is.EqualTo(first));
        Assert.That(stage.position, Is.EqualTo(home));

        while (Time.unscaledTimeAsDouble - start < 20.1)
        {
            yield return null;
            MeasureTurn(spin, ref previousYaw, ref traveledDegrees);
        }

        Assert.That(traveledDegrees, Is.EqualTo(720f).Within(8f), "Two full turns before the model swap.");
        TestContext.WriteLine($"Showcase measured {traveledDegrees:F1}° over the first hold.");

        yield return new WaitUntil(() => Time.unscaledTimeAsDouble - start >= 20.35);
        Assert.That(VisibleModel(spin), Is.EqualTo(first));
        Assert.That(stage.position.x, Is.GreaterThan(home.x));
        Assert.That(Quaternion.Angle(Quaternion.identity, spin.localRotation), Is.LessThan(8f));

        yield return new WaitUntil(() => Time.unscaledTimeAsDouble - start >= 21.2);
        var second = VisibleModel(spin);
        Assert.That(second, Is.Not.EqualTo(first));
        TestContext.WriteLine($"Showcase switched from {first.name} to {second.name}.");
        Assert.That(stage.position.x, Is.GreaterThan(home.x));
        Assert.That(sceneCamera.WorldToViewportPoint(stage.position).x, Is.GreaterThan(0.9f));

        yield return new WaitUntil(() => Time.unscaledTimeAsDouble - start >= 22.2);
        Assert.That(stage.position, Is.EqualTo(home));
        Assert.That(VisibleModel(spin), Is.EqualTo(second));
    }

    private static void MeasureTurn(Transform spin, ref float previousYaw, ref float traveledDegrees)
    {
        float yaw = spin.localEulerAngles.y;
        traveledDegrees += Mathf.DeltaAngle(previousYaw, yaw);
        previousYaw = yaw;
    }

    private static GameObject VisibleModel(Transform spin)
    {
        GameObject visible = null;
        foreach (Transform model in spin)
        {
            if (!model.gameObject.activeSelf)
                continue;

            Assert.That(visible, Is.Null, "Only one display model can be active.");
            visible = model.gameObject;
        }

        Assert.That(visible, Is.Not.Null);
        Assert.That(visible.GetComponentInChildren<MeshRenderer>(), Is.Not.Null);
        return visible;
    }
}
