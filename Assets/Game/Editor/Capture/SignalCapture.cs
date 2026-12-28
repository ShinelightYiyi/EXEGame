using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using Neon.Pulse;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Neon.Editor
{
    // Batch-only export. Uses the production controller, its menus, camera, motions
    // and fixed-tick pilot. No Play Mode, saved scene or player data is required.
    public static class SignalCapture
    {
        const int Width = 1280, Height = 720, MinSeconds = 18, MaxSeconds = 28;

        public static void Export()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请使用独立 Unity 批处理进程导出预览。");
            int status = 1;
            try
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                    throw new InvalidOperationException("离线采集需要图形设备，请去掉 -nographics。");
                var args = Environment.GetCommandLineArgs();
                int fps = FrameRate(args);
                bool sound = Array.IndexOf(args, "-signalCaptureAudio") >= 0;
                bool expedition = Array.IndexOf(args, "-signalCaptureExpedition") >= 0;
                var book = Resources.Load<CombatBook>("Neon/SignalBook");
                if (!book || book.version != 2) throw new InvalidDataException("缺少第二版 SignalBook。");
                string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Previews"));
                Directory.CreateDirectory(folder);
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
                string audioTag = (sound ? "-sfx" : "") + (expedition ? "-expedition" : "");
                string output = Path.Combine(folder, $"NeonRelay-{stamp}-{fps}fps{audioTag}-{suffix}.mp4");
                string part = Path.Combine(folder, $".capture-{stamp}-{suffix}.partial.mp4");
                if (File.Exists(output) || File.Exists(part)) throw new IOException("输出文件已存在。");
                Debug.Log($"SIGNAL_CAPTURE_START {Width}x{Height} {fps}fps {SystemInfo.graphicsDeviceType} sound={sound}");
                int frames = Capture(book, fps, part, sound, expedition);
                long bytes = new FileInfo(part).Length;
                if (bytes < 65536) throw new IOException($"编码输出异常，只有 {bytes} 字节。");
                File.Move(part, output);
                Debug.Log($"SIGNAL_CAPTURE_OK path={output} frames={frames} fps={fps} seconds={(float)frames / fps:F2} bytes={bytes}");
                status = 0;
            }
            catch (Exception ex)
            {
                Debug.LogError("SIGNAL_CAPTURE_FAILED " + ex);
            }
            EditorApplication.Exit(status);
        }

        static int FrameRate(string[] args)
        {
            int i = Array.IndexOf(args, "-signalCaptureFps");
            if (i < 0) return 30;
            if (i + 1 < args.Length && int.TryParse(args[i + 1], out int fps) && (fps == 30 || fps == 60)) return fps;
            throw new ArgumentException("-signalCaptureFps 仅支持 30 或 60。");
        }

        static MediaEncoder OpenEncoder(string path, int fps, bool sound)
        {
            var h264 = new H264EncoderAttributes
            {
                profile = VideoEncodingProfile.H264Main,
                gopSize = (uint)(fps * 2),
                numConsecutiveBFrames = 0
            };
            var video = new VideoTrackEncoderAttributes(h264)
            {
                width = Width, height = Height, includeAlpha = false,
                frameRate = new MediaRational(fps, 1),
                bitRateMode = VideoBitrateMode.High
            };
            if (!sound) return new MediaEncoder(path, video);
            return new MediaEncoder(path, video, new AudioTrackAttributes
            {
                sampleRate = new MediaRational(SignalTrack.Rate, 1), channelCount = 2, language = ""
            });
        }

        static int Capture(CombatBook book, int fps, string path, bool sound, bool expedition)
        {
            var active = RenderTexture.active;
            // Batch mode starts in an unsaved untitled scene. A preview scene is
            // independent and does not require saving or replacing that scene.
            var stage = EditorSceneManager.NewPreviewScene();
            Camera camera = null;
            RenderTexture target = null;
            Texture2D pixels = null;
            GameObject host = null;
            Ink ink = null;
            try
            {
                if (!stage.IsValid()) throw new InvalidOperationException("无法创建预览场景。");
                camera = new GameObject("Preview Camera").AddComponent<Camera>();
                SceneManager.MoveGameObjectToScene(camera.gameObject, stage);
                camera.enabled = false;
                camera.scene = stage;
                camera.allowHDR = camera.allowMSAA = false;
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                if (!target.Create()) throw new InvalidOperationException("无法创建预览渲染目标。");
                camera.targetTexture = target;
                pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false, false);
                host = new GameObject("Preview Ink");
                ink = new Ink(camera, host);
                // Move the full hierarchy after Ink creates its text child.
                SceneManager.MoveGameObjectToScene(host, stage);
                using var audio = new RelayAudio(host);
                using var game = new PulseGame(book, ink, audio);
                game.Automated = true;
                game.SetRunSlot(new MemoryRunSlot());
                game.SetBindings(null);
                game.Data.Reduced = game.Animations.ReducedMotion = false;
                game.Data.Power = game.Animations.Strength = 1;
                game.Data.Effects.Preset(1);
                using var track = sound ? new SignalTrack(audio, fps) : null;
                audio.Muted = !sound;
                var script = new Sequence(ink, expedition);
                int limit = expedition ? 150 : MaxSeconds;
                game.Driver = script.Drive;
                using var encoder = OpenEncoder(path, fps, sound);
                var area = new Rect(0, 0, Width, Height);
                bool checkedTitle = false, checkedFight = false;
                for (int frame = 0; frame < limit * fps; frame++)
                {
                    game.Update(1f / fps);
                    // Ink.Begin uses the editor Game view, which is unrelated to this
                    // camera's render target. Correct the projection before each render.
                    camera.aspect = (float)Width / Height;
                    camera.orthographicSize = 450;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(area, 0, 0, false);
                    pixels.Apply(false, false);
                    if (!checkedTitle && frame == fps)
                    {
                        ValidateImage(pixels, "Home");
                        checkedTitle = true;
                    }
                    if (!checkedFight && game.Data.Page == Panel.Field && game.Data.Fight.Tick >= 80)
                    {
                        ValidateImage(pixels, "Field");
                        checkedFight = true;
                    }
                    if (!encoder.AddFrame(pixels)) throw new IOException("无法写入视频帧 " + frame);
                    track?.Append(encoder);
                    if (script.Done && frame + 1 >= MinSeconds * fps)
                    {
                        if (!checkedTitle || !checkedFight) throw new InvalidDataException("画面检查未完成。");
                        track?.Check(frame + 1);
                        return frame + 1;
                    }
                }
                throw new TimeoutException($"未在 {limit} 秒内完成演示，当前 {game.Status}。");
            }
            finally
            {
                RenderTexture.active = active;
                if (camera) camera.targetTexture = null;
                if (pixels) Object.DestroyImmediate(pixels);
                if (target) { target.Release(); Object.DestroyImmediate(target); }
                try { ReleaseInk(host, ink); }
                finally
                {
                    if (host) Object.DestroyImmediate(host);
                    if (camera) Object.DestroyImmediate(camera.gameObject);
                    if (stage.IsValid()) EditorSceneManager.ClosePreviewScene(stage);
                }
            }
        }

        static void ValidateImage(Texture2D image, string page)
        {
            float low = 1, high = 0;
            for (int y = 20; y < Height; y += 40)
            for (int x = 20; x < Width; x += 40)
            {
                float v = image.GetPixel(x, y).grayscale;
                low = Mathf.Min(low, v); high = Mathf.Max(high, v);
            }
            if (high - low < .08f) throw new InvalidDataException(page + " 相机输出几乎单色，请检查图形设备和预览场景。");
        }

        static void ReleaseInk(GameObject host, Ink ink)
        {
            // Ink.Dispose uses delayed Destroy, which is unavailable outside Play
            // Mode. Only release the preview instance's generated native objects.
            if (!host) return;
            foreach (var item in host.GetComponentsInChildren<MeshFilter>())
                if (item.sharedMesh && !EditorUtility.IsPersistent(item.sharedMesh)) Object.DestroyImmediate(item.sharedMesh);
            foreach (var item in host.GetComponentsInChildren<MeshRenderer>())
                foreach (var material in item.sharedMaterials)
                    if (material && !EditorUtility.IsPersistent(material)) Object.DestroyImmediate(material);
            if (ink == null) return;
            var font = typeof(Ink).GetField("font", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ink) as Font;
            if (font && !EditorUtility.IsPersistent(font)) Object.DestroyImmediate(font);
        }

        sealed class Sequence
        {
            readonly Action<float> setScale;
            readonly Action<Vector2> setMargin;
            Panel? last;
            int previousSector = -1;
            readonly bool expedition;
            bool confirmed, upgraded, phase;
            public bool Done { get; private set; }

            public Sequence(Ink ink, bool expedition)
            {
                this.expedition = expedition;
                // Only override the temporary design surface. Changing the global
                // Game view or screen resolution would affect the user's editor.
                setScale = Setter<float>(ink, nameof(Ink.Scale));
                setMargin = Setter<Vector2>(ink, nameof(Ink.Margin));
            }

            static Action<T> Setter<T>(Ink ink, string name)
            {
                var setter = typeof(Ink).GetProperty(name)?.GetSetMethod(true);
                if (setter == null) throw new MissingMemberException("Ink." + name);
                return (Action<T>)Delegate.CreateDelegate(typeof(Action<T>), ink, setter);
            }

            public void Drive(PulseGame game)
            {
                // Driver runs after Ink.Begin and before labels are composed.
                setScale(Width / 1600f);
                setMargin(Vector2.zero);
                var d = game.Data;
                if (last != d.Page || previousSector != d.Sector)
                {
                    last = d.Page;
                    previousSector = d.Sector;
                    Debug.Log($"SIGNAL_CAPTURE_PAGE t={d.Clock:F2} page={d.Page} sector={d.Sector}");
                }
                if (d.Page == Panel.Presets) d.SeedInput = expedition ? "24" : "7";
                if (game.Busy || Done) return;
                switch (d.Page)
                {
                    case Panel.Home:
                        if (d.Age >= 1.65f) game.Activate(0);
                        break;
                    case Panel.Presets:
                        if (d.Age >= 1.80f) game.Activate(0);
                        break;
                    case Panel.Briefing:
                        if (d.Age < (d.Sector == 0 ? 1.10f : .90f)) break;
                        var pilot = new Pilot((expedition ? 435 : 1) + d.Sector, 2);
                        game.TestPilot = f => pilot.Think(f, f.A);
                        game.Activate(0);
                        break;
                    case Panel.Field:
                        if (expedition && !phase && d.Sector == 3 && d.Fight.SecondPhase(d.Fight.B))
                        {
                            phase = true;
                            Debug.Log($"SIGNAL_CAPTURE_PHASE t={d.Clock:F2} tick={d.Fight.Tick} hp={d.Fight.B.Hp}");
                        }
                        break;
                    case Panel.Recap:
                        if (d.Age < (d.Sector == 0 ? 1.35f : 1.60f)) break;
                        var trip = d.Trip;
                        if (trip.Fight.Winner != 0 || trip.Node != Node.Spoils || trip.Totals.Perfect < 1)
                            throw new InvalidDataException("演示缺少胜利或完美格挡。");
                        Debug.Log($"SIGNAL_CAPTURE_WIN tick={trip.Fight.Tick} perfect={trip.Totals.Perfect} finish={trip.Totals.Finishes}");
                        if (d.Sector == 0 || expedition) game.Activate(0);
                        else
                        {
                            if (!confirmed || trip.Battles != 2 || trip.Totals.Finishes < 1)
                                throw new InvalidDataException("演示缺少选牌、第二战或终式。");
                            Done = true;
                        }
                        break;
                    case Panel.Loot:
                        if (d.Age < 1.95f) break;
                        if (!d.Trip.CanTake(0)) throw new InvalidDataException("首张奖励牌不可选。");
                        game.Activate(0);
                        confirmed = true;
                        break;
                    case Panel.Route:
                        if (d.Age >= 1.60f) game.Activate(expedition ? 1 : 0);
                        break;
                    case Panel.Workshop when expedition:
                        if (d.Age >= 1.40f) game.Activate(upgraded ? 3 : 1);
                        break;
                    case Panel.Library when expedition && d.Shelf == Shelf.Upgrade:
                        if (d.Age >= 1.50f)
                        {
                            game.Activate(0);
                            upgraded = true;
                        }
                        break;
                    case Panel.Result when expedition:
                        if (d.Age < 2.75f) break;
                        var run = d.Trip;
                        if (!phase || !confirmed || !upgraded || run.Node != Node.Complete || run.Battles != 4 ||
                            run.Totals.Finishes < 1 || run.Totals.Perfect < 1 || run.Life <= 0)
                            throw new InvalidDataException("远征缺少二阶段、胜利、完美格挡、工坊或终式。");
                        Debug.Log($"SIGNAL_CAPTURE_RUN hp={run.Life} damage={run.Totals.Damage} perfect={run.Totals.Perfect} finish={run.Totals.Finishes}");
                        Done = true;
                        break;
                    default:
                        throw new InvalidOperationException("演示意外进入 " + d.Page);
                }
            }
        }
    }
}
