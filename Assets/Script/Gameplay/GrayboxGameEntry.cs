using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using UnityEngine.Profiling;
#endif
using YUIFramework;
using YUIFramework.Bootstrap;
using YUIFramework.Bootstrap.YooAsset;

namespace MathRun.Gameplay
{
    public sealed class GrayboxGameEntry : MonoBehaviour, IBootstrapGameEntry
    {
        private sealed class EntryOwnership
        {
            public readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
            public Exception CleanupFailure;
        }

        private static EntryOwnership _ownership = new EntryOwnership();
        private BootstrapRunner _runner;
        private YooAssetBootstrapComposition _composition;
        private IUIInstanceLease _arena;
        private IUIAssetLease<GameObject> _arenaAsset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOwnership() => _ownership = new EntryOwnership();
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        private StartupMeasurement _startup;
        internal IUIInstanceLease ArenaLease => _arena;
        internal IUIResourceService ResourceService => _composition?.ResourceService;
        internal bool HasStarted => _runner != null;
        internal static bool HasOwner => _ownership.Gate.CurrentCount == 0;

        [Serializable]
        private sealed class StartupMeasurement
        {
            public string mode = "Offline", cpu, gpu, graphicsApi, unityVersion;
            public int width, height, vSyncCount, targetFrameRate, frames;
            public double bootstrapMs, maxFrameMs;
            public long startAllocatedBytes, peakSampledAllocatedBytes, readyAllocatedBytes;
            [NonSerialized] public double started;
            [NonSerialized] public int startFrame, readyFrame = -1;
        }
#endif

        private void Start()
        {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            var args = Environment.GetCommandLineArgs();
            var measurementModes = (Array.IndexOf(args, "-mathrun-startup-benchmark") >= 0 ? 1 : 0) +
                (Array.IndexOf(args, "-mathrun-benchmark") >= 0 ? 1 : 0) +
                (Array.IndexOf(args, "-mathrun-crowd-benchmark") >= 0 ? 1 : 0) +
                (Array.IndexOf(args, "-mathrun-lifecycle-smoke") >= 0 ? 1 : 0);
            if (measurementModes > 1)
            {
                Debug.LogError("Benchmark and lifecycle smoke modes must run separately.");
                Application.Quit(1);
                return;
            }
            if (Array.IndexOf(args, "-mathrun-crowd-combat") >= 0 &&
                Array.IndexOf(args, "-mathrun-crowd-benchmark") < 0)
            {
                Debug.LogError("The crowd combat workload requires -mathrun-crowd-benchmark.");
                Application.Quit(1);
                return;
            }
            if (Array.IndexOf(args, "-mathrun-startup-benchmark") >= 0)
            {
                var allocated = Profiler.GetTotalAllocatedMemoryLong();
                _startup = new StartupMeasurement
                {
                    cpu = SystemInfo.processorType,
                    gpu = SystemInfo.graphicsDeviceName,
                    graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                    unityVersion = Application.unityVersion,
                    width = Screen.width,
                    height = Screen.height,
                    vSyncCount = QualitySettings.vSyncCount,
                    targetFrameRate = Application.targetFrameRate,
                    started = Time.realtimeSinceStartupAsDouble,
                    startFrame = Time.frameCount,
                    startAllocatedBytes = allocated,
                    peakSampledAllocatedBytes = allocated
                };
            }
#endif
            RunAsync(destroyCancellationToken).Forget(Debug.LogException);
        }

#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        private void Update()
        {
            if (_startup == null || Time.frameCount <= _startup.startFrame) return;
            _startup.frames++;
            _startup.maxFrameMs = Math.Max(_startup.maxFrameMs, Time.unscaledDeltaTime * 1000.0);
            _startup.peakSampledAllocatedBytes = Math.Max(
                _startup.peakSampledAllocatedBytes, Profiler.GetTotalAllocatedMemoryLong());
            if (_startup.readyFrame < 0 || Time.frameCount <= _startup.readyFrame) return;
            Debug.Log("[MathRun] Startup benchmark: " + JsonUtility.ToJson(_startup));
            _startup = null;
            Application.Quit();
        }
#endif

        private async UniTask RunAsync(CancellationToken cancellationToken)
        {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            var startupFailed = false;
#endif
            var ownership = _ownership;
            var acquired = false;
            try
            {
                await ownership.Gate.WaitAsync(cancellationToken);
                acquired = true;
                cancellationToken.ThrowIfCancellationRequested();
                if (ownership.CleanupFailure != null)
                    throw new InvalidOperationException(
                        "A previous graybox entry failed to clean up its resources.", ownership.CleanupFailure);
                _runner = new BootstrapRunner(new YooAssetBootstrapBackend(), this);
#if UNITY_EDITOR
                const BootstrapMode mode = BootstrapMode.EditorSimulate;
#else
                const BootstrapMode mode = BootstrapMode.Offline;
#endif
                var applicationId = Application.identifier;
                if (string.IsNullOrWhiteSpace(applicationId))
                {
                    applicationId = "YUIFramework.Application";
                    Debug.LogWarning("Application.identifier is empty; using the framework's demo application ID for graybox startup.");
                }
                var profile = new BootstrapProfile(
                    mode, new[] { new BootstrapPackageProfile("GameContent") },
                    applicationId, "default", Application.version, null, null);
                // Caller cancellation does not stop the runner's shared run.
                // Drain startup before releasing the entry's leases and package.
                var result = await _runner.RunAsync(profile);
                cancellationToken.ThrowIfCancellationRequested();
                if (!result.IsSuccess)
                    throw new InvalidOperationException(
                        $"Graybox bootstrap failed: {result.ErrorCode}, {result.Failure?.Operation}");
                Debug.Log("[MathRun] Graybox arena ready.");
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
                if (_startup != null)
                {
                    _startup.bootstrapMs = (Time.realtimeSinceStartupAsDouble - _startup.started) * 1000;
                    _startup.readyAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
                    _startup.peakSampledAllocatedBytes = Math.Max(
                        _startup.peakSampledAllocatedBytes, _startup.readyAllocatedBytes);
                    _startup.readyFrame = Time.frameCount;
                }
                var args = Environment.GetCommandLineArgs();
                if (Array.IndexOf(args, "-mathrun-benchmark") >= 0)
                    GrayboxSyntheticBenchmark.StartOn(_arena.Instance);
                if (Array.IndexOf(args, "-mathrun-crowd-benchmark") >= 0)
                    GrayboxCrowdBenchmark.StartOn(_arena.Instance);
#endif
                await UniTask.WaitUntilCanceled(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            catch (Exception exception) when (_startup != null)
            {
                Debug.LogException(exception);
                _startup = null;
                startupFailed = true;
            }
#endif
            finally
            {
                if (acquired)
                {
                    try
                    {
                        try
                        {
                            if (_arena != null)
                            {
                                var arenaInstance = _arena.Instance;
                                _arena.Release();
                                if (arenaInstance)
                                    await UniTask.WaitUntil(() => !arenaInstance);
                            }
                        }
                        finally
                        {
                            try
                            {
                                _arenaAsset?.Release();
                            }
                            finally
                            {
                                try
                                {
                                    if (_composition != null)
                                        await _composition.ShutdownResourceServiceAsync();
                                }
                                finally
                                {
                                    if (_runner != null)
                                        await _runner.ShutdownAsync();
                                }
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        ownership.CleanupFailure = exception;
                        throw;
                    }
                    finally
                    {
                        ownership.Gate.Release();
                    }
                }
            }
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
            if (startupFailed) Application.Quit(1);
#endif
        }

        public async UniTask EnterAsync(BootstrapReadyContext context, CancellationToken cancellationToken)
        {
            _composition = YooAssetBootstrapComposition.Create(context);
            _arenaAsset = await _composition.ResourceService.LoadAssetAsync<GameObject>(
                UIResourceKey.Of<GameObject>("GrayboxArena", "GameContent"),
                cancellationToken: cancellationToken);
            _arena = await _composition.ResourceService.InstantiateAsync(
                UIResourceKey.Of<GameObject>("GrayboxArena", "GameContent"),
                cancellationToken: cancellationToken);
        }
    }
}
