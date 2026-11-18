#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Globalization;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

namespace MathRun.Gameplay
{
    internal sealed class GrayboxSyntheticBenchmark : MonoBehaviour
    {
        private const int Units = 300;
        private const int Projectiles = 600;
        private const int Effects = 100;
        private const int MaximumSamples = 120000;
        private const double WarmupSeconds = 2;
        private const double SampleSeconds = 10;

        [Serializable]
        private sealed class Report
        {
            public string scenario, workload = "synthetic moving sprites, no AI, physics or real effects";
            public string cpu, gpu, graphicsApi, operatingSystem, unityVersion;
            public int systemMemoryMb, graphicsMemoryMb, width, height, vSyncCount, targetFrameRate;
            public int units, projectiles, effects, scale;
            public double warmupSeconds = WarmupSeconds, requestedSeconds = SampleSeconds, measuredSeconds;
            public int frames, cpuSamples, gpuSamples, gcSamples, drawCallsSamples, batchesSamples;
            public int renderThreadSamples, physics2DSamples;
            public bool truncated, cpuAvailable, gpuAvailable, gcAvailable, drawCallsAvailable, batchesAvailable;
            public bool renderThreadAvailable, physics2DAvailable;
            public double frameMeanMs, frameP95Ms, frameP99Ms;
            public double cpuP95Ms, cpuP99Ms, gpuP95Ms, gpuP99Ms, gcMeanBytesPerFrame;
            public double drawCallsP95, batchesP95, renderThreadP95Ms, physics2DP95Ms;
            public long gcMaxBytesPerFrame, allocatedMemoryBytes, monoUsedBytes;
        }

        private readonly double[] _frameMs = new double[MaximumSamples];
        private readonly double[] _cpuMs = new double[MaximumSamples];
        private readonly double[] _gpuMs = new double[MaximumSamples];
        private readonly double[] _drawCalls = new double[MaximumSamples];
        private readonly double[] _batches = new double[MaximumSamples];
        private readonly double[] _renderThreadMs = new double[MaximumSamples];
        private readonly double[] _physics2DMs = new double[MaximumSamples];
        private readonly FrameTiming[] _timings = new FrameTiming[1];
        private readonly Report _report = new Report();
        private Transform[] _sprites;
        private int[] _layoutIndices;
        private ProfilerRecorder _cpu, _gc, _drawCallsRecorder, _batchesRecorder, _physics2D;
        private double _started, _sampleStarted, _frameSum, _gcSum;

        public static void StartOn(GameObject arena)
        {
            if (!arena) throw new ArgumentNullException(nameof(arena));
            var source = arena.GetComponentInChildren<SpriteRenderer>();
            if (!source || !source.sprite)
                throw new InvalidOperationException("The graybox arena has no sprite for the synthetic benchmark.");
            var args = Environment.GetCommandLineArgs();
            var scenario = ReadScenario(args);
            var scale = ReadScale(args);
            if (Array.IndexOf(args, "-mathrun-uncapped") >= 0)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            var host = new GameObject("Synthetic benchmark");
            host.transform.SetParent(arena.transform, false);
            host.AddComponent<GrayboxSyntheticBenchmark>().Initialize(source.sprite, scenario, scale);
        }

        private static string ReadScenario(string[] args)
        {
            const string option = "-mathrun-scenario";
            var index = Array.IndexOf(args, option);
            if (index < 0) return "combined";
            if (index + 1 >= args.Length || Array.LastIndexOf(args, option) != index)
                throw new ArgumentException("Specify -mathrun-scenario exactly once with a scenario name.");
            var scenario = args[index + 1];
            switch (scenario)
            {
                case "baseline":
                case "units":
                case "projectiles":
                case "effects":
                case "combined":
                    return scenario;
                default:
                    throw new ArgumentException("Unknown benchmark scenario: " + scenario);
            }
        }

        private static int ReadScale(string[] args)
        {
            const string option = "-mathrun-scale";
            var index = Array.IndexOf(args, option);
            if (index < 0) return 1;
            if (index + 1 >= args.Length || Array.LastIndexOf(args, option) != index ||
                !int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var scale) ||
                scale < 1 || scale > 4)
                throw new ArgumentException("Specify -mathrun-scale exactly once with an integer from 1 to 4.");
            return scale;
        }

        private void Initialize(Sprite sprite, string scenario, int scale)
        {
            Application.runInBackground = true;
            _report.scenario = scenario;
            _report.scale = scale;
            _report.units = scenario == "units" || scenario == "combined" ? Units * scale : 0;
            _report.projectiles = scenario == "projectiles" || scenario == "combined" ? Projectiles * scale : 0;
            _report.effects = scenario == "effects" || scenario == "combined" ? Effects * scale : 0;
            _sprites = new Transform[_report.units + _report.projectiles + _report.effects];
            _layoutIndices = new int[_sprites.Length];
            var slot = 0;
            for (var i = 0; i < (Units + Projectiles + Effects) * scale; i++)
            {
                var index = i % (Units + Projectiles + Effects);
                var isUnit = index < Units;
                var isProjectile = index >= Units && index < Units + Projectiles;
                if ((isUnit && _report.units == 0) || (isProjectile && _report.projectiles == 0) ||
                    (!isUnit && !isProjectile && _report.effects == 0)) continue;
                var instance = new GameObject("Synthetic sprite");
                instance.transform.SetParent(transform, false);
                instance.transform.localScale = Vector3.one * (isUnit ? 0.3f : isProjectile ? 0.1f : 0.2f);
                var renderer = instance.AddComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.color = isUnit ? Color.red : isProjectile ? Color.yellow : Color.cyan;
                _sprites[slot] = instance.transform;
                _layoutIndices[slot++] = index;
            }
            _cpu = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1,
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
            _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 1);
            _physics2D = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics2D.Simulate", 1,
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
            _started = Time.realtimeSinceStartupAsDouble;
        }

        private void Update()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var elapsed = (float)(now - _started);
            for (var i = 0; i < _sprites.Length; i++)
            {
                var index = _layoutIndices[i];
                var x = (index % 40) * 0.35f - 6.8f;
                var y = (index / 40) * 0.3f - 3.6f;
                _sprites[i].localPosition = new Vector3(x + Mathf.Sin(elapsed + index * 0.1f) * 0.15f, y, 0);
            }
            FrameTimingManager.CaptureFrameTimings();
            if (now - _started < WarmupSeconds) return;
            if (_sampleStarted == 0) { _sampleStarted = now; return; }
            if (_report.frames == MaximumSamples)
            {
                _report.truncated = true;
                Finish(now);
                return;
            }

            var frame = Time.unscaledDeltaTime * 1000.0;
            _frameMs[_report.frames++] = frame;
            _frameSum += frame;
            if (_cpu.Valid && _cpu.Count > 0 && _cpu.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds)
                _cpuMs[_report.cpuSamples++] = _cpu.LastValue / 1000000.0;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                FrameTimingManager.GetLatestTimings(1, _timings) > 0)
            {
                if (_timings[0].gpuFrameTime > 0)
                    _gpuMs[_report.gpuSamples++] = _timings[0].gpuFrameTime;
                if (_timings[0].cpuRenderThreadFrameTime > 0)
                    _renderThreadMs[_report.renderThreadSamples++] = _timings[0].cpuRenderThreadFrameTime;
            }
            if (_gc.Valid && _gc.Count > 0 && _gc.UnitType == ProfilerMarkerDataUnit.Bytes)
            {
                var allocated = _gc.LastValue;
                _report.gcSamples++;
                _gcSum += allocated;
                _report.gcMaxBytesPerFrame = Math.Max(_report.gcMaxBytesPerFrame, allocated);
            }
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                RecordSample(_drawCallsRecorder, ProfilerMarkerDataUnit.Count, _drawCalls, ref _report.drawCallsSamples, 1);
                RecordSample(_batchesRecorder, ProfilerMarkerDataUnit.Count, _batches, ref _report.batchesSamples, 1);
            }
            if (_physics2D.Valid && _physics2D.Count > 0 &&
                _physics2D.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds &&
                _physics2D.GetSample(_physics2D.Count - 1).Count > 0)
                _physics2DMs[_report.physics2DSamples++] = _physics2D.LastValue / 1000000.0;
            if (now - _sampleStarted >= SampleSeconds) Finish(now);
        }

        private static void RecordSample(ProfilerRecorder recorder, ProfilerMarkerDataUnit unit,
            double[] samples, ref int count, double divisor)
        {
            if (recorder.Valid && recorder.Count > 0 && recorder.UnitType == unit)
                samples[count++] = recorder.LastValue / divisor;
        }

        private void Finish(double now)
        {
            _report.measuredSeconds = now - _sampleStarted;
            _report.cpu = SystemInfo.processorType;
            _report.gpu = SystemInfo.graphicsDeviceName;
            _report.graphicsApi = SystemInfo.graphicsDeviceType.ToString();
            _report.operatingSystem = SystemInfo.operatingSystem;
            _report.unityVersion = Application.unityVersion;
            _report.systemMemoryMb = SystemInfo.systemMemorySize;
            _report.graphicsMemoryMb = SystemInfo.graphicsMemorySize;
            _report.width = Screen.width;
            _report.height = Screen.height;
            _report.vSyncCount = QualitySettings.vSyncCount;
            _report.targetFrameRate = Application.targetFrameRate;
            _report.allocatedMemoryBytes = Profiler.GetTotalAllocatedMemoryLong();
            _report.monoUsedBytes = Profiler.GetMonoUsedSizeLong();
            _report.frameMeanMs = _frameSum / _report.frames;
            _report.frameP95Ms = Percentile(_frameMs, _report.frames, 0.95);
            _report.frameP99Ms = Percentile(_frameMs, _report.frames, 0.99);
            _report.cpuAvailable = _report.cpuSamples > 0;
            _report.gpuAvailable = _report.gpuSamples > 0;
            _report.gcAvailable = _report.gcSamples > 0;
            _report.drawCallsAvailable = _report.drawCallsSamples > 0;
            _report.batchesAvailable = _report.batchesSamples > 0;
            _report.renderThreadAvailable = _report.renderThreadSamples > 0;
            _report.physics2DAvailable = _report.physics2DSamples > 0;
            if (_report.cpuAvailable)
            {
                _report.cpuP95Ms = Percentile(_cpuMs, _report.cpuSamples, 0.95);
                _report.cpuP99Ms = Percentile(_cpuMs, _report.cpuSamples, 0.99);
            }
            if (_report.gpuAvailable)
            {
                _report.gpuP95Ms = Percentile(_gpuMs, _report.gpuSamples, 0.95);
                _report.gpuP99Ms = Percentile(_gpuMs, _report.gpuSamples, 0.99);
            }
            if (_report.gcAvailable) _report.gcMeanBytesPerFrame = _gcSum / _report.gcSamples;
            if (_report.drawCallsAvailable) _report.drawCallsP95 = Percentile(_drawCalls, _report.drawCallsSamples, 0.95);
            if (_report.batchesAvailable) _report.batchesP95 = Percentile(_batches, _report.batchesSamples, 0.95);
            if (_report.renderThreadAvailable) _report.renderThreadP95Ms = Percentile(_renderThreadMs, _report.renderThreadSamples, 0.95);
            if (_report.physics2DAvailable) _report.physics2DP95Ms = Percentile(_physics2DMs, _report.physics2DSamples, 0.95);
            Debug.Log("[MathRun] Synthetic benchmark: " + JsonUtility.ToJson(_report));
            Application.Quit();
        }

        private static double Percentile(double[] samples, int count, double percentile)
        {
            Array.Sort(samples, 0, count);
            return samples[Math.Max(0, (int)Math.Ceiling(count * percentile) - 1)];
        }

        private void OnDestroy()
        {
            _cpu.Dispose();
            _gc.Dispose();
            _drawCallsRecorder.Dispose();
            _batchesRecorder.Dispose();
            _physics2D.Dispose();
        }
    }
}
#endif
