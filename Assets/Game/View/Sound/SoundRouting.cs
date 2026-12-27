using System;
using Neon.Pulse;

namespace Neon
{
    /// <summary>Read-only event routing. The Count sentinel means no audible event.</summary>
    public static class SoundRouting
    {
        public static SoundCue SkillCue(Cue shape)=>shape switch
        {
            Cue.Slash=>SoundCue.BackCut,Cue.Laser=>SoundCue.Laser,Cue.Thunder=>SoundCue.Thunder,
            Cue.Ward=>SoundCue.Ward,Cue.Dash=>SoundCue.Dash,Cue.Ember=>SoundCue.Ember,
            Cue.Drone=>SoundCue.Drone,_=>SoundCue.Burst
        };

        public static SoundCue Classic(Feedback fx)=>fx.Kind switch
        {
            Signal.Step=>SoundCue.Step,Signal.Dash=>SoundCue.Dash,
            Signal.Shot=>fx.Area==1?SoundCue.Drone:SoundCue.Shot,
            Signal.Blade=>fx.Value>=3?SoundCue.Finisher:fx.Value==2?SoundCue.BackCut:SoundCue.Cut,
            Signal.Impact=>fx.Value<17?SoundCue.Tap:SoundCue.Hit,
            Signal.Destroy=>SoundCue.Break,Signal.Warning=>SoundCue.WarningBasic,
            Signal.Danger=>SoundCue.Danger,Signal.Hurt=>SoundCue.Hurt,Signal.Parry=>SoundCue.Parry,
            Signal.Cast=>SoundCue.Cast,Signal.Skill=>SkillCue(fx.Beat?.cue??Cue.Burst),
            Signal.Shuffle=>SoundCue.Shuffle,Signal.Ready=>SoundCue.Ready,Signal.Invalid=>SoundCue.Invalid,
            Signal.Rage=>SoundCue.Rage,Signal.Clear=>SoundCue.Clear,_=>SoundCue.Count
        };

        static SoundCue Warning(Notice e,Fight f,int side,bool both)
        {
            var hit=e.Hit;
            if(e.Kind!=PulseEvent.Warn || hit?.Owner==null || hit.Beat==null || !hit.Attack ||
                hit.Owner.Id!=e.Source || !hit.Owner.Alive || hit.Warn!=e.Tick || hit.At<=e.Tick ||
                hit.Mask==0 || !both && hit.Owner.Side==side)return SoundCue.Count;
            foreach(var unit in f.Units)
                if(unit.Alive && unit.Side!=hit.Owner.Side && (hit.Nullified&(1<<unit.Id))==0)
                    return Sounds.Warning(hit.Kind);
            return SoundCue.Count;
        }

        public static SoundCue Pulse(Notice e,Fight f,int side,bool both=false,int first=0)
        {
            if(f==null || (uint)e.Source>=(uint)f.Units.Count)return SoundCue.Count;
            var unit=f.Units[e.Source];
            bool local=both||unit.Side==side;
            switch(e.Kind)
            {
                case PulseEvent.Warn:
                    var warning=Warning(e,f,side,both);
                    if(warning==SoundCue.Count)return warning;
                    // One cue per simultaneous warning cluster. A white blade
                    // requiring movement wins over a red arc and a basic shot.
                    for(int i=Math.Max(0,first);i<f.Events.Count;i++)
                    {
                        var other=f.Events[i];
                        if(other.Kind!=PulseEvent.Warn || other.Tick!=e.Tick || other.Hit==e.Hit)continue;
                        if(Sounds.Spec(Warning(other,f,side,both)).Priority>Sounds.Spec(warning).Priority)
                            return SoundCue.Count;
                    }
                    return warning;
                case PulseEvent.Step:return SoundCue.Step;
                case PulseEvent.Dash:return SoundCue.Dash;
                case PulseEvent.Strike:
                    if(e.Hit?.Beat==null || e.Hit.Cast==null)return SoundCue.Count;
                    if(e.Hit.Cast.Normal)
                        return e.Hit.Cast.Action==Act.Shot?SoundCue.Shot:
                            unit.Variant>=2?SoundCue.Finisher:unit.Variant==1?SoundCue.BackCut:SoundCue.Cut;
                    return SkillCue(e.Hit.Beat.cue);
                case PulseEvent.Perfect:return SoundCue.Parry;
                case PulseEvent.Block:return SoundCue.Ready;
                case PulseEvent.Shield:return SoundCue.Ward;
                case PulseEvent.Drop:return SoundCue.Break;
                case PulseEvent.Damage:
                    if(e.Value==0)return SoundCue.Count;
                    if(e.Value<0)return SoundCue.Ward;
                    return unit.Side==side&&!both?SoundCue.Hurt:e.Value<17?SoundCue.Tap:SoundCue.Hit;
            }
            if(!local)return SoundCue.Count;
            return e.Kind switch
            {
                PulseEvent.Cast when !both=>SoundCue.Cast,
                PulseEvent.Draw=>SoundCue.Draw,PulseEvent.Shuffle=>SoundCue.Shuffle,
                PulseEvent.Invalid=>SoundCue.Invalid,
                PulseEvent.Point when e.Value>0=>unit.Sp>=f.Rules.maxPoints?SoundCue.PointsFull:SoundCue.Point,
                PulseEvent.Charge when e.Value>0 && unit.Fuel>=f.Rules.ultMax=>SoundCue.UltimateFull,
                _=>SoundCue.Count
            };
        }
    }

    /// <summary>Bound duplicate events on the audio clock, independent of simulation speed.</summary>
    public sealed class SoundGate
    {
        readonly double[] next=new double[(int)SoundCue.Count];
        double clock,alertUntil;
        int alertPriority;
        public bool TryOpen(SoundCue cue,double now,float gapMs=0)
        {
            if((uint)cue>=(uint)SoundCue.Count || double.IsNaN(now) || double.IsInfinity(now) || now<0)return false;
            if(now<clock)Reset();
            clock=now;
            var spec=Sounds.Spec(cue);
            int index=(int)cue;
            if(now<next[index])return false;
            if(spec.Bus==SoundBus.Warning)
            {
                if(now<alertUntil && spec.Priority<=alertPriority)return false;
                alertUntil=now+.047;
                alertPriority=spec.Priority;
            }
            double gap=gapMs>0&&gapMs<=1000?Math.Max(30,gapMs):spec.GapMs;
            next[index]=now+gap*.001;
            return true;
        }
        public void Reset()
        {
            Array.Clear(next,0,next.Length);
            clock=alertUntil=0;alertPriority=0;
        }
    }
}
