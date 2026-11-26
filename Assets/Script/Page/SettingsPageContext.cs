using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using MathRun.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using YUIFramework;

public sealed class SettingsPageContext : BasePageContext
{
    private RectTransform _safe, _content;
    private Button _back;
    private readonly List<Button> _tabs = new List<Button>();
    private int _tab;
    private bool _fullscreen, _displayPending;
    private Vector2Int _resolution, _previousResolution;
    private bool _previousFullscreen;
    private int _displayGeneration;
    private InputAction _captureAction;
    private InputActionRebindingExtensions.RebindingOperation _capture;
    private string _message;

    public override GameObject DefaultFocus => _tabs.Count > 0 ? _tabs[_tab].gameObject : _back?.gameObject;

    protected override void HandleInit()
    {
        var root = (RectTransform)ViewObject.transform;
        var background = Panel(root, "Background", Vector2.zero, Vector2.one, new Color(.035f, .055f, .09f, 1));
        _safe = Panel(background, "SafeArea", Vector2.zero, Vector2.one, Color.clear);
        _safe.gameObject.AddComponent<UISafeAreaContent>();
        Label(_safe, "Title", T("设置", "Settings"), new Vector2(.04f, .88f), new Vector2(.7f, .96f), 44);
        _back = Button(_safe, "Back", T("返回", "Back"), new Vector2(.84f, .89f), new Vector2(.97f, .96f), Back);
        for (var i = 0; i < 4; i++)
        {
            var tab = i;
            var top = .80f - i * .12f;
            _tabs.Add(Button(_safe, "Tab" + i, TabName(i), new Vector2(.04f, top - .09f),
                new Vector2(.22f, top), () => SelectTab(tab)));
        }
        _content = Panel(_safe, "Content", new Vector2(.25f, .08f), new Vector2(.97f, .82f),
            new Color(.055f, .09f, .13f, 1));
        _fullscreen = Screen.fullScreen;
        _resolution = new Vector2Int(Screen.width, Screen.height);
        Refresh();
    }

    protected override void HandleShow(object args) =>
        TrackDisplayBinding(_safe.GetComponent<UISafeAreaContent>().Bind(Services.RootRuntime.ScreenLayout));

    protected override void HandleDestroy()
    {
        CancelCapture();
        RevertDisplay();
    }

    private void SelectTab(int tab)
    {
        CancelCapture();
        RevertDisplay();
        _tab = tab;
        _message = null;
        Refresh();
    }

    private void Refresh()
    {
        var selected = Services.RootRuntime.EventSystem.currentSelectedGameObject;
        var selectedName = selected && selected.transform.IsChildOf(_content) ? selected.name : null;
        _safe.Find("Title").GetComponent<TextMeshProUGUI>().text = T("设置", "Settings");
        _back.GetComponentInChildren<TextMeshProUGUI>().text = T("返回", "Back");
        for (var i = 0; i < _tabs.Count; i++)
            _tabs[i].GetComponentInChildren<TextMeshProUGUI>().text = TabName(i);
        while (_content.childCount > 0)
        {
            var child = _content.GetChild(0);
            child.gameObject.SetActive(false);
            child.SetParent(null, false);
            UnityEngine.Object.Destroy(child.gameObject);
        }
        switch (_tab)
        {
            case 0: AudioPage(); break;
            case 1: DisplayPage(); break;
            case 2: ControlsPage(); break;
            case 3: LanguagePage(); break;
        }
        if (!string.IsNullOrEmpty(_message))
            Label(_content, "Message", _message, new Vector2(.04f, .01f),
                new Vector2(_tab == 2 ? .46f : .96f, .09f), 22);
        if (selectedName != null)
        {
            var replacement = _content.Find(selectedName);
            Services.RootRuntime.EventSystem.SetSelectedGameObject(replacement ? replacement.gameObject : _tabs[_tab].gameObject);
        }
    }

    private void AudioPage()
    {
        VolumeRow(0, T("总音量", "Master"), "Master", GameSettings.MasterVolume);
        VolumeRow(1, T("音乐", "Music"), "Music", GameSettings.MusicVolume);
        VolumeRow(2, T("音效", "Effects"), "Effects", GameSettings.EffectsVolume);
        Row(3, T("音乐静音", "Mute music"), GameSettings.MusicMuted ? T("开启", "On") : T("关闭", "Off"),
            () => { GameSettings.SetMusicMuted(!GameSettings.MusicMuted); Refresh(); });
        Label(_content, "AudioNote", T("音乐和音效素材接入后使用对应音量。", "Audio assets will use their respective channels."),
            new Vector2(.04f, .08f), new Vector2(.96f, .16f), 22);
    }

    private void VolumeRow(int row, string label, string channel, float value)
    {
        var y = .90f - row * .14f;
        Label(_content, channel + "Label", label, new Vector2(.04f, y - .09f), new Vector2(.40f, y), 28);
        Button(_content, channel + "Minus", "-", new Vector2(.44f, y - .09f), new Vector2(.55f, y),
            () => { GameSettings.SetVolume(channel, value - .1f); Refresh(); });
        var amount = Label(_content, channel + "Value", Mathf.RoundToInt(value * 100) + "%",
            new Vector2(.56f, y - .09f), new Vector2(.72f, y), 28);
        amount.alignment = TextAlignmentOptions.Center;
        Button(_content, channel + "Plus", "+", new Vector2(.74f, y - .09f), new Vector2(.85f, y),
            () => { GameSettings.SetVolume(channel, value + .1f); Refresh(); });
    }

    private void DisplayPage()
    {
        if (_displayPending)
        {
            Label(_content, "ConfirmMessage", T("保留当前显示设置？15 秒后自动还原。", "Keep display settings? Reverting in 15 seconds."),
                new Vector2(.04f, .67f), new Vector2(.96f, .83f), 30);
            Button(_content, "Confirm", T("保留", "Keep"), new Vector2(.15f, .44f), new Vector2(.45f, .55f), ConfirmDisplay);
            Button(_content, "Revert", T("还原", "Revert"), new Vector2(.55f, .44f), new Vector2(.85f, .55f),
                () => { RevertDisplay(); Refresh(); });
            return;
        }
        Row(0, T("显示模式", "Display mode"), _fullscreen ? T("全屏", "Fullscreen") : T("窗口", "Windowed"),
            () => { _fullscreen = !_fullscreen; ChooseNearest(); Refresh(); });
        var choices = GameSettings.Resolutions(_fullscreen);
        var y = .76f;
        Label(_content, "ResolutionLabel", T("分辨率", "Resolution"), new Vector2(.04f, y - .09f), new Vector2(.40f, y), 28);
        Button(_content, "ResolutionPrevious", "<", new Vector2(.44f, y - .09f), new Vector2(.53f, y),
            () => StepResolution(choices, -1));
        var size = Label(_content, "ResolutionValue", _resolution.x + " x " + _resolution.y,
            new Vector2(.54f, y - .09f), new Vector2(.78f, y), 28);
        size.alignment = TextAlignmentOptions.Center;
        Button(_content, "ResolutionNext", ">", new Vector2(.79f, y - .09f), new Vector2(.88f, y),
            () => StepResolution(choices, 1));
        Row(2, T("帧率上限", "Frame limit"), GameSettings.FrameLimit < 0 ? T("不限", "Unlimited") : GameSettings.FrameLimit.ToString(),
            () =>
            {
                var limits = new[] { 30, 60, 120, -1 };
                var index = Array.IndexOf(limits, GameSettings.FrameLimit);
                GameSettings.SetPerformance(limits[(index + 1) % limits.Length], GameSettings.VSync);
                Refresh();
            });
        Row(3, T("垂直同步", "VSync"), GameSettings.VSync ? T("开启", "On") : T("关闭", "Off"),
            () => { GameSettings.SetPerformance(GameSettings.FrameLimit, !GameSettings.VSync); Refresh(); });
        Row(4, T("画质预设", "Quality"), QualitySettings.names[GameSettings.QualityLevel],
            () => { GameSettings.SetQuality((GameSettings.QualityLevel + 1) % QualitySettings.names.Length); Refresh(); });
        Button(_content, "ApplyDisplay", T("应用显示设置", "Apply display"), new Vector2(.35f, .11f), new Vector2(.8f, .20f),
            ApplyDisplay);
    }

    private void ControlsPage()
    {
        var labels = new[] { T("向上", "Move up"), T("向下", "Move down"), T("向左", "Move left"),
            T("向右", "Move right"), T("技能", "Skill"), T("闪避", "Dodge"), T("交互", "Interact") };
        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var top = .95f - i * .105f;
            Label(_content, "KeyLabel" + i, labels[i], new Vector2(.04f, top - .08f), new Vector2(.44f, top), 25);
            Button(_content, "Key" + i, GameSettings.Binding(i).ToUpperInvariant(),
                new Vector2(.49f, top - .08f), new Vector2(.84f, top), () => StartCapture(index));
        }
        Label(_content, "ControlNote", T("方向键和手柄绑定保留。", "Arrow keys and gamepad bindings remain available."),
            new Vector2(.04f, .13f), new Vector2(.96f, .21f), 21);
        Button(_content, "ResetKeys", T("恢复默认", "Reset keys"), new Vector2(.49f, .03f), new Vector2(.84f, .11f),
            () => { CancelCapture(); GameSettings.ResetBindings(); _message = null; Refresh(); });
    }

    private void LanguagePage()
    {
        Row(0, T("界面语言", "Interface language"), GameSettings.English ? "English" : "简体中文",
            () => { GameSettings.SetEnglish(!GameSettings.English); Refresh(); });
        Label(_content, "LanguageNote", T("当前支持大厅和设置界面；其他内容仍在翻译中。",
            "Lobby and settings are translated; other content is not yet localized."),
            new Vector2(.04f, .55f), new Vector2(.96f, .67f), 24);
    }

    private void Row(int index, string label, string value, Action action)
    {
        var y = .90f - index * .14f;
        Label(_content, "RowLabel" + index, label, new Vector2(.04f, y - .09f), new Vector2(.43f, y), 28);
        Button(_content, "RowValue" + index, value, new Vector2(.48f, y - .09f), new Vector2(.88f, y), action);
    }

    private void StartCapture(int index)
    {
        CancelCapture();
        _message = T("按新按键；Esc 取消，方向键保留。", "Press a key; Esc cancels. Arrows are reserved.");
        Refresh();
        _captureAction = new InputAction("Rebind", InputActionType.Button, "<Keyboard>/space");
        _capture = _captureAction.PerformInteractiveRebinding()
            .WithControlsHavingToMatchPath("<Keyboard>")
            .WithCancelingThrough("<Keyboard>/escape")
            .OnCancel(_ => { CancelCapture(); _message = null; Refresh(); })
            .OnComplete(operation =>
            {
                var key = operation.selectedControl.name;
                CancelCapture();
                _message = GameSettings.SetBinding(index, key) ? null :
                    T("按键无效或已被使用。", "Key is invalid or already assigned.");
                Refresh();
            });
        _capture.Start();
    }

    private void CancelCapture()
    {
        var capture = _capture;
        _capture = null;
        if (capture != null) capture.Dispose();
        if (_captureAction != null) { _captureAction.Dispose(); _captureAction = null; }
    }

    private void ChooseNearest()
    {
        var choices = GameSettings.Resolutions(_fullscreen);
        var best = choices[0];
        var distance = long.MaxValue;
        foreach (var choice in choices)
        {
            var dx = (long)choice.x - _resolution.x;
            var dy = (long)choice.y - _resolution.y;
            var candidate = dx * dx + dy * dy;
            if (candidate < distance) { best = choice; distance = candidate; }
        }
        _resolution = best;
    }

    private void StepResolution(IReadOnlyList<Vector2Int> choices, int direction)
    {
        var index = -1;
        for (var i = 0; i < choices.Count; i++) if (choices[i] == _resolution) { index = i; break; }
        _resolution = choices[(index < 0 ? 0 : (index + direction + choices.Count) % choices.Count)];
        Refresh();
    }

    private void ApplyDisplay()
    {
        if (_fullscreen) ChooseNearest();
        _previousResolution = new Vector2Int(Screen.width, Screen.height);
        _previousFullscreen = Screen.fullScreen;
        _displayPending = true;
        var generation = ++_displayGeneration;
        GameSettings.ApplyDisplay(_resolution.x, _resolution.y, _fullscreen);
        Refresh();
        RevertAfterDelayAsync(generation).Forget(Debug.LogException);
    }

    private async UniTask RevertAfterDelayAsync(int generation)
    {
        try
        {
            await UniTask.Delay(TimeSpan.FromSeconds(15), ignoreTimeScale: true, cancellationToken: LifetimeToken);
            if (_displayPending && generation == _displayGeneration) { RevertDisplay(); Refresh(); }
        }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
    }

    private void ConfirmDisplay()
    {
        if (!_displayPending) return;
        _displayPending = false;
        ++_displayGeneration;
        GameSettings.ConfirmDisplay(_resolution.x, _resolution.y, _fullscreen);
        Refresh();
    }
    private void RevertDisplay()
    {
        if (!_displayPending) return;
        _displayPending = false;
        ++_displayGeneration;
        GameSettings.ApplyDisplay(_previousResolution.x, _previousResolution.y, _previousFullscreen);
        _resolution = _previousResolution;
        _fullscreen = _previousFullscreen;
    }
    private void Back()
    {
        if (IsInteractable && !Services.Navigator.IsBusy) BackAsync().Forget(Debug.LogException);
    }
    private async UniTask BackAsync()
    {
        try { await Services.Navigator.BackAsync(cancellationToken: LifetimeToken); }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
    }
    private static string T(string zh, string en) => GameSettings.Text(zh, en);
    private static string TabName(int index) => new[] { T("声音", "Audio"), T("画面", "Display"),
        T("控制", "Controls"), T("语言", "Language") }[index];
    private static RectTransform Panel(Transform parent, string name, Vector2 min, Vector2 max, Color color) =>
        CharacterSelectionPageContext.Panel(parent, name, min, max, color);
    private static TextMeshProUGUI Label(Transform parent, string name, string text, Vector2 min, Vector2 max, float size) =>
        CharacterSelectionPageContext.Label(parent, name, text, min, max, size);
    private static Button Button(Transform parent, string name, string text, Vector2 min, Vector2 max, Action action)
    {
        var button = CharacterSelectionPageContext.Button(parent, name, text, min, max);
        button.onClick.AddListener(() => action());
        return button;
    }
}
