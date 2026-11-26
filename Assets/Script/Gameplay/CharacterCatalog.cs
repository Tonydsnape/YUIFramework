using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json.Linq;
using YUIFramework;
using YUIFramework.Configuration;

namespace MathRun.Gameplay
{
    public enum CharacterShape { Circle, Rectangle, Triangle }

    public sealed class CharacterLevel
    {
        public int Id { get; internal set; }
        public int Level { get; internal set; }
        public string Name { get; internal set; }
        public string LobbyName { get; internal set; }
        public string Description { get; internal set; }
        public string SkillTreeId { get; internal set; }
        public string SkillDescription { get; internal set; }
        public CharacterShape Shape { get; internal set; }
        public float MaxHealth { get; internal set; }
        public float AttackCooldown { get; internal set; }
        public float Attack { get; internal set; }
        public float Defense { get; internal set; }
        public float CriticalRate { get; internal set; }
        public float CriticalDamage { get; internal set; }
        public float MoveSpeed { get; internal set; }
    }

    public sealed class CharacterCatalog
    {
        public static readonly ConfigTable<CharacterCatalog> Table =
            new ConfigTable<CharacterCatalog>("Characters", true, Parse);
        private readonly Dictionary<int, SortedDictionary<int, CharacterLevel>> _rows =
            new Dictionary<int, SortedDictionary<int, CharacterLevel>>();
        private readonly List<int> _ids = new List<int>();
        public IReadOnlyList<int> Ids => _ids.AsReadOnly();

        public static async UniTask<CharacterCatalog> LoadAsync(CancellationToken token)
        {
            var resources = new UIResourceService();
            resources.Packages.Register(new ResourcesResourceProvider(), true);
            var configs = new ConfigService(new ResourceConfigSource(resources, prefix: "MathRunConfig/"),
                new ConfigCodec(), ConfigFormat.Json, new ConfigTable[] { Table });
            try
            {
                var snapshot = await configs.InitializeAsync(token);
                token.ThrowIfCancellationRequested();
                return snapshot.Get(Table);
            }
            finally
            {
                try { await configs.ShutdownAsync(); }
                finally { await resources.ShutdownAsync(); }
            }
        }

        public CharacterLevel Get(int id, int level)
        {
            if (!_rows.TryGetValue(id, out var levels) || !levels.TryGetValue(level, out var row))
                throw new ConfigDataException($"Character configuration not found: {id} / {level}.");
            return row;
        }

        private static CharacterCatalog Parse(JToken root)
        {
            var result = new CharacterCatalog();
            foreach (var node in ConfigValue.EnumerateRows(root, 2, "Characters"))
            {
                var id = ConfigValue.ReadInt32(node.Keys[0], "character id");
                var level = ConfigValue.ReadInt32(node.Keys[1], "character level");
                var row = node.Row;
                var context = $"Characters {id}/{level}";
                var shapeName = ConfigValue.ReadString(row, "shape", context);
                if (id <= 0 || level <= 0 || !Enum.TryParse(shapeName, false, out CharacterShape shape) ||
                    !Enum.IsDefined(typeof(CharacterShape), shape))
                    throw new ConfigDataException($"Invalid id, level or shape in {context}.");
                var entry = new CharacterLevel
                {
                    Id = id, Level = level, Shape = shape,
                    Name = ConfigValue.ReadString(row, "name", context),
                    LobbyName = ConfigValue.ReadString(row, "lobbyName", context),
                    Description = ConfigValue.ReadString(row, "description", context),
                    SkillTreeId = ConfigValue.ReadString(row, "skillTreeId", context),
                    SkillDescription = ConfigValue.ReadString(row, "skillDescription", context),
                    MaxHealth = ConfigValue.ReadSingle(row, "maxHealth", context),
                    AttackCooldown = ConfigValue.ReadSingle(row, "attackCooldown", context),
                    Attack = ConfigValue.ReadSingle(row, "attack", context),
                    Defense = ConfigValue.ReadSingle(row, "defense", context),
                    CriticalRate = ConfigValue.ReadSingle(row, "criticalRate", context),
                    CriticalDamage = ConfigValue.ReadSingle(row, "criticalDamage", context),
                    MoveSpeed = ConfigValue.ReadSingle(row, "moveSpeed", context)
                };
                if (string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.LobbyName) ||
                    string.IsNullOrWhiteSpace(entry.SkillTreeId) ||
                    entry.MaxHealth <= 0 || entry.AttackCooldown <= 0 || entry.Attack < 0 ||
                    entry.Defense < 0 || entry.CriticalRate < 0 || entry.CriticalRate > 1 ||
                    entry.CriticalDamage < 1 || entry.MoveSpeed <= 0)
                    throw new ConfigDataException($"Invalid character attributes in {context}.");
                if (!result._rows.TryGetValue(id, out var levels))
                {
                    levels = new SortedDictionary<int, CharacterLevel>();
                    result._rows.Add(id, levels);
                    result._ids.Add(id);
                }
                if (levels.ContainsKey(level)) throw new ConfigDataException($"Duplicate character level {context}.");
                levels.Add(level, entry);
            }
            if (result._rows.Count == 0) throw new ConfigDataException("Characters configuration is empty.");
            result._ids.Sort();
            foreach (var id in result._ids)
                if (!result._rows[id].ContainsKey(1))
                    throw new ConfigDataException($"Character {id} is missing level 1.");
            return result;
        }
    }
}
