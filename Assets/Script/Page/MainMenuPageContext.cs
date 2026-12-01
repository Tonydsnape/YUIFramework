using System;
using Cysharp.Threading.Tasks;
using MathRun.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YUIFramework;

public sealed class MainMenuPageContext : BasePageContext
{
    private UISafeAreaContent _safeArea;
    private CharacterCatalog _catalog;
    private CharacterShapeGraphic _character;
    private TextMeshProUGUI _characterName, _musicLabel;
    private Button _characterButton, _musicButton, _setting, _skills, _equipment, _start;
    private AudioSource _musicSource;

    public override GameObject DefaultFocus =>
        _characterButton && _characterButton.interactable ? _characterButton.gameObject : _musicButton?.gameObject;

    protected override void HandleInit()
    {
        var root = (RectTransform)ViewObject.transform;
        var background = Panel(root, "Background", Vector2.zero, Vector2.one, new Color(.035f, .055f, .09f, 1));
        var safe = Panel(background, "SafeArea", Vector2.zero, Vector2.one, Color.clear);
        _safeArea = safe.gameObject.AddComponent<UISafeAreaContent>();

        _setting = MakeButton(safe, "Settings", "设置", new Vector2(.025f, .88f), new Vector2(.17f, .96f));
        _setting.onClick.AddListener(OnSettingsClicked);
        var functions = Panel(safe, "Functions", new Vector2(.57f, .88f), new Vector2(.975f, .96f), Color.clear);
        _characterButton = MakeButton(functions, "CharacterChange", "角色", Vector2.zero, new Vector2(.31f, 1));
        _characterButton.interactable = false;
        _characterButton.onClick.AddListener(OnCharacterClicked);
        _skills = MakeButton(functions, "Skills", "技能 · 待开放", new Vector2(.345f, 0), new Vector2(.655f, 1));
        _skills.interactable = false;
        _equipment = MakeButton(functions, "Equipment", "装备 · 待开放", new Vector2(.69f, 0), Vector2.one);
        _equipment.interactable = false;

        var title = Label(safe, "Title", "MATH RUN", new Vector2(.25f, .78f), new Vector2(.75f, .86f), 32);
        title.alignment = TextAlignmentOptions.Center;
        title.color = new Color(.52f, .71f, .76f, 1);
        var subtitle = Label(safe, "Subtitle", "YOUR NEXT RUN STARTS HERE", new Vector2(.25f, .73f), new Vector2(.75f, .78f), 18);
        subtitle.alignment = TextAlignmentOptions.Center;
        subtitle.color = new Color(.35f, .53f, .58f, 1);
        _characterName = Label(safe, "CharacterName", "角色加载中…", new Vector2(.3f, .60f), new Vector2(.7f, .68f), 46);
        _characterName.alignment = TextAlignmentOptions.Center;

        var stage = Panel(safe, "CharacterStage", new Vector2(.32f, .20f), new Vector2(.68f, .60f), Color.clear);
        var halo = Shape(stage, "Halo", new Vector2(.12f, .02f), new Vector2(.88f, .98f), new Color(.09f, .19f, .24f, 1));
        halo.Shape = CharacterShape.Circle;
        var inner = Shape(stage, "HaloInner", new Vector2(.155f, .055f), new Vector2(.845f, .945f), new Color(.045f, .085f, .115f, 1));
        inner.Shape = CharacterShape.Circle;
        var behind = Slot(stage, "EffectsBehind");
        _character = Shape(stage, "Character", new Vector2(.25f, .20f), new Vector2(.75f, .80f), new Color(.36f, .84f, .82f, 1));
        var front = Slot(stage, "EffectsFront");
        var effects = ViewObject.GetComponent<LobbyPreviewEffects>();
        if (!effects) throw new InvalidOperationException("Lobby requires effect slot configuration.");
        effects.Mount(behind, front);

        _start = MakeButton(safe, "Start", "开始游戏", new Vector2(.39f, .075f), new Vector2(.61f, .145f));
        _start.onClick.AddListener(OnStartClicked);
        _musicButton = MakeButton(safe, "Music", "", new Vector2(.83f, .035f), new Vector2(.975f, .115f));
        _musicLabel = _musicButton.GetComponentInChildren<TextMeshProUGUI>();
        _musicButton.onClick.AddListener(ToggleMusic);
        _musicSource = ViewObject.AddComponent<AudioSource>();
        _musicSource.playOnAwake = false;
        _musicSource.loop = true;
        ViewObject.AddComponent<SettingsAudioSource>();
        GameSettings.Changed += ApplySettings;
        ApplySettings();
        LoadCharactersAsync().Forget(Debug.LogException);
    }

    protected override void HandleShow(object args)
    {
        TrackDisplayBinding(_safeArea.Bind(Services.RootRuntime.ScreenLayout));
        RefreshCharacter();
        ApplySettings();
    }

    protected override void HandleDestroy()
    {
        if (_characterButton) _characterButton.onClick.RemoveListener(OnCharacterClicked);
        if (_musicButton) _musicButton.onClick.RemoveListener(ToggleMusic);
        if (_setting) _setting.onClick.RemoveListener(OnSettingsClicked);
        if (_start) _start.onClick.RemoveListener(OnStartClicked);
        GameSettings.Changed -= ApplySettings;
    }

    private async UniTask LoadCharactersAsync()
    {
        try
        {
            _catalog = await CharacterCatalog.LoadAsync(LifetimeToken);
            LifetimeToken.ThrowIfCancellationRequested();
            RefreshCharacter();
            _characterButton.interactable = true;
            if (IsInteractable) Services.RootRuntime.Focus.Focus(this);
        }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (_characterName) _characterName.text = "角色配置加载失败";
            Debug.LogException(exception);
        }
    }

    private void RefreshCharacter()
    {
        if (_catalog == null) return;
        var row = _catalog.Get(CharacterSelectionPageContext.SelectedCharacterId, 1);
        _characterName.text = row.LobbyName;
        _character.Shape = row.Shape;
    }

    private void ToggleMusic()
    {
        GameSettings.SetMusicMuted(!GameSettings.MusicMuted);
    }

    private void ApplySettings()
    {
        _musicLabel.text = GameSettings.MusicMuted ? GameSettings.Text("音乐 / 关闭", "Music / Off") :
            GameSettings.Text("音乐 / 开启", "Music / On");
        _setting.GetComponentInChildren<TextMeshProUGUI>().text = GameSettings.Text("设置", "Settings");
        _characterButton.GetComponentInChildren<TextMeshProUGUI>().text = GameSettings.Text("角色", "Characters");
        _skills.GetComponentInChildren<TextMeshProUGUI>().text = GameSettings.Text("技能 · 待开放", "Skills · Soon");
        _equipment.GetComponentInChildren<TextMeshProUGUI>().text = GameSettings.Text("装备 · 待开放", "Equipment · Soon");
        _start.GetComponentInChildren<TextMeshProUGUI>().text = GameSettings.Text("开始游戏", "Start");
    }

    private void OnStartClicked()
    {
        if (IsInteractable && !Services.Navigator.IsBusy) OpenLevelAsync().Forget(Debug.LogException);
    }
    private async UniTask OpenLevelAsync()
    {
        try { await Services.Navigator.PushAsync<LevelPageContext>(1, cancellationToken: LifetimeToken); }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
    }

    private void OnSettingsClicked()
    {
        if (IsInteractable && !Services.Navigator.IsBusy) OpenSettingsAsync().Forget(Debug.LogException);
    }

    private async UniTask OpenSettingsAsync()
    {
        try { await Services.Navigator.PushAsync<SettingsPageContext>(cancellationToken: LifetimeToken); }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
    }

    private void OnCharacterClicked()
    {
        if (IsInteractable && !Services.Navigator.IsBusy) OpenCharacterAsync().Forget(Debug.LogException);
    }

    private async UniTask OpenCharacterAsync()
    {
        try { await Services.Navigator.PushAsync<CharacterSelectionPageContext>(cancellationToken: LifetimeToken); }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
    }

    private static RectTransform Panel(Transform parent, string name, Vector2 min, Vector2 max, Color color) =>
        CharacterSelectionPageContext.Panel(parent, name, min, max, color);

    private static TextMeshProUGUI Label(Transform parent, string name, string text, Vector2 min, Vector2 max, float size) =>
        CharacterSelectionPageContext.Label(parent, name, text, min, max, size);

    private static Button MakeButton(Transform parent, string name, string text, Vector2 min, Vector2 max)
    {
        var button = CharacterSelectionPageContext.Button(parent, name, text, min, max);
        button.GetComponent<Image>().color = new Color(.11f, .18f, .22f, 1);
        return button;
    }

    private static CharacterShapeGraphic Shape(Transform parent, string name, Vector2 min, Vector2 max, Color color)
    {
        var graphic = new GameObject(name, typeof(RectTransform), typeof(CharacterShapeGraphic)).GetComponent<CharacterShapeGraphic>();
        var rect = (RectTransform)graphic.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min; rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        graphic.color = color;
        graphic.raycastTarget = false;
        return graphic;
    }

    private static RectTransform Slot(Transform parent, string name)
    {
        var slot = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        slot.SetParent(parent, false);
        slot.anchorMin = Vector2.zero; slot.anchorMax = Vector2.one;
        slot.offsetMin = slot.offsetMax = Vector2.zero;
        return slot;
    }
}
