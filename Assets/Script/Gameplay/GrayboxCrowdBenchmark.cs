#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace MathRun.Gameplay
{
    internal sealed class GrayboxCrowdBenchmark : MonoBehaviour
    {
        private const int MaxSamples = 120000;
        private const double WarmupSeconds = 2;
        private const double SampleSeconds = 10;

        [Serializable]
        private sealed class Report
        {
            public string workload;
            public string cpu, gpu, graphicsApi, unityVersion;
            public int enemies, width, height, vSyncCount, targetFrameRate, frames, combatSamples, flowSamples, gcSamples, flowRebuilds;
            public int shotsFired, peakActiveProjectiles, enemyHits, obstacleHits;
            public double measuredSeconds, frameP95Ms, frameP99Ms, combatP95Ms, combatP99Ms, flowP95Ms;
            public double gcMeanBytesPerFrame;
            public long gcMaxBytesPerFrame;
            public bool combatAvailable, flowAvailable, gcAvailable, truncated;
        }

        private readonly double[] _frames = new double[MaxSamples];
        private readonly double[] _combat = new double[MaxSamples];
        private readonly double[] _flow = new double[MaxSamples];
        private readonly Report _report = new Report();
        private ProfilerRecorder _combatRecorder, _flowRecorder, _gcRecorder;
        private GrayboxCombat _combatSystem;
        private double _started, _sampleStarted, _gcTotal;
        private int _initialEnemyHits, _initialObstacleHits;

        public static void StartOn(GameObject arena)
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-mathrun-benchmark") >= 0 ||
                Array.IndexOf(args, "-mathrun-startup-benchmark") >= 0 ||
                Array.IndexOf(args, "-mathrun-lifecycle-smoke") >= 0)
                throw new InvalidOperationException("Crowd benchmark must run separately from other smoke or benchmark modes.");
            Application.runInBackground = true;
            if (Array.IndexOf(args, "-mathrun-uncapped") >= 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            var host = new GameObject("Crowd benchmark");
            host.transform.SetParent(arena.transform, false);
            var benchmark = host.AddComponent<GrayboxCrowdBenchmark>();
            benchmark._combatSystem = arena.GetComponent<GrayboxCombat>();
            if (!benchmark._combatSystem) throw new InvalidOperationException("Crowd benchmark needs a combat system.");
            benchmark._report.workload = Array.IndexOf(args, "-mathrun-crowd-combat") >= 0
                ? "fixed map, one player, up to 100 contact enemies, continuous player shooting"
                : "fixed map, one player, up to 100 contact enemies, minimal shooting";
            benchmark._combatSystem.ProjectileFired += benchmark.OnProjectileFired;
            var input = arena.GetComponentInChildren<PlayerInput2D>();
            if (!input) throw new InvalidOperationException("Crowd benchmark needs a player input.");
            input.enabled = false;
            benchmark._combatRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "MathRun.CrowdCombat", 1,
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
            benchmark._flowRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "MathRun.FlowRebuild", 1,
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
            benchmark._gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1,
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
            benchmark._started = Time.realtimeSinceStartupAsDouble;
        }

        private void OnProjectileFired(Vector2 position, Vector2 velocity)
        {
            if (_sampleStarted == 0) return;
            _report.shotsFired++;
            _report.peakActiveProjectiles = Math.Max(_report.peakActiveProjectiles, _combatSystem.ActiveProjectiles);
        }

        private void Update()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (_combatSystem.LivingEnemies == 0)
            {
                if (now - _started > 15)
                {
                    Debug.LogError("Crowd benchmark did not initialize any enemies.");
                    Application.Quit(1);
                    enabled = false;
                }
                return;
            }
            if (now - _started < WarmupSeconds) return;
            if (_sampleStarted == 0)
            {
                _sampleStarted = now;
                _initialEnemyHits = _combatSystem.BenchmarkEnemyHits;
                _initialObstacleHits = _combatSystem.BenchmarkObstacleHits;
                _report.peakActiveProjectiles = _combatSystem.ActiveProjectiles;
                return;
            }
            if (_report.frames == MaxSamples)
            {
                _report.truncated = true;
                Finish(now);
                return;
            }
            _frames[_report.frames++] = Time.unscaledDeltaTime * 1000;
            SampleTime(_combatRecorder, _combat, ref _report.combatSamples);
            SampleTime(_flowRecorder, _flow, ref _report.flowSamples);
            if (_gcRecorder.Valid && _gcRecorder.Count > 0 && _gcRecorder.UnitType == ProfilerMarkerDataUnit.Bytes)
            {
                var value = _gcRecorder.LastValue;
                _report.gcSamples++;
                _gcTotal += value;
                _report.gcMaxBytesPerFrame = Math.Max(_report.gcMaxBytesPerFrame, value);
            }
            if (now - _sampleStarted >= SampleSeconds) Finish(now);
        }

        private static void SampleTime(ProfilerRecorder recorder, double[] samples, ref int count)
        {
            if (recorder.Valid && recorder.Count > 0 && recorder.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds &&
                recorder.GetSample(recorder.Count - 1).Count > 0)
                samples[count++] = recorder.LastValue / 1000000.0;
        }

        private static double Percentile(double[] values, int count, double percentile)
        {
            if (count == 0) return 0;
            Array.Sort(values, 0, count);
            return values[Math.Min(count - 1, (int)Math.Ceiling(count * percentile) - 1)];
        }

        private void Finish(double now)
        {
            _report.measuredSeconds = now - _sampleStarted;
            _report.cpu = SystemInfo.processorType;
            _report.gpu = SystemInfo.graphicsDeviceName;
            _report.graphicsApi = SystemInfo.graphicsDeviceType.ToString();
            _report.unityVersion = Application.unityVersion;
            _report.width = Screen.width;
            _report.height = Screen.height;
            _report.vSyncCount = QualitySettings.vSyncCount;
            _report.targetFrameRate = Application.targetFrameRate;
            _report.enemies = _combatSystem.LivingEnemies;
            _report.flowRebuilds = _combatSystem.FlowRebuilds;
            _report.enemyHits = _combatSystem.BenchmarkEnemyHits - _initialEnemyHits;
            _report.obstacleHits = _combatSystem.BenchmarkObstacleHits - _initialObstacleHits;
            _report.frameP95Ms = Percentile(_frames, _report.frames, 0.95);
            _report.frameP99Ms = Percentile(_frames, _report.frames, 0.99);
            _report.combatAvailable = _report.combatSamples > 0;
            _report.flowAvailable = _report.flowSamples > 0;
            _report.gcAvailable = _report.gcSamples > 0;
            _report.combatP95Ms = Percentile(_combat, _report.combatSamples, 0.95);
            _report.combatP99Ms = Percentile(_combat, _report.combatSamples, 0.99);
            _report.flowP95Ms = Percentile(_flow, _report.flowSamples, 0.95);
            if (_report.gcSamples > 0) _report.gcMeanBytesPerFrame = _gcTotal / _report.gcSamples;
            Debug.Log("[MathRun] Crowd benchmark: " + JsonUtility.ToJson(_report));
            Application.Quit(0);
            enabled = false;
        }

        private void OnDestroy()
        {
            if (_combatSystem) _combatSystem.ProjectileFired -= OnProjectileFired;
            _combatRecorder.Dispose();
            _flowRecorder.Dispose();
            _gcRecorder.Dispose();
        }
    }
}
#endif
