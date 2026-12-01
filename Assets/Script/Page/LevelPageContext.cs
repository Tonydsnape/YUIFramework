using System;
using Cysharp.Threading.Tasks;
using MathRun.Gameplay;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using YUIFramework;

public sealed class LevelPageContext : BasePageContext
{
    private RectTransform _safe, _result;
    private TextMeshProUGUI _status, _health, _enemies, _resultTitle;
    private Button _back, _retry, _resultBack;
    private GameObject _arena;
    private LevelDefinition _definition;
    private GameObject _arenaPrefab;
    private GrayboxCombat _combat;
    private GrayboxFloorMap _map;
    private bool _ended;
    private bool _loadStarted;

    public override GameObject DefaultFocus => _result && _result.gameObject.activeSelf ?
        _retry.gameObject : _back?.gameObject;

    protected override void HandleInit()
    {
        var root = (RectTransform)ViewObject.transform;
        _safe = Panel(root, "SafeArea", Vector2.zero, Vector2.one, Color.clear);
        _safe.gameObject.AddComponent<UISafeAreaContent>();
        _health = Label(_safe, "Health", "", new Vector2(.03f, .90f), new Vector2(.25f, .97f), 30);
        _enemies = Label(_safe, "Enemies", "", new Vector2(.32f, .90f), new Vector2(.65f, .97f), 30);
        _back = Button(_safe, "Back", T("返回大厅", "Lobby"), new Vector2(.83f, .90f), new Vector2(.97f, .97f), Back);
        _status = Label(_safe, "Status", T("关卡加载中...", "Loading level..."),
            new Vector2(.25f, .43f), new Vector2(.75f, .55f), 36);
        _status.alignment = TextAlignmentOptions.Center;
        _result = Panel(_safe, "Result", new Vector2(.28f, .27f), new Vector2(.72f, .73f),
            new Color(.035f, .07f, .11f, .98f));
        _resultTitle = Label(_result, "Title", "", new Vector2(.08f, .64f), new Vector2(.92f, .88f), 48);
        _resultTitle.alignment = TextAlignmentOptions.Center;
        _retry = Button(_result, "Retry", T("再试一次", "Retry"), new Vector2(.10f, .18f), new Vector2(.46f, .36f), Restart);
        _resultBack = Button(_result, "Lobby", T("返回大厅", "Lobby"), new Vector2(.54f, .18f), new Vector2(.90f, .36f), Back);
        _result.gameObject.SetActive(false);
    }

    protected override void HandleShow(object args)
    {
        TrackDisplayBinding(_safe.GetComponent<UISafeAreaContent>().Bind(Services.RootRuntime.ScreenLayout));
        if (_loadStarted) return;
        if (!(args is int levelId) || levelId < 1) throw new ArgumentException("A valid level ID is required.");
        _loadStarted = true;
        LoadAsync(levelId).Forget(Debug.LogException);
    }

    protected override void HandleDestroy() => DisposeArena();

    private async UniTask LoadAsync(int levelId)
    {
        try
        {
            var catalog = await LevelCatalog.LoadAsync(LifetimeToken);
            _definition = catalog.Get(levelId);
            var request = Resources.LoadAsync<LevelArenaReference>(_definition.ArenaResource);
            await request.ToUniTask(cancellationToken: LifetimeToken);
            var reference = request.asset as LevelArenaReference;
            if (!reference || !reference.arena) throw new InvalidOperationException("Level arena reference is missing.");
            _arenaPrefab = reference.arena;
            Restart();
        }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested) { }
        catch (Exception exception)
        {
            _status.text = T("关卡加载失败，请返回大厅。", "Level failed to load; return to lobby.");
            Debug.LogException(exception);
        }
    }

    private void Restart()
    {
        DisposeArena();
        _result.gameObject.SetActive(false);
        _ended = false;
        try
        {
            _arena = UnityEngine.Object.Instantiate(_arenaPrefab);
            _map = _arena.GetComponent<GrayboxFloorMap>();
            _combat = _arena.GetComponent<GrayboxCombat>();
            if (!_map || !_combat) throw new InvalidOperationException("Level arena requires map and combat components.");
            _combat.ConfigureLevel(_definition);
            _combat.EnemyKilled += OnEnemyKilled;
            _combat.PlayerHealthChanged += OnHealthChanged;
            _map.PlayerDied += OnPlayerDied;
            _health.text = T("生命 ", "Health ") + _definition.PlayerHealth + " / " + _definition.PlayerHealth;
            _enemies.text = T("剩余敌人 ", "Enemies ") + _definition.EnemyCount;
            _status.text = "";
            if (IsInteractable) Services.RootRuntime.Focus.Focus(this);
        }
        catch (Exception exception)
        {
            DisposeArena();
            _status.text = T("关卡启动失败，请返回大厅。", "Level could not start; return to lobby.");
            Debug.LogException(exception);
        }
    }

    private void OnEnemyKilled()
    {
        _enemies.text = T("剩余敌人 ", "Enemies ") + _combat.LivingEnemies;
        if (_combat.LivingEnemies == 0) Finish(true);
    }
    private void OnHealthChanged(float health, float max) =>
        _health.text = T("生命 ", "Health ") + health + " / " + max;
    private void OnPlayerDied(GrayboxDeathCause cause) => Finish(false);
    private void Finish(bool won)
    {
        if (_ended) return;
        _ended = true;
        _combat.StopCombat();
        _resultTitle.text = won ? T("关卡成功", "Victory") : T("挑战失败", "Defeat");
        _result.gameObject.SetActive(true);
        _back.interactable = false;
        if (IsInteractable) Services.RootRuntime.Focus.Focus(this);
    }
    private void DisposeArena()
    {
        if (_combat)
        {
            _combat.EnemyKilled -= OnEnemyKilled;
            _combat.PlayerHealthChanged -= OnHealthChanged;
        }
        if (_map) _map.PlayerDied -= OnPlayerDied;
        if (_arena)
        {
            _arena.SetActive(false);
            UnityEngine.Object.Destroy(_arena);
        }
        _arena = null; _combat = null; _map = null;
        if (_back) _back.interactable = true;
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
