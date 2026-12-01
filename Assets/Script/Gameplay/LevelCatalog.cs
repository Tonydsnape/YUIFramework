using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json.Linq;
using YUIFramework;
using YUIFramework.Configuration;

namespace MathRun.Gameplay
{
    public sealed class LevelDefinition
    {
        public int Id;
        public string ArenaResource;
        public int EnemyCount;
        public float SpawnMinPixels;
        public float SpawnMaxPixels;
        public float PlayerHealth;
        public float EnemyHealth;
        public float ProjectileDamage;
        public ScatterShotPattern StartingScatter;
        public float EnemyDamage;
        public float EnemyAttackInterval;
        public float EnemyAttackReach;
    }

    public sealed class LevelCatalog
    {
        public static readonly ConfigTable<LevelCatalog> Table = new ConfigTable<LevelCatalog>("Levels", true, Parse);
        private readonly Dictionary<int, LevelDefinition> _levels = new Dictionary<int, LevelDefinition>();
        public LevelDefinition Get(int id) => _levels.TryGetValue(id, out var level) ? level :
            throw new ConfigDataException($"Level {id} is not configured.");

        public static async UniTask<LevelCatalog> LoadAsync(CancellationToken token)
        {
            var resources = new UIResourceService();
            resources.Packages.Register(new ResourcesResourceProvider(), true);
            var configs = new ConfigService(new ResourceConfigSource(resources, prefix: "MathRunConfig/"),
                new ConfigCodec(), ConfigFormat.Json, new ConfigTable[] { Table });
            try { return (await configs.InitializeAsync(token)).Get(Table); }
            finally
            {
                try { await configs.ShutdownAsync(); }
                finally { await resources.ShutdownAsync(); }
            }
        }

        private static LevelCatalog Parse(JToken root)
        {
            var result = new LevelCatalog();
            foreach (var node in ConfigValue.EnumerateRows(root, 1, "Levels"))
            {
                var id = ConfigValue.ReadInt32(node.Keys[0], "level id");
                var context = $"Level {id}";
                var row = node.Row;
                var scatter = default(ScatterShotPattern);
                if (row["scatter"] != null)
                {
                    if (!(row["scatter"] is JObject settings))
                        throw new ConfigDataException($"{context}.scatter must be an object.");
                    var step = ConfigValue.ReadSingle(settings, "stepDegrees", context + ".scatter");
                    var rank = ConfigValue.ReadInt32(settings, "startingRank", context + ".scatter");
                    if (!ScatterShotPattern.IsValid(step, rank))
                        throw new ConfigDataException($"Invalid scatter step or starting rank for {context}.");
                    scatter = new ScatterShotPattern(step, rank);
                }
                var value = new LevelDefinition
                {
                    Id = id,
                    ArenaResource = ConfigValue.ReadString(row, "arenaResource", context),
                    EnemyCount = ConfigValue.ReadInt32(row, "enemyCount", context),
                    SpawnMinPixels = ConfigValue.ReadSingle(row, "spawnMinPixels", context),
                    SpawnMaxPixels = ConfigValue.ReadSingle(row, "spawnMaxPixels", context),
                    PlayerHealth = ConfigValue.ReadSingle(row, "playerHealth", context),
                    EnemyHealth = ConfigValue.ReadSingle(row, "enemyHealth", context),
                    ProjectileDamage = ConfigValue.ReadSingle(row, "projectileDamage", context),
                    StartingScatter = scatter,
                    EnemyDamage = ConfigValue.ReadSingle(row, "enemyDamage", context),
                    EnemyAttackInterval = ConfigValue.ReadSingle(row, "enemyAttackInterval", context),
                    EnemyAttackReach = ConfigValue.ReadSingle(row, "enemyAttackReach", context)
                };
                if (id < 1 || string.IsNullOrWhiteSpace(value.ArenaResource) ||
                    value.EnemyCount < 1 || value.EnemyCount > 1000 ||
                    !Positive(value.SpawnMinPixels) || !Positive(value.SpawnMaxPixels) ||
                    value.SpawnMaxPixels <= value.SpawnMinPixels || !Positive(value.PlayerHealth) ||
                    !Positive(value.EnemyHealth) || !Positive(value.ProjectileDamage) ||
                    !Positive(value.EnemyDamage) || !Positive(value.EnemyAttackInterval) ||
                    !Positive(value.EnemyAttackReach) || result._levels.ContainsKey(id))
                    throw new ConfigDataException($"Invalid configuration for {context}.");
                result._levels.Add(id, value);
            }
            if (result._levels.Count == 0) throw new ConfigDataException("Levels configuration is empty.");
            return result;
        }
        private static bool Positive(float value) => value > 0 && !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
