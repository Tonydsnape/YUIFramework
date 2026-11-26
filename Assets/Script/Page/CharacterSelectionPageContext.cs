using System;
using System.Globalization;
using System.Linq;
using Cysharp.Threading.Tasks;
using MathRun.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YUIFramework;

public sealed class CharacterSelectionPageContext : BasePageContext
{
    public static int SelectedCharacterId { get; private set; } = 1;
    public static string SelectedCharacterName { get; private set; } = "圆形";
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSelection()
    {
        SelectedCharacterId = 1;
        SelectedCharacterName = "圆形";
    }
    private RectTransform _safe;
    private TMP_FontAsset _font;
    private TextMeshProUGUI _name, _description, _stats, _skills;
    private CharacterShapeGraphic _shape;
    private Button _back, _first;
    private CharacterCatalog _catalog;

    public override GameObject DefaultFocus => _first ? _first.gameObject : _back?.gameObject;

    protected override void HandleInit()
    {
        _font = Resources.Load<TMP_FontAsset>("YUIPresentation/WenKai");
        if (!_font) throw new InvalidOperationException("Character selection requires the WenKai font.");
        var root = (RectTransform)ViewObject.transform;
        var background = Panel(root, "Background", Vector2.zero, Vector2.one, new Color(.035f, .055f, .10f, 1));
        _safe = Panel(background, "SafeArea", Vector2.zero, Vector2.one, Color.clear);
        _safe.gameObject.AddComponent<UISafeAreaContent>();
        Label(_safe, "Title", "角色选择", new Vector2(.03f, .87f), new Vector2(.7f, .97f), 48);
        _back = Button(_safe, "Back", "返回", new Vector2(.85f, .88f), new Vector2(.98f, .96f));
        _back.onClick.AddListener(Back);
        Label(_safe, "ListTitle", "角色", new Vector2(.03f, .76f), new Vector2(.19f, .83f), 30);
        _name = Label(_safe, "CharacterName", "加载中…", new Vector2(.22f, .69f), new Vector2(.39f, .81f), 38);
        _description = Label(_safe, "CharacterDescription", "", new Vector2(.22f, .48f), new Vector2(.39f, .68f), 26);
        var preview = Panel(_safe, "CharacterPreview", new Vector2(.41f, .36f), new Vector2(.68f, .78f),
            new Color(.09f, .15f, .22f, 1));
        _shape = new GameObject("Shape", typeof(RectTransform), typeof(CharacterShapeGraphic)).GetComponent<CharacterShapeGraphic>();
        _shape.transform.SetParent(preview, false);
        var shapeRect = (RectTransform)_shape.transform;
        shapeRect.anchorMin = new Vector2(.25f, .23f);
        shapeRect.anchorMax = new Vector2(.75f, .77f);
        shapeRect.offsetMin = shapeRect.offsetMax = Vector2.zero;
        _shape.color = new Color(.3f, .84f, .91f, 1);
        _shape.raycastTarget = false;
        Label(_safe, "StatsTitle", "基础属性 · 等级 1", new Vector2(.71f, .74f), new Vector2(.97f, .82f), 30);
        _stats = Label(_safe, "Stats", "", new Vector2(.71f, .31f), new Vector2(.97f, .73f), 25);
        Label(_safe, "SkillTitle", "技能详情", new Vector2(.22f, .22f), new Vector2(.96f, .29f), 30);
        _skills = Label(_safe, "Skills", "", new Vector2(.22f, .05f), new Vector2(.96f, .21f), 25);
        LoadAsync().Forget(Debug.LogException);
    }

    protected override void HandleShow(object args)
    {
        TrackDisplayBinding(_safe.GetComponent<UISafeAreaContent>().Bind(Services.RootRuntime.ScreenLayout));
    }

    protected override void HandleDestroy()
    {
        if (_back) _back.onClick.RemoveListener(Back);
    }

    private async UniTask LoadAsync()
    {
        try
        {
            _catalog = await CharacterCatalog.LoadAsync(LifetimeToken);
            LifetimeToken.ThrowIfCancellationRequested();
            var count = _catalog.Ids.Count;
            for (var i = 0; i < count; i++)
            {
                var id = _catalog.Ids[i];
                var top = .74f - i * .12f;
                var button = Button(_safe, "Character_" + id, _catalog.Get(id, 1).Name,
                    new Vector2(.03f, top - .095f), new Vector2(.19f, top));
                button.onClick.AddListener(() => Select(id));
                if (!_first) _first = button;
            }
            if (!_catalog.Ids.Contains(SelectedCharacterId)) SelectedCharacterId = _catalog.Ids[0];
            Select(SelectedCharacterId);
            if (IsInteractable) Services.RootRuntime.Focus.Focus(this);
        }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (_name) _name.text = "角色配置加载失败";
            Debug.LogException(exception);
        }
    }

    private void Select(int id)
    {
        var row = _catalog.Get(id, 1);
        SelectedCharacterId = id;
        SelectedCharacterName = row.Name;
        _name.text = row.Name + "\n已选择";
        _description.text = row.Description;
        _shape.Shape = row.Shape;
        _stats.text = string.Format(CultureInfo.InvariantCulture,
            "生命       {0:0.##}\n攻击间隔   {1:0.##} 秒\n攻击力     {2:0.##}\n防御力     {3:0.##}\n暴击率     {4:0.#}%\n暴击伤害   {5:0.#}%\n移动速度   {6:0.##}",
            row.MaxHealth, row.AttackCooldown, row.Attack, row.Defense, row.CriticalRate * 100,
            row.CriticalDamage * 100, row.MoveSpeed);
        _skills.text = "技能树：" + row.SkillTreeId + "\n" + row.SkillDescription;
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

    internal static RectTransform Panel(Transform parent, string name, Vector2 min, Vector2 max, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min; rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = color.a > 0;
        return rect;
    }

    internal static TextMeshProUGUI Label(Transform parent, string name, string text, Vector2 min, Vector2 max,
        float size, TMP_FontAsset font = null)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min; rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var label = go.GetComponent<TextMeshProUGUI>();
        label.font = font ? font : Resources.Load<TMP_FontAsset>("YUIPresentation/WenKai");
        label.text = text; label.fontSize = size;
        label.enableAutoSizing = true; label.fontSizeMin = 14; label.fontSizeMax = size;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.color = Color.white; label.raycastTarget = false;
        return label;
    }

    internal static Button Button(Transform parent, string name, string text, Vector2 min, Vector2 max)
    {
        var rect = Panel(parent, name, min, max, new Color(.14f, .28f, .38f, 1));
        var button = rect.gameObject.AddComponent<Button>();
        var colors = button.colors;
        colors.highlightedColor = new Color(.5f, 1, 1, 1);
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;
        var label = Label(rect, "Label", text, new Vector2(.08f, .05f), new Vector2(.92f, .95f), 30);
        label.alignment = TextAlignmentOptions.Center;
        return button;
    }
}
