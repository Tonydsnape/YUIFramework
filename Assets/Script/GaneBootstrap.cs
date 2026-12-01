using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using YUIFramework;

public sealed class GameBootstrap : MonoBehaviour
{
    public const string LoginCoverPrefabKey = "UI/Pages/LoginCoverPage";
    public const string MainMenuPrefabKey = "UI/Pages/Home/MathRunLobby";
    public const string CharacterSelectionPrefabKey = "UI/Pages/CharacterSelection";
    public const string SettingsPrefabKey = "UI/Pages/Settings";
    private UIManager _ui;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        StartAsync(destroyCancellationToken).Forget(Debug.LogException);
    }

    public static UIRootRuntimeOptions CreateRootOptions()
    {
        return new UIRootRuntimeOptions
        {
            ScalePolicy = new UIScalePolicy(
                new Vector2(1920, 1080), CanvasScaler.ScreenMatchMode.Expand)
        };
    }

    private async UniTask StartAsync(CancellationToken cancellationToken)
    {
        _ui = new UIManager();
        UIRootRuntime root = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            root = UIRootRuntime.CreateOwned(CreateRootOptions());
            await _ui.InitializeAsync(new ResourcesLoader(), root, cancellationToken: cancellationToken);
            RegisterAllUI(_ui);
            var cover = await _ui.Navigator.PushAsync<LoginCoverPageContext>(cancellationToken: cancellationToken);
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-mathrun-character-smoke") >= 0)
                await CharacterSmokeAsync(cover, cancellationToken);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-mathrun-settings-smoke") >= 0)
                await SettingsSmokeAsync(cover, cancellationToken);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-mathrun-level-smoke") >= 0)
                await LevelSmokeAsync(cover, cancellationToken);
#endif
            await UniTask.WaitUntilCanceled(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            if (_ui.IsInitialized) await _ui.ShutdownAsync();
            else root?.Dispose();
        }
    }

#if DEVELOPMENT_BUILD && !UNITY_EDITOR
    private async UniTask LevelSmokeAsync(LoginCoverPageContext cover, CancellationToken token)
    {
        try
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            await cover.EnterAsync(token);
            var lobby = _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea");
            lobby.Find("Start").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(LevelPageContext), cancellationToken: token)
                .Timeout(TimeSpan.FromSeconds(10));
            var safe = _ui.Navigator.CurrentPage.ViewObject.transform.Find("SafeArea");
            MathRun.Gameplay.GrayboxCombat combat = null;
            await UniTask.WaitUntil(() =>
            {
                combat = UnityEngine.Object.FindObjectOfType<MathRun.Gameplay.GrayboxCombat>();
                return combat && combat.LivingEnemies == 20;
            }, cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            if (combat.PlayerHealth != 10) throw new InvalidOperationException("First-level health is incorrect.");
            var screenshot = Environment.GetEnvironmentVariable("MATH_RUN_LEVEL_SCREENSHOT");
            if (!string.IsNullOrEmpty(screenshot))
            {
                if (!System.IO.Path.IsPathRooted(screenshot) || System.IO.File.Exists(screenshot))
                    throw new InvalidOperationException("Level screenshot must be a new absolute file path.");
                await UniTask.NextFrame(token);
                ScreenCapture.CaptureScreenshot(screenshot);
                await UniTask.WaitUntil(() => System.IO.File.Exists(screenshot), cancellationToken: token)
                    .Timeout(TimeSpan.FromSeconds(10));
            }
            var frames = new System.Collections.Generic.List<float>();
            var combatTimes = new System.Collections.Generic.List<double>();
            using var recorder = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts,
                "MathRun.CrowdCombat", 1, Unity.Profiling.ProfilerRecorderOptions.Default |
                Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame);
            var initialEnemies = combat.LivingEnemies;
            var started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 3f && combat && !combat.GetComponent<MathRun.Gameplay.GrayboxFloorMap>().IsDead)
            {
                await UniTask.NextFrame(token);
                frames.Add(Time.unscaledDeltaTime * 1000f);
                if (recorder.Valid && recorder.Count > 0 && recorder.GetSample(recorder.Count - 1).Count > 0)
                    combatTimes.Add(recorder.LastValue / 1000000.0);
            }
            frames.Sort();
            combatTimes.Sort();
            if (frames.Count == 0) throw new InvalidOperationException("No level frames were sampled.");
            Debug.Log($"[MathRun] Level performance: frames={frames.Count}, frameP95Ms={frames[(int)(frames.Count * .95f)]}, " +
                $"combatSamples={combatTimes.Count}, combatP95Ms={(combatTimes.Count > 0 ? combatTimes[(int)(combatTimes.Count * .95f)] : -1)}, " +
                $"initialEnemies={initialEnemies}, remainingEnemies={combat.LivingEnemies}, resolution={Screen.width}x{Screen.height}.");
            combat.GetComponent<MathRun.Gameplay.GrayboxFloorMap>().KillPlayer(MathRun.Gameplay.GrayboxDeathCause.Cliff);
            if (!safe.Find("Result").gameObject.activeSelf) throw new InvalidOperationException("Defeat popup did not appear.");
            var resultScreenshot = Environment.GetEnvironmentVariable("MATH_RUN_RESULT_SCREENSHOT");
            if (!string.IsNullOrEmpty(resultScreenshot))
            {
                if (!System.IO.Path.IsPathRooted(resultScreenshot) || System.IO.File.Exists(resultScreenshot))
                    throw new InvalidOperationException("Result screenshot must be a new absolute file path.");
                await UniTask.NextFrame(token);
                ScreenCapture.CaptureScreenshot(resultScreenshot);
                await UniTask.WaitUntil(() => System.IO.File.Exists(resultScreenshot), cancellationToken: token)
                    .Timeout(TimeSpan.FromSeconds(10));
            }
            safe.Find("Result/Retry").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() =>
            {
                combat = UnityEngine.Object.FindObjectOfType<MathRun.Gameplay.GrayboxCombat>();
                return combat && combat.LivingEnemies == 20 && !safe.Find("Result").gameObject.activeSelf;
            }, cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            combat.GetComponent<MathRun.Gameplay.GrayboxFloorMap>().KillPlayer(MathRun.Gameplay.GrayboxDeathCause.River);
            safe.Find("Result/Lobby").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(MainMenuPageContext), cancellationToken: token)
                .Timeout(TimeSpan.FromSeconds(10));
            Debug.Log("[MathRun] Level smoke: passed.");
            Application.Quit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Application.Quit(1);
        }
    }

    private async UniTask SettingsSmokeAsync(LoginCoverPageContext cover, CancellationToken token)
    {
        var oldWidth = Screen.width;
        var oldHeight = Screen.height;
        var oldMode = Screen.fullScreenMode;
        try
        {
            await cover.EnterAsync(token);
            var lobby = _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea");
            lobby.Find("Settings").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(SettingsPageContext), cancellationToken: token)
                .Timeout(TimeSpan.FromSeconds(10));
            var safe = _ui.Navigator.CurrentPage.ViewObject.transform.Find("Background/SafeArea");
            safe.Find("Tab1").GetComponent<Button>().onClick.Invoke();
            var content = safe.Find("Content");
            if (MathRun.Gameplay.GameSettings.Resolutions(false).Count < 10)
                throw new InvalidOperationException("Window resolution list is incomplete.");
            if (Screen.fullScreen) content.Find("RowValue0").GetComponent<Button>().onClick.Invoke();
            for (var i = 0; i < 13 &&
                content.Find("ResolutionValue").GetComponent<TMPro.TextMeshProUGUI>().text != "1280 x 720"; i++)
                content.Find("ResolutionNext").GetComponent<Button>().onClick.Invoke();
            if (content.Find("ResolutionValue").GetComponent<TMPro.TextMeshProUGUI>().text != "1280 x 720")
                throw new InvalidOperationException("1280 x 720 window choice is missing.");
            content.Find("ApplyDisplay").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => !Screen.fullScreen && Screen.width == 1280 && Screen.height == 720,
                cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            content.Find("Revert").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => Screen.fullScreen == (oldMode != FullScreenMode.Windowed) &&
                Screen.width == oldWidth && Screen.height == oldHeight, cancellationToken: token)
                .Timeout(TimeSpan.FromSeconds(10));
            if (!Screen.fullScreen) content.Find("RowValue0").GetComponent<Button>().onClick.Invoke();
            content.Find("ApplyDisplay").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => Screen.fullScreen, cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            content.Find("Revert").GetComponent<Button>().onClick.Invoke();
            await UniTask.WaitUntil(() => Screen.fullScreen == (oldMode != FullScreenMode.Windowed),
                cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            var screenshot = Environment.GetEnvironmentVariable("MATH_RUN_SETTINGS_SCREENSHOT");
            if (!string.IsNullOrEmpty(screenshot))
            {
                if (!System.IO.Path.IsPathRooted(screenshot) || System.IO.File.Exists(screenshot))
                    throw new InvalidOperationException("Settings screenshot must be a new absolute file path.");
                await UniTask.NextFrame(token);
                ScreenCapture.CaptureScreenshot(screenshot);
                await UniTask.WaitUntil(() => System.IO.File.Exists(screenshot), cancellationToken: token)
                    .Timeout(TimeSpan.FromSeconds(10));
            }
            Debug.Log("[MathRun] Settings smoke: passed.");
            Application.Quit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Screen.SetResolution(oldWidth, oldHeight, oldMode);
            Application.Quit(1);
        }
    }

    private async UniTask CharacterSmokeAsync(LoginCoverPageContext cover, CancellationToken token)
    {
        try
        {
            await cover.EnterAsync(token);
            var lobby = _ui.Navigator.CurrentPage;
            await UniTask.WaitUntil(() => lobby.ViewObject.transform.Find("Background/SafeArea/Functions/CharacterChange").GetComponent<Button>().interactable,
                cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            var open = lobby.ViewObject.transform.Find("Background/SafeArea/Functions/CharacterChange").GetComponent<Button>();
            open.onClick.Invoke();
            await UniTask.WaitUntil(() => _ui.Navigator.CurrentPageType == typeof(CharacterSelectionPageContext),
                cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            var page = _ui.Navigator.CurrentPage;
            await UniTask.WaitUntil(() => page.ViewObject.transform.Find("Background/SafeArea/Character_3"),
                cancellationToken: token).Timeout(TimeSpan.FromSeconds(10));
            var safe = page.ViewObject.transform.Find("Background/SafeArea");
            safe.Find("Character_3").GetComponent<Button>().onClick.Invoke();
            if (CharacterSelectionPageContext.SelectedCharacterId != 3 ||
                safe.Find("CharacterPreview/Shape").GetComponent<CharacterShapeGraphic>().Shape != MathRun.Gameplay.CharacterShape.Triangle)
                throw new InvalidOperationException("Character selection did not update.");
            Canvas.ForceUpdateCanvases();
            foreach (var label in page.ViewObject.GetComponentsInChildren<TMPro.TextMeshProUGUI>())
            {
                label.ForceMeshUpdate();
                if (label.isTextOverflowing) throw new InvalidOperationException("Character label overflows: " + label.text);
                for (var i = 0; i < label.textInfo.characterCount; i++)
                {
                    var character = label.textInfo.characterInfo[i];
                    if (character.isVisible && character.textElement.glyph.index == 0)
                        throw new InvalidOperationException("Character label has a missing glyph: " + label.text);
                }
            }
            await _ui.Navigator.BackAsync(cancellationToken: token);
            if (_ui.Navigator.CurrentPageType != typeof(MainMenuPageContext))
                throw new InvalidOperationException("Character selection did not return to the lobby.");
            var lobbySafe = lobby.ViewObject.transform.Find("Background/SafeArea");
            if (lobbySafe.Find("CharacterName").GetComponent<TMPro.TextMeshProUGUI>().text != "triangle" ||
                lobbySafe.Find("CharacterStage/Character").GetComponent<CharacterShapeGraphic>().Shape != MathRun.Gameplay.CharacterShape.Triangle)
                throw new InvalidOperationException("Lobby character preview did not update.");
            var screenshot = Environment.GetEnvironmentVariable("MATH_RUN_LOBBY_SCREENSHOT");
            if (!string.IsNullOrEmpty(screenshot))
            {
                if (!System.IO.Path.IsPathRooted(screenshot) || System.IO.File.Exists(screenshot))
                    throw new InvalidOperationException("Lobby screenshot must be a new absolute file path.");
                await UniTask.NextFrame(token);
                ScreenCapture.CaptureScreenshot(screenshot);
                await UniTask.WaitUntil(() => System.IO.File.Exists(screenshot), cancellationToken: token)
                    .Timeout(TimeSpan.FromSeconds(10));
            }
            Debug.Log("[MathRun] Character lobby smoke: passed.");
            Application.Quit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Application.Quit(1);
        }
    }
#endif

    public static void RegisterAllUI(IUIService ui)
    {
        if (ui == null) throw new ArgumentNullException(nameof(ui));
        ui.Register<LoginCoverPageContext>(new UIConfig
        {
            Id = "LoginCoverPage",
            PrefabKey = LoginCoverPrefabKey,
            Layer = UILayer.Normal,
            FullScreen = true
        });
        ui.Register<MainMenuPageContext>(new UIConfig
        {
            Id = "MainMenuPage",
            PrefabKey = MainMenuPrefabKey,
            Layer = UILayer.Normal,
            CacheOnClose = true,
            FullScreen = true,
        });
        ui.Register<CharacterSelectionPageContext>(new UIConfig
        {
            Id = "CharacterSelectionPage",
            PrefabKey = CharacterSelectionPrefabKey,
            Layer = UILayer.Normal,
            FullScreen = true
        });
        ui.Register<SettingsPageContext>(new UIConfig
        {
            Id = "SettingsPage",
            PrefabKey = SettingsPrefabKey,
            Layer = UILayer.Normal,
            FullScreen = true
        });
        ui.Register<LevelPageContext>(new UIConfig
        {
            Id = "LevelPage",
            PrefabKey = SettingsPrefabKey,
            Layer = UILayer.Normal,
            FullScreen = true
        });
    }
}
