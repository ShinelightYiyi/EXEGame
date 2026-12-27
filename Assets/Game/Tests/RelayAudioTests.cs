using System;
using System.Collections.Generic;
using Neon.Pulse;
using NUnit.Framework;
using UnityEngine;

namespace Neon.Tests
{
    public sealed class RelayAudioTests
    {
        [Test]
        public void EveryEventHasAnEditableDefinitionAndFiniteShortSamples()
        {
            var all=RelaySoundBank.Defaults();
            var keys=new HashSet<SoundCue>();
            Assert.AreEqual((int)SoundCue.Count,all.Count);
            foreach(var item in all)
            {
                Assert.IsTrue(keys.Add(item.cue));
                Assert.IsNull(item.Error());
                var spec=Sounds.Spec(item.cue);
                Assert.Greater(spec.Gain,0);
                Assert.GreaterOrEqual(spec.GapMs,30);
                float[] samples=RelayAudio.Synthesize(item.cue);
                Assert.Less(samples.Length,RelayAudio.SampleRate);
                Assert.AreEqual(0,samples[0]);
                Assert.AreEqual(0,samples[samples.Length-1]);
                float peak=0;
                foreach(float value in samples)peak=Math.Max(peak,Math.Abs(value));
                Assert.AreEqual(.86f,peak,.00001f,item.cue.ToString());
            }
        }

        static float Peak(float[] pcm,int startMs,int endMs)
        {
            float result=0;
            for(int i=startMs*RelayAudio.SampleRate/1000;i<endMs*RelayAudio.SampleRate/1000&&i<pcm.Length;i++)
                result=Math.Max(result,Math.Abs(pcm[i]));
            return result;
        }

        [Test]
        public void WarningsRemainDistinctInMono()
        {
            var single=RelayAudio.Synthesize(Sounds.Warning(AttackKind.Basic));
            var pair=RelayAudio.Synthesize(Sounds.Warning(AttackKind.Red));
            var scrape=RelayAudio.Synthesize(Sounds.Warning(AttackKind.White));
            Assert.Greater(Peak(pair,0,40),.4f);
            Assert.Less(Peak(pair,58,64),.02f);
            Assert.Greater(Peak(pair,65,100),.4f);
            Assert.Greater(Peak(single,58,64),.08f);
            Assert.Greater(Peak(scrape,140,166),.015f);
            Assert.AreEqual(0,Peak(single,145,166));
            Assert.AreEqual(SoundCue.Count,Sounds.Warning(AttackKind.Blue));
            Assert.AreEqual(SoundCue.Count,Sounds.Warning(AttackKind.Grey));
        }

        [Test]
        public void SharedGateBoundsBurstsAllowsUrgentWarningsAndResetsClock()
        {
            var gate=new SoundGate();
            Assert.IsTrue(gate.TryOpen(SoundCue.WarningBasic,3));
            Assert.IsFalse(gate.TryOpen(SoundCue.WarningBasic,3.04));
            Assert.IsTrue(gate.TryOpen(SoundCue.WarningWhite,3.04));
            Assert.IsFalse(gate.TryOpen(SoundCue.WarningRed,3.05));
            Assert.IsTrue(gate.TryOpen(SoundCue.WarningRed,3.13));
            Assert.IsTrue(gate.TryOpen(SoundCue.Point,3.13,1));
            Assert.IsFalse(gate.TryOpen(SoundCue.Point,3.15,1));
            Assert.IsTrue(gate.TryOpen(SoundCue.Point,3.17,1));
            Assert.IsTrue(gate.TryOpen(SoundCue.Point,0));
            Assert.IsFalse(gate.TryOpen(SoundCue.Count,1));
        }

        [Test]
        public void LegacyFeedbackAndOverridesHaveDefaultsAndBounds()
        {
            foreach(Signal signal in Enum.GetValues(typeof(Signal)))
                Assert.AreNotEqual(SoundCue.Count,SoundRouting.Classic(new Feedback(signal,0)));
            Assert.AreEqual(SoundCue.Finisher,SoundRouting.Classic(new Feedback(Signal.Blade,0,3)));
            Assert.AreEqual(SoundCue.Thunder,SoundRouting.Classic(
                new Feedback(Signal.Skill,0,beat:new Beat{cue=Cue.Thunder})));
            Assert.AreEqual(0,Sounds.Volume(-1));
            Assert.AreEqual(1,Sounds.Volume(2));
            Assert.IsNotNull(new SoundSetting{gain=float.NaN}.Error());
            Assert.IsNotNull(new SoundSetting{pitch=5}.Error());
            Assert.IsNotNull(new SoundSetting{gapMs=-1}.Error());
        }

        [Test]
        public void UnityAssetWarningFollowsTheActualTickAndTheHighestLiveThreat()
        {
            var book=ScriptableObject.CreateInstance<CombatBook>();
            try
            {
                book.rules=new SignalRules();
                var fight=new Fight(book);
                var me=new Unit(0,5,100){Id=0};
                var other=new Unit(1,5,100){Id=1};
                fight.Units.Add(me);fight.Units.Add(other);
                var h=new Strike{Owner=other,Mask=0xff,At=60,Warn=15,Beat=new Beat{kind=AttackKind.Red}};
                var w=new Strike{Owner=other,Mask=0xff,At=51,Warn=15,Beat=new Beat{kind=AttackKind.White}};
                Notice Event(PulseEvent kind,int tick,Strike hit)=>new Notice(kind,tick,other,0,null,hit,hit.Mask);
                SoundCue Route(Notice e)=>SoundRouting.Pulse(e,fight,0);
                Assert.AreEqual(SoundCue.Count,Route(Event(PulseEvent.Cast,1,h)));
                Assert.AreEqual(SoundCue.Count,Route(Event(PulseEvent.Warn,1,h)));
                var red=Event(PulseEvent.Warn,15,h);
                Assert.AreEqual(SoundCue.WarningRed,Route(red));
                Assert.AreEqual(SoundCue.Count,SoundRouting.Pulse(red,fight,1));
                fight.Events.Add(Event(PulseEvent.Warn,15,w));
                Assert.AreEqual(SoundCue.Count,Route(red));
                Assert.AreEqual(SoundCue.WarningWhite,Route(fight.Events[0]));
                w.Nullified=1<<me.Id;
                Assert.AreEqual(SoundCue.WarningRed,Route(red));
                h.Mask=0;
                Assert.AreEqual(SoundCue.Count,Route(red));
                me.Sp=fight.Rules.maxPoints;
                Assert.AreEqual(SoundCue.PointsFull,Route(new Notice(PulseEvent.Point,15,me,1,null,null,0)));
                me.Fuel=fight.Rules.ultMax;
                Assert.AreEqual(SoundCue.UltimateFull,Route(new Notice(PulseEvent.Charge,15,me,1,null,null,0)));
            }
            finally{UnityEngine.Object.DestroyImmediate(book);}
        }
    }
}
