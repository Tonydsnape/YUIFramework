using System;
using System.Collections;
using System.Reflection;
using Cysharp.Threading.Tasks;
using MathRun.Gameplay;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YooAsset;

public sealed class GrayboxPlayModeTests
{
    [UnityTest]
    public IEnumerator ImmediateReentryDuringStartupWaitsForCleanup() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        await EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
        GameObject next = null;
        var first = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
        try
        {
            await UniTask.WaitUntil(() => YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
            UnityEngine.Object.Destroy(first.gameObject);
            next = new GameObject("Immediate reentry");
            var nextEntry = next.AddComponent<GrayboxGameEntry>();
            var arenaField = typeof(GrayboxGameEntry).GetField("_arena", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(arenaField, Is.Not.Null);
            await UniTask.WaitUntil(() => arenaField.GetValue(nextEntry) != null)
                .Timeout(TimeSpan.FromSeconds(30));
            await UniTask.Yield();
            Assert.That(UnityEngine.Object.FindObjectsOfType<PlayerMotor2D>(), Has.Length.EqualTo(1));
            Assert.That(next, Is.Not.Null);
        }
        finally
        {
            if (first) UnityEngine.Object.Destroy(first.gameObject);
            if (next) UnityEngine.Object.Destroy(next);
        }
        await UniTask.Yield();
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
        Assert.That(UnityEngine.Object.FindObjectOfType<PlayerMotor2D>(), Is.Null);
    });

    [UnityTest]
    public IEnumerator NewEntryWaitsForOwnerAndCanceledWaiterDoesNotBlockRestart() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        await EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
        var first = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
        GameObject waiting = null;
        GameObject next = null;
        try
        {
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<PlayerMotor2D>())
                .Timeout(TimeSpan.FromSeconds(20));
            var original = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>();
            waiting = new GameObject("Canceled waiting graybox");
            waiting.AddComponent<GrayboxGameEntry>();
            next = new GameObject("Next graybox");
            next.AddComponent<GrayboxGameEntry>();
            await UniTask.DelayFrame(5);
            Assert.That(UnityEngine.Object.FindObjectsOfType<PlayerMotor2D>(), Has.Length.EqualTo(1),
                "A second entry must not load while the first still owns its package.");
            UnityEngine.Object.Destroy(waiting);
            waiting = null;
            await UniTask.Yield();
            UnityEngine.Object.Destroy(first.gameObject);
            await UniTask.WaitUntil(() => !original).Timeout(TimeSpan.FromSeconds(30));
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<PlayerMotor2D>())
                .Timeout(TimeSpan.FromSeconds(30));
            Assert.That(UnityEngine.Object.FindObjectsOfType<PlayerMotor2D>(), Has.Length.EqualTo(1));
        }
        finally
        {
            if (first) UnityEngine.Object.Destroy(first.gameObject);
            if (waiting) UnityEngine.Object.Destroy(waiting);
            if (next) UnityEngine.Object.Destroy(next);
        }
        await UniTask.Yield();
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
        Assert.That(UnityEngine.Object.FindObjectOfType<PlayerMotor2D>(), Is.Null);
    });

    [UnityTest]
    public IEnumerator DestroyDuringStartupDrainsResourcesBeforeRestart() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
            await UniTask.WaitUntil(() => YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
            var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
            Assert.That(entry, Is.Not.Null);
            UnityEngine.Object.Destroy(entry.gameObject);
            await UniTask.Yield();
            await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
            await UniTask.Yield();
            Assert.That(UnityEngine.Object.FindObjectOfType<PlayerMotor2D>(), Is.Null,
                "A canceled entry must not leave an arena behind.");
        }

        await EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
        try
        {
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<PlayerMotor2D>())
                .Timeout(TimeSpan.FromSeconds(20));
        }
        finally
        {
            var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
            if (entry) UnityEngine.Object.Destroy(entry.gameObject);
        }
        await UniTask.Yield();
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
        Assert.That(UnityEngine.Object.FindObjectOfType<PlayerMotor2D>(), Is.Null);
    });

    [UnityTest]
    public IEnumerator LoadsMovesAndStopsAtObstacle() => UniTask.ToCoroutine(async () =>
    {
        var oldBackground = InputSystem.settings.backgroundBehavior;
        var oldEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var gamepad = InputSystem.AddDevice<Gamepad>();
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var mouse = InputSystem.AddDevice<Mouse>();
        try
        {
            await EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<PlayerInput2D>())
                .Timeout(TimeSpan.FromSeconds(20));
            var input = UnityEngine.Object.FindObjectOfType<PlayerInput2D>();
            var motor = input.GetComponent<PlayerMotor2D>();
            Assert.That(motor.GetComponent<SpriteRenderer>().sprite, Is.Not.Null);
            Assert.That(GameObject.Find("ObstacleA").GetComponent<SpriteRenderer>().sprite, Is.Not.Null);
            var camera = Camera.main;
            Assert.That(camera, Is.Not.Null);
            var start = motor.transform.position;

            InputSystem.QueueStateEvent(gamepad, new GamepadState
            {
                leftStick = Vector2.right,
                rightStick = Vector2.up
            });
            await UniTask.Delay(TimeSpan.FromSeconds(0.7));
            var position = motor.transform.position;
            Assert.That(position.x, Is.GreaterThan(start.x + 0.5f));
            Assert.That(position.x, Is.LessThan(3f), "Player must not pass through the obstacle.");
            Assert.That(input.AimDirection.y, Is.GreaterThan(0.9f));
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Assert.That(camera.transform.position.x, Is.EqualTo(motor.transform.position.x).Within(0.01f));
            Assert.That(camera.transform.position.y, Is.EqualTo(motor.transform.position.y).Within(0.01f));

            InputSystem.QueueStateEvent(gamepad, new GamepadState { rightStick = Vector2.up });
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(motor.MoveInput.magnitude, Is.LessThan(0.01f));

            InputSystem.EnableDevice(mouse);
            var mousePosition = camera.WorldToScreenPoint(motor.transform.position + Vector3.left * 3);
            var mouseState = new MouseState
            {
                position = mousePosition,
                delta = new Vector2(-5, 0)
            }.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, mouseState);
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(input.AimDirection.x, Is.LessThan(-0.9f));
            Assert.That(input.IsAttacking, Is.True);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mousePosition });

            var skill = 0;
            var dodge = 0;
            var interact = 0;
            input.SkillPressed += () => skill++;
            input.DodgePressed += () => dodge++;
            input.InteractPressed += () => interact++;
            var previousY = motor.transform.position.y;
            // Headless Editor disables keyboards when its Game view has no focus.
            InputSystem.EnableDevice(keyboard);
            Assert.That(keyboard.enabled, Is.True, "Injected keyboard must remain enabled.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.E, Key.Space, Key.F));
            await UniTask.Delay(TimeSpan.FromSeconds(0.2));
            Assert.That(keyboard.wKey.isPressed, Is.True, "Injected keyboard state must reach the device.");
            Assert.That(motor.MoveInput.y, Is.GreaterThan(0.9f), "Keyboard movement must be active.");
            Assert.That(motor.transform.position.y, Is.GreaterThan(previousY + 0.1f));
            Assert.That(skill, Is.EqualTo(1));
            Assert.That(dodge, Is.EqualTo(1));
            Assert.That(interact, Is.EqualTo(1));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(gamepad, new GamepadState { rightTrigger = 1f });
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(input.IsAttacking, Is.True);
            input.enabled = false;
            Assert.That(input.IsAttacking, Is.False);
            Assert.That(motor.MoveInput, Is.EqualTo(Vector2.zero));
        }
        finally
        {
            var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
            if (entry)
            {
                var motor = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>();
                UnityEngine.Object.Destroy(entry.gameObject);
                if (motor) await UniTask.WaitUntil(() => !motor).Timeout(TimeSpan.FromSeconds(10));
            }
            InputSystem.RemoveDevice(gamepad);
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(mouse);
            InputSystem.settings.backgroundBehavior = oldBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
        }
    });
}
