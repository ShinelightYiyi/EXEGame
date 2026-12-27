using System;
using System.IO;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;

namespace Neon.Editor
{
    // One fixed-size stereo packet per video frame. The same sample cursor also
    // drives the game's duplicate gate, alert ducking and voice stealing.
    internal sealed class SignalTrack : RelayAudio.ICapture, IDisposable
    {
        public const int Rate = 48000;
        readonly RelayAudio audio;
        readonly int framesPerPacket;
        readonly float[][] waves = new float[(int)SoundCue.Count][];
        readonly Voice[] voices;
        NativeArray<float> packet;
        int samples, events, parries, warnings, wins;
        float peak;
        double energy;

        struct Voice
        {
            public float[] Wave;
            public double Offset, Step;
            public float L, R;
        }

        public double Clock => (double)samples / Rate;

        public SignalTrack(RelayAudio source, int fps)
        {
            if (fps <= 0 || Rate % fps != 0) throw new ArgumentOutOfRangeException(nameof(fps));
            if (source.Capture != null) throw new InvalidOperationException("音效输出已有接收器。");
            audio = source;
            voices = new Voice[source.CaptureVoiceCount];
            framesPerPacket = Rate / fps;
            packet = new NativeArray<float>(framesPerPacket * 2, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            source.Capture = this;
        }

        public double Start(int voice, SoundCue cue, float gain, float pitch, float pan)
        {
            var wave = waves[(int)cue] ??= RelayAudio.Synthesize(cue);
            pan = Mathf.Clamp(pan, -1, 1);
            voices[voice] = new Voice
            {
                Wave = wave,
                Step = (double)RelayAudio.SampleRate * pitch / Rate,
                L = gain * Mathf.Sqrt(1 - pan),
                R = gain * Mathf.Sqrt(1 + pan)
            };
            events++;
            if (cue == SoundCue.Parry) parries++;
            if (cue == SoundCue.Victory) wins++;
            if (Sounds.Spec(cue).Bus == SoundBus.Warning) warnings++;
            return wave.Length / ((double)RelayAudio.SampleRate * pitch);
        }

        public void Silence() => Array.Clear(voices, 0, voices.Length);

        float SoftLimit(float x)
        {
            // Preserve normal transients. A soft knee reserves headroom for AAC.
            float a = Math.Abs(x);
            if (a > .75f)
            {
                float excess = a - .75f;
                a = .75f + .18f * excess / (.18f + excess);
            }
            peak = Math.Max(peak, a);
            energy += (double)a * a;
            return x < 0 ? -a : a;
        }

        public void Append(MediaEncoder encoder)
        {
            for (int frame = 0; frame < framesPerPacket; frame++)
            {
                float left = 0, right = 0;
                for (int i = 0; i < voices.Length; i++)
                {
                    ref var v = ref voices[i];
                    if (v.Wave == null) continue;
                    int a = (int)v.Offset;
                    if (a >= v.Wave.Length) { v.Wave = null; continue; }
                    int b = Math.Min(a + 1, v.Wave.Length - 1);
                    float x = v.Wave[a] + (v.Wave[b] - v.Wave[a]) * (float)(v.Offset - a);
                    left += x * v.L;
                    right += x * v.R;
                    v.Offset += v.Step;
                }
                packet[2 * frame] = SoftLimit(left);
                packet[2 * frame + 1] = SoftLimit(right);
            }
            if (!encoder.AddSamples(packet)) throw new IOException("写入音效轨道失败，采样位置 " + samples);
            samples += framesPerPacket;
        }

        public void Check(int frames)
        {
            if (samples != frames * framesPerPacket || !(peak > .0001f) || !(energy > 0))
                throw new InvalidDataException("音效轨道为空或时长异常，请检查项目音效库音量。");
            Debug.Log($"SIGNAL_CAPTURE_AUDIO rate={Rate} channels=2 samples={samples} cues={events} " +
                $"warnings={warnings} parries={parries} victories={wins} peak={peak:F4} rms={Math.Sqrt(energy / (samples * 2)):F4}");
        }

        public void Dispose()
        {
            if (ReferenceEquals(audio.Capture, this)) audio.Capture = null;
            if (packet.IsCreated) packet.Dispose();
        }
    }
}
