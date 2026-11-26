#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;
using YUIFramework;

namespace MathRun.Gameplay
{
    internal sealed class GrayboxDestroySmokeProbe : MonoBehaviour
    {
        internal Action OnDestroyed;
        private void OnDestroy() => OnDestroyed?.Invoke();
    }

    internal sealed class GrayboxLifecycleSmoke : MonoBehaviour
    {
        [Serializable]
        private sealed class Report
        {
            public string mode = "Offline", cpu, gpu, graphicsApi, unityVersion;
            public int width, height, sampledFrames;
            public double switchMs, maxFrameMs;
            public long startAllocatedBytes, peakSampledAllocatedBytes;
        }

        private readonly Report _report = new Report();
        private bool _sampling;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartSmoke()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-mathrun-lifecycle-smoke") < 0) return;
            if (Array.IndexOf(args, "-mathrun-startup-benchmark") >= 0 ||
                Array.IndexOf(args, "-mathrun-benchmark") >= 0)
            {
                Debug.LogError("Lifecycle smoke must run separately from benchmarks.");
                Application.Quit(1);
                return;
            }
            var host = new GameObject("Graybox lifecycle smoke");
            DontDestroyOnLoad(host);
            host.AddComponent<GrayboxLifecycleSmoke>().RunAsync().Forget();
        }

        private void Update()
        {
            if (!_sampling) return;
            _report.sampledFrames++;
            _report.maxFrameMs = Math.Max(_report.maxFrameMs, Time.unscaledDeltaTime * 1000.0);
            _report.peakSampledAllocatedBytes = Math.Max(
                _report.peakSampledAllocatedBytes, Profiler.GetTotalAllocatedMemoryLong());
        }

        private async UniTaskVoid RunAsync()
        {
            try
            {
                Application.runInBackground = true;
                await VerifyAsync().Timeout(TimeSpan.FromSeconds(60));
                Debug.Log("[MathRun] Lifecycle smoke: " + JsonUtility.ToJson(_report));
                Application.Quit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Application.Quit(1);
            }
        }

        private async UniTask VerifyAsync()
        {
            var first = FindObjectOfType<GrayboxGameEntry>();
            Require(first, "Graybox entry not found.");
            await UniTask.WaitUntil(() => first.ArenaLease != null);
            var arena = first.ArenaLease.Instance;
            var combat = arena.GetComponent<GrayboxCombat>();
            Require(combat, "Combat smoke requires the graybox combat system.");
            await UniTask.WaitUntil(() => combat.LivingEnemies > 0);
            var initialEnemies = combat.LivingEnemies;
            var body = arena.GetComponentInChildren<PlayerMotor2D>().GetComponent<Rigidbody2D>();
            var initialHealth = combat.PlayerHealth;
            body.position = new Vector2(0, 3.1f);
            await UniTask.WaitUntil(() => combat.PlayerHealth < initialHealth);
            Require(!arena.GetComponent<GrayboxFloorMap>().IsDead, "Contact damage must not kill a full-health player.");
            body.position = Vector2.zero;
            await UniTask.WaitUntil(() => combat.LivingEnemies < initialEnemies);
            await VerifyFloorsAsync(arena);
            var map = arena.GetComponent<GrayboxFloorMap>();
            var cause = (GrayboxDeathCause?)null;
            map.PlayerDied += value => cause = value;
            var cliff = arena.transform.Find("Floor0Cliff");
            Require(cliff, "Floor smoke requires a cliff.");
            arena.GetComponentInChildren<PlayerMotor2D>().GetComponent<Rigidbody2D>().position = cliff.position;
            await UniTask.WaitUntil(() => map.IsDead);
            Require(cause == GrayboxDeathCause.Cliff, "Cliff must kill the player.");
            var service = first.ResourceService;
            bool? liveAtDestroy = null;
            arena.AddComponent<GrayboxDestroySmokeProbe>().OnDestroyed = () =>
            {
                var snapshot = service.GetDiagnostics();
                liveAtDestroy = !snapshot.IsShutDown && snapshot.TotalLeases > 0;
            };

            _report.cpu = SystemInfo.processorType;
            _report.gpu = SystemInfo.graphicsDeviceName;
            _report.graphicsApi = SystemInfo.graphicsDeviceType.ToString();
            _report.unityVersion = Application.unityVersion;
            _report.width = Screen.width;
            _report.height = Screen.height;
            _report.startAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
            _report.peakSampledAllocatedBytes = _report.startAllocatedBytes;
            var started = Time.realtimeSinceStartupAsDouble;
            _sampling = true;
            Destroy(first.gameObject);
            var second = new GameObject("Graybox reentry").AddComponent<GrayboxGameEntry>();
            await UniTask.WaitUntil(() => second.ArenaLease != null);
            _report.switchMs = (Time.realtimeSinceStartupAsDouble - started) * 1000;
            _sampling = false;
            Require(liveAtDestroy == true, "Arena was destroyed without a live service and prefab lease.");
            var final = service.GetDiagnostics();
            Require(final.IsShutDown && final.TotalLeases == 0 && final.IsNativeBalanced,
                "The first resource service did not clean up its leases and handles.");
            Require(FindObjectsOfType<PlayerMotor2D>().Length == 1, "Reentry must leave exactly one arena.");

            Destroy(second.gameObject);
            await UniTask.WaitUntil(() => !GrayboxGameEntry.HasOwner);
            var third = new GameObject("Graybox startup cancellation").AddComponent<GrayboxGameEntry>();
            await UniTask.WaitUntil(() => third.HasStarted);
            Require(third.ArenaLease == null, "Startup completed before the cancellation scenario could run.");
            Destroy(third.gameObject);
            var fourth = new GameObject("Graybox startup reentry").AddComponent<GrayboxGameEntry>();
            await UniTask.WaitUntil(() => fourth.ArenaLease != null);
            Require(FindObjectsOfType<PlayerMotor2D>().Length == 1, "Startup reentry must leave exactly one arena.");
            var lastService = fourth.ResourceService;
            Destroy(fourth.gameObject);
            await UniTask.WaitUntil(() => !GrayboxGameEntry.HasOwner);
            final = lastService.GetDiagnostics();
            Require(final.IsShutDown && final.TotalLeases == 0 && final.IsNativeBalanced,
                "The final resource service did not clean up its leases and handles.");
            Require(FindObjectsOfType<PlayerMotor2D>().Length == 0, "Arena remained after shutdown.");
        }

        private static async UniTask VerifyFloorsAsync(GameObject arena)
        {
            var map = arena.GetComponent<GrayboxFloorMap>();
            var motor = arena.GetComponentInChildren<PlayerMotor2D>();
            var ladder = arena.transform.Find("Ladder");
            var down = arena.transform.Find("RampDown");
            Require(map && motor && ladder && down, "Floor smoke requires the graybox map, player and ramps.");
            var body = motor.GetComponent<Rigidbody2D>();
            body.position = ladder.position;
            await UniTask.WaitUntil(() => map.CurrentFloor == 1);
            body.position = Vector2.zero;
            await UniTask.DelayFrame(2, PlayerLoopTiming.FixedUpdate);
            body.position = down.position;
            await UniTask.WaitUntil(() => map.CurrentFloor == 0);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
#endif
