using System;
using Unity.Profiling;
using UnityEngine;

namespace MathRun.Gameplay
{
    [Serializable]
    public struct LinearCombatValue
    {
        public float baseValue;
        public float perLevel;

        public float AtLevel(int level)
        {
            if (level < 1) throw new ArgumentOutOfRangeException(nameof(level));
            return baseValue + perLevel * (level - 1);
        }
    }

    internal struct CombatMotion
    {
        public Vector2 position;
        public Vector2 velocity;
    }

    internal struct CombatHealth
    {
        public float value;
    }

    internal struct CombatDamage
    {
        public float value;
    }

    internal struct CombatLifetime
    {
        public float remaining;
    }

    internal static class StraightProjectileMotion
    {
        public static void Advance(ref CombatMotion motion, float seconds)
        {
            motion.position += motion.velocity * seconds;
        }
    }

    [DefaultExecutionOrder(100)]
    public sealed class GrayboxCombat : MonoBehaviour
    {
        private static readonly ProfilerMarker CombatMarker = new ProfilerMarker("MathRun.CrowdCombat");
        private static readonly ProfilerMarker FlowMarker = new ProfilerMarker("MathRun.FlowRebuild");
        [Serializable]
        private struct EnemySpawn
        {
            public Vector2 position;
            public int floor;
        }

        private struct Enemy
        {
            public Vector2 position;
            public CombatHealth health;
            public int floor;
            public bool alive;
            public SpriteRenderer view;
            public Vector2 waypoint;
            public int waypointGeneration;
            public bool hasWaypoint;
            public float stalledTime;
            public float escapeTime;
            public Vector2 escapeDirection;
            public float attackCooldown;
            public CircleCollider2D collider;
        }

        private struct Projectile
        {
            public CombatMotion motion;
            public float radius;
            public CombatDamage damage;
            public CombatLifetime lifetime;
            public int floor;
            public bool active;
            public SpriteRenderer view;
        }

        [SerializeField] private GrayboxFloorMap map;
        [SerializeField] private Transform player;
        [SerializeField] private Sprite enemySprite;
        [SerializeField, Min(1)] private int level = 1;
        [SerializeField] private LinearCombatValue projectileRadius = new LinearCombatValue { baseValue = 0.12f, perLevel = 0.01f };
        [SerializeField] private LinearCombatValue projectileSpeed = new LinearCombatValue { baseValue = 8f, perLevel = 0.5f };
        [SerializeField] private LinearCombatValue projectileDamage = new LinearCombatValue { baseValue = 10f, perLevel = 2f };
        [SerializeField, Min(0.01f)] private float fireInterval = 0.5f;
        [SerializeField, Min(0.01f)] private float projectileLifetime = 3f;
        [SerializeField, Min(1)] private int projectileCapacity = 64;
        [SerializeField, Min(0.01f)] private float enemyRadius = 0.35f;
        [SerializeField, Min(0f)] private float enemySpeed = 0.5f;
        [SerializeField, Min(0.01f)] private float enemyHealth = 30f;
        [SerializeField, Min(0.01f)] private float enemyContactDamage = 10f;
        [SerializeField, Min(0.01f)] private float playerMaxHealth = 100f;
        [SerializeField, Min(0.01f)] private float contactDamageInterval = 1f;
        [SerializeField] private Vector2 navigationOrigin = new Vector2(-7.5f, -5f);
        [SerializeField] private Vector2 navigationSize = new Vector2(15f, 10f);
        [SerializeField, Min(0.01f)] private float navigationCellSize = 0.5f;
        [SerializeField, Min(0.01f)] private float repathInterval = 0.75f;
        [SerializeField] private EnemySpawn[] enemySpawns;

        private Enemy[] _enemies;
        private Projectile[] _projectiles;
        private ScatterShotPattern _scatter;
        private Texture2D _bulletTexture;
        private Sprite _bulletSprite;
        private float _cooldown;
        private bool _poolWarning;
        private CircleCollider2D _playerCollider;
        private GrayboxFlowField _flowField;
        private GrayboxCrowdGrid _crowd;
        private float _flowRemaining;
        private int _flowFloor;
        private bool _hasFlow;
        private int _crowdOrder;
        private float _contactCooldown;
        private Transform _healthFill;
        private LevelDefinition _levelDefinition;
        private bool _finished;

        public int LivingEnemies { get; private set; }
        public int ActiveProjectiles { get; private set; }
        public int FlowRebuilds { get; private set; }
        public float PlayerHealth { get; private set; }
        public int ScatterRank => _scatter.Rank;
        public bool TryUpgradeScatter() => !_finished && _scatter.TryUpgrade();
        public event Action<Vector2, Vector2> ProjectileFired;
        public event Action EnemyKilled;
        public event Action<float, float> PlayerHealthChanged;
        public event Action<Vector2> EnemyAttacked;
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        internal int BenchmarkEnemyHits { get; private set; }
        internal int BenchmarkObstacleHits { get; private set; }
#endif

        private void Start()
        {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-mathrun-crowd-benchmark") >= 0)
                ConfigureCrowdBenchmark();
#endif
            if (!map || !player || !enemySprite || enemySpawns == null || level < 1 ||
                projectileCapacity < 1 || !Positive(fireInterval) || !Positive(projectileLifetime) ||
                !Positive(enemyRadius) || !Positive(enemyHealth) || !NonNegative(enemySpeed) ||
                !Positive(enemyContactDamage) || !Positive(playerMaxHealth) || !Positive(contactDamageInterval) ||
                !Positive(repathInterval) ||
                !Positive(projectileRadius.AtLevel(level)) || !Positive(projectileSpeed.AtLevel(level)) ||
                !Positive(projectileDamage.AtLevel(level)))
                throw new InvalidOperationException("Invalid graybox combat configuration.");
            _playerCollider = map.PlayerCollider as CircleCollider2D;
            if (!_playerCollider || _playerCollider.transform != player)
                throw new InvalidOperationException("Graybox combat requires the player's circle collider.");
            if (_flowField == null) _flowField = new GrayboxFlowField(map, navigationOrigin, navigationSize, navigationCellSize);
            _crowd = new GrayboxCrowdGrid(enemySpawns.Length, enemyRadius * 2f);
            PlayerHealth = playerMaxHealth;
            CreateHealthBar();
            map.PlayerDied += OnPlayerDied;
            foreach (var spawn in enemySpawns)
                if (!map.HasFloor(spawn.floor) || !Finite(spawn.position.x) || !Finite(spawn.position.y))
                    throw new InvalidOperationException("Invalid graybox enemy spawn.");
            for (var i = 0; i < enemySpawns.Length; i++)
                for (var j = 0; j < i; j++)
                    if (enemySpawns[i].floor == enemySpawns[j].floor &&
                        (enemySpawns[i].position - enemySpawns[j].position).sqrMagnitude <
                        enemyRadius * enemyRadius * 4f - 0.000001f)
                        throw new InvalidOperationException("Enemies cannot spawn overlapping on the same floor.");

            _bulletTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            _bulletTexture.filterMode = FilterMode.Bilinear;
            for (var y = 0; y < 32; y++)
                for (var x = 0; x < 32; x++)
                    _bulletTexture.SetPixel(x, y, (new Vector2(x + 0.5f, y + 0.5f) - Vector2.one * 16).sqrMagnitude <= 256
                        ? Color.white : Color.clear);
            _bulletTexture.Apply();
            _bulletSprite = Sprite.Create(_bulletTexture, new Rect(0, 0, 32, 32), Vector2.one * 0.5f, 32);
            _enemies = new Enemy[enemySpawns.Length];
            for (var i = 0; i < _enemies.Length; i++)
            {
                var view = CreateView("Enemy", enemySprite, new Color(1f, 0.4f, 0.15f), enemyRadius * 2f);
                _enemies[i] = new Enemy { position = enemySpawns[i].position, floor = enemySpawns[i].floor,
                    health = new CombatHealth { value = enemyHealth }, alive = true, view = view };
                view.transform.position = _enemies[i].position;
                if (_levelDefinition != null)
                {
                    var collider = view.gameObject.AddComponent<CircleCollider2D>();
                    collider.radius = enemySprite.bounds.size.x * .5f;
                    _enemies[i].collider = collider;
                }
            }
            LivingEnemies = _enemies.Length;
            // Reserve at least one complete volley, even at the highest supported rank.
            _projectiles = new Projectile[Math.Max(projectileCapacity, 1 + 2 * _scatter.MaxRank)];
            for (var i = 0; i < _projectiles.Length; i++)
            {
                _projectiles[i].view = CreateView("Projectile", _bulletSprite, Color.yellow, 1f);
                _projectiles[i].view.enabled = false;
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Positive(float value) => Finite(value) && value > 0f;
        private static bool NonNegative(float value) => Finite(value) && value >= 0f;

        public void ConfigureLevel(LevelDefinition definition)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (_enemies != null || _levelDefinition != null)
                throw new InvalidOperationException("Combat has already been configured.");
            _levelDefinition = definition;
            playerMaxHealth = definition.PlayerHealth;
            enemyHealth = definition.EnemyHealth;
            enemyContactDamage = definition.EnemyDamage;
            contactDamageInterval = definition.EnemyAttackInterval;
            projectileDamage = new LinearCombatValue { baseValue = definition.ProjectileDamage, perLevel = 0 };
            _scatter = definition.StartingScatter;
            if (!map || !player || !(map.PlayerCollider is CircleCollider2D))
                throw new InvalidOperationException("Level requires an initialized map and a player circle collider.");
            _flowField = new GrayboxFlowField(map, navigationOrigin, navigationSize, navigationCellSize);
            GenerateLevelSpawns();
        }

        private void GenerateLevelSpawns()
        {
            var camera = GetComponentInChildren<Camera>();
            if (!camera || !camera.orthographic)
                throw new InvalidOperationException("Level spawns require an orthographic gameplay camera.");
            var pixelsToWorld = camera.orthographicSize * 2f / 1080f;
            var min = _levelDefinition.SpawnMinPixels * pixelsToWorld;
            var max = _levelDefinition.SpawnMaxPixels * pixelsToWorld;
            var center = (Vector2)player.position;
            var floor = map.CurrentFloor;
            enemySpawns = new EnemySpawn[_levelDefinition.EnemyCount];
            Physics2D.SyncTransforms();
            _flowField.Rebuild(floor, center, enemyRadius + .005f);
            var count = 0;
            for (var attempt = 0; attempt < 100000 && count < enemySpawns.Length; attempt++)
            {
                var angle = UnityEngine.Random.value * Mathf.PI * 2f;
                var distance = Mathf.Sqrt(UnityEngine.Random.Range(min * min, max * max));
                var position = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                if (position.x < navigationOrigin.x || position.y < navigationOrigin.y ||
                    position.x >= navigationOrigin.x + navigationSize.x || position.y >= navigationOrigin.y + navigationSize.y ||
                    !map.IsNavigationPositionClear(floor, position, enemyRadius + .005f)) continue;
                if (!map.IsNavigationPathClear(floor, position, center, enemyRadius + .005f) &&
                    !_flowField.TryGetWaypoint(floor, position, enemyRadius + .005f, out _)) continue;
                var occupied = false;
                for (var i = 0; i < count; i++)
                    if ((position - enemySpawns[i].position).sqrMagnitude < enemyRadius * enemyRadius * 4.01f)
                    { occupied = true; break; }
                if (occupied) continue;
                enemySpawns[count++] = new EnemySpawn { position = position, floor = floor };
            }
            if (count != enemySpawns.Length)
                throw new InvalidOperationException($"Could only place {count}/{enemySpawns.Length} enemies at the configured distance.");
        }

        public void StopCombat()
        {
            _finished = true;
            if (player)
            {
                var input = player.GetComponent<PlayerInput2D>();
                var motor = player.GetComponent<PlayerMotor2D>();
                if (input) input.enabled = false;
                if (motor) motor.enabled = false;
            }
        }

        private SpriteRenderer CreateView(string name, Sprite sprite, Color color, float diameter)
        {
            var view = new GameObject(name).AddComponent<SpriteRenderer>();
            view.transform.SetParent(transform, false);
            view.sprite = sprite;
            view.color = color;
            view.sortingOrder = 3;
            view.transform.localScale = Vector3.one * (diameter / sprite.bounds.size.x);
            return view;
        }

        private void CreateHealthBar()
        {
            var background = new GameObject("Health background").AddComponent<SpriteRenderer>();
            background.transform.SetParent(player, false);
            background.transform.localPosition = new Vector3(0, 1.2f, 0);
            background.transform.localScale = new Vector3(1f / enemySprite.bounds.size.x,
                0.14f / enemySprite.bounds.size.y, 1);
            background.sprite = enemySprite;
            background.color = Color.black;
            background.sortingOrder = 4;
            var fill = new GameObject("Health fill").AddComponent<SpriteRenderer>();
            fill.transform.SetParent(player, false);
            fill.sprite = enemySprite;
            fill.color = Color.green;
            fill.sortingOrder = 5;
            _healthFill = fill.transform;
            UpdateHealthBar();
        }

        private void UpdateHealthBar()
        {
            var fraction = PlayerHealth / playerMaxHealth;
            _healthFill.localPosition = new Vector3((fraction - 1f) * 0.45f, 1.2f, 0);
            _healthFill.localScale = new Vector3(0.9f * fraction / enemySprite.bounds.size.x,
                0.09f / enemySprite.bounds.size.y, 1);
        }

        private void OnPlayerDied(GrayboxDeathCause cause)
        {
            if (PlayerHealth <= 0f) return;
            PlayerHealth = 0f;
            UpdateHealthBar();
            PlayerHealthChanged?.Invoke(PlayerHealth, playerMaxHealth);
        }

        private void FixedUpdate()
        {
            if (_enemies == null || map.IsDead || _finished) return;
            using (CombatMarker.Auto()) TickCombat();
        }

        private void TickCombat()
        {
            var dt = Time.fixedDeltaTime;
            var playerPosition = (Vector2)player.position;
            var floor = map.CurrentFloor;
            _contactCooldown -= dt;
            _flowRemaining -= dt;
            var playerCenter = (Vector2)_playerCollider.transform.TransformPoint(_playerCollider.offset);
            var playerScale = _playerCollider.transform.lossyScale;
            var playerRadius = _playerCollider.radius * Mathf.Max(Mathf.Abs(playerScale.x), Mathf.Abs(playerScale.y));
            _crowd.Clear();
            for (var i = 0; i < _enemies.Length; i++)
                if (_enemies[i].alive && _enemies[i].floor == floor)
                    _crowd.Add(i, _enemies[i].position);
            for (var order = 0; order < _enemies.Length; order++)
            {
                var i = (order + _crowdOrder) % _enemies.Length;
                ref var enemy = ref _enemies[i];
                if (!enemy.alive) continue;
                enemy.view.enabled = enemy.floor == floor;
                if (enemy.collider) enemy.collider.enabled = enemy.floor == floor;
                if (enemy.floor == floor)
                {
                    var previous = enemy.position;
                    var attackRange = _levelDefinition == null ? 0f :
                        enemyRadius + playerRadius + _levelDefinition.EnemyAttackReach;
                    var withinReach = _levelDefinition != null &&
                        (enemy.position - playerCenter).sqrMagnitude <= attackRange * attackRange &&
                        map.IsNavigationPathClear(floor, enemy.position, playerCenter, .01f);
                    if (!withinReach)
                        MoveEnemy(i, ref enemy, playerPosition, dt);
                    if (_levelDefinition != null)
                    {
                        var delta = enemy.position - playerCenter;
                        var minimum = enemyRadius + playerRadius + .01f;
                        if (delta.sqrMagnitude < minimum * minimum)
                        {
                            var direction = delta.sqrMagnitude > .000001f ? delta : previous - playerCenter;
                            enemy.position = playerCenter +
                                (direction.sqrMagnitude > .000001f ? direction.normalized : Vector2.right) * minimum;
                        }
                    }
                    _crowd.Move(i, enemy.position);
                    enemy.view.transform.position = enemy.position;
                    var displacement = enemy.position - previous;
                    var distance = displacement.magnitude;
                    var contact = distance > 0f
                        ? CircleIntersection(previous, displacement / distance, playerCenter, enemyRadius + playerRadius) <= distance
                        : (previous - playerCenter).sqrMagnitude <= (enemyRadius + playerRadius) * (enemyRadius + playerRadius);
                    enemy.attackCooldown -= dt;
                    var inRange = _levelDefinition == null ? contact :
                        (enemy.position - playerCenter).sqrMagnitude <= (attackRange + .01f) * (attackRange + .01f) &&
                        map.IsNavigationPathClear(floor, enemy.position, playerCenter, .01f);
                    var canAttack = _levelDefinition == null ? _contactCooldown <= 0f : enemy.attackCooldown <= 0f;
                    if (inRange && canAttack)
                    {
                        PlayerHealth = Mathf.Max(0f, PlayerHealth - enemyContactDamage);
                        UpdateHealthBar();
                        _contactCooldown = contactDamageInterval;
                        enemy.attackCooldown = contactDamageInterval;
                        EnemyAttacked?.Invoke(enemy.position);
                        PlayerHealthChanged?.Invoke(PlayerHealth, playerMaxHealth);
                        if (PlayerHealth <= 0f)
                        {
                            map.KillPlayer(GrayboxDeathCause.EnemyContact);
                            return;
                        }
                    }
                }
            }
            if (_enemies.Length > 0) _crowdOrder = (_crowdOrder + 1) % _enemies.Length;

            for (var i = 0; i < _projectiles.Length; i++)
            {
                ref var bullet = ref _projectiles[i];
                if (!bullet.active) continue;
                var step = Mathf.Min(dt, bullet.lifetime.remaining);
                var distance = bullet.motion.velocity.magnitude * step;
                var direction = bullet.motion.velocity.normalized;
                var obstacleDistance = map.ObstacleDistance(bullet.floor, bullet.motion.position, bullet.radius, direction, distance);
                var hitIndex = -1;
                var hitDistance = obstacleDistance;
                for (var j = 0; j < _enemies.Length; j++)
                {
                    if (!_enemies[j].alive || _enemies[j].floor != bullet.floor) continue;
                    var hit = CircleIntersection(bullet.motion.position, direction, _enemies[j].position,
                        bullet.radius + enemyRadius);
                    if (hit <= hitDistance && hit <= distance)
                    {
                        hitDistance = hit;
                        hitIndex = j;
                    }
                }
                if (hitIndex >= 0)
                {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
                    BenchmarkEnemyHits++;
#endif
                    _enemies[hitIndex].health.value -= bullet.damage.value;
                    if (_enemies[hitIndex].health.value <= 0f)
                    {
                        _enemies[hitIndex].alive = false;
                        _enemies[hitIndex].view.enabled = false;
                        if (_enemies[hitIndex].collider) _enemies[hitIndex].collider.enabled = false;
                        LivingEnemies--;
                        ReleaseProjectile(i);
                        EnemyKilled?.Invoke();
                        if (_finished) return;
                    }
                    else ReleaseProjectile(i);
                }
                else if (obstacleDistance < distance)
                {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
                    BenchmarkObstacleHits++;
#endif
                    ReleaseProjectile(i);
                }
                else
                {
                    StraightProjectileMotion.Advance(ref bullet.motion, step);
                    bullet.lifetime.remaining -= step;
                    bullet.view.transform.position = bullet.motion.position;
                    bullet.view.enabled = bullet.floor == floor;
                    if (bullet.lifetime.remaining <= 0f) ReleaseProjectile(i);
                }
            }

            _cooldown -= dt;
            if (_cooldown > 0f) return;
            var pattern = _scatter;
            var shotCount = pattern.ShotCount;
            if (_projectiles.Length - ActiveProjectiles < shotCount)
            {
                if (!_poolWarning)
                {
                    Debug.LogWarning("[MathRun] Projectile pool full; waiting for a complete volley.");
                    _poolWarning = true;
                }
                return;
            }
            var nearest = -1;
            var nearestDistance = float.PositiveInfinity;
            var nearestVisible = -1;
            var nearestVisibleDistance = float.PositiveInfinity;
            var radius = projectileRadius.AtLevel(level);
            for (var i = 0; i < _enemies.Length; i++)
            {
                if (!_enemies[i].alive || _enemies[i].floor != floor) continue;
                var delta = _enemies[i].position - playerPosition;
                var distance = delta.sqrMagnitude;
                if (distance < nearestDistance) { nearest = i; nearestDistance = distance; }
                if (distance >= nearestVisibleDistance) continue;
                var centerDistance = Mathf.Sqrt(distance);
                var hitDistance = Mathf.Max(0f, centerDistance - enemyRadius - radius);
                if (hitDistance > 0f && map.ObstacleDistance(floor, playerPosition, radius,
                    delta / centerDistance, hitDistance) < hitDistance) continue;
                nearestVisible = i;
                nearestVisibleDistance = distance;
            }
            if (nearestVisible >= 0) nearest = nearestVisible;
            if (nearest < 0) return;
            var aim = _enemies[nearest].position - playerPosition;
            if (aim.sqrMagnitude < 0.000001f) aim = Vector2.right;
            var mainVelocity = aim.normalized * projectileSpeed.AtLevel(level);
            var damage = projectileDamage.AtLevel(level);
            var shot = 0;
            _poolWarning = false;
            _cooldown = fireInterval;
            for (var i = 0; i < _projectiles.Length && shot < shotCount; i++)
            {
                if (_projectiles[i].active) continue;
                ref var bullet = ref _projectiles[i];
                bullet.motion.position = playerPosition;
                bullet.motion.velocity = pattern.Velocity(mainVelocity, shot++);
                bullet.radius = radius;
                bullet.damage.value = damage;
                bullet.lifetime.remaining = projectileLifetime;
                bullet.floor = floor;
                bullet.active = true;
                bullet.view.transform.position = bullet.motion.position;
                bullet.view.transform.localScale = Vector3.one * (bullet.radius * 2f / _bulletSprite.bounds.size.x);
                bullet.view.enabled = true;
                ActiveProjectiles++;
                ProjectileFired?.Invoke(bullet.motion.position, bullet.motion.velocity);
            }
        }

        private void MoveEnemy(int index, ref Enemy enemy, Vector2 target, float dt)
        {
            if (enemySpeed <= 0f) return;
            var navigationRadius = enemyRadius + 0.005f;
            Vector2 destination;
            if (map.IsNavigationPathClear(enemy.floor, enemy.position, target, navigationRadius))
            {
                enemy.hasWaypoint = false;
                destination = target;
            }
            else
            {
                if (!_hasFlow || _flowFloor != enemy.floor || _flowRemaining <= 0f)
                {
                    using (FlowMarker.Auto())
                        _flowField.Rebuild(enemy.floor, target, navigationRadius);
                    FlowRebuilds++;
                    _flowFloor = enemy.floor;
                    _hasFlow = true;
                    _flowRemaining = repathInterval;
                }
                if (enemy.hasWaypoint && (enemy.waypointGeneration != FlowRebuilds ||
                    (enemy.waypoint - enemy.position).sqrMagnitude <= 0.000001f ||
                    !map.IsNavigationPathClear(enemy.floor, enemy.position, enemy.waypoint, navigationRadius)))
                    enemy.hasWaypoint = false;
                if (!enemy.hasWaypoint)
                {
                    if (!_flowField.TryGetWaypoint(enemy.floor, enemy.position, navigationRadius, out enemy.waypoint)) return;
                    enemy.waypointGeneration = FlowRebuilds;
                    enemy.hasWaypoint = true;
                }
                destination = enemy.waypoint;
            }
            var delta = destination - enemy.position;
            var distance = Mathf.Min(delta.magnitude, enemySpeed * dt);
            if (distance <= 0f) return;
            var desired = delta.normalized;
            var bestPosition = enemy.position;
            var bestScore = 0f;
            if (enemy.escapeTime > 0f)
            {
                var allowed = CrowdClearance(index, enemy.position, enemy.escapeDirection, distance);
                var next = enemy.position + enemy.escapeDirection * allowed;
                enemy.escapeTime -= dt;
                if (allowed > 0.00001f && map.IsNavigationPositionClear(enemy.floor, next, navigationRadius) &&
                    map.IsNavigationPathClear(enemy.floor, enemy.position, next, navigationRadius))
                {
                    enemy.position = next;
                    return;
                }
                enemy.escapeTime = 0f;
            }
            var escaping = enemy.stalledTime >= 0.75f;
            for (var attempt = 0; attempt < (escaping ? 7 : 5); attempt++)
            {
                var sign = ((index & 1) == 0 ? 1f : -1f) * (attempt % 2 == 1 ? 1f : -1f);
                var angle = attempt == 0 ? 0f : attempt <= 2 ? 45f * sign :
                    attempt <= 4 ? 90f * sign : 135f * sign;
                var radians = angle * Mathf.Deg2Rad;
                var direction = new Vector2(desired.x * Mathf.Cos(radians) - desired.y * Mathf.Sin(radians),
                    desired.x * Mathf.Sin(radians) + desired.y * Mathf.Cos(radians));
                var allowed = CrowdClearance(index, enemy.position, direction, distance);
                if (allowed <= 0.00001f) continue;
                var next = enemy.position + direction * allowed;
                if (!map.IsNavigationPositionClear(enemy.floor, next, navigationRadius) ||
                    !map.IsNavigationPathClear(enemy.floor, enemy.position, next, navigationRadius) ||
                    (enemy.hasWaypoint && attempt < 5 &&
                        !map.IsNavigationPathClear(enemy.floor, next, destination, navigationRadius))) continue;
                var score = allowed * (0.25f + 0.75f * Mathf.Max(0f, Vector2.Dot(direction, desired)));
                if (attempt >= 5) score = allowed * 0.1f;
                if (score <= bestScore) continue;
                bestScore = score;
                bestPosition = next;
                if (attempt >= 5)
                {
                    enemy.escapeDirection = direction;
                    enemy.escapeTime = 0.25f;
                }
                else enemy.escapeTime = 0f;
                if (attempt == 0 && allowed >= distance - 0.00001f) break;
            }
            var progress = Vector2.Dot(bestPosition - enemy.position, desired);
            enemy.stalledTime = progress > distance * 0.1f ? 0f : enemy.stalledTime + dt;
            enemy.position = bestPosition;
        }

        private float CrowdClearance(int index, Vector2 origin, Vector2 direction, float distance)
        {
            var end = origin + direction * distance;
            var diameter = enemyRadius * 2f;
            var minX = _crowd.Cell(Mathf.Min(origin.x, end.x) - diameter);
            var maxX = _crowd.Cell(Mathf.Max(origin.x, end.x) + diameter);
            var minY = _crowd.Cell(Mathf.Min(origin.y, end.y) - diameter);
            var maxY = _crowd.Cell(Mathf.Max(origin.y, end.y) + diameter);
            var allowed = distance;
            for (var y = minY; y <= maxY; y++)
                for (var x = minX; x <= maxX; x++)
                    for (var other = _crowd.Head(x, y); other >= 0; other = _crowd.Next(other))
                    {
                        if (other == index) continue;
                        var offset = origin - _enemies[other].position;
                        var radius = diameter + 0.0001f;
                        var c = offset.sqrMagnitude - radius * radius;
                        var b = Vector2.Dot(offset, direction);
                        if (b >= 0f) continue;
                        var discriminant = b * b - c;
                        if (discriminant < 0f) continue;
                        var hit = c <= 0f ? 0f : -b - Mathf.Sqrt(discriminant);
                        if (hit >= 0f) allowed = Mathf.Min(allowed, Mathf.Max(0f, hit - 0.0001f));
                    }
            return allowed;
        }

        private static float CircleIntersection(Vector2 origin, Vector2 direction, Vector2 center, float radius)
        {
            var offset = origin - center;
            var c = offset.sqrMagnitude - radius * radius;
            if (c <= 0f) return 0f;
            var b = Vector2.Dot(offset, direction);
            var discriminant = b * b - c;
            if (discriminant < 0f) return float.PositiveInfinity;
            var distance = -b - Mathf.Sqrt(discriminant);
            return distance >= 0f ? distance : float.PositiveInfinity;
        }

        private void ReleaseProjectile(int index)
        {
            _projectiles[index].active = false;
            _projectiles[index].view.enabled = false;
            ActiveProjectiles--;
        }

        private void OnDestroy()
        {
            if (map) map.PlayerDied -= OnPlayerDied;
            if (_bulletSprite) Destroy(_bulletSprite);
            if (_bulletTexture) Destroy(_bulletTexture);
        }

#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        private void ConfigureCrowdBenchmark()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-mathrun-crowd-count");
            var count = 100;
            if (index >= 0 && (index + 1 >= args.Length || Array.LastIndexOf(args, "-mathrun-crowd-count") != index ||
                !int.TryParse(args[index + 1], out count) || count < 1 || count > 100))
                throw new ArgumentException("Crowd benchmark count must be an integer from 1 to 100.");
            enemyRadius = 0.16f;
            enemySpeed = 0.6f;
            enemyHealth = 1000000f;
            playerMaxHealth = 1000000f;
            fireInterval = Array.IndexOf(args, "-mathrun-crowd-combat") >= 0 ? 0.02f : 100f;
            enemySpawns = new EnemySpawn[count];
            for (var i = 0; i < count; i++)
                enemySpawns[i] = new EnemySpawn
                {
                    position = new Vector2(3.8f + i % 10 * 0.36f, -3.8f + i / 10 * 0.36f),
                    floor = 0
                };
        }
#endif
    }
}
