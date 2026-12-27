using System;
using Unity.Profiling;
using UnityEngine;
using Clock = System.Diagnostics.Stopwatch;

namespace Neon.Pulse
{
    // Optional standalone measurement. A sample spans two early Update calls.
    // LateUpdate attaches the state actually drawn between those calls.
    [DefaultExecutionOrder(-30000)]
    public sealed class FrameProbe : MonoBehaviour
    {
        public static bool Active { get; private set; }
        static long drawStart, uiStart, meshStart, meshEnd;
        internal static void BeginUpdate() { drawStart = Clock.GetTimestamp(); uiStart = meshStart = meshEnd = 0; }
        internal static void BeginHud() => uiStart = Clock.GetTimestamp();
        internal static void BeginUpload() => meshStart = Clock.GetTimestamp();
        internal static void EndUpload() => meshEnd = Clock.GetTimestamp();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer || Active ||
                Array.IndexOf(Environment.GetCommandLineArgs(), "-signalPerf") < 0) return;
            Active = true;
            var host = new GameObject("Signal frame probe");
            DontDestroyOnLoad(host);
            host.AddComponent<FrameProbe>();
        }

        const int Limit = 196608;
        enum Part { Overall, Battle, Menu, Transition, Replay, Warmup }

        struct Sample
        {
            public Part Part;
            public Panel Page;
            public int Frame, Sector, Tick;
            public long Bytes;
            public double Ms, Main, Render;
            public float Scene, Hud, Upload;
        }

        struct Timing
        {
            public double Main, Render, Gpu, Wait;
        }

        [Serializable] sealed class Group
        {
            public string section;
            public int frames, over16_67, over33_33, over50, over100, allocSamples, mainSamples, renderSamples;
            public double seconds, fps, slow1Fps, p50Ms, p95Ms, p99Ms, maxMs;
            public double allocMeanB, allocP95B, allocMaxB, mainP95Ms, renderP95Ms;
            public int heapSamples;
            public double heapMeanB, heapP95B, heapMaxB;
        }

        [Serializable] sealed class Spike
        {
            public string section, page;
            public int frame, sector, tick;
            public long bytes, heapGrowthB;
            public double ms, sceneMs, hudMs, uploadMs;
        }

        [Serializable] sealed class Report
        {
            public string api, allocationSource, heapSource;
            public int width, height, targetFps, vSync, sampled, omitted, unfocused, gc0;
            public bool development, frameTiming;
            public int timingSamples, gpuSamples;
            public double timingMainP95Ms, timingRenderP95Ms, timingWaitP95Ms, gpuP50Ms, gpuP95Ms;
            public Group[] groups;
            public Spike[] spikes;
        }

        readonly Sample[] samples = new Sample[Limit];
        readonly FrameTiming[] latest = new FrameTiming[1];
        Timing[] timings;
        ProfilerRecorder alloc, main, render;
        RelayController controller;
        Sample previous;
        long started, last, lastBytes;
        ulong lastStamp;
        int count, omitted, timingCount, unfocused, gcStart = -1;
        bool hasFrame, threadBytes, written, heapDelta;
        int lastCollections;
        Panel? page;

        static ProfilerRecorder Counter(ProfilerCategory category, string name, ProfilerMarkerDataUnit unit)
        {
            try
            {
                var counter = ProfilerRecorder.StartNew(category, name, 1);
                if (counter.Valid && counter.IsRunning && counter.UnitType == unit) return counter;
                if (counter.Valid) counter.Dispose();
            }
            catch (Exception) { } // A non-development player may not publish the marker.
            return default;
        }

        static long Read(ProfilerRecorder counter) =>
            counter.Valid && counter.IsRunning && counter.Count > 0 ? counter.LastValue : -1;

        static bool ThreadCounterWorks()
        {
            try
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                var calibration = new byte[4096];
                long after = GC.GetAllocatedBytesForCurrentThread();
                GC.KeepAlive(calibration);
                return after - before >= 4096;
            }
            catch (Exception) { return false; }
        }

        void Start()
        {
            controller = FindFirstObjectByType<RelayController>();
            threadBytes = ThreadCounterWorks();
            if (!threadBytes) alloc = Counter(ProfilerCategory.Memory, "GC Allocated In Frame", ProfilerMarkerDataUnit.Bytes);
            // In retail Mono both allocation counters can be stripped. Keep a
            // distinct, process-wide net growth measure; never label this allocated bytes.
            heapDelta = !threadBytes && !alloc.Valid && GC.GetTotalMemory(false) > 0;
            main = Counter(ProfilerCategory.Internal, "Main Thread", ProfilerMarkerDataUnit.TimeNanoseconds);
            render = Counter(ProfilerCategory.Internal, "Render Thread", ProfilerMarkerDataUnit.TimeNanoseconds);
            if (FrameTimingManager.IsFeatureEnabled()) timings = new Timing[Limit];
            Debug.Log("PULSE_PERF_START " + SystemInfo.graphicsDeviceType + " timing=" + (timings != null));
        }

        void Update()
        {
            long now = Clock.GetTimestamp();
            long bytes = threadBytes ? GC.GetAllocatedBytesForCurrentThread() :
                heapDelta ? GC.GetTotalMemory(false) : -1;
            int collections = heapDelta ? GC.CollectionCount(0) : 0;
            if (hasFrame && now > last)
            {
                if (count == Limit) omitted++;
                else
                {
                    previous.Ms = (now - last) * 1000.0 / Clock.Frequency;
                    previous.Bytes = threadBytes || heapDelta ?
                        (collections == lastCollections && bytes >= lastBytes ? bytes - lastBytes : -1) : Read(alloc);
                    previous.Main = Read(main) / 1000000.0;
                    previous.Render = Read(render) / 1000000.0;
                    samples[count++] = previous;
                    if (!Application.isFocused) unfocused++;
                }
            }
            hasFrame = false;
            if (started == 0) started = now;
            last = now; lastBytes = bytes; lastCollections = collections;
            if (timings != null && timingCount < Limit)
            {
                // Engine timings can lag by several frames. Keep them separate
                // from the current menu or fight, and never count one stamp twice.
                if (FrameTimingManager.GetLatestTimings(1, latest) != 0 && latest[0].frameStartTimestamp > lastStamp)
                {
                    var f = latest[0];
                    lastStamp = f.frameStartTimestamp;
                    timings[timingCount++] = new Timing { Main = f.cpuMainThreadFrameTime,
                        Render = f.cpuRenderThreadFrameTime, Wait = f.cpuMainThreadPresentWaitTime, Gpu = f.gpuFrameTime };
                }
                FrameTimingManager.CaptureFrameTimings();
            }
        }

        void LateUpdate()
        {
            if (!controller || controller.PulseGame == null) return;
            var game = controller.PulseGame;
            var d = game.Data;
            Part part = last - started < Clock.Frequency ? Part.Warmup :
                game.Busy || page != d.Page ? Part.Transition : d.Reviewing ? Part.Replay :
                d.Page != Panel.Field ? Part.Menu :
                d.Countdown > 0 || d.Fight == null || d.Fight.Tick == 0 ? Part.Transition : Part.Battle;
            if (part != Part.Warmup && gcStart < 0) gcStart = GC.CollectionCount(0);
            previous = new Sample { Part = part, Page = d.Page, Sector = d.Sector, Frame = Time.frameCount,
                Tick = d.Page == Panel.Field && d.Fight != null ? d.Fight.Tick : -1 };
            if (meshEnd >= meshStart && meshStart >= uiStart && uiStart >= drawStart && drawStart > 0)
            {
                const float ms = 1000f;
                previous.Scene = (uiStart - drawStart) * ms / Clock.Frequency;
                previous.Hud = (meshStart - uiStart) * ms / Clock.Frequency;
                previous.Upload = (meshEnd - meshStart) * ms / Clock.Frequency;
            }
            page = d.Page;
            hasFrame = true;
        }

        static double Round(double n) => Math.Round(n, 3);
        static double P(double[] data, int n, int pct) =>
            n == 0 ? -1 : Round(data[(n * pct + 99) / 100 - 1]);

        // All sorting, string formatting and report allocations occur on exit.
        Group Summary(Part part)
        {
            var g = new Group { section = part.ToString() };
            var intervals = new double[count];
            var memory = new double[count];
            var cpu = new double[count];
            var graphics = new double[count];
            int byteCount = 0;
            double duration = 0, total = 0;
            for (int i = 0; i < count; i++)
            {
                var s = samples[i];
                if (part == Part.Overall ? s.Part == Part.Warmup : s.Part != part) continue;
                intervals[g.frames++] = s.Ms;
                duration += s.Ms;
                if (s.Ms > 1000.0 / 60) g.over16_67++;
                if (s.Ms > 1000.0 / 30) g.over33_33++;
                if (s.Ms > 50) g.over50++;
                if (s.Ms > 100) g.over100++;
                if (s.Bytes >= 0) { memory[byteCount++] = s.Bytes; total += s.Bytes; }
                if (s.Main > 0) cpu[g.mainSamples++] = s.Main;
                if (s.Render > 0) graphics[g.renderSamples++] = s.Render;
            }
            Array.Sort(intervals, 0, g.frames);
            Array.Sort(memory, 0, byteCount);
            if (heapDelta) g.heapSamples = byteCount;
            else g.allocSamples = byteCount;
            Array.Sort(cpu, 0, g.mainSamples);
            Array.Sort(graphics, 0, g.renderSamples);
            int tail = (g.frames + 99) / 100;
            double slow = 0;
            for (int i = g.frames - tail; i < g.frames; i++) slow += intervals[i];
            g.seconds = Round(duration / 1000);
            g.fps = duration > 0 ? Round(g.frames * 1000 / duration) : -1;
            g.slow1Fps = slow > 0 ? Round(tail * 1000 / slow) : -1;
            g.p50Ms = P(intervals, g.frames, 50); g.p95Ms = P(intervals, g.frames, 95);
            g.p99Ms = P(intervals, g.frames, 99); g.maxMs = P(intervals, g.frames, 100);
            g.allocMeanB = g.allocSamples > 0 ? Round(total / g.allocSamples) : -1;
            g.allocP95B = P(memory, g.allocSamples, 95); g.allocMaxB = P(memory, g.allocSamples, 100);
            g.heapMeanB = g.heapSamples > 0 ? Round(total / g.heapSamples) : -1;
            g.heapP95B = P(memory, g.heapSamples, 95); g.heapMaxB = P(memory, g.heapSamples, 100);
            g.mainP95Ms = P(cpu, g.mainSamples, 95);
            g.renderP95Ms = P(graphics, g.renderSamples, 95);
            return g;
        }

        double TimingP(Func<Timing,double> select, int pct, out int valid)
        {
            var values = new double[timingCount];
            valid = 0;
            for (int i = 0; i < timingCount; i++)
            {
                double v = select(timings[i]);
                if (v > 0 && !double.IsInfinity(v)) values[valid++] = v;
            }
            Array.Sort(values, 0, valid);
            return P(values, valid, pct);
        }

        void OnApplicationQuit()
        {
            if (written) return;
            written = true;
            var r = new Report {
                api = SystemInfo.graphicsDeviceType.ToString(), development = Debug.isDebugBuild,
                width = Screen.width, height = Screen.height, targetFps = Application.targetFrameRate,
                vSync = QualitySettings.vSyncCount, sampled = count, omitted = omitted, unfocused = unfocused,
                gc0 = gcStart < 0 ? -1 : GC.CollectionCount(0) - gcStart,
                allocationSource = threadBytes ? "MainThreadBytes" : alloc.Valid ? "GCAllocatedInFrame" : "Unavailable",
                heapSource = heapDelta ? "GetTotalMemoryDelta" : "Unavailable",
                frameTiming = timings != null, timingSamples = timingCount,
                timingMainP95Ms = TimingP(x => x.Main, 95, out _),
                timingRenderP95Ms = TimingP(x => x.Render, 95, out _),
                timingWaitP95Ms = TimingP(x => x.Wait, 95, out _),
                gpuP50Ms = TimingP(x => x.Gpu, 50, out _),
                gpuP95Ms = TimingP(x => x.Gpu, 95, out int gpuCount),
                gpuSamples = gpuCount,
                groups = new Group[(int)Part.Warmup + 1]
            };
            for (int i = 0; i < r.groups.Length; i++) r.groups[i] = Summary((Part)i);
            Array.Sort(samples, 0, count, System.Collections.Generic.Comparer<Sample>.Create((a,b) => b.Ms.CompareTo(a.Ms)));
            r.spikes = new Spike[Math.Min(5, r.groups[0].frames)];
            for (int i = 0, j = 0; i < count && j < r.spikes.Length; i++)
            {
                var s = samples[i];
                if (s.Part == Part.Warmup) continue;
                r.spikes[j++] = new Spike { section = s.Part.ToString(), page = s.Page.ToString(), frame = s.Frame,
                    sector = s.Sector, tick = s.Tick, bytes = heapDelta ? -1 : s.Bytes,
                    heapGrowthB = heapDelta ? s.Bytes : -1, ms = Round(s.Ms),
                    sceneMs = Round(s.Scene), hudMs = Round(s.Hud), uploadMs = Round(s.Upload) };
            }
            Debug.Log("PULSE_PERF_REPORT " + JsonUtility.ToJson(r));
        }

        void OnDestroy()
        {
            if (alloc.Valid) alloc.Dispose();
            if (main.Valid) main.Dispose();
            if (render.Valid) render.Dispose();
            Active = false;
        }
    }
}
