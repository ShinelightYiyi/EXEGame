using System;
using Neon.Pulse;
using UnityEngine;
using Sound = Neon.SoundCue;

namespace Neon
{
    /// <summary>Cached, bounded, 2D effects. Call on the Unity main thread.</summary>
    public sealed class RelayAudio : IDisposable
    {
        public const int SampleRate=32000;
#if UNITY_EDITOR
        // Optional per-instance sink for frame-stepped editor captures. The
        // normal player build contains neither this interface nor any capture.
        public interface ICapture
        {
            double Clock { get; }
            double Start(int voice, SoundCue cue, float gain, float pitch, float pan);
            void Silence();
        }
        public ICapture Capture { get; set; }
        public int CaptureVoiceCount=>voices.Length;
#endif
        sealed class Voice
        {
            public AudioSource Source;
            public double Start,End;
            public int Priority;
            public float Gain;
            public SoundBus Bus;
        }
        readonly Voice[] voices=new Voice[10];
        readonly AudioClip[] clips=new AudioClip[(int)Sound.Count];
        readonly SoundGate gate=new SoundGate();
        RelaySoundBank bank;
        bool muted,disposed;
        uint variation=0x32ea47u;
        double lastClock;
        float master=1,warning=1,combat=1,ui=1;

        public bool Muted
        {
            get=>muted;
            set
            {
                if(muted==value)return;
                muted=value;
                if(value&&!disposed)Silence();
            }
        }
        public float MasterVolume {get=>master;set=>SetVolumes(value,warning,combat,ui);}
        public float WarningVolume {get=>warning;set=>SetVolumes(master,value,combat,ui);}
        public float CombatVolume {get=>combat;set=>SetVolumes(master,warning,value,ui);}
        public float UiVolume {get=>ui;set=>SetVolumes(master,warning,combat,value);}

        public RelayAudio(GameObject host):this(host,Resources.Load<RelaySoundBank>(RelaySoundBank.ResourcePath)){}
        public RelayAudio(GameObject host,RelaySoundBank profile)
        {
            if(!host)throw new ArgumentNullException(nameof(host));
            try
            {
                for(int i=0;i<clips.Length;i++)
                {
                    var samples=Synthesize((Sound)i);
                    var clip=clips[i]=AudioClip.Create("Relay / "+(Sound)i,samples.Length,1,SampleRate,false);
                    clip.SetData(samples,0);
                }
                for(int i=0;i<voices.Length;i++)
                {
                    var src=host.AddComponent<AudioSource>();
                    voices[i]=new Voice{Source=src};
                    src.playOnAwake=false;src.loop=false;src.spatialBlend=0;
                    src.dopplerLevel=0;src.reverbZoneMix=0;src.bypassReverbZones=true;
                }
                UseBank(profile,true);
            }
            catch { Dispose();throw; }
        }

        public void UseBank(RelaySoundBank profile,bool resetMix=false)
        {
            bank=profile;
            if(!resetMix)return;
            if(bank)SetVolumes(bank.master,bank.warning,bank.combat,bank.ui);
            else SetVolumes(1,1,1,1);
        }
        public void SetVolumes(float master,float warning,float combat,float ui)
        {
            this.master=Sounds.Volume(master);this.warning=Sounds.Volume(warning);
            this.combat=Sounds.Volume(combat);this.ui=Sounds.Volume(ui);
            if(disposed)return;
            foreach(var v in voices)
                if(v!=null && v.Source)v.Source.volume=v.Gain*Level(v.Bus);
        }
        float Level(SoundBus bus)=>master*(bus==SoundBus.Warning?warning:bus==SoundBus.Ui?ui:combat);
        public void Click()=>Play(Sound.Click);
        public void Play(Sound id)=>Trigger(id);
        public void PlayWarning(AttackKind kind)=>Trigger(Sounds.Warning(kind));
        public void Play(Feedback fx)
        {
            if(muted||disposed)return;
            var id=SoundRouting.Classic(fx);
            float pan=fx.Kind switch
            {
                Signal.Impact or Signal.Destroy or Signal.Warning or Signal.Danger=>.07f+Board.X(fx.Cell)*.043f,
                Signal.Step or Signal.Dash or Signal.Shot or Signal.Hurt or Signal.Cast=>-.09f,
                _=>0
            };
            Trigger(id,pan,fx.Beat?.sound,fx.Kind==Signal.Impact&&fx.Value>=60?1.25f:1);
        }
        public void PlayPulse(Notice e,Fight fight,int side,bool both=false)
        {
            if(muted || disposed)return;
            var id=SoundRouting.Pulse(e,fight,side,both);
            if(id==Sound.Count)return;
            float pan=Sounds.Spec(id).Bus==SoundBus.Combat?(fight.Units[e.Source].Side==side?-.09f:.09f):0;
            Trigger(id,pan,e.Kind==PulseEvent.Strike?e.Hit?.Beat?.sound:null);
        }
        public void PlayPreviewWarnings(Fight fight,int side,int first)
        {
            if(muted || disposed || fight==null || first<0)return;
            for(int i=first;i<fight.Events.Count;i++)
            {
                var e=fight.Events[i];
                if(e.Kind==PulseEvent.Warn)Trigger(SoundRouting.Pulse(e,fight,side,false,first));
            }
        }

        void Trigger(Sound id,float pan=0,AudioClip beat=null,float gain=1)
        {
            if(muted || disposed || (uint)id>=(uint)Sound.Count)return;
            var spec=Sounds.Spec(id);
            if(Level(spec.Bus)<=0)return;
            var entry=bank?bank.Find(id):null;
            if(entry!=null && entry.Error()!=null)entry=null;
            if(entry!=null && (!entry.enabled||entry.gain<=0))return;
#if UNITY_EDITOR
            // The export may only synthesize our own effects. Do not read or
            // play an externally assigned clip, even when one is authored.
            if(Capture!=null)beat=null;
            double now=Capture?.Clock??AudioSettings.dspTime;
#else
            double now=AudioSettings.dspTime;
#endif
            if(now<lastClock)Silence();
            lastClock=now;
            // Explicit beat clips keep their pitch and their own duplicate gate.
            if((!beat || entry!=null&&entry.gapMs>0) && !gate.TryOpen(id,now,entry?.gapMs??0))return;
            AudioClip overrideClip=beat?beat:entry?.replacement;
#if UNITY_EDITOR
            if(Capture!=null)overrideClip=null;
#endif
            var clip=overrideClip?overrideClip:clips[(int)id];
            float pitch=beat?1:entry?.pitch??1;
            if(!overrideClip && spec.Priority<4)
            {
                variation=unchecked(variation*1664525u+1013904223u);
                pitch*=1+((variation>>24)-127.5f)*.00029f;
            }
            gain=(beat ? .58f : spec.Gain*gain)*(entry?.gain??1);
            StartVoice(id,clip,spec,Math.Min(.84f,gain),pitch,pan,now,overrideClip);
        }
        void StartVoice(Sound id,AudioClip clip,SoundSpec spec,float gain,float pitch,float pan,double now,bool custom)
        {
            Voice free=null,weak=null;
            int active=0;
            bool alert=false;
#if UNITY_EDITOR
            bool offline=Capture!=null;
#else
            const bool offline=false;
#endif
            foreach(var v in voices)
            {
                if(!offline && (!v.Source || !v.Source.isActiveAndEnabled))continue;
                if(custom && v.Source.clip==clip && now-v.Start<.045)return;
                if(v.End<=now){free??=v;continue;}
                active++;
                alert|=v.Bus==SoundBus.Warning;
                if(v.Priority>=spec.Priority)continue;
                if(weak==null || v.Priority<weak.Priority || v.Priority==weak.Priority && v.End<weak.End)weak=v;
            }
            // Two voices remain available for critical feedback during large bursts.
            Voice choice=active>=voices.Length-2 && spec.Priority<5?weak:free??weak;
            if(choice==null)return;
            if(alert && spec.Priority<5)gain*=.64f;
            gain/=1+(spec.Priority>=5?.046f:.115f)*active;
            choice.Gain=gain;choice.Bus=spec.Bus;
#if UNITY_EDITOR
            if(Capture!=null)
            {
                double duration=Capture.Start(Array.IndexOf(voices,choice),id,gain*Level(spec.Bus),pitch,pan);
                choice.Start=now;choice.End=now+Math.Max(.035,duration);choice.Priority=spec.Priority;
                return;
            }
#endif
            var src=choice.Source;
            src.Stop();src.clip=clip;
            src.volume=gain*Level(spec.Bus);src.pitch=pitch;src.panStereo=pan;
            src.priority=190-spec.Priority*20;
            choice.Start=now;choice.End=now+Math.Max(.035,clip.length/pitch);choice.Priority=spec.Priority;
            src.Play();
        }

        void Silence()
        {
            gate.Reset();
#if UNITY_EDITOR
            Capture?.Silence();
#endif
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
            const int Rate = SampleRate;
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

            public float[] Bake(int echo)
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
                return samples;
            }
        }

        public static float[] Synthesize(Sound id)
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
                case Sound.WarningBasic:
                    // One rounded, hollow metal pulse. No stereo cue is required.
                    p.Sweep(0,141,.47,614,730,4);p.Sweep(2,85,.16,1050,890,3);
                    p.Air(0,36,.53,530,2470,2);p.Sweep(0,76,.16,331,161);break;
                case Sound.WarningRed:
                    // Separate attacks with a short quiet valley in between.
                    for(int j=0;j<2;j++)
                    {
                        int at=j*64;
                        p.Air(at,40,.9,490,3420);p.Sweep(at,56,.52,1110,322,2);
                        p.Sweep(at+3,53,.36,417,257,3);
                    }
                    break;
                case Sound.WarningWhite:
                    // Continuous shearing hiss cuts through a busy midrange.
                    p.Air(0,198,2.35,1050,5450,16);p.Air(0,126,1.31,320,3010,7);
                    p.Sweep(1,179,.23,2221,607,9);p.Sweep(14,188,.18,328,1104,24);
                    p.Air(72,90,1.12,1770,4580,15);break;
                case Sound.Danger:
                    p.Air(0,195,2.13,170,2100,6); p.Sweep(0,163,.54,389,49);
                    p.Sweep(0,112,.22,980,165); p.Snap(4,.51); room=32; break;
                case Sound.Hurt:
                    p.Sweep(0,225,.71,274,47); p.Air(0,162,2.4,74,3000);
                    p.Sweep(10,224,.38,445,61); p.Sweep(12,185,.29,464,65);
                    p.Air(58,161,1.5,140,975); room=38; break;
                case Sound.Parry:
                    p.Snap(0,.9);p.Arc(5,.45);p.Sweep(0,159,.76,283,65);
                    p.Sweep(6,268,.36,1380,978);p.Sweep(4,190,.18,1940,1527);
                    p.Air(14,205,.9,960,3190,11);p.Air(31,140,1.3,150,1270,16);
                    room=43;break;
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
                case Sound.Point:
                    p.Snap(0,.43);p.Sweep(0,102,.42,854,1340,3);
                    p.Air(7,53,.48,1170,3900);break;
                case Sound.PointsFull:
                    p.Snap(0,.67);p.Sweep(0,158,.39,480,1220,6);
                    p.Sweep(7,225,.23,1880,1520,8);p.Air(19,151,.94,910,3760,18);
                    room=26;break;
                case Sound.UltimateFull:
                    p.Air(0,294,1.7,270,2170,26);p.Sweep(0,272,.44,157,788,18);
                    p.Sweep(9,250,.18,635,1644,9);p.Arc(76,.63);
                    p.Sweep(86,197,.41,286,73,5);room=37;break;
                case Sound.Draw:
                    p.Air(0,103,1.36,540,4160,11);p.Air(12,67,.66,1040,4920,4);
                    p.Snap(54,.48);p.Sweep(54,49,.31,526,171);break;
                case Sound.Deal:
                    for(int j=0;j<3;j++)
                    {
                        int at=j*53;
                        p.Air(at,110,1.12,560,3500,13);p.Snap(at+24,.31+j*.095);
                    }
                    p.Sweep(132,115,.41,470,151);break;
                case Sound.Confirm:
                    p.Air(0,79,.74,320,2700,5);p.Snap(6,.94);p.Sweep(8,94,.47,583,136);
                    p.Sweep(12,135,.29,1127,742);p.Sweep(29,84,.28,221,67);room=19;break;
                case Sound.Transition:
                    p.Air(0,281,2.2,135,1600,88);p.Air(20,198,.84,720,3210,72);
                    p.Sweep(4,272,.39,83,389,76);p.Sweep(97,149,.34,583,99,5);break;
                case Sound.Victory:
                    p.Snap(5,.62);p.Air(0,481,1.8,182,2054,68);
                    p.Sweep(0,258,.52,127,442,27);p.Air(54,385,.95,1050,3960,30);
                    p.Arc(113,.44);p.Sweep(107,304,.21,1720,871,6);
                    p.Sweep(118,306,.68,257,59);room=62;break;
                case Sound.Defeat:
                    p.Air(0,403,1.65,102,1580,4);p.Sweep(0,433,.64,233,51,8);
                    p.Sweep(8,316,.22,825,117,3);p.Snap(98,.38);
                    p.Air(34,344,.92,403,2060,11);room=49;break;
                default: throw new ArgumentOutOfRangeException(nameof(id));
            }
            return p.Bake(room);
        }
    }
}
