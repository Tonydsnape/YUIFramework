using System;
using System.Collections;
using System.IO;
using System.Threading;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEditor;
using TMPro;
using MathRun.Gameplay;
using YUIFramework.Configuration;
using YUIFramework;

public sealed class LoginCoverPlayModeTests
{
    private UIManager _ui;
    private CoverLoader _loader;
    private Texture2D _texture;
    private Sprite _background;
    private Sprite _button;
    private GameObject _source;

    [UnitySetUp]
    public IEnumerator SetUp() => UniTask.ToCoroutine(async () =>
    {
        _texture = new Texture2D(192, 108);
        _background = Sprite.Create(_texture, new Rect(0, 0, 192, 108), Vector2.one * .5f);
        _button = Sprite.Create(_texture, new Rect(0, 0, 96, 96), Vector2.one * .5f);
        _source = LoginCoverAssets.CreateView(_background, _button);
        _source.SetActive(false);
        _loader = new CoverLoader(_source);
        _ui = new UIManager();
        var root = UIRootRuntime.CreateOwned(GameBootstrap.CreateRootOptions());
        await _ui.InitializeAsync(_loader, root);
        GameBootstrap.RegisterAllUI(_ui);
    });

    [UnityTearDown]
    public IEnumerator TearDown() => UniTask.ToCoroutine(async () =>
    {
        await _ui.ShutdownAsync();
        if (_source) UnityEngine.Object.Destroy(_source);
        UnityEngine.Object.Destroy(_button);
        UnityEngine.Object.Destroy(_background);
        UnityEngine.Object.Destroy(_texture);
        await UniTask.NextFrame();
    });

    [UnityTest]
    public IEnumerator CharacterConfigUsesCharacterAndLevelKeys() => UniTask.ToCoroutine(async () =>
    {
        var resources = new UIResourceService();
        resources.Packages.Register(new ResourcesResourceProvider(), true);
        var configs = new ConfigService(new ResourceConfigSource(resources, prefix: "MathRunConfig/"),
            new ConfigCodec(), ConfigFormat.Json, new ConfigTable[] { CharacterCatalog.Table });
        try
        {
            var catalog = (await configs.InitializeAsync()).Get(CharacterCatalog.Table);
            Assert.That(catalog.Ids.Count, Is.EqualTo(3));
            Assert.That(catalog.Get(1, 1).Attack, Is.EqualTo(10));
            Assert.That(catalog.Get(1, 1).LobbyName, Is.EqualTo("cricle"));
            Assert.That(catalog.Get(1, 2).Attack, Is.EqualTo(12));
            Assert.That(catalog.Get(2, 1).Shape, Is.EqualTo(CharacterShape.Rectangle));
            Assert.That(catalog.Get(3, 2).SkillTreeId, Is.EqualTo("triangle"));
            Assert.Throws<ConfigDataException>(() => catalog.Get(3, 3));
        }
        finally
        {
            await configs.ShutdownAsync();
            await resources.ShutdownAsync();
        }
    });

    [UnityTest]
    public IEnumerator LobbyCharacterSelectionShowsAndSwitchesThreeCharacters() => UniTask.ToCoroutine(async () =>
    {
        var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        await cover.EnterAsync();
        var menu = _ui.Navigator.CurrentPage;
        var lobby = menu.ViewObject.transform.Find("Background/SafeArea");
        var open = lobby.Find("Functions/CharacterChange").GetComponent<Button>();
        await UniTask.WaitUntil(() => open.interactable).Timeout(TimeSpan.FromSeconds(10));
        open.onClick.Invoke();
        await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(CharacterSelectionPageContext))
            .Timeout(TimeSpan.FromSeconds(10));
        var page = _ui.Navigator.CurrentPage;
        await UniTask.WaitUntil(() => page.ViewObject.transform.Find("Background/SafeArea/Character_3"))
            .Timeout(TimeSpan.FromSeconds(10));
        var safe = page.ViewObject.transform.Find("Background/SafeArea");
        Assert.That(_ui.RootRuntime.EventSystem.currentSelectedGameObject,
            Is.SameAs(safe.Find("Character_1").gameObject));
        var shape = safe.Find("CharacterPreview/Shape").GetComponent<CharacterShapeGraphic>();
        var name = safe.Find("CharacterName").GetComponent<TextMeshProUGUI>();
        var stats = safe.Find("Stats").GetComponent<TextMeshProUGUI>();
        var skills = safe.Find("Skills").GetComponent<TextMeshProUGUI>();
        foreach (var entry in new[] { (1, "圆形", CharacterShape.Circle), (2, "矩形", CharacterShape.Rectangle),
            (3, "三角形", CharacterShape.Triangle) })
        {
            safe.Find("Character_" + entry.Item1).GetComponent<Button>().onClick.Invoke();
            Assert.That(CharacterSelectionPageContext.SelectedCharacterId, Is.EqualTo(entry.Item1));
            Assert.That(name.text, Does.StartWith(entry.Item2));
            Assert.That(shape.Shape, Is.EqualTo(entry.Item3));
            Assert.That(stats.text, Does.Contain("攻击间隔").And.Contain("移动速度"));
            Assert.That(skills.text, Does.Contain("技能树").And.Contain("尚未配置"));
        }
        Canvas.ForceUpdateCanvases();
        var canvas = _ui.RootRuntime.Root.GetComponent<Canvas>();
        var root = (RectTransform)canvas.transform;
        canvas.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        _ui.RootRuntime.ScreenLayout.enabled = false;
        foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080),
            new Vector2(1440, 1080), new Vector2(3440, 1440) })
        {
            var scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
            root.sizeDelta = size / scale;
            _ui.RootRuntime.ScreenLayout.Apply(new UIScreenFrame(size, new Rect(50, 30, size.x - 100, size.y - 60)),
                new Rect(0, 0, 1, 1));
            await UniTask.NextFrame();
            Canvas.ForceUpdateCanvases();
            var safeRect = BoundsIn((RectTransform)safe, (RectTransform)page.ViewObject.transform);
            foreach (var label in page.ViewObject.GetComponentsInChildren<TextMeshProUGUI>())
            {
                var bounds = BoundsIn((RectTransform)label.transform, (RectTransform)page.ViewObject.transform);
                Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(safeRect.xMin - .1f), size.ToString());
                Assert.That(bounds.xMax, Is.LessThanOrEqualTo(safeRect.xMax + .1f), size.ToString());
                label.ForceMeshUpdate();
                Assert.That(label.isTextOverflowing, Is.False, size + ": " + label.text);
                foreach (var character in label.textInfo.characterInfo)
                {
                    if (!character.isVisible) continue;
                    Assert.That(character.textElement.glyph.index, Is.Not.Zero, label.text);
                }
            }
        }
        await _ui.Navigator.BackAsync();
        Assert.That(_ui.Navigator.CurrentPageType, Is.EqualTo(typeof(MainMenuPageContext)));
        Assert.That(lobby.Find("CharacterName").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("triangle"));
        Assert.That(lobby.Find("CharacterStage/Character").GetComponent<CharacterShapeGraphic>().Shape,
            Is.EqualTo(CharacterShape.Triangle));
        foreach (var entry in new[] { (1, "cricle", CharacterShape.Circle), (2, "rectangle", CharacterShape.Rectangle) })
        {
            open.onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(CharacterSelectionPageContext))
                .Timeout(TimeSpan.FromSeconds(10));
            var selection = _ui.Navigator.CurrentPage;
            await UniTask.WaitUntil(() => selection.ViewObject.transform.Find("Background/SafeArea/Character_" + entry.Item1))
                .Timeout(TimeSpan.FromSeconds(10));
            selection.ViewObject.transform.Find("Background/SafeArea/Character_" + entry.Item1).GetComponent<Button>().onClick.Invoke();
            await _ui.Navigator.BackAsync();
            Assert.That(lobby.Find("CharacterName").GetComponent<TextMeshProUGUI>().text, Is.EqualTo(entry.Item2));
            Assert.That(lobby.Find("CharacterStage/Character").GetComponent<CharacterShapeGraphic>().Shape,
                Is.EqualTo(entry.Item3));
        }
    });

    [UnityTest]
    public IEnumerator LobbyEffectPrefabsMountInSeparateOrderedSlots() => UniTask.ToCoroutine(async () =>
    {
        var host = new GameObject("Effect test", typeof(RectTransform), typeof(LobbyPreviewEffects));
        var behind = new GameObject("Behind", typeof(RectTransform));
        var front = new GameObject("Front", typeof(RectTransform));
        var backPrefab = new GameObject("Back effect", typeof(RectTransform));
        var frontPrefab = new GameObject("Front effect", typeof(RectTransform));
        try
        {
            behind.transform.SetParent(host.transform);
            front.transform.SetParent(host.transform);
            var component = host.GetComponent<LobbyPreviewEffects>();
            var data = new SerializedObject(component);
            var back = data.FindProperty("behindEffects");
            back.arraySize = 1;
            back.GetArrayElementAtIndex(0).objectReferenceValue = backPrefab;
            var forward = data.FindProperty("frontEffects");
            forward.arraySize = 1;
            forward.GetArrayElementAtIndex(0).objectReferenceValue = frontPrefab;
            data.ApplyModifiedPropertiesWithoutUndo();
            component.Mount((RectTransform)behind.transform, (RectTransform)front.transform);
            Assert.That(behind.transform.childCount, Is.EqualTo(1));
            Assert.That(front.transform.childCount, Is.EqualTo(1));
            Assert.That(behind.transform.GetChild(0).name, Does.StartWith("Back effect"));
            Assert.That(front.transform.GetChild(0).name, Does.StartWith("Front effect"));
        }
        finally
        {
            UnityEngine.Object.Destroy(host);
            UnityEngine.Object.Destroy(backPrefab);
            UnityEngine.Object.Destroy(frontPrefab);
        }
        await UniTask.NextFrame();
    });

    [UnityTest]
    public IEnumerator SettingsPageAppliesAndPersistsControlsAudioAndLanguage() => UniTask.ToCoroutine(async () =>
    {
        const string prefix = "MathRun.Settings.";
        var oldMaster = PlayerPrefs.GetFloat(prefix + "Master", 1f);
        var oldMusic = PlayerPrefs.GetFloat(prefix + "Music", 1f);
        var oldEffects = PlayerPrefs.GetFloat(prefix + "Effects", 1f);
        var oldEnglish = PlayerPrefs.GetInt(prefix + "English", 0);
        var oldMuted = PlayerPrefs.GetInt(prefix + "MusicMuted", 0);
        var displayKeys = new[] { "Width", "Height", "Fullscreen" };
        var hadDisplay = new bool[displayKeys.Length];
        var oldDisplay = new int[displayKeys.Length];
        for (var i = 0; i < displayKeys.Length; i++)
        {
            hadDisplay[i] = PlayerPrefs.HasKey(prefix + displayKeys[i]);
            oldDisplay[i] = PlayerPrefs.GetInt(prefix + displayKeys[i], 0);
        }
        var bindingKeys = new[] { "Up", "Down", "Left", "Right", "Skill", "Dodge", "Interact" };
        var hadBinding = new bool[bindingKeys.Length];
        var oldBindings = new string[bindingKeys.Length];
        for (var i = 0; i < bindingKeys.Length; i++)
        {
            hadBinding[i] = PlayerPrefs.HasKey(prefix + "Key." + bindingKeys[i]);
            oldBindings[i] = PlayerPrefs.GetString(prefix + "Key." + bindingKeys[i], "");
        }
        var oldBackground = InputSystem.settings.backgroundBehavior;
        var oldEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var effectsObject = new GameObject("Settings effects");
        effectsObject.SetActive(false);
        var effects = effectsObject.AddComponent<AudioSource>();
        var effectsSettings = effectsObject.AddComponent<SettingsAudioSource>();
        var serializedEffects = new SerializedObject(effectsSettings);
        serializedEffects.FindProperty("channel").enumValueIndex = (int)SettingsAudioSource.Channel.Effects;
        serializedEffects.ApplyModifiedPropertiesWithoutUndo();
        effectsObject.SetActive(true);
        try
        {
            GameSettings.SetEnglish(false);
            GameSettings.SetMusicMuted(false);
            GameSettings.SetVolume("Master", 1);
            GameSettings.SetVolume("Music", 1);
            GameSettings.SetVolume("Effects", 1);
            GameSettings.ResetBindings();
            var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
            await cover.EnterAsync();
            var lobby = _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea");
            lobby.Find("Settings").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(SettingsPageContext))
                .Timeout(TimeSpan.FromSeconds(10));
            var safe = _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea");
            var content = safe.Find("Content");
            content.Find("MasterMinus").GetComponent<Button>().onClick.Invoke();
            Assert.That(GameSettings.MasterVolume, Is.EqualTo(.9f).Within(.001f));
            Assert.That(AudioListener.volume, Is.EqualTo(.9f).Within(.001f));
            content.Find("MusicMinus").GetComponent<Button>().onClick.Invoke();
            Assert.That(_ui.Navigator.CurrentPageType, Is.EqualTo(typeof(SettingsPageContext)));
            content.Find("EffectsMinus").GetComponent<Button>().onClick.Invoke();
            Assert.That(effects.volume, Is.EqualTo(.9f).Within(.001f));
            content.Find("RowValue3").GetComponent<Button>().onClick.Invoke();
            Assert.That(GameSettings.MusicMuted, Is.True);
            Assert.That(effects.mute, Is.False);
            Assert.That(lobby.Find("Music/Label").GetComponent<TextMeshProUGUI>().text, Does.Contain("关闭"));

            safe.Find("Tab1").GetComponent<Button>().onClick.Invoke();
            if (Screen.fullScreen) content.Find("RowValue0").GetComponent<Button>().onClick.Invoke();
            var resolutions = GameSettings.Resolutions(false);
            Assert.That(resolutions.Count, Is.GreaterThanOrEqualTo(10));
            Assert.That(content.Find("ResolutionNext"), Is.Not.Null);
            var seen = new System.Collections.Generic.HashSet<string>();
            for (var i = 0; i < resolutions.Count; i++)
            {
                content.Find("ResolutionNext").GetComponent<Button>().onClick.Invoke();
                seen.Add(content.Find("ResolutionValue").GetComponent<TextMeshProUGUI>().text);
            }
            Assert.That(seen.Count, Is.EqualTo(resolutions.Count));
            content.Find("ApplyDisplay").GetComponent<Button>().onClick.Invoke();
            Assert.That(content.Find("Confirm"), Is.Not.Null);
            content.Find("Revert").GetComponent<Button>().onClick.Invoke();
            Assert.That(content.Find("ApplyDisplay"), Is.Not.Null);
            content.Find("ApplyDisplay").GetComponent<Button>().onClick.Invoke();
            await UniTask.Delay(TimeSpan.FromSeconds(15.5), ignoreTimeScale: true);
            Assert.That(content.Find("ApplyDisplay"), Is.Not.Null, "Unconfirmed display changes must time out.");
            content.Find("ResolutionNext").GetComponent<Button>().onClick.Invoke();
            content.Find("ApplyDisplay").GetComponent<Button>().onClick.Invoke();
            content.Find("Confirm").GetComponent<Button>().onClick.Invoke();
            Assert.That(PlayerPrefs.GetInt(prefix + "Width"), Is.GreaterThan(0));
            Assert.That(PlayerPrefs.GetInt(prefix + "Height"), Is.GreaterThan(0));

            safe.Find("Tab2").GetComponent<Button>().onClick.Invoke();
            content.Find("Key0").GetComponent<Button>().onClick.Invoke();
            InputSystem.EnableDevice(keyboard);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
            await UniTask.WaitUntil(() => GameSettings.Binding(0) == "q").Timeout(TimeSpan.FromSeconds(5));
            Assert.That(PlayerPrefs.GetString(prefix + "Key.Up"), Is.EqualTo("q"));
            Assert.That(GameSettings.SetBinding(1, "q"), Is.False);
            Assert.That(GameSettings.SetBinding(1, "upArrow"), Is.False);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());

            safe.Find("Tab3").GetComponent<Button>().onClick.Invoke();
            content.Find("RowValue0").GetComponent<Button>().onClick.Invoke();
            Assert.That(GameSettings.English, Is.True);
            Assert.That(lobby.Find("Settings/Label").GetComponent<TextMeshProUGUI>().text, Is.EqualTo("Settings"));
            safe.Find("Back").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(MainMenuPageContext))
                .Timeout(TimeSpan.FromSeconds(10));
            Assert.That(GameSettings.MusicMuted, Is.True);
            Assert.That(lobby.parent.parent.GetComponent<AudioSource>().volume, Is.EqualTo(.9f).Within(.001f));
            Assert.That(PlayerPrefs.GetFloat(prefix + "Master"), Is.EqualTo(.9f).Within(.001f));
            lobby.Find("Settings").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(SettingsPageContext))
                .Timeout(TimeSpan.FromSeconds(10));
            Assert.That(_ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea/Content/MasterValue")
                .GetComponent<TextMeshProUGUI>().text, Is.EqualTo("90%"));
        }
        finally
        {
            UnityEngine.Object.Destroy(effectsObject);
            InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.backgroundBehavior = oldBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
            GameSettings.ResetBindings();
            for (var i = 0; i < bindingKeys.Length; i++)
                if (hadBinding[i]) PlayerPrefs.SetString(prefix + "Key." + bindingKeys[i], oldBindings[i]);
            for (var i = 0; i < displayKeys.Length; i++)
            {
                if (hadDisplay[i]) PlayerPrefs.SetInt(prefix + displayKeys[i], oldDisplay[i]);
                else PlayerPrefs.DeleteKey(prefix + displayKeys[i]);
            }
            GameSettings.SetVolume("Master", oldMaster);
            GameSettings.SetVolume("Music", oldMusic);
            GameSettings.SetVolume("Effects", oldEffects);
            GameSettings.SetEnglish(oldEnglish != 0);
            GameSettings.SetMusicMuted(oldMuted != 0);
        }
    });

    [UnityTest]
    public IEnumerator SettingsLabelsFitSafeAreaAcrossLanguagesAndDisplays() => UniTask.ToCoroutine(async () =>
    {
        var oldEnglish = GameSettings.English;
        try
        {
            var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
            await cover.EnterAsync();
            _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea/Settings").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(SettingsPageContext))
                .Timeout(TimeSpan.FromSeconds(10));
            var page = _ui.Navigator.CurrentPage;
            var safe = page.ViewObject.transform.Find("Background/SafeArea");
            var canvas = _ui.RootRuntime.Root.GetComponent<Canvas>();
            var root = (RectTransform)canvas.transform;
            canvas.GetComponent<CanvasScaler>().enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            _ui.RootRuntime.ScreenLayout.enabled = false;
            foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(3440, 1440) })
            {
                var scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
                root.sizeDelta = size / scale;
                _ui.RootRuntime.ScreenLayout.Apply(new UIScreenFrame(size, new Rect(50, 30, size.x - 100, size.y - 60)),
                    new Rect(0, 0, 1, 1));
                foreach (var english in new[] { false, true })
                {
                    GameSettings.SetEnglish(english);
                    for (var tab = 0; tab < 4; tab++)
                    {
                        safe.Find("Tab" + tab).GetComponent<Button>().onClick.Invoke();
                        await UniTask.NextFrame();
                        Canvas.ForceUpdateCanvases();
                        var bounds = BoundsIn((RectTransform)safe, (RectTransform)page.ViewObject.transform);
                        foreach (var label in page.ViewObject.GetComponentsInChildren<TextMeshProUGUI>())
                        {
                            var rect = BoundsIn((RectTransform)label.transform, (RectTransform)page.ViewObject.transform);
                            Assert.That(rect.xMin, Is.GreaterThanOrEqualTo(bounds.xMin - .1f), label.name);
                            Assert.That(rect.xMax, Is.LessThanOrEqualTo(bounds.xMax + .1f), label.name);
                            Assert.That(rect.yMin, Is.GreaterThanOrEqualTo(bounds.yMin - .1f), label.name);
                            Assert.That(rect.yMax, Is.LessThanOrEqualTo(bounds.yMax + .1f), label.name);
                            label.ForceMeshUpdate();
                            Assert.That(label.isTextOverflowing, Is.False, size + ": " + label.text);
                        }
                    }
                }
            }
        }
        finally { GameSettings.SetEnglish(oldEnglish); }
    });

    [UnityTest]
    public IEnumerator LevelRandomSpawnsRespectDistanceAndAvoidObstaclesAcrossSeeds() => UniTask.ToCoroutine(async () =>
    {
        var oldRandom = UnityEngine.Random.state;
        var definition = (await LevelCatalog.LoadAsync(CancellationToken.None)).Get(1);
        var reference = Resources.Load<LevelArenaReference>(definition.ArenaResource);
        Assert.That(reference, Is.Not.Null);
        Assert.That(reference.arena, Is.Not.Null);
        try
        {
            for (var seed = 0; seed < 20; seed++)
            {
                UnityEngine.Random.InitState(seed);
                var arena = UnityEngine.Object.Instantiate(reference.arena);
                try
                {
                    var map = arena.GetComponent<GrayboxFloorMap>();
                    var combat = arena.GetComponent<GrayboxCombat>();
                    combat.ConfigureLevel(definition);
                    var data = new SerializedObject(combat);
                    var spawns = data.FindProperty("enemySpawns");
                    Assert.That(spawns.arraySize, Is.EqualTo(20));
                    var points = new System.Collections.Generic.List<Vector2>();
                    for (var i = 0; i < spawns.arraySize; i++)
                    {
                        var point = spawns.GetArrayElementAtIndex(i).FindPropertyRelative("position").vector2Value;
                        Assert.That(point.magnitude, Is.GreaterThanOrEqualTo(500f * 12f / 1080f - .0001f), "seed " + seed);
                        Assert.That(map.IsNavigationPositionClear(0, point, .35f), Is.True, "seed " + seed);
                        foreach (var other in points) Assert.That(Vector2.Distance(point, other), Is.GreaterThanOrEqualTo(.7f));
                        points.Add(point);
                    }
                }
                finally { arena.SetActive(false); UnityEngine.Object.Destroy(arena); }
                await UniTask.NextFrame();
            }
        }
        finally { UnityEngine.Random.state = oldRandom; }
    });

    [UnityTest]
    public IEnumerator FirstLevelSpawnsAndVictoryRetryAndHazardFailureWork() => UniTask.ToCoroutine(async () =>
    {
        var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        await cover.EnterAsync();
        _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea/Start").GetComponent<Button>().onClick.Invoke();
        await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(LevelPageContext))
            .Timeout(TimeSpan.FromSeconds(10));
        var page = _ui.Navigator.CurrentPage;
        var safe = page.ViewObject.transform.Find("SafeArea");
        GrayboxCombat combat = null;
        await UniTask.WaitUntil(() =>
        {
            combat = UnityEngine.Object.FindObjectOfType<GrayboxCombat>();
            return combat && combat.LivingEnemies == 20;
        }).Timeout(TimeSpan.FromSeconds(10));
        Assert.That(combat.PlayerHealth, Is.EqualTo(10));
        var enemies = combat.transform.GetComponentsInChildren<SpriteRenderer>();
        var count = 0;
        foreach (var enemy in enemies)
        {
            if (enemy.name != "Enemy") continue;
            count++;
            Assert.That(((Vector2)enemy.transform.position).magnitude, Is.GreaterThanOrEqualTo(500f * 12f / 1080f - .05f));
            Assert.That(enemy.GetComponent<CircleCollider2D>(), Is.Not.Null);
        }
        Assert.That(count, Is.EqualTo(20));
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(GrayboxCombat).GetField("enemySpeed", flags).SetValue(combat, 0f);
        typeof(GrayboxCombat).GetField("fireInterval", flags).SetValue(combat, .03f);
        var array = (Array)typeof(GrayboxCombat).GetField("_enemies", flags).GetValue(combat);
        var position = array.GetType().GetElementType().GetField("position");
        for (var i = 0; i < array.Length; i++)
        {
            var enemy = array.GetValue(i);
            position.SetValue(enemy, new Vector2(-1.6f, 0));
            array.SetValue(enemy, i);
        }
        await UniTask.WaitUntil(() => safe.Find("Result").gameObject.activeSelf).Timeout(TimeSpan.FromSeconds(15));
        Assert.That(combat.LivingEnemies, Is.Zero);
        Assert.That(safe.Find("Result/Title").GetComponent<TextMeshProUGUI>().text, Is.EqualTo(GameSettings.Text("关卡成功", "Victory")));
        Assert.That(combat.GetComponentInChildren<PlayerMotor2D>().enabled, Is.False);
        safe.Find("Result/Retry").GetComponent<Button>().onClick.Invoke();
        await UniTask.WaitUntil(() => safe.Find("Result").gameObject.activeSelf == false &&
            UnityEngine.Object.FindObjectOfType<GrayboxCombat>() &&
            UnityEngine.Object.FindObjectOfType<GrayboxCombat>().LivingEnemies == 20).Timeout(TimeSpan.FromSeconds(10));
        var map = UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>();
        map.KillPlayer(GrayboxDeathCause.Cliff);
        Assert.That(safe.Find("Result").gameObject.activeSelf, Is.True);
        Assert.That(safe.Find("Result/Title").GetComponent<TextMeshProUGUI>().text, Is.EqualTo(GameSettings.Text("挑战失败", "Defeat")));
        safe.Find("Result/Lobby").GetComponent<Button>().onClick.Invoke();
        await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(MainMenuPageContext))
            .Timeout(TimeSpan.FromSeconds(10));
        await UniTask.NextFrame();
        Assert.That(UnityEngine.Object.FindObjectOfType<GrayboxCombat>(), Is.Null);
    });

    [UnityTest]
    public IEnumerator LevelEnemiesAttackWithoutOverlapAndDefeatPlayerAtConfiguredCooldown() => UniTask.ToCoroutine(async () =>
    {
        var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        await cover.EnterAsync();
        _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea/Start").GetComponent<Button>().onClick.Invoke();
        await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(LevelPageContext))
            .Timeout(TimeSpan.FromSeconds(10));
        var safe = _ui.Navigator.CurrentPage.ViewObject.transform.Find("SafeArea");
        GrayboxCombat combat = null;
        await UniTask.WaitUntil(() => { combat = UnityEngine.Object.FindObjectOfType<GrayboxCombat>(); return combat && combat.LivingEnemies == 20; })
            .Timeout(TimeSpan.FromSeconds(10));
        var player = combat.GetComponentInChildren<PlayerMotor2D>();
        player.GetComponent<PlayerInput2D>().enabled = false;
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(GrayboxCombat).GetField("_cooldown", flags).SetValue(combat, 1000f);
        typeof(GrayboxCombat).GetField("enemySpeed", flags).SetValue(combat, 2f);
        var array = (Array)typeof(GrayboxCombat).GetField("_enemies", flags).GetValue(combat);
        var type = array.GetType().GetElementType();
        for (var i = 0; i < array.Length; i++)
        {
            var enemy = array.GetValue(i);
            if (i == 0) type.GetField("position").SetValue(enemy, new Vector2(-2, 0));
            else
            {
                type.GetField("alive").SetValue(enemy, false);
                ((SpriteRenderer)type.GetField("view").GetValue(enemy)).enabled = false;
                ((CircleCollider2D)type.GetField("collider").GetValue(enemy)).enabled = false;
            }
            array.SetValue(enemy, i);
        }
        var times = new System.Collections.Generic.List<float>();
        combat.EnemyAttacked += _ => times.Add(Time.fixedTime);
        var tracked = ((SpriteRenderer)type.GetField("view").GetValue(array.GetValue(0))).transform;
        typeof(GrayboxCombat).GetField("enemySpeed", flags).SetValue(combat, 0f);
        await UniTask.Delay(TimeSpan.FromSeconds(.1));
        player.SetMoveInput(Vector2.left);
        var moveUntil = Time.realtimeSinceStartup + .6f;
        await UniTask.WaitUntil(() =>
        {
            Assert.That(Vector2.Distance(tracked.position, player.transform.position), Is.GreaterThanOrEqualTo(.84f));
            return Time.realtimeSinceStartup >= moveUntil;
        });
        player.SetMoveInput(Vector2.zero);
        typeof(GrayboxCombat).GetField("enemySpeed", flags).SetValue(combat, 2f);
        var deadline = Time.realtimeSinceStartup + 10f;
        await UniTask.WaitUntil(() =>
        {
            Assert.That(Vector2.Distance(tracked.position, player.transform.position), Is.GreaterThanOrEqualTo(.84f));
            if (Time.realtimeSinceStartup > deadline) Assert.Fail("Enemy did not defeat the player.");
            return safe.Find("Result").gameObject.activeSelf;
        });
        Assert.That(times.Count, Is.EqualTo(10));
        for (var i = 1; i < times.Count; i++)
            Assert.That(times[i] - times[i - 1], Is.GreaterThanOrEqualTo(.499f));
        Assert.That(combat.PlayerHealth, Is.Zero);
        Assert.That(safe.Find("Result/Title").GetComponent<TextMeshProUGUI>().text,
            Is.EqualTo(GameSettings.Text("挑战失败", "Defeat")));
    });

    [UnityTest]
    public IEnumerator LevelNearbyEnemiesHaveIndependentAttackCooldowns() => UniTask.ToCoroutine(async () =>
    {
        var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        await cover.EnterAsync();
        _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea/Start").GetComponent<Button>().onClick.Invoke();
        await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(LevelPageContext))
            .Timeout(TimeSpan.FromSeconds(10));
        GrayboxCombat combat = null;
        await UniTask.WaitUntil(() => { combat = UnityEngine.Object.FindObjectOfType<GrayboxCombat>(); return combat && combat.LivingEnemies == 20; })
            .Timeout(TimeSpan.FromSeconds(10));
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(GrayboxCombat).GetField("_cooldown", flags).SetValue(combat, 1000f);
        typeof(GrayboxCombat).GetField("enemySpeed", flags).SetValue(combat, 0f);
        var array = (Array)typeof(GrayboxCombat).GetField("_enemies", flags).GetValue(combat);
        var type = array.GetType().GetElementType();
        for (var i = 0; i < array.Length; i++)
        {
            var enemy = array.GetValue(i);
            if (i < 2) type.GetField("position").SetValue(enemy, new Vector2(i == 0 ? -1 : 1, 0));
            else
            {
                type.GetField("alive").SetValue(enemy, false);
                ((SpriteRenderer)type.GetField("view").GetValue(enemy)).enabled = false;
                ((CircleCollider2D)type.GetField("collider").GetValue(enemy)).enabled = false;
            }
            array.SetValue(enemy, i);
        }
        await UniTask.WaitUntil(() => combat.PlayerHealth < 10).Timeout(TimeSpan.FromSeconds(5));
        Assert.That(combat.PlayerHealth, Is.EqualTo(8), "Both enemies should attack without a shared cooldown.");
        await UniTask.Delay(TimeSpan.FromSeconds(.2));
        Assert.That(combat.PlayerHealth, Is.EqualTo(8));
        await UniTask.WaitUntil(() => combat.PlayerHealth < 8).Timeout(TimeSpan.FromSeconds(2));
        Assert.That(combat.PlayerHealth, Is.EqualTo(6));
    });

    [UnityTest]
    public IEnumerator LevelResultFitsSafeAreaAndFocusesRetry() => UniTask.ToCoroutine(async () =>
    {
        var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        await cover.EnterAsync();
        _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea/Start").GetComponent<Button>().onClick.Invoke();
        await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(LevelPageContext))
            .Timeout(TimeSpan.FromSeconds(10));
        var page = _ui.Navigator.CurrentPage;
        var safe = page.ViewObject.transform.Find("SafeArea");
        GrayboxCombat combat = null;
        await UniTask.WaitUntil(() => { combat = UnityEngine.Object.FindObjectOfType<GrayboxCombat>(); return combat && combat.LivingEnemies == 20; })
            .Timeout(TimeSpan.FromSeconds(10));
        combat.GetComponent<GrayboxFloorMap>().KillPlayer(GrayboxDeathCause.River);
        Assert.That(_ui.RootRuntime.EventSystem.currentSelectedGameObject, Is.SameAs(safe.Find("Result/Retry").gameObject));
        var canvas = _ui.RootRuntime.Root.GetComponent<Canvas>();
        var root = (RectTransform)canvas.transform;
        canvas.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        _ui.RootRuntime.ScreenLayout.enabled = false;
        foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(3440, 1440) })
        {
            var scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
            root.sizeDelta = size / scale;
            _ui.RootRuntime.ScreenLayout.Apply(new UIScreenFrame(size, new Rect(50, 30, size.x - 100, size.y - 60)),
                new Rect(0, 0, 1, 1));
            await UniTask.NextFrame();
            Canvas.ForceUpdateCanvases();
            var bounds = BoundsIn((RectTransform)safe, (RectTransform)page.ViewObject.transform);
            foreach (var label in page.ViewObject.GetComponentsInChildren<TextMeshProUGUI>())
            {
                var rect = BoundsIn((RectTransform)label.transform, (RectTransform)page.ViewObject.transform);
                Assert.That(rect.xMin, Is.GreaterThanOrEqualTo(bounds.xMin - .1f));
                Assert.That(rect.xMax, Is.LessThanOrEqualTo(bounds.xMax + .1f));
                Assert.That(rect.yMin, Is.GreaterThanOrEqualTo(bounds.yMin - .1f));
                Assert.That(rect.yMax, Is.LessThanOrEqualTo(bounds.yMax + .1f));
                label.ForceMeshUpdate();
                Assert.That(label.isTextOverflowing, Is.False, size + ": " + label.text);
            }
        }
    });

    [UnityTest]
    public IEnumerator LobbyShowsConfiguredCharacterMusicAndSafeLayout() => UniTask.ToCoroutine(async () =>
    {
        var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        await cover.EnterAsync();
        var page = _ui.Navigator.CurrentPage;
        var safe = page.ViewObject.transform.Find("Background/SafeArea");
        var open = safe.Find("Functions/CharacterChange").GetComponent<Button>();
        await UniTask.WaitUntil(() => open.interactable).Timeout(TimeSpan.FromSeconds(10));
        var character = safe.Find("CharacterStage/Character").GetComponent<CharacterShapeGraphic>();
        var characterName = safe.Find("CharacterName").GetComponent<TextMeshProUGUI>();
        var catalog = await CharacterCatalog.LoadAsync(CancellationToken.None);
        var selected = catalog.Get(CharacterSelectionPageContext.SelectedCharacterId, 1);
        Assert.That(character.Shape, Is.EqualTo(selected.Shape));
        Assert.That(characterName.text, Is.EqualTo(selected.LobbyName));
        var stage = safe.Find("CharacterStage");
        Assert.That(stage.Find("EffectsBehind").GetSiblingIndex(), Is.LessThan(character.transform.GetSiblingIndex()));
        Assert.That(stage.Find("EffectsFront").GetSiblingIndex(), Is.GreaterThan(character.transform.GetSiblingIndex()));
        Assert.That(safe.Find("Settings").GetComponent<Button>().interactable, Is.True);
        Assert.That(safe.Find("Functions/Skills").GetComponent<Button>().interactable, Is.False);
        var music = safe.Find("Music").GetComponent<Button>();
        var musicSource = page.ViewObject.GetComponent<AudioSource>();
        var effects = new GameObject("Sound effect").AddComponent<AudioSource>();
        try
        {
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)music.transform;
            var pointer = new PointerEventData(_ui.RootRuntime.EventSystem)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            _ui.RootRuntime.EventSystem.RaycastAll(pointer, hits);
            Assert.That(hits, Is.Not.Empty);
            var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
            Assert.That(target, Is.SameAs(music.gameObject));
            var initial = musicSource.mute;
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
            Assert.That(musicSource.mute, Is.Not.EqualTo(initial));
            Assert.That(effects.mute, Is.False, "Music must not mute sound effects.");
            Assert.That(music.GetComponentInChildren<TextMeshProUGUI>().text,
                Does.Contain(musicSource.mute ? "关闭" : "开启"));
            music.onClick.Invoke();
            Assert.That(musicSource.mute, Is.EqualTo(initial));
        }
        finally { UnityEngine.Object.Destroy(effects.gameObject); }
        var canvas = _ui.RootRuntime.Root.GetComponent<Canvas>();
        var root = (RectTransform)canvas.transform;
        canvas.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        _ui.RootRuntime.ScreenLayout.enabled = false;
        foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1440, 1080), new Vector2(3440, 1440) })
        {
            var scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
            root.sizeDelta = size / scale;
            _ui.RootRuntime.ScreenLayout.Apply(new UIScreenFrame(size, new Rect(50, 30, size.x - 100, size.y - 60)),
                new Rect(0, 0, 1, 1));
            await UniTask.NextFrame();
            Canvas.ForceUpdateCanvases();
            var safeBounds = BoundsIn((RectTransform)safe, (RectTransform)page.ViewObject.transform);
            foreach (var label in page.ViewObject.GetComponentsInChildren<TextMeshProUGUI>())
            {
                var bounds = BoundsIn((RectTransform)label.transform, (RectTransform)page.ViewObject.transform);
                Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(safeBounds.xMin - .1f));
                Assert.That(bounds.xMax, Is.LessThanOrEqualTo(safeBounds.xMax + .1f));
                Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(safeBounds.yMin - .1f));
                Assert.That(bounds.yMax, Is.LessThanOrEqualTo(safeBounds.yMax + .1f));
                label.ForceMeshUpdate();
                Assert.That(label.isTextOverflowing, Is.False, size + ": " + label.text);
            }
        }
    });

    [UnityTest]
    public IEnumerator OverlayCanvasActuallyUsesExpandAtCurrentScreenSize() => UniTask.ToCoroutine(async () =>
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        await UniTask.NextFrame();
        Canvas.ForceUpdateCanvases();
        var root = _ui.RootRuntime.Root.GetComponent<RectTransform>();
        var scale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
        Assert.That(root.rect.width, Is.EqualTo(Screen.width / scale).Within(1));
        Assert.That(root.rect.height, Is.EqualTo(Screen.height / scale).Within(1));
        Assert.That(((RectTransform)page.ViewObject.transform).rect.size, Is.EqualTo(root.rect.size));
    });

    [UnityTest]
    public IEnumerator ActualRectsCoverViewportAndKeepButtonInsideSafeAreaAcrossDevices() =>
        UniTask.ToCoroutine(VerifyDeviceLayoutsAsync);

    [UnityTest]
    public IEnumerator RealArtworkUsesSameSafeLayoutAndEntersExistingMainMenu() => UniTask.ToCoroutine(async () =>
    {
        _loader.UseRealCover = true;
        await VerifyDeviceLayoutsAsync();
        var page = (LoginCoverPageContext)_ui.Navigator.CurrentPage;
        var view = page.ViewObject.GetComponent<LoginCoverView>();
        Assert.That(view.Background.sprite.name, Is.EqualTo("Background_01"));
        Assert.That(((Image)view.StartButton.targetGraphic).sprite.name, Is.EqualTo("Btn_IconButton_Circle_359"));
        Assert.That(_ui.RootRuntime.EventSystem.currentSelectedGameObject, Is.SameAs(view.StartButton.gameObject));
        await page.EnterAsync();
        Assert.That(_ui.Navigator.CurrentPageType, Is.EqualTo(typeof(MainMenuPageContext)));
        Assert.That(_ui.Navigator.Count, Is.EqualTo(1));
        Assert.That(await _ui.Navigator.BackAsync(), Is.False);
    });

    private async UniTask VerifyDeviceLayoutsAsync()
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        var view = page.ViewObject.GetComponent<LoginCoverView>();
        var canvas = _ui.RootRuntime.Root.GetComponent<Canvas>();
        var root = (RectTransform)canvas.transform;
        canvas.GetComponent<CanvasScaler>().enabled = false;
        canvas.renderMode = RenderMode.WorldSpace;
        _ui.RootRuntime.ScreenLayout.enabled = false;
        var sizes = new[]
        {
            new Vector2(1920, 1080), new Vector2(1280, 720), new Vector2(2560, 1440),
            new Vector2(1920, 1200), new Vector2(1440, 1080), new Vector2(2340, 1080),
            new Vector2(2400, 1080), new Vector2(2560, 1080), new Vector2(3440, 1440),
            new Vector2(720, 1280)
        };
        foreach (var size in sizes)
        {
            var scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
            root.sizeDelta = size / scale;
            var safe = new Rect(110, 40, size.x - 150, size.y - 80);
            _ui.RootRuntime.ScreenLayout.Apply(new UIScreenFrame(size, safe), new Rect(0, 0, 1, 1));
            await UniTask.NextFrame();
            Canvas.ForceUpdateCanvases();
            var background = BoundsIn(view.Background.rectTransform, root);
            Assert.That(background.xMin, Is.LessThanOrEqualTo(root.rect.xMin + .1f), size.ToString());
            Assert.That(background.yMin, Is.LessThanOrEqualTo(root.rect.yMin + .1f), size.ToString());
            Assert.That(background.xMax, Is.GreaterThanOrEqualTo(root.rect.xMax - .1f), size.ToString());
            Assert.That(background.yMax, Is.GreaterThanOrEqualTo(root.rect.yMax - .1f), size.ToString());
            var aspect = view.Background.sprite.rect.width / view.Background.sprite.rect.height;
            Assert.That(background.width / background.height, Is.EqualTo(aspect).Within(.001f));
            var content = (RectTransform)view.SafeArea.transform;
            var button = BoundsIn((RectTransform)view.StartButton.transform, content);
            Assert.That(button.xMin, Is.GreaterThanOrEqualTo(content.rect.xMin - .1f));
            Assert.That(button.yMin, Is.GreaterThanOrEqualTo(content.rect.yMin - .1f));
            Assert.That(button.xMax, Is.LessThanOrEqualTo(content.rect.xMax + .1f));
            Assert.That(button.yMax, Is.LessThanOrEqualTo(content.rect.yMax + .1f));
            Assert.That(button.width, Is.EqualTo(button.height).Within(.01f));
            Assert.That(button.center.x, Is.EqualTo(content.rect.center.x).Within(.1f));
            Assert.That(button.center.y, Is.EqualTo(content.rect.yMin + content.rect.height * .18f).Within(.1f));
            view.StartLabel.ForceMeshUpdate();
            Assert.That(view.StartLabel.isTextOverflowing, Is.False);
            Assert.That(view.StartLabel.textInfo.characterCount, Is.EqualTo(2));
            for (var i = 0; i < view.StartLabel.textInfo.characterCount; ++i)
            {
                var character = view.StartLabel.textInfo.characterInfo[i];
                Assert.That(character.isVisible, Is.True);
                Assert.That(character.textElement.glyph.index, Is.Not.Zero);
                Assert.That(view.StartLabel.font.HasCharacter(character.character, true, true), Is.True);
            }
            var expected = _ui.RootRuntime.ScreenLayout.SafeRectIn((RectTransform)page.ViewObject.transform);
            var actual = BoundsIn(content, (RectTransform)page.ViewObject.transform);
            Assert.That(actual.xMin, Is.EqualTo(expected.xMin).Within(.1f));
            Assert.That(actual.yMin, Is.EqualTo(expected.yMin).Within(.1f));
            Assert.That(actual.width, Is.EqualTo(expected.width).Within(.1f));
            Assert.That(actual.height, Is.EqualTo(expected.height).Within(.1f));
        }
    }

    [UnityTest]
    public IEnumerator FocusHasVisibleShapeAndSubmitReplacesCoverWithoutBackEntry() => UniTask.ToCoroutine(async () =>
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        var view = page.ViewObject.GetComponent<LoginCoverView>();
        var events = _ui.RootRuntime.EventSystem;
        Assert.That(events.currentSelectedGameObject, Is.SameAs(view.StartButton.gameObject));
        Assert.That(view.StartButton.FocusIndicator.activeSelf, Is.True);
        events.SetSelectedGameObject(null);
        Assert.That(view.StartButton.FocusIndicator.activeSelf, Is.False);
        events.SetSelectedGameObject(view.StartButton.gameObject);
        ExecuteEvents.Execute(view.StartButton.gameObject, new BaseEventData(events), ExecuteEvents.submitHandler);
        await UniTask.WaitUntil(() => _ui.Navigator.CurrentPage is MainMenuPageContext)
            .Timeout(TimeSpan.FromSeconds(10));
        Assert.That(_ui.Navigator.Count, Is.EqualTo(1));
        Assert.That(await _ui.Navigator.BackAsync(), Is.False);
        Assert.That(_ui.IsOpen<LoginCoverPageContext>(), Is.False);
        Assert.That(page.State, Is.EqualTo(UIContextState.Released));
    });

    [UnityTest]
    public IEnumerator RepeatedPointerClicksAndDirectRequestsShareOneNavigation() => UniTask.ToCoroutine(async () =>
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        var button = page.ViewObject.GetComponent<LoginCoverView>().StartButton;
        _loader.MainGate = new UniTaskCompletionSource();
        var pointer = new PointerEventData(_ui.RootRuntime.EventSystem) { button = PointerEventData.InputButton.Left };
        button.OnPointerClick(pointer);
        button.OnPointerClick(pointer);
        await page.EnterAsync();
        await UniTask.WaitUntil(() => _loader.MainLoads > 0).Timeout(TimeSpan.FromSeconds(10));
        Assert.That(page.IsEntering, Is.True);
        Assert.That(button.interactable, Is.False);
        Assert.That(_loader.MainLoads, Is.EqualTo(1));
        _loader.MainGate.TrySetResult();
        await UniTask.WaitUntil(() => !page.IsEntering).Timeout(TimeSpan.FromSeconds(10));
        Assert.That(_ui.Navigator.CurrentPageType, Is.EqualTo(typeof(MainMenuPageContext)));
        Assert.That(_loader.MainLoads, Is.EqualTo(1));
    });

    [UnityTest]
    public IEnumerator FailedLoadKeepsCoverAndAllowsRetry() => UniTask.ToCoroutine(async () =>
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        var view = page.ViewObject.GetComponent<LoginCoverView>();
        _loader.FailNextMain = true;
        Exception failure = null;
        try { await page.EnterAsync(); }
        catch (Exception error) { failure = error; }
        Assert.That(failure, Is.Not.Null);
        StringAssert.Contains("Directed main-menu load failure", failure.ToString());
        Assert.That(_ui.Navigator.CurrentPage, Is.SameAs(page));
        Assert.That(page.IsVisible, Is.True);
        Assert.That(page.IsEntering, Is.False);
        Assert.That(view.StartButton.interactable, Is.True);
        Assert.That(_ui.RootRuntime.EventSystem.currentSelectedGameObject, Is.SameAs(view.StartButton.gameObject));
        await page.EnterAsync();
        Assert.That(_ui.Navigator.CurrentPageType, Is.EqualTo(typeof(MainMenuPageContext)));
    });

    [UnityTest]
    public IEnumerator CallerCancellationRestoresButtonAndDoesNotAdvance() => UniTask.ToCoroutine(async () =>
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        var view = page.ViewObject.GetComponent<LoginCoverView>();
        _loader.MainGate = new UniTaskCompletionSource();
        using var cancellation = new CancellationTokenSource();
        var entering = page.EnterAsync(cancellation.Token).AsTask();
        await UniTask.WaitUntil(() => _loader.MainLoads > 0).Timeout(TimeSpan.FromSeconds(10));
        cancellation.Cancel();
        var canceled = false;
        try { await entering; }
        catch (OperationCanceledException) { canceled = true; }
        Assert.That(canceled, Is.True);
        Assert.That(_ui.Navigator.CurrentPage, Is.SameAs(page));
        Assert.That(page.IsEntering, Is.False);
        Assert.That(view.StartButton.interactable, Is.True);
        Assert.That(_ui.RootRuntime.EventSystem.currentSelectedGameObject, Is.SameAs(view.StartButton.gameObject));
        _loader.MainGate.TrySetResult();
        await page.EnterAsync();
        Assert.That(_ui.Navigator.CurrentPageType, Is.EqualTo(typeof(MainMenuPageContext)));
    });

    [UnityTest]
    public IEnumerator ExternalCloseCancelsPendingEntryAndReleasesDisplayBinding() => UniTask.ToCoroutine(async () =>
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        var view = page.ViewObject.GetComponent<LoginCoverView>();
        var safe = (RectTransform)view.SafeArea.transform;
        var restored = false;
        page.StateChanged += (previous, current) =>
        {
            if (current == UIContextState.Hidden)
            {
                restored = safe.anchorMin == Vector2.zero && safe.anchorMax == Vector2.one;
            }
        };
        _loader.MainGate = new UniTaskCompletionSource();
        var entering = page.EnterAsync().AsTask();
        await UniTask.WaitUntil(() => _loader.MainLoads > 0).Timeout(TimeSpan.FromSeconds(10));
        await _ui.CloseAsync(page);
        var canceled = false;
        try { await entering; }
        catch (OperationCanceledException) { canceled = true; }
        Assert.That(canceled, Is.True);
        Assert.That(page.State, Is.EqualTo(UIContextState.Released));
        Assert.That(_ui.IsOpen<MainMenuPageContext>(), Is.False);
        Assert.That(restored, Is.True, "Display binding must restore the original anchors before releasing the view.");
        _loader.MainGate.TrySetResult();
        await UniTask.NextFrame();
        Assert.That(_ui.IsOpen<MainMenuPageContext>(), Is.False);
    });

    [UnityTest]
    public IEnumerator ShutdownCancelsInFlightEntryWithoutLeavingRootOrEventSystem() => UniTask.ToCoroutine(async () =>
    {
        var page = await _ui.Navigator.PushAsync<LoginCoverPageContext>();
        _loader.MainGate = new UniTaskCompletionSource();
        var entering = page.EnterAsync().AsTask();
        await UniTask.WaitUntil(() => _loader.MainLoads > 0).Timeout(TimeSpan.FromSeconds(10));
        await _ui.ShutdownAsync();
        var canceled = false;
        try { await entering; }
        catch (OperationCanceledException) { canceled = true; }
        Assert.That(canceled, Is.True);
        await UniTask.NextFrame();
        Assert.That(UIRoot.Active, Is.Null);
        Assert.That(EventSystem.current, Is.Null);
    });

    private static Rect BoundsIn(RectTransform rect, RectTransform parent)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        var min = parent.InverseTransformPoint(corners[0]);
        var max = parent.InverseTransformPoint(corners[2]);
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private sealed class CoverLoader : IResourceLoader
    {
        private readonly GameObject _cover;
        public int MainLoads;
        public bool FailNextMain;
        public UniTaskCompletionSource MainGate;
        public bool UseRealCover;
        public CoverLoader(GameObject cover) { _cover = cover; }

        public async UniTask<GameObject> LoadPrefabAsync(string key, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (key == GameBootstrap.LoginCoverPrefabKey)
            {
                if (!UseRealCover) return _cover;
                var cover = Resources.Load<GameObject>(key);
                if (!cover) throw new InvalidOperationException("Real LoginCoverPage prefab is missing.");
                return cover;
            }
            if (key == GameBootstrap.CharacterSelectionPrefabKey || key == GameBootstrap.SettingsPrefabKey)
                return Resources.Load<GameObject>(key);
            if (key != GameBootstrap.MainMenuPrefabKey) throw new InvalidOperationException("Unexpected test key: " + key);
            ++MainLoads;
            if (MainGate != null) await MainGate.Task.AttachExternalCancellation(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (FailNextMain)
            {
                FailNextMain = false;
                throw new IOException("Directed main-menu load failure");
            }
            var prefab = Resources.Load<GameObject>(key);
            if (!prefab) throw new InvalidOperationException("Lobby prefab is missing.");
            return prefab;
        }

        public void Release(string key, GameObject instance)
        {
            if (instance) UnityEngine.Object.Destroy(instance);
        }
    }
}
