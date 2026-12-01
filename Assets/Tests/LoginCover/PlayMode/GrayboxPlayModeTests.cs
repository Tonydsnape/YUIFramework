using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Cysharp.Threading.Tasks;
using MathRun.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using YUIFramework;
using YooAsset;

public sealed class GrayboxDestroyProbe : MonoBehaviour
{
    public Action OnDestroyed;
    private void OnDestroy() => OnDestroyed?.Invoke();
}

public sealed class GrayboxPlayModeTests
{
    [Test]
    public void ObstaclesKeepSlicedBordersAndCollisionDimensions()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
        var names = new[] { "ObstacleA", "ObstacleB", "ObstacleC", "UpperObstacle",
            "Floor0BoundaryLeft", "Floor0BoundaryRight", "Floor0BoundaryTop", "Floor0BoundaryBottom",
            "Floor1BoundaryLeft", "Floor1BoundaryRight", "Floor1BoundaryTop", "Floor1BoundaryBottom",
            "Floor0Cliff", "Floor1Cliff", "Floor0River", "Floor1River", "RampDown", "Ladder/RampArea" };
        var sizes = new[] { new Vector2(1, 4), new Vector2(2, 1), new Vector2(4, 1), new Vector2(1, 2),
            new Vector2(.5f, 10), new Vector2(.5f, 10), new Vector2(15.5f, .5f), new Vector2(15.5f, .5f),
            new Vector2(.5f, 10), new Vector2(.5f, 10), new Vector2(15.5f, .5f), new Vector2(15.5f, .5f),
            new Vector2(1.7f, 1.4f), new Vector2(1.7f, 1.4f), new Vector2(1.6f, 1.5f),
            new Vector2(1.6f, 1.5f), new Vector2(2.5f, .6f), new Vector2(2.5f, .6f) };
        var arena = UnityEngine.Object.Instantiate(prefab);
        try
        {
            Physics2D.SyncTransforms();
            for (var i = 0; i < names.Length; i++)
            {
                var obstacle = arena.transform.Find(names[i]);
                var renderer = obstacle.GetComponent<SpriteRenderer>();
                var collider = obstacle.GetComponent<BoxCollider2D>();
                Assert.That(renderer.sprite.border.sqrMagnitude, Is.GreaterThan(0), names[i] + " needs a bordered sprite.");
                Assert.That(renderer.drawMode, Is.EqualTo(SpriteDrawMode.Sliced));
                Assert.That(obstacle.localScale, Is.EqualTo(Vector3.one));
                Assert.That(renderer.size, Is.EqualTo(sizes[i]));
                Assert.That(renderer.bounds.size.x, Is.EqualTo(sizes[i].x).Within(0.001f));
                Assert.That(renderer.bounds.size.y, Is.EqualTo(sizes[i].y).Within(0.001f));
                if (collider)
                {
                    Assert.That(collider.size.x, Is.EqualTo(sizes[i].x).Within(.001f));
                    Assert.That(collider.size.y, Is.EqualTo(sizes[i].y).Within(.001f));
                    Assert.That(collider.bounds.size.x, Is.EqualTo(sizes[i].x).Within(0.001f));
                    Assert.That(collider.bounds.size.y, Is.EqualTo(sizes[i].y).Within(0.001f));
                }
                else Assert.That(names[i], Is.EqualTo("Ladder/RampArea"));
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(arena);
        }
    }

    [UnityTest]
    public IEnumerator DefaultCombatFiresRepeatedlyAndKillsEnemies() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Default combat test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            var shots = 0;
            combat.ProjectileFired += (_, __) => shots++;
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.LivingEnemies > 0).Timeout(TimeSpan.FromSeconds(5));
            var initial = combat.LivingEnemies;
            await UniTask.WaitUntil(() => shots >= 4 && combat.LivingEnemies < initial).Timeout(TimeSpan.FromSeconds(8));
            Assert.That(arena.GetComponent<GrayboxFloorMap>().IsDead, Is.False);
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator DefaultCrowdMakesProgressAroundTerrain() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Default crowd test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemyHealth").floatValue = 100000;
            data.FindProperty("playerMaxHealth").floatValue = 100000;
            data.FindProperty("fireInterval").floatValue = 100;
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.LivingEnemies == 5).Timeout(TimeSpan.FromSeconds(5));
            var enemies = EnemyViews(arena);
            var initial = enemies.ConvertAll(enemy => (Vector2)enemy.position);
            var map = arena.GetComponent<GrayboxFloorMap>();
            var deadline = Time.realtimeSinceStartup + 10;
            await UniTask.WaitUntil(() =>
            {
                for (var i = 0; i < enemies.Count; i++)
                {
                    Assert.That(map.IsNavigationPositionClear(0, enemies[i].position, 0.35f), Is.True);
                    for (var j = 0; j < i; j++)
                        Assert.That(Vector2.Distance(enemies[i].position, enemies[j].position),
                            Is.GreaterThanOrEqualTo(0.699f));
                }
                return Time.realtimeSinceStartup >= deadline;
            });
            for (var i = 2; i < enemies.Count; i++)
                Assert.That(Vector2.Distance(initial[i], enemies[i].position), Is.GreaterThan(1.5f),
                    "Default enemy " + i + " stalled: " + string.Join(", ", enemies.ConvertAll(e => e.position.ToString("F3"))));
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator CrowdUpdatesEveryEnemyOncePerPhysicsStep() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Crowd update test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 1;
            data.FindProperty("enemyHealth").floatValue = 100000;
            data.FindProperty("fireInterval").floatValue = 100;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 4;
            var positions = new[] { new Vector2(-2, -1), new Vector2(-2, -2),
                new Vector2(-1, -2), new Vector2(-1, -1) };
            for (var i = 0; i < positions.Length; i++)
            {
                var spawn = spawns.GetArrayElementAtIndex(i);
                spawn.FindPropertyRelative("position").vector2Value = positions[i];
                spawn.FindPropertyRelative("floor").intValue = 0;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.LivingEnemies == positions.Length).Timeout(TimeSpan.FromSeconds(5));
            combat.enabled = false;
            var enemies = EnemyViews(arena);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(GrayboxCombat).GetField("_crowdOrder", flags).SetValue(combat, 0);
            for (var step = 0; step < positions.Length; step++)
            {
                var before = new Vector2[enemies.Count];
                for (var i = 0; i < enemies.Count; i++) before[i] = enemies[i].position;
                typeof(GrayboxCombat).GetMethod("TickCombat", flags).Invoke(combat, null);
                for (var i = 0; i < enemies.Count; i++)
                {
                    var distance = Vector2.Distance(before[i], enemies[i].position);
                    Assert.That(distance, Is.EqualTo(Time.fixedDeltaTime).Within(0.001f),
                        "Every unobstructed enemy must advance exactly once.");
                }
                Assert.That((int)typeof(GrayboxCombat).GetField("_crowdOrder", flags).GetValue(combat),
                    Is.EqualTo((step + 1) % positions.Length));
            }
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator CrowdSharesFlowAndNavigatesAroundWallWithoutOverlapping() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Crowd wall test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 2;
            data.FindProperty("enemyHealth").floatValue = 100000;
            data.FindProperty("playerMaxHealth").floatValue = 100000;
            data.FindProperty("fireInterval").floatValue = 100;
            data.FindProperty("repathInterval").floatValue = 0.75f;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 6;
            for (var i = 0; i < spawns.arraySize; i++)
            {
                var spawn = spawns.GetArrayElementAtIndex(i);
                spawn.FindPropertyRelative("position").vector2Value = new Vector2(4.2f + i % 3 * 0.8f,
                    i / 3 == 0 ? -1 : 0);
                spawn.FindPropertyRelative("floor").intValue = 0;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.LivingEnemies == 6).Timeout(TimeSpan.FromSeconds(5));
            var enemies = EnemyViews(arena);
            var map = arena.GetComponent<GrayboxFloorMap>();
            var started = Time.realtimeSinceStartup;
            await UniTask.WaitUntil(() =>
            {
                var crossed = 0;
                for (var i = 0; i < enemies.Count; i++)
                {
                    if (enemies[i].position.x < 2) crossed++;
                    Assert.That(map.IsNavigationPositionClear(0, enemies[i].position, 0.35f), Is.True,
                        "Enemy " + i + " overlaps terrain at " + enemies[i].position);
                    for (var j = 0; j < i; j++)
                        Assert.That(Vector2.Distance(enemies[i].position, enemies[j].position),
                            Is.GreaterThanOrEqualTo(0.699f), "Enemy circles must not overlap.");
                }
                if (Time.realtimeSinceStartup - started > 15)
                    Assert.Fail("Crowd did not navigate around the wall: " +
                        string.Join(", ", enemies.ConvertAll(enemy => enemy.position.ToString("F3"))));
                return crossed >= 3;
            });
            Assert.That(combat.FlowRebuilds, Is.GreaterThan(0));
            Assert.That(combat.FlowRebuilds,
                Is.LessThanOrEqualTo(Mathf.CeilToInt((Time.realtimeSinceStartup - started) / 0.75f) + 2),
                "The flow field should be shared rather than rebuilt for each enemy.");
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator CrowdQueuesThroughNarrowPassageWithoutOverlapping() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Crowd passage test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 2;
            data.FindProperty("enemyHealth").floatValue = 100000;
            data.FindProperty("playerMaxHealth").floatValue = 100000;
            data.FindProperty("fireInterval").floatValue = 100;
            data.FindProperty("navigationOrigin").vector2Value = new Vector2(-1, -5);
            data.FindProperty("navigationSize").vector2Value = new Vector2(8, 10);
            data.FindProperty("navigationCellSize").floatValue = 0.25f;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 3;
            for (var i = 0; i < spawns.arraySize; i++)
            {
                var spawn = spawns.GetArrayElementAtIndex(i);
                spawn.FindPropertyRelative("position").vector2Value = new Vector2(4 + i * 0.8f, 0);
                spawn.FindPropertyRelative("floor").intValue = 0;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            var wallTop = arena.transform.Find("ObstacleA");
            wallTop.position = new Vector3(2.5f, 2.75f, 0);
            ResizeObstacle(wallTop, new Vector2(0.5f, 4.5f));
            var wallBottom = arena.transform.Find("ObstacleB");
            wallBottom.position = new Vector3(2.5f, -2.75f, 0);
            ResizeObstacle(wallBottom, new Vector2(0.5f, 4.5f));
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.LivingEnemies == 3).Timeout(TimeSpan.FromSeconds(5));
            var enemies = EnemyViews(arena);
            var map = arena.GetComponent<GrayboxFloorMap>();
            var deadline = Time.realtimeSinceStartup + 12;
            await UniTask.WaitUntil(() =>
            {
                var crossed = 0;
                for (var i = 0; i < enemies.Count; i++)
                {
                    if (enemies[i].position.x < 2) crossed++;
                    Assert.That(map.IsNavigationPositionClear(0, enemies[i].position, 0.35f), Is.True,
                        "Enemy " + i + " overlaps terrain at " + enemies[i].position);
                    for (var j = 0; j < i; j++)
                        Assert.That(Vector2.Distance(enemies[i].position, enemies[j].position),
                            Is.GreaterThanOrEqualTo(0.699f), "Enemies must queue without overlapping.");
                }
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("Crowd did not pass through the corridor.");
                return crossed >= 2;
            });
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    private static List<Transform> EnemyViews(GameObject arena)
    {
        var result = new List<Transform>();
        foreach (Transform child in arena.transform)
            if (child.name == "Enemy") result.Add(child);
        return result;
    }

    private static void ResizeObstacle(Transform obstacle, Vector2 size)
    {
        obstacle.GetComponent<SpriteRenderer>().size = size;
        obstacle.GetComponent<BoxCollider2D>().size = size;
    }

    [UnityTest]
    public IEnumerator FastCrowdCannotPassThroughEachOther() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Fast crowd test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 100;
            data.FindProperty("enemyHealth").floatValue = 100000;
            data.FindProperty("playerMaxHealth").floatValue = 100000;
            data.FindProperty("fireInterval").floatValue = 100;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 2;
            for (var i = 0; i < spawns.arraySize; i++)
            {
                var spawn = spawns.GetArrayElementAtIndex(i);
                spawn.FindPropertyRelative("position").vector2Value = new Vector2(i == 0 ? -2 : 2, 0);
                spawn.FindPropertyRelative("floor").intValue = 0;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.LivingEnemies == 2).Timeout(TimeSpan.FromSeconds(5));
            var enemies = EnemyViews(arena);
            var deadline = Time.realtimeSinceStartup + 0.5f;
            await UniTask.WaitUntil(() =>
            {
                Assert.That(Vector2.Distance(enemies[0].position, enemies[1].position), Is.GreaterThanOrEqualTo(0.699f),
                    "Fast enemies must not tunnel through one another.");
                return Time.realtimeSinceStartup >= deadline;
            });
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator ContactEnemyPathsAroundWallAndDamagesPlayer() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Enemy path test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 2;
            data.FindProperty("enemyHealth").floatValue = 10000;
            data.FindProperty("enemyContactDamage").floatValue = 7;
            data.FindProperty("playerMaxHealth").floatValue = 50;
            data.FindProperty("fireInterval").floatValue = 100;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 1;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("position").vector2Value = new Vector2(4, 0);
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("floor").intValue = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            arena.transform.Find("Floor0River").position = new Vector3(1.5f, 0, 0);
            var damageEvents = 0;
            combat.PlayerHealthChanged += (_, __) => damageEvents++;
            root.SetActive(true);
            var map = arena.GetComponent<GrayboxFloorMap>();
            var deadline = Time.realtimeSinceStartup + 10;
            await UniTask.WaitUntil(() =>
            {
                var enemy = arena.transform.Find("Enemy");
                if (enemy)
                    Assert.That(map.IsNavigationPositionClear(0, enemy.position, 0.35f), Is.True,
                        "Enemy must stay clear of obstacles and hazards while navigating: " + enemy.position);
                if (Time.realtimeSinceStartup > deadline) Assert.Fail("Enemy did not reach the player.");
                return damageEvents > 0;
            });
            Assert.That(combat.PlayerHealth, Is.EqualTo(43));
            Assert.That(arena.transform.Find("Enemy").position.x, Is.LessThan(2),
                "The enemy must navigate around the wall before reaching the player.");
            Assert.That(arena.GetComponent<GrayboxFloorMap>().IsDead, Is.False);
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator ContactDamageHasSharedCooldownAndKillsOnlyOnSameFloor() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Enemy contact test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 0;
            data.FindProperty("enemyHealth").floatValue = 10000;
            data.FindProperty("enemyContactDamage").floatValue = 10;
            data.FindProperty("playerMaxHealth").floatValue = 15;
            data.FindProperty("contactDamageInterval").floatValue = 0.5f;
            data.FindProperty("fireInterval").floatValue = 100;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 2;
            for (var i = 0; i < spawns.arraySize; i++)
            {
                var spawn = spawns.GetArrayElementAtIndex(i);
                spawn.FindPropertyRelative("position").vector2Value = Vector2.zero;
                spawn.FindPropertyRelative("floor").intValue = i;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            var map = arena.GetComponent<GrayboxFloorMap>();
            GrayboxDeathCause? cause = null;
            map.PlayerDied += value => cause = value;
            var damageEvents = 0;
            combat.PlayerHealthChanged += (_, __) => damageEvents++;
            root.SetActive(true);
            await UniTask.WaitUntil(() => damageEvents == 1).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(combat.PlayerHealth, Is.EqualTo(5));
            var healthFill = arena.GetComponentInChildren<PlayerMotor2D>().transform.Find("Health fill");
            Assert.That(healthFill.localScale.x * healthFill.GetComponent<SpriteRenderer>().sprite.bounds.size.x,
                Is.EqualTo(0.9f / 3f).Within(0.001f));
            await UniTask.Delay(TimeSpan.FromSeconds(0.15));
            Assert.That(damageEvents, Is.EqualTo(1));
            Assert.That(map.IsDead, Is.False);
            await UniTask.WaitUntil(() => map.IsDead).Timeout(TimeSpan.FromSeconds(3));
            Assert.That(damageEvents, Is.EqualTo(2));
            Assert.That(combat.PlayerHealth, Is.Zero);
            Assert.That(cause, Is.EqualTo(GrayboxDeathCause.EnemyContact));
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator EnemyWaitsForRouteAndReplansWhenObstacleMoves() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Enemy blocked path test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 2;
            data.FindProperty("enemyHealth").floatValue = 10000;
            data.FindProperty("fireInterval").floatValue = 100;
            data.FindProperty("repathInterval").floatValue = 0.25f;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 1;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("position").vector2Value = new Vector2(4, 0);
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("floor").intValue = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            var wall = arena.transform.Find("ObstacleA");
            ResizeObstacle(wall, new Vector2(1, 10));
            root.SetActive(true);
            await UniTask.Delay(TimeSpan.FromSeconds(0.8));
            Assert.That(combat.PlayerHealth, Is.EqualTo(100));
            Assert.That(arena.transform.Find("Enemy").position.x, Is.GreaterThan(3.5f),
                "An unreachable target must not make the enemy cross a wall.");
            ResizeObstacle(wall, new Vector2(1, 4));
            Physics2D.SyncTransforms();
            await UniTask.WaitUntil(() => combat.PlayerHealth < 100).Timeout(TimeSpan.FromSeconds(10));
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator EnemyReachesPlayerAfterTargetMovesDuringFlowNavigation() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Moving flow target test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 2;
            data.FindProperty("enemyHealth").floatValue = 100000;
            data.FindProperty("playerMaxHealth").floatValue = 100000;
            data.FindProperty("fireInterval").floatValue = 100;
            data.FindProperty("repathInterval").floatValue = 0.25f;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 1;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("position").vector2Value = new Vector2(4, 0);
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("floor").intValue = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
            var input = arena.GetComponentInChildren<PlayerInput2D>(true);
            input.enabled = false;
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.FlowRebuilds > 0).Timeout(TimeSpan.FromSeconds(5));
            input.GetComponent<Rigidbody2D>().position = new Vector2(-1, -1);
            await UniTask.WaitUntil(() => combat.PlayerHealth < 100000).Timeout(TimeSpan.FromSeconds(12));
            Assert.That(Vector2.Distance(arena.transform.Find("Enemy").position, new Vector2(-1, -1)),
                Is.LessThan(0.9f), "Enemy should pursue the player's new position.");
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator OtherFloorContactCannotDamagePlayer() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Other floor contact test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 0;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 1;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("position").vector2Value = Vector2.zero;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("floor").intValue = 1;
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            root.SetActive(true);
            await UniTask.Delay(TimeSpan.FromSeconds(0.3));
            Assert.That(combat.PlayerHealth, Is.EqualTo(100));
            Assert.That(arena.GetComponent<GrayboxFloorMap>().IsDead, Is.False);
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [Test]
    public void CombatValuesUseLinearLevelGrowth()
    {
        var value = new LinearCombatValue { baseValue = 10, perLevel = 2.5f };
        Assert.That(value.AtLevel(1), Is.EqualTo(10));
        Assert.That(value.AtLevel(4), Is.EqualTo(17.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => value.AtLevel(0));
    }

    [TestCase(10f, 9, 90f)]
    [TestCase(22f, 4, 88f)]
    [TestCase(22.5f, 4, 90f)]
    public void ScatterUpgradesAddSymmetricPairsWithoutPassingRightAngles(float step, int cap, float outer)
    {
        var pattern = new ScatterShotPattern(step, 0);
        var main = new Vector2(-3, 4);
        for (var rank = 0; rank <= cap; rank++)
        {
            if (rank > 0) Assert.That(pattern.TryUpgrade(), Is.True);
            Assert.That(pattern.ShotCount, Is.EqualTo(1 + rank * 2));
            Assert.That(pattern.Velocity(main, 0), Is.EqualTo(main));
            for (var pair = 1; pair <= rank; pair++)
            {
                var left = pattern.Velocity(main, pair * 2 - 1);
                var right = pattern.Velocity(main, pair * 2);
                Assert.That(Vector2.SignedAngle(main, left), Is.EqualTo(pair * step).Within(.001f));
                Assert.That(Vector2.SignedAngle(main, right), Is.EqualTo(-pair * step).Within(.001f));
                Assert.That(left.magnitude, Is.EqualTo(main.magnitude).Within(.0001f));
                Assert.That(right.magnitude, Is.EqualTo(main.magnitude).Within(.0001f));
            }
        }
        Assert.That(pattern.TryUpgrade(), Is.False);
        Assert.That(Vector2.SignedAngle(main, pattern.Velocity(main, pattern.ShotCount - 1)),
            Is.EqualTo(-outer).Within(.001f));
    }

    [UnityTest]
    public IEnumerator ScatterFiresOneVolleyPerCooldownAndUpgradesTheNextVolley() => UniTask.ToCoroutine(async () =>
    {
        var definition = (await LevelCatalog.LoadAsync(System.Threading.CancellationToken.None)).Get(1);
        var reference = Resources.Load<LevelArenaReference>(definition.ArenaResource);
        var arena = UnityEngine.Object.Instantiate(reference.arena);
        try
        {
            var combat = arena.GetComponent<GrayboxCombat>();
            combat.ConfigureLevel(definition);
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 0;
            data.FindProperty("enemyHealth").floatValue = 100;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 1;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("position").vector2Value = new Vector2(-2, 0);
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>().enabled = false;
            var velocities = new List<Vector2>();
            var times = new List<float>();
            combat.ProjectileFired += (_, velocity) => { velocities.Add(velocity); times.Add(Time.fixedTime); };
            await UniTask.WaitUntil(() => velocities.Count >= 3).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(combat.TryUpgradeScatter(), Is.True);
            await UniTask.WaitUntil(() => velocities.Count >= 8).Timeout(TimeSpan.FromSeconds(5));
            var angles = new[] { 0, 10, -10, 0, 10, -10, 20, -20 };
            for (var i = 0; i < angles.Length; i++)
            {
                Assert.That(Vector2.SignedAngle(Vector2.left, velocities[i]), Is.EqualTo(angles[i]).Within(.001f));
                Assert.That(times[i], Is.EqualTo(i < 3 ? times[0] : times[3]));
            }
            Assert.That(times[3] - times[0], Is.GreaterThanOrEqualTo(.5f - .001f));
            Assert.That(definition.StartingScatter.Rank, Is.EqualTo(1), "Upgrading a run must not mutate its config.");
        }
        finally { arena.SetActive(false); UnityEngine.Object.Destroy(arena); }
    });

    [UnityTest]
    public IEnumerator CombatTargetsNearestSameFloorAndKillsWithLeveledDamage() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Combat test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("level").intValue = 2;
            data.FindProperty("enemyHealth").floatValue = 11;
            data.FindProperty("fireInterval").floatValue = 1;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 3;
            var positions = new[] { new Vector2(0, -2), new Vector2(0, 3.5f), new Vector2(0.5f, 0) };
            for (var i = 0; i < spawns.arraySize; i++)
            {
                var spawn = spawns.GetArrayElementAtIndex(i);
                spawn.FindPropertyRelative("position").vector2Value = positions[i];
                spawn.FindPropertyRelative("floor").intValue = i == 2 ? 1 : 0;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            Vector2? shotVelocity = null;
            combat.ProjectileFired += (_, velocity) => { if (!shotVelocity.HasValue) shotVelocity = velocity; };
            var kills = 0;
            combat.EnemyKilled += () => kills++;
            root.SetActive(true);
            await UniTask.WaitUntil(() => shotVelocity.HasValue).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(shotVelocity.Value.x, Is.EqualTo(0).Within(0.01f));
            Assert.That(shotVelocity.Value.y, Is.EqualTo(-8.5f).Within(0.01f),
                "The closer enemy on another floor must not be targeted.");
            var projectile = arena.transform.Find("Projectile").GetComponent<SpriteRenderer>();
            Assert.That(projectile.transform.localScale.x * projectile.sprite.bounds.size.x,
                Is.EqualTo(0.26f).Within(0.001f));
            var enemy = arena.transform.Find("Enemy");
            Assert.That(enemy.position.y, Is.GreaterThan(-2f), "Enemy should slowly approach the player.");
            await UniTask.WaitUntil(() => kills == 1).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(combat.LivingEnemies, Is.EqualTo(2), "Level 2 damage must kill an 11 HP enemy in one hit.");
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator CombatPrefersVisibleEnemyAndKeepsFiringWhenAllAreBlocked() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Combat line of sight test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 0;
            data.FindProperty("enemyHealth").floatValue = 10;
            data.FindProperty("fireInterval").floatValue = 0.2f;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 2;
            var positions = new[] { new Vector2(4, 0), new Vector2(-4, -2) };
            for (var i = 0; i < positions.Length; i++)
            {
                var spawn = spawns.GetArrayElementAtIndex(i);
                spawn.FindPropertyRelative("position").vector2Value = positions[i];
                spawn.FindPropertyRelative("floor").intValue = 0;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            var shots = 0;
            Vector2 firstVelocity = Vector2.zero;
            combat.ProjectileFired += (_, velocity) => { if (shots++ == 0) firstVelocity = velocity; };
            root.SetActive(true);
            await UniTask.WaitUntil(() => combat.LivingEnemies == 1).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(firstVelocity.x, Is.LessThan(0), "The nearer enemy behind a wall must not block a clear target.");
            var shotsAfterKill = shots;
            await UniTask.WaitUntil(() => shots >= shotsAfterKill + 2).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(combat.LivingEnemies, Is.EqualTo(1));
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator FastProjectileIsBlockedBySameFloorObstacle() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Combat obstacle test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("enemySpeed").floatValue = 0;
            data.FindProperty("enemyHealth").floatValue = 1;
            data.FindProperty("fireInterval").floatValue = 0.2f;
            data.FindProperty("projectileCapacity").intValue = 1;
            data.FindProperty("projectileSpeed").FindPropertyRelative("baseValue").floatValue = 200;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 1;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("position").vector2Value = new Vector2(4, 0);
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("floor").intValue = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
            arena.GetComponentInChildren<PlayerInput2D>(true).enabled = false;
            var shots = 0;
            combat.ProjectileFired += (_, __) => shots++;
            root.SetActive(true);
            await UniTask.WaitUntil(() => shots >= 2).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(combat.LivingEnemies, Is.EqualTo(1),
                "Fast projectiles must not pass through the same-floor obstacle.");
            arena.transform.Find("ObstacleA").position = new Vector3(3, 3, 0);
            Physics2D.SyncTransforms();
            await UniTask.WaitUntil(() => combat.LivingEnemies == 0).Timeout(TimeSpan.FromSeconds(5));
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator ProjectileKeepsItsInitialDirectionWhenPlayerMoves() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Straight projectile test root");
        root.SetActive(false);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameContent/Gameplay/GrayboxArena.prefab");
            Assert.That(prefab, Is.Not.Null);
            var arena = UnityEngine.Object.Instantiate(prefab, root.transform);
            var combat = arena.GetComponent<GrayboxCombat>();
            var data = new SerializedObject(combat);
            data.FindProperty("fireInterval").floatValue = 5;
            data.FindProperty("projectileSpeed").FindPropertyRelative("baseValue").floatValue = 2;
            var spawns = data.FindProperty("enemySpawns");
            spawns.arraySize = 1;
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("position").vector2Value = new Vector2(4, -2);
            spawns.GetArrayElementAtIndex(0).FindPropertyRelative("floor").intValue = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
            var input = arena.GetComponentInChildren<PlayerInput2D>(true);
            input.enabled = false;
            Vector2? velocity = null;
            combat.ProjectileFired += (_, direction) => velocity = direction;
            root.SetActive(true);
            await UniTask.WaitUntil(() => velocity.HasValue).Timeout(TimeSpan.FromSeconds(5));
            var projectile = arena.transform.Find("Projectile");
            var start = (Vector2)projectile.position;
            input.GetComponent<Rigidbody2D>().position = new Vector2(-2, 0);
            await UniTask.Delay(TimeSpan.FromSeconds(0.3));
            Assert.That(combat.ActiveProjectiles, Is.EqualTo(1));
            var delta = (Vector2)projectile.position - start;
            Assert.That(delta.magnitude, Is.GreaterThan(0.4f));
            Assert.That(delta.x * velocity.Value.y - delta.y * velocity.Value.x, Is.EqualTo(0).Within(0.001f),
                "A fired projectile must not turn toward a moving target.");
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator MovementPassesOtherFloorObstacleAndStopsAfterChangingFloor() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Floor collision test");
        root.SetActive(false);
        try
        {
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            var player = new GameObject("Player");
            player.transform.SetParent(root.transform, false);
            var body = player.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            body.position = new Vector2(-2, 0);
            var playerCollider = player.AddComponent<CircleCollider2D>();
            playerCollider.radius = 0.2f;
            var input = player.AddComponent<PlayerInput2D>();
            var inputData = new SerializedObject(input);
            inputData.FindProperty("gameplayCamera").objectReferenceValue = camera;
            inputData.ApplyModifiedPropertiesWithoutUndo();
            input.enabled = false;
            var motor = player.GetComponent<PlayerMotor2D>();

            var wall = new GameObject("Upper floor wall");
            wall.transform.SetParent(root.transform, false);
            var wallCollider = wall.AddComponent<BoxCollider2D>();
            wallCollider.size = new Vector2(0.5f, 4);
            var ramp = new GameObject("Ramp");
            ramp.transform.SetParent(root.transform, false);
            ramp.transform.localPosition = new Vector3(2, 0, 0);
            var rampCollider = ramp.AddComponent<BoxCollider2D>();
            rampCollider.isTrigger = true;
            rampCollider.size = new Vector2(0.5f, 1);

            var map = root.AddComponent<GrayboxFloorMap>();
            var data = new SerializedObject(map);
            data.FindProperty("player").objectReferenceValue = input;
            data.FindProperty("playerCollider").objectReferenceValue = playerCollider;
            var floors = data.FindProperty("floors");
            floors.arraySize = 2;
            for (var i = 0; i < 2; i++)
            {
                var floor = floors.GetArrayElementAtIndex(i);
                floor.FindPropertyRelative("id").intValue = i;
                var obstacles = floor.FindPropertyRelative("obstacles");
                obstacles.arraySize = i;
                if (i == 1) obstacles.GetArrayElementAtIndex(0).objectReferenceValue = wallCollider;
                floor.FindPropertyRelative("visuals").arraySize = 0;
                floor.FindPropertyRelative("hazards").arraySize = 0;
            }
            var connections = data.FindProperty("connections");
            connections.arraySize = 1;
            var connection = connections.GetArrayElementAtIndex(0);
            connection.FindPropertyRelative("area").objectReferenceValue = rampCollider;
            connection.FindPropertyRelative("fromFloor").intValue = 0;
            connection.FindPropertyRelative("toFloor").intValue = 1;
            data.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);

            motor.SetMoveInput(Vector2.right);
            await UniTask.WaitUntil(() => map.CurrentFloor == 1).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(body.position.x, Is.GreaterThan(1),
                "The upper floor wall must not block movement on the lower floor.");
            motor.SetMoveInput(Vector2.left);
            await UniTask.Delay(TimeSpan.FromSeconds(1));
            Assert.That(body.position.x, Is.InRange(0.4f, 0.55f),
                "The same wall must block movement after changing floors.");
            Assert.That(map.CurrentFloor, Is.EqualTo(1));
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator MovingThroughOverlappingRampsIgnoresTheWrongFloor() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        var oldBackground = InputSystem.settings.backgroundBehavior;
        var oldEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var gamepad = InputSystem.AddDevice<Gamepad>();
        GrayboxGameEntry entry = null;
        try
        {
            await EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
            entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>())
                .Timeout(TimeSpan.FromSeconds(20));
            var map = UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>();
            var motor = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>();
            var body = motor.GetComponent<Rigidbody2D>();
            GameObject.Find("RampDown").transform.position = new Vector3(0, 0.65f, 0);
            Physics2D.SyncTransforms();
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(map.CurrentFloor, Is.Zero);
            InputSystem.QueueStateEvent(gamepad, new GamepadState { leftStick = Vector2.up });
            await UniTask.WaitUntil(() => map.CurrentFloor == 1).Timeout(TimeSpan.FromSeconds(3));
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            await UniTask.Delay(TimeSpan.FromSeconds(0.15));
            Assert.That(map.CurrentFloor, Is.EqualTo(1), "Overlapping ramps must not bounce the player back.");
            Assert.That(body.position.y, Is.GreaterThan(0.3f));
        }
        finally
        {
            if (entry) UnityEngine.Object.Destroy(entry.gameObject);
            InputSystem.RemoveDevice(gamepad);
            InputSystem.settings.backgroundBehavior = oldBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
        }
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
    });

    [UnityTest]
    public IEnumerator MovingIntoCliffAndRiverCausesDeath() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        var oldBackground = InputSystem.settings.backgroundBehavior;
        var oldEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var gamepad = InputSystem.AddDevice<Gamepad>();
        try
        {
            foreach (var cause in new[] { GrayboxDeathCause.Cliff, GrayboxDeathCause.River })
            {
                await EditorSceneManager.LoadSceneAsyncInPlayMode(
                    "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
                var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
                try
                {
                    await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>())
                        .Timeout(TimeSpan.FromSeconds(20));
                    var map = UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>();
                    var motor = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>();
                    var body = motor.GetComponent<Rigidbody2D>();
                    body.position = cause == GrayboxDeathCause.Cliff
                        ? new Vector2(-3.4f, -2.5f) : new Vector2(3.5f, 2.5f);
                    await UniTask.Delay(TimeSpan.FromSeconds(0.1));
                    Assert.That(map.IsDead, Is.False);
                    GrayboxDeathCause? observed = null;
                    map.PlayerDied += value => observed = value;
                    var start = body.position.x;
                    InputSystem.QueueStateEvent(gamepad, new GamepadState
                    {
                        leftStick = cause == GrayboxDeathCause.Cliff ? Vector2.left : Vector2.right
                    });
                    await UniTask.WaitUntil(() => map.IsDead).Timeout(TimeSpan.FromSeconds(3));
                    InputSystem.QueueStateEvent(gamepad, new GamepadState());
                    Assert.That(observed, Is.EqualTo(cause));
                    Assert.That(Mathf.Abs(body.position.x - start), Is.GreaterThan(0.1f));
                    Assert.That(body.velocity, Is.EqualTo(Vector2.zero));
                }
                finally
                {
                    if (entry) UnityEngine.Object.Destroy(entry.gameObject);
                }
                await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
            }
        }
        finally
        {
            InputSystem.RemoveDevice(gamepad);
            InputSystem.settings.backgroundBehavior = oldBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
        }
    });

    [UnityTest]
    public IEnumerator AutomaticRampsRespectFloorsBlockedTargetsAndReentry() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        await EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
        var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
        try
        {
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>())
                .Timeout(TimeSpan.FromSeconds(20));
            var map = UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>();
            var body = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>().GetComponent<Rigidbody2D>();
            var upper = GameObject.Find("UpperObstacle").GetComponent<Collider2D>();
            var lower = GameObject.Find("ObstacleA").GetComponent<Collider2D>();
            var up = GameObject.Find("Ladder").transform;
            var down = GameObject.Find("RampDown").transform;
            var original = upper.transform.position;
            upper.transform.position = up.position;
            Physics2D.SyncTransforms();
            body.position = up.position;
            await UniTask.Delay(TimeSpan.FromSeconds(0.15));
            Assert.That(map.CurrentFloor, Is.Zero, "A blocked destination must not be entered.");
            upper.transform.position = original;
            Physics2D.SyncTransforms();
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(map.CurrentFloor, Is.Zero, "A blocked ramp requires exiting before retry.");
            body.position = Vector2.zero;
            await UniTask.Delay(TimeSpan.FromSeconds(0.15));
            body.position = up.position;
            await UniTask.WaitUntil(() => map.CurrentFloor == 1).Timeout(TimeSpan.FromSeconds(5));
            await UniTask.Delay(TimeSpan.FromSeconds(0.15));
            Assert.That(map.CurrentFloor, Is.EqualTo(1), "Staying on a ramp must not retrigger it.");
            var playerCollider = body.GetComponent<Collider2D>();
            Assert.That(Physics2D.GetIgnoreCollision(playerCollider, lower), Is.True);
            Assert.That(Physics2D.GetIgnoreCollision(playerCollider, upper), Is.False);
            Assert.That(lower.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(upper.GetComponent<Renderer>().enabled, Is.True);
            var input = body.GetComponent<PlayerInput2D>();
            var motor = body.GetComponent<PlayerMotor2D>();
            input.enabled = false;
            body.position = new Vector2(0, 3.8f);
            body.velocity = Vector2.zero;
            motor.SetMoveInput(Vector2.right);
            await UniTask.Delay(TimeSpan.FromSeconds(2));
            Assert.That(body.position.x, Is.InRange(6.6f, 6.85f),
                "The upper floor boundary must block the player.");
            motor.SetMoveInput(Vector2.zero);
            body.velocity = Vector2.zero;
            input.enabled = true;
            body.position = Vector2.zero;
            await UniTask.Delay(TimeSpan.FromSeconds(0.15));
            body.position = down.position;
            await UniTask.WaitUntil(() => map.CurrentFloor == 0).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(Physics2D.GetIgnoreCollision(playerCollider, lower), Is.False);
            Assert.That(Physics2D.GetIgnoreCollision(playerCollider, upper), Is.True);
            body.GetComponent<PlayerInput2D>().enabled = false;
            body.position = new Vector2(0, 3.8f);
            body.velocity = Vector2.zero;
            body.GetComponent<PlayerMotor2D>().SetMoveInput(Vector2.right);
            await UniTask.Delay(TimeSpan.FromSeconds(2));
            Assert.That(body.position.x, Is.InRange(6.6f, 6.85f),
                "The floor boundary must block the player.");
        }
        finally
        {
            if (entry) UnityEngine.Object.Destroy(entry.gameObject);
        }
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
    });

    [UnityTest]
    public IEnumerator PolygonRampsCanCrossMultipleConfiguredFloors() => UniTask.ToCoroutine(async () =>
    {
        var root = new GameObject("Configurable ramp test");
        root.SetActive(false);
        try
        {
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            var player = new GameObject("Player");
            player.transform.SetParent(root.transform, false);
            player.transform.localPosition = new Vector3(-4, 0, 0);
            var body = player.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            var playerCollider = player.AddComponent<CircleCollider2D>();
            playerCollider.radius = 0.1f;
            var input = player.AddComponent<PlayerInput2D>();
            var inputData = new SerializedObject(input);
            inputData.FindProperty("gameplayCamera").objectReferenceValue = camera;
            inputData.ApplyModifiedPropertiesWithoutUndo();
            var map = root.AddComponent<GrayboxFloorMap>();
            var data = new SerializedObject(map);
            data.FindProperty("player").objectReferenceValue = input;
            data.FindProperty("playerCollider").objectReferenceValue = playerCollider;
            var floors = data.FindProperty("floors");
            floors.arraySize = 3;
            var ids = new[] { 0, 7, 31 };
            for (var i = 0; i < ids.Length; i++)
            {
                var floor = floors.GetArrayElementAtIndex(i);
                floor.FindPropertyRelative("id").intValue = ids[i];
                floor.FindPropertyRelative("obstacles").arraySize = 0;
                floor.FindPropertyRelative("visuals").arraySize = 0;
                floor.FindPropertyRelative("hazards").arraySize = 0;
            }
            var connections = data.FindProperty("connections");
            connections.arraySize = 2;
            for (var i = 0; i < 2; i++)
            {
                var area = new GameObject("Polygon ramp " + i);
                area.transform.SetParent(root.transform, false);
                area.transform.localPosition = new Vector3(i * 4, 0, 0);
                var polygon = area.AddComponent<PolygonCollider2D>();
                polygon.isTrigger = true;
                polygon.points = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1) };
                var connection = connections.GetArrayElementAtIndex(i);
                connection.FindPropertyRelative("area").objectReferenceValue = polygon;
                connection.FindPropertyRelative("fromFloor").intValue = i == 0 ? 0 : 31;
                connection.FindPropertyRelative("toFloor").intValue = i == 0 ? 31 : 7;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            root.SetActive(true);
            body.position = new Vector2(0.75f, 0.75f);
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(map.CurrentFloor, Is.Zero, "A polygon's bounding box must not act as the ramp.");
            body.position = new Vector2(-0.5f, -0.5f);
            await UniTask.WaitUntil(() => map.CurrentFloor == 31).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(map.CurrentFloor, Is.EqualTo(31), "One ramp may cross multiple floor IDs.");
            body.position = new Vector2(2, 0);
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            body.position = new Vector2(3.5f, -0.5f);
            await UniTask.WaitUntil(() => map.CurrentFloor == 7).Timeout(TimeSpan.FromSeconds(5));
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
        }
    });

    [UnityTest]
    public IEnumerator HazardsKillOnlyOnTheirFloorAndResetOnRestart() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        foreach (var cause in new[] { GrayboxDeathCause.Cliff, GrayboxDeathCause.River })
        {
            await EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
            var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
            try
            {
                await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>())
                    .Timeout(TimeSpan.FromSeconds(20));
                var map = UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>();
                var motor = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>();
                var body = motor.GetComponent<Rigidbody2D>();
                GrayboxDeathCause? observed = null;
                var notifications = 0;
                map.PlayerDied += death => { observed = death; notifications++; };
                Assert.That(map.IsDead, Is.False);
                var otherFloorHazard = GameObject.Find("Floor1" + cause);
                otherFloorHazard.transform.position = Vector3.zero;
                Physics2D.SyncTransforms();
                await UniTask.Delay(TimeSpan.FromSeconds(0.1));
                Assert.That(map.IsDead, Is.False, "Other floors' hazards must not kill the player.");
                var hazard = GameObject.Find("Floor0" + cause);
                body.position = hazard.transform.position;
                await UniTask.WaitUntil(() => map.IsDead).Timeout(TimeSpan.FromSeconds(5));
                Assert.That(observed, Is.EqualTo(cause));
                Assert.That(motor.enabled, Is.False);
                Assert.That(motor.GetComponent<PlayerInput2D>().enabled, Is.False);
                Assert.That(body.velocity, Is.EqualTo(Vector2.zero));
                await UniTask.Delay(TimeSpan.FromSeconds(0.1));
                Assert.That(notifications, Is.EqualTo(1));
            }
            finally
            {
                if (entry) UnityEngine.Object.Destroy(entry.gameObject);
            }
            await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
        }
    });

    [UnityTest]
    public IEnumerator DestinationHazardKillsAfterAutomaticTransition() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        await EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
        var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
        try
        {
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>())
                .Timeout(TimeSpan.FromSeconds(20));
            var map = UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>();
            var body = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>().GetComponent<Rigidbody2D>();
            var ramp = GameObject.Find("Ladder").transform;
            GameObject.Find("Floor1River").transform.position = ramp.position;
            Physics2D.SyncTransforms();
            GrayboxDeathCause? cause = null;
            map.PlayerDied += value => cause = value;
            body.position = ramp.position;
            await UniTask.WaitUntil(() => map.IsDead).Timeout(TimeSpan.FromSeconds(5));
            Assert.That(map.CurrentFloor, Is.EqualTo(1));
            Assert.That(cause, Is.EqualTo(GrayboxDeathCause.River));
        }
        finally
        {
            if (entry) UnityEngine.Object.Destroy(entry.gameObject);
        }
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
    });

    [UnityTest]
    public IEnumerator MountainAndStoneBlockPlayerMovement() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        await EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
        var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
        try
        {
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<GrayboxFloorMap>())
                .Timeout(TimeSpan.FromSeconds(20));
            var motor = UnityEngine.Object.FindObjectOfType<PlayerMotor2D>();
            var body = motor.GetComponent<Rigidbody2D>();
            motor.GetComponent<PlayerInput2D>().enabled = false;
            body.position = new Vector2(-5.5f, 1);
            motor.SetMoveInput(Vector2.right);
            await UniTask.Delay(TimeSpan.FromSeconds(0.7));
            Assert.That(body.position.x, Is.InRange(-4.6f, -4.4f), "Mountain must block movement.");
            body.velocity = Vector2.zero;
            body.position = new Vector2(0, -4.25f);
            motor.SetMoveInput(Vector2.up);
            await UniTask.Delay(TimeSpan.FromSeconds(0.7));
            Assert.That(body.position.y, Is.InRange(-4.1f, -3.9f), "Stone must block movement.");
        }
        finally
        {
            if (entry) UnityEngine.Object.Destroy(entry.gameObject);
        }
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
    });

    [UnityTest]
    public IEnumerator ArenaIsDestroyedBeforeResourceServiceShutsDown() => UniTask.ToCoroutine(async () =>
    {
        await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(20));
        await EditorSceneManager.LoadSceneAsyncInPlayMode(
            "Assets/Scenes/MathRunGraybox.unity", new LoadSceneParameters(LoadSceneMode.Single));
        var entry = UnityEngine.Object.FindObjectOfType<GrayboxGameEntry>();
        try
        {
            await UniTask.WaitUntil(() => UnityEngine.Object.FindObjectOfType<PlayerMotor2D>())
                .Timeout(TimeSpan.FromSeconds(20));
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var lease = (IUIInstanceLease)typeof(GrayboxGameEntry).GetField("_arena", flags).GetValue(entry);
            var composition = typeof(GrayboxGameEntry).GetField("_composition", flags).GetValue(entry);
            var service = (IUIResourceService)composition.GetType().GetProperty("ResourceService").GetValue(composition);
            bool? serviceWasShutdownAtDestroy = null;
            var leasesAtDestroy = -1;
            lease.Instance.AddComponent<GrayboxDestroyProbe>().OnDestroyed =
                () =>
                {
                    var snapshot = service.GetDiagnostics();
                    serviceWasShutdownAtDestroy = snapshot.IsShutDown;
                    leasesAtDestroy = snapshot.TotalLeases;
                };
            UnityEngine.Object.Destroy(entry.gameObject);
            await UniTask.WaitUntil(() => serviceWasShutdownAtDestroy.HasValue).Timeout(TimeSpan.FromSeconds(20));
            Assert.That(serviceWasShutdownAtDestroy.Value, Is.False,
                "The arena must finish destruction while its resource service is still alive.");
            Assert.That(leasesAtDestroy, Is.GreaterThan(0),
                "The arena prefab must stay leased through instance destruction.");
            await UniTask.WaitUntil(() => !YooAssets.IsInitialized).Timeout(TimeSpan.FromSeconds(30));
            var final = service.GetDiagnostics();
            Assert.That(final.IsShutDown, Is.True);
            Assert.That(final.TotalLeases, Is.Zero);
            Assert.That(final.IsNativeBalanced, Is.True, final.ToString());
        }
        finally
        {
            if (entry) UnityEngine.Object.Destroy(entry.gameObject);
        }
    });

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
        var bindingKeys = new[] { "Up", "Down", "Left", "Right", "Skill", "Dodge", "Interact" };
        var hadBinding = new bool[bindingKeys.Length];
        var oldBindings = new string[bindingKeys.Length];
        for (var i = 0; i < bindingKeys.Length; i++)
        {
            var key = "MathRun.Settings.Key." + bindingKeys[i];
            hadBinding[i] = PlayerPrefs.HasKey(key);
            oldBindings[i] = PlayerPrefs.GetString(key, "");
        }
        GameSettings.ResetBindings();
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
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(GameSettings.SetBinding(0, "q"), Is.True);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(motor.MoveInput.y, Is.GreaterThan(.9f), "Rebound key must move the live player.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            await UniTask.Delay(TimeSpan.FromSeconds(0.1));
            Assert.That(motor.MoveInput.y, Is.EqualTo(0).Within(.01f), "The old binding must stop moving the player.");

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
            for (var i = 0; i < bindingKeys.Length; i++)
            {
                var key = "MathRun.Settings.Key." + bindingKeys[i];
                if (hadBinding[i]) PlayerPrefs.SetString(key, oldBindings[i]);
                else PlayerPrefs.DeleteKey(key);
            }
            PlayerPrefs.Save();
        }
    });
}
