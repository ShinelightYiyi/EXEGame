using System.Collections.Generic;
using Neon.Pulse;
using NUnit.Framework;

namespace Neon.Tests
{
    public sealed class SkillFxTests
    {
        [Test]
        public void OldBeatInheritsSceneWithoutBeingEdited()
        {
            var beat=new Beat{cue=Cue.Ember};
            var fx=new SkillFx(beat,.28f);
            Assert.AreEqual(.28f,fx.Life);
            Assert.AreEqual(1f,fx.Width);
            Assert.AreEqual(1f,fx.Intensity);
            Assert.AreEqual(Cue.Ember,fx.Shape);
            Assert.IsNull(fx.Motion);
            Assert.AreEqual(0f,beat.fxLife);
        }

        [Test]
        public void InvalidSettingsFallBackAndLargeValuesAreLimited()
        {
            var beat=new Beat{fxLife=float.PositiveInfinity,fxWidth=-3,fxIntensity=float.NaN,fxMotion="invalid id"};
            var invalid=new SkillFx(beat,float.NaN);
            Assert.AreEqual(.19f,invalid.Life);
            Assert.AreEqual(1f,invalid.Width);
            Assert.AreEqual(1f,invalid.Intensity);
            Assert.IsNull(invalid.Motion);
            beat.fxLife=10;beat.fxWidth=25;beat.fxIntensity=.01f;beat.fxMotion="skill.twin_1";
            var clipped=new SkillFx(beat);
            Assert.AreEqual(.60f,clipped.Life);
            Assert.AreEqual(2f,clipped.Width);
            Assert.AreEqual(.25f,clipped.Intensity);
            Assert.AreEqual("skill.twin_1",clipped.Motion);
        }

        [Test]
        public void ReducedDisablesTimelinesAndLimitsPersistentFlashes()
        {
            var beat=new Beat{fxLife=.6f,fxIntensity=1.6f,fxWidth=2f,fxMotion="guard.perfect"};
            var fx=new SkillFx(beat,reduced:true);
            Assert.IsNull(fx.Motion);
            Assert.AreEqual(.10f,fx.Life);
            Assert.AreEqual(.66f,fx.Intensity);
            Assert.AreEqual(1f,fx.Width);
            Assert.AreEqual("guard.perfect",beat.fxMotion);
        }

        static Notice HitAt(Strike h,int unit,int cell,int power,PulseEvent kind=PulseEvent.Damage)
        {
            var target=new Unit(1,cell,99){Id=unit};
            return new Notice(kind,h.At,target,power,h.Owner,h,0);
        }

        [Test]
        public void MultiTargetStrikeOnlyStampsActuallyDamagedCells()
        {
            var strike=new Strike{At=8,Mask=0xf0,Nullified=1<<3};
            var events=new List<Notice>{
                HitAt(strike,1,4,8),HitAt(strike,2,5,-2),HitAt(strike,3,6,12),
                HitAt(strike,4,7,0),HitAt(strike,5,8,5),HitAt(new Strike{At=8},6,7,6)
            };
            int cells=SkillFx.ImpactCells(strike,events,out bool contact);
            Assert.AreEqual((1<<4)|(1<<5),cells);
            Assert.IsTrue(contact);
            Assert.AreEqual(0xf0,strike.Mask);
            Assert.AreEqual(1<<3,strike.Nullified);
        }

        [Test]
        public void DodgeAndPerfectGuardDoNotProduceImpactStamps()
        {
            var strike=new Strike{At=6,Mask=0xff};
            var events=new List<Notice>{HitAt(strike,1,6,0,PulseEvent.Dodge)};
            Assert.AreEqual(0,SkillFx.ImpactCells(strike,events,out bool contact));
            Assert.IsFalse(contact);
            events.Add(HitAt(strike,2,5,2,PulseEvent.Perfect));
            Assert.AreEqual(0,SkillFx.ImpactCells(strike,events,out contact));
            Assert.IsTrue(contact);
        }
    }
}
