using System;
using UnityEngine;

namespace Neon
{
    /// <summary>Short procedural combat effects. Call on the Unity main thread.</summary>
    public sealed class RelayAudio : IDisposable
    {
        enum Sound
        {
            Step, Dash, Shot, Cut, BackCut, Finisher, Tap, Hit, Break, Warning, Danger,
            Hurt, Parry, Cast, Shuffle, Ready, Invalid, Rage, Clear, Click, Laser, Thunder,
            Burst, Ward, Ember, Drone, Count
        }

        // Each source owns exactly one voice. There is no unbounded PlayOneShot queue.
        sealed class Voice
        {
            public AudioSource Source;
            public double Start, End;
            public int Priority;
        }
        readonly Voice[] voices = new Voice[10];
        readonly AudioClip[] clips = new AudioClip[(int)Sound.Count];
        readonly double[] next = new double[(int)Sound.Count];
        bool muted, disposed;
        uint variation = 0x32ea47u;
        double lastClock;
        public bool Muted
        {
            get => muted;
            set
            {
                muted = value;
                if (value && !disposed) Silence();
            }
        }

        public RelayAudio(GameObject host)
        {
            if (!host) throw new ArgumentNullException(nameof(host));
            try
            {
                for (int i = 0; i < clips.Length; i++) clips[i] = Build((Sound)i);
                for (int i = 0; i < voices.Length; i++)
                {
                    var src = host.AddComponent<AudioSource>();
                    voices[i] = new Voice { Source = src };
                    src.playOnAwake = false;
                    src.loop = false;
                    src.spatialBlend = 0;
                    src.dopplerLevel = 0;
                    src.reverbZoneMix = 0;
                    src.bypassReverbZones = true;
                }
            }
            catch { Dispose(); throw; }
        }

        public void Click() => Trigger(Sound.Click, .36f, .044, 4);

        public void Play(Feedback fx)
        {
            if (disposed || muted) return;
            if (fx.Beat?.sound)
            {
                // Designer-supplied clips keep their pitch. We never destroy these.
                StartVoice(fx.Beat.sound, .58f, 1f, 0, 6, Clock(), true);
                return;
            }

            // Only a slight stereo offset so all warnings remain legible in mono.
            float right = .07f + Board.X(fx.Cell) * .043f;
            switch (fx.Kind)
            {
                case Signal.Step: Trigger(Sound.Step,.22f,.072,0,-.1f); break;
                case Signal.Dash: Trigger(Sound.Dash,.43f,.065,2,-.08f); break;
                case Signal.Shot:
                    if (fx.Area == 1) Trigger(Sound.Drone,.29f,.065,1);
                    else Trigger(Sound.Shot,.34f,.058,1,-.09f);
                    break;
                case Signal.Blade:
                    if (fx.Value >= 3) Trigger(Sound.Finisher,.54f,.08,3);
                    else Trigger(fx.Value == 2 ? Sound.BackCut : Sound.Cut,.44f,.052,2);
                    break;
                case Signal.Impact:
                    if (fx.Value < 17) Trigger(Sound.Tap,.25f,.052,1,right);
                    else Trigger(Sound.Hit,fx.Value >= 60 ? .5f : .37f,.047,2,right);
                    break;
                case Signal.Destroy: Trigger(Sound.Break,.46f,.09,3,right); break;
                case Signal.Warning: Trigger(Sound.Warning,.31f,.15,4,right); break;
                case Signal.Danger: Trigger(Sound.Danger,.36f,.08,3,right); break;
                case Signal.Hurt: Trigger(Sound.Hurt,.61f,.09,5,-.08f); break;
                case Signal.Parry: Trigger(Sound.Parry,.57f,.10,5,-.06f); break;
                case Signal.Cast: Trigger(Sound.Cast,.27f,.066,1,-.12f); break;
                case Signal.Skill:
                    switch (fx.Beat?.cue)
                    {
                        case Cue.Slash: Trigger(Sound.BackCut,.44f,.04,3); break;
                        case Cue.Laser: Trigger(Sound.Laser,.45f,.047,3); break;
                        case Cue.Thunder: Trigger(Sound.Thunder,.53f,.079,3); break;
                        case Cue.Ward: Trigger(Sound.Ward,.41f,.067,3,-.1f); break;
                        case Cue.Dash: Trigger(Sound.Dash,.46f,.065,2); break;
                        case Cue.Ember: Trigger(Sound.Ember,.42f,.08,3); break;
                        case Cue.Drone: Trigger(Sound.Drone,.37f,.055,2); break;
                        default: Trigger(Sound.Burst,.42f,.052,3); break;
                    }
                    break;
                case Signal.Shuffle: Trigger(Sound.Shuffle,.35f,.22,2); break;
                case Signal.Ready: Trigger(Sound.Ready,.38f,.2,4); break;
                case Signal.Invalid: Trigger(Sound.Invalid,.28f,.2,2); break;
                case Signal.Rage: Trigger(Sound.Rage,.55f,.45,5); break;
                case Signal.Clear: Trigger(Sound.Clear,.50f,.4,5); break;
            }
        }

        double Clock()
        {
            double now = AudioSettings.dspTime;
            // Output device changes can restart the DSP clock at zero.
            if (now < lastClock) Silence();
            lastClock = now;
            return now;
        }

        void Trigger(Sound id, float gain, double interval, int priority, float pan = 0)
        {
            if (muted || disposed) return;
            double now = Clock();
            int slot = (int)id;
            if (now < next[slot]) return;
            next[slot] = now + interval;
            // Subtle mechanical variation, independent of the gameplay PRNG.
            variation = unchecked(variation * 1664525u + 1013904223u);
            float shift = priority >= 4 ? 0 : ((variation >> 24) - 127.5f) * .00036f;
            StartVoice(clips[slot], gain, 1f + shift, pan, priority, now, false);
        }

        void StartVoice(AudioClip clip, float gain, float pitch, float pan, int priority, double now, bool custom)
        {
            Voice choice = null;
            int active = 0;
            foreach (var v in voices)
            {
                if (!v.Source || !v.Source.isActiveAndEnabled) continue;
                if (custom && v.Source.clip == clip && now - v.Start < .035) return;
                if (v.End <= now)
                {
                    if (choice == null || choice.End > now) choice = v;
                    continue;
                }
                active++;
                if (choice != null && choice.End <= now) continue;
                // Only interrupt a less important voice, preferably near its end.
                if (v.Priority >= priority) continue;
                if (choice == null || v.Priority < choice.Priority ||
                    (v.Priority == choice.Priority && v.End < choice.End)) choice = v;
            }
            if (choice == null) return;
            var src = choice.Source;
            src.Stop();
            src.clip = clip;
            src.volume = gain / (1f + .082f * active);
            src.pitch = pitch;
            src.panStereo = pan;
            src.priority = 190 - priority * 20;
            choice.Start = now;
            choice.End = now + Math.Max(.035, clip.length / pitch);
            choice.Priority = priority;
            src.Play();
        }

        void Silence()
        {
            Array.Clear(next, 0, next.Length);
            foreach (var v in voices)
            {
                if (v == null || !v.Source) continue;
                v.Source.Stop();
                v.Source.clip = null;
                v.End = 0;
            }
        }

        static void Release(UnityEngine.Object item)
        {
            if (!item) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(item);
            else UnityEngine.Object.DestroyImmediate(item);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Silence();
            foreach (var v in voices) if (v != null) Release(v.Source);
            foreach (var c in clips) Release(c);
        }

        // Millisecond-domain offline synthesizer. No OnAudioFilterRead or work on playback.
        sealed class Patch
        {
            const int Rate = 32000;
            const double Tau = Math.PI * 2;
            readonly double[] data = new double[Rate * 85 / 100];
            uint random;
            int written;
            public Patch(uint seed) { random = seed; }
            static int Index(int ms) => ms * (Rate / 1000);

            static double Envelope(int j, int attack, int length)
            {
                if (j < attack) return (double)j / attack;
                double u = (double)(length - j) / (length - attack);
                return u * u;
            }

            // A transducer drops rapidly from the strike frequency to the body resonance.
            public void Sweep(int at, int ms, double gain, double startHz, double endHz, int attack = 1)
            {
                int first = Index(at), n = Index(ms), rise = Index(attack);
                double phase = 0;
                for (int j = 0; j < n; j++)
                {
                    double k = 1 - (double)j / n;
                    phase += (endHz + (startHz - endHz) * k * k * k) * Tau / Rate;
                    data[first + j] += gain * Math.Sin(phase) * Envelope(j, rise, n);
                }
                written = Math.Max(written, first + n);
            }

            // Two cascaded low passes followed by subtraction of a slower low pass.
            public void Air(int at, int ms, double gain, int lowHz, int highHz, int attack = 1)
            {
                int first = Index(at), n = Index(ms), rise = Index(attack);
                double fast = 1 - Math.Exp(-Tau * highHz / Rate), slow = 1 - Math.Exp(-Tau * lowHz / Rate);
                double a = 0, b = 0, c = 0;
                for (int j = 0; j < n; j++)
                {
                    random ^= random << 13; random ^= random >> 17; random ^= random << 5;
                    double white = (random >> 8) / 8388608.0 - 1;
                    a += fast * (white - a);
                    b += fast * (a - b);
                    c += slow * (b - c);
                    data[first + j] += gain * (b - c) * Envelope(j, rise, n);
                }
                written = Math.Max(written, first + n);
            }

            public void Snap(int at, double scale)
            {
                Air(at,24,.7*scale,720,5900);
                Sweep(at,30,.36*scale,1260,430);
                Sweep(at+4,56,.42*scale,305,137);
            }
            public void Arc(int at, double scale)
            {
                for (int j = 0; j < 5; j++)
                {
                    int start = at + j * (j + 4);
                    Air(start,10+j*3,(1-j*.11)*scale,1200,6700);
                    Sweep(start,14+j*4,.24*scale,2100-j*190,310+j*80);
                }
            }

            public AudioClip Bake(string name, int echo)
            {
                int n = written + (echo > 0 ? Index(echo * 2) : 0);
                var samples = new float[n];
                double peak = .001, dc = 0;
                for (int i = 0; i < n; i++)
                {
                    double v = data[i];
                    if (echo > 0 && i >= Index(echo)) v += .17 * data[i-Index(echo)];
                    if (echo > 0 && i >= Index(echo*2)) v += .05 * data[i-Index(echo*2)];
                    dc += .005 * (v - dc);
                    double value = Math.Tanh(1.5*(v-dc));
                    value *= Math.Min(1,(n-1-i)/(double)Index(6));
                    peak = Math.Max(peak, Math.Abs(value));
                    samples[i] = (float)value;
                }
                for (int i = 0; i < n; i++) samples[i] *= (float)(.86/peak);
                var clip = AudioClip.Create("Relay / " + name, n, 1, Rate, false);
                clip.SetData(samples,0);
                return clip;
            }
        }

        static AudioClip Build(Sound id)
        {
            var p = new Patch(0xbead31u + (uint)id*97u);
            int room = 0;
            switch (id)
            {
                case Sound.Step:
                    p.Air(0,52,.85,390,2300); p.Sweep(1,56,.39,168,75);
                    p.Air(28,39,.48,930,3600); break;
                case Sound.Dash:
                    p.Air(0,187,2.3,140,1900,19); p.Air(9,125,1,760,4600,16);
                    p.Sweep(0,106,.27,325,1080,13); p.Sweep(34,162,.38,212,43);
                    p.Air(117,63,.55,570,3300); room=28; break;
                case Sound.Shot:
                    p.Snap(0,.82); p.Sweep(0,102,.67,1220,128);
                    p.Sweep(4,89,.43,233,71); p.Air(58,42,.34,860,3550); break;
                case Sound.Cut:
                case Sound.BackCut:
                case Sound.Finisher:
                    bool heavy = id==Sound.Finisher, back = id==Sound.BackCut;
                    p.Air(0,heavy?267:166,2.5,160,back?2750:1900,9);
                    p.Air(2,115,1.12,1320,5700,5);
                    p.Sweep(2,heavy?201:104,.36,back?876:621,heavy?73:191,4);
                    p.Sweep(9,heavy?248:138,.42,heavy?153:222,heavy?42:68);
                    p.Sweep(12,161,.14,back?1923:1521,back?1271:1022,3);
                    if (heavy) { p.Arc(13,.75); p.Air(51,215,1.94,90,1350); }
                    room=heavy?46:27; break;
                case Sound.Tap:
                    p.Snap(0,.63); p.Sweep(1,93,.44,336,84); p.Air(5,67,.62,130,1100); break;
                case Sound.Hit:
                    p.Snap(0,1); p.Air(0,126,2.1,115,2200); p.Sweep(0,156,.92,205,56);
                    p.Sweep(2,92,.39,680,149); p.Air(32,74,.86,400,3800); room=31; break;
                case Sound.Break:
                    p.Air(0,307,3.4,65,1240,3); p.Sweep(0,263,.75,191,39);
                    p.Arc(1,.91); p.Air(56,189,1.81,230,3600);
                    p.Snap(119,.43); p.Snap(181,.25); room=49; break;
                case Sound.Warning:
                    p.Sweep(0,161,.45,443,750,5); p.Air(2,72,.44,1020,2700);
                    p.Sweep(18,106,.13,940,1210,8); break;
                case Sound.Danger:
                    p.Air(0,195,2.13,170,2100,6); p.Sweep(0,163,.54,389,49);
                    p.Sweep(0,112,.22,980,165); p.Snap(4,.51); room=32; break;
                case Sound.Hurt:
                    p.Sweep(0,225,.71,274,47); p.Air(0,162,2.4,74,3000);
                    p.Sweep(10,224,.38,445,61); p.Sweep(12,185,.29,464,65);
                    p.Air(58,161,1.5,140,975); room=38; break;
                case Sound.Parry:
                    p.Snap(0,.7); p.Arc(6,.65); p.Sweep(2,142,.5,209,67);
                    p.Sweep(2,327,.41,1232,1023); p.Sweep(1,217,.23,1842,1650);
                    p.Air(16,232,.81,1050,3370,11); room=54; break;
                case Sound.Cast:
                    p.Air(0,93,1.3,340,2990,12); p.Sweep(0,109,.38,240,690,12); break;
                case Sound.Shuffle:
                    for (int j = 0; j < 6; j++)
                    {
                        int at = j*35+j*j*3;
                        p.Air(at,62,.89-j*.06,730,4900,4); p.Snap(at+1,.36);
                    }
                    p.Sweep(0,318,.23,395,126,32); p.Snap(302,.67); break;
                case Sound.Ready:
                    p.Snap(0,.67); p.Sweep(8,119,.45,461,853,5);
                    p.Sweep(14,188,.18,1578,1256); room=29; break;
                case Sound.Invalid:
                    p.Air(0,63,.67,290,2210); p.Sweep(0,122,.49,218,108);
                    p.Sweep(6,111,.23,249,112); break;
                case Sound.Rage:
                    p.Air(0,558,3.22,78,981,92); p.Sweep(0,441,.66,57,181,71);
                    p.Sweep(3,406,.42,80,229,90); p.Arc(119,.58); p.Arc(205,.68);
                    p.Air(212,307,1.63,460,3400,15); p.Sweep(216,309,.51,214,41); room=63; break;
                case Sound.Clear:
                    p.Snap(31,.64); p.Air(0,510,1.61,183,2170,72);
                    p.Sweep(29,337,.43,90,451,35); p.Sweep(106,313,.22,600,1418,29);
                    p.Air(120,456,.97,1500,4390,41); room=83; break;
                case Sound.Click:
                    p.Snap(0,.53); p.Sweep(0,52,.48,1049,519);
                    p.Sweep(17,68,.23,1442,1041); break;
                case Sound.Laser:
                    p.Arc(0,.66); p.Sweep(0,174,.61,1659,163);
                    p.Sweep(4,141,.32,1307,111); p.Air(12,162,1.6,260,2810); room=27; break;
                case Sound.Thunder:
                    p.Arc(0,1.3); p.Arc(61,.83); p.Sweep(7,232,.81,286,44);
                    p.Air(9,254,3.2,69,1731); p.Air(54,446,3.41,61,476,25);
                    p.Sweep(79,327,.46,117,41); room=68; break;
                case Sound.Burst:
                    p.Sweep(0,152,.6,343,58); p.Air(1,173,2.2,173,3276);
                    p.Snap(4,.51); p.Arc(14,.7); room=32; break;
                case Sound.Ward:
                    p.Air(0,234,1.24,240,1540,26); p.Sweep(0,207,.42,177,591,15);
                    p.Sweep(16,267,.22,1120,918,5); p.Sweep(17,231,.11,1650,1427,4); room=43; break;
                case Sound.Ember:
                    p.Air(0,376,3.1,53,984,19); p.Air(24,307,1.47,440,3190,21);
                    p.Sweep(4,278,.36,186,63);
                    for (int j=0; j<7; j++) p.Air(27+j*21+j*j*3,18+j,.82-j*.061,1220,5430);
                    room=34; break;
                case Sound.Drone:
                    p.Sweep(0,131,.44,981,305); p.Air(0,122,1.2,670,3213);
                    p.Snap(0,.54); p.Sweep(42,103,.28,755,293); break;
                default: throw new ArgumentOutOfRangeException(nameof(id));
            }
            return p.Bake(id.ToString(), room);
        }
    }
}
