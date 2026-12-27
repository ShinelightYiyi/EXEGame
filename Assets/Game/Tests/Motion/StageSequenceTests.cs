using NUnit.Framework;
using UnityEngine;

namespace Neon.MotionLab.Tests
{
    public sealed class StageSequenceTests
    {
        readonly StageStyle style=new();
        readonly MotionPlayer motion=new MotionPlayer(null,true);
        StageDirector director;
        StageSequencePlayer track;

        [SetUp]
        public void SetUp()
        {
            motion.Clear();motion.ReducedMotion=false;motion.Strength=1;
            director=new StageDirector(motion);
            track=new StageSequencePlayer(motion,director);
            style.bindings=StageStyle.DefaultBindings();
        }
        StagePose Tick(float delta){track.Advance(delta);return director.Tick(delta);}
        static StageSequence Steps(params StageStep[] steps)=>new StageSequence{steps=new(steps)};
        static StageStep Pan(float beat=0,float length=1)=>
            new StageStep{key="pan",action=StageAction.Focus,at=beat,beats=length};
        static StageStep Card(string key,float beat=0)=>
            new StageStep{key=key,motion=MotionIds.Board,at=beat};

        [Test]
        public void IndependentPartsUseAuthoredTempoAndStagger()
        {
            var first=Card("one");first.beats=1.5f;
            var take=Steps(Card("two",1),first);
            take.bpm=60;
            Assert.Greater(track.Play(take,style),0);
            Assert.AreEqual(1.5f,track.Duration,.0001f);
            Assert.IsFalse(track.TrySample("two",out _));
            Assert.IsFalse(track.TrySample("absent",out _));
            Tick(.3f);
            Assert.Greater(track.Sample("one").Alpha,track.Sample("one",3).Alpha);
            Tick(.7f);
            Assert.IsTrue(track.TrySample("two",out var next));
            Assert.AreEqual(0,next.Alpha,.00001f);
            Tick(.5f);
            Assert.IsFalse(track.Active);
            Assert.IsTrue(track.Sample("two").Done);
        }

        [Test]
        public void CuesCrossingAFrameBoundaryUseOnlyRemainingTime()
        {
            var take=Steps(Pan(.5f),new StageStep{key="wave",action=StageAction.Wave,at=.5f});
            track.Play(take,style,14,true);
            Assert.AreEqual(Vector2.zero,Tick(.24f).Pan);
            var pose=Tick(.09f);
            var expected=new StageDirector(motion);
            expected.Play(style,StageCue.Focus,14,true,.5f);
            expected.Play(style,StageCue.Wave,14,true);
            var reference=expected.Tick(.08f);
            Assert.AreEqual(reference.Pan.x,pose.Pan.x,.0001f);
            Assert.AreEqual(reference.Lift(3,true),pose.Lift(3,true),.0001f);
            Assert.Less(pose.Pan.x,0);
            Assert.Greater(pose.Lift(3,true),0);
            Assert.AreEqual(pose.Pan,Tick(0).Pan);
        }

        [Test]
        public void ExplicitTargetAndSceneBindingSurviveEditingTheRecipe()
        {
            var focus=Pan();focus.follow=false;focus.cell=3;
            style.Find(MotionIds.Board).id=MotionIds.Parry;
            var take=Steps(focus,Card("a"));
            track.Play(take,style,12,true);
            focus.right=true;take.steps.Clear();
            Assert.Greater(Tick(.09f).Pan.x,0);
            int reference=motion.Play(MotionIds.Parry);
            motion.Tick(.09f);
            Assert.IsTrue(track.TrySample("a",out var frame));
            Assert.AreEqual(motion.Sample(reference).Alpha,frame.Alpha,.0001f);
            Assert.AreEqual(motion.Sample(reference).Scale,frame.Scale,.0001f);
        }

        [Test]
        public void InvalidReplacementNeverStopsTheActiveTake()
        {
            int handle=track.Play(Steps(Pan()),style);
            Assert.AreEqual(0,track.Play(Steps(Card("a"),Card("a")),style));
            Assert.AreEqual(0,track.Play(StageSequence.Intro(),style,16));
            Assert.AreEqual(0,track.Play(null,style));
            Assert.AreEqual(0,track.Play(StageSequence.Intro(),style,0,false,float.NaN));
            Assert.IsTrue(track.IsPlaying(handle));
            Assert.Greater(Tick(.09f).Pan.x,0);
        }

        [Test]
        public void InterruptAffectsOwnedJobsOnlyAndHandlesAreVersioned()
        {
            int external=director.Play(style,StageCue.Push,seconds:1);
            int h=track.Play(Steps(Pan()),style);
            float pan=Tick(.15f).Pan.x;
            Assert.IsTrue(track.Stop(h));
            float released=Tick(.05f).Pan.x;
            Assert.Greater(released,0);
            Assert.Less(released,pan);
            Assert.IsTrue(director.Active(external));
            int second=track.Play(Steps(Card("a")),style);
            Assert.IsFalse(track.Stop(h,true));
            Assert.AreEqual(Vector2.zero,Tick(.005f).Pan);
            Assert.IsTrue(track.IsPlaying(second));
            Assert.IsTrue(track.Stop(second,true));
            Assert.IsTrue(director.Active(external));
        }

        [Test]
        public void ReducedMotionDropsScheduledCameraWithoutReplayingIt()
        {
            motion.ReducedMotion=true;
            track.Play(Steps(Pan(),Card("a")),style);
            Assert.AreEqual(Vector2.zero,Tick(.045f).Pan);
            var f=track.Sample("a");
            Assert.AreEqual(0,f.Y);
            Assert.AreEqual(0,f.Glow);
            Assert.Greater(f.Alpha,0);
            motion.ReducedMotion=false;
            Assert.AreEqual(Vector2.zero,Tick(.03f).Pan);
            track.Play(Steps(Pan()),style);
            Assert.Greater(Tick(.1f).Pan.x,0);
            motion.ReducedMotion=true;
            Assert.AreEqual(Vector2.zero,Tick(.01f).Pan);
        }

        [Test]
        public void LateFrameAndArbitraryInputCannotFireAnExpiredCue()
        {
            track.Play(Steps(Pan(2),Card("a",10)),style);
            Tick(float.NaN);Tick(float.PositiveInfinity);Tick(-1);
            Assert.AreEqual(0,track.Time);
            Assert.AreEqual(Vector2.zero,Tick(2).Pan);
            Assert.AreEqual(1,track.MissedDirections);
            Assert.IsTrue(track.Active);
            Assert.AreEqual(Vector2.zero,Tick(4).Pan);
            Assert.IsFalse(track.Active);
        }

        [Test]
        public void DirectorRateLimitsCannotStarveOtherMotions()
        {
            int external=director.Play(style,StageCue.Focus);
            int free=motion.Play(MotionIds.Scene);
            track.Play(Steps(Pan(),Card("board")),style);
            Tick(.1f);
            Assert.AreEqual(1,track.MissedDirections);
            Assert.IsTrue(track.TrySample("board",out _));
            Assert.AreEqual(0,motion.Sample(free).Progress,.0001f);
            track.Stop(true);
            Assert.IsTrue(director.Active(external));
        }

        [Test]
        public void RejectInvalidFieldsAndDirectorOversubscription()
        {
            StageStep a=Pan(), b=Pan(.3f), c=Pan(.55f);
            b.key="b"; c.key="c";
            Assert.IsNotNull(Steps(a,b,c).Error(style,motion));
            b.at=.08f;
            Assert.IsNotNull(Steps(a,b).Error(style,motion));
            b.at=1;
            Assert.IsNull(Steps(b,a).Error(style,motion));
            b.motion="bad.override";
            Assert.IsNotNull(Steps(b).Error(style,motion));
            Assert.IsNotNull(Steps(new StageStep{key="bad",motion="missing"}).Error(style,motion));
            Assert.IsNotNull(Steps(Pan(0,.1f)).Error(style,motion));
            Assert.IsNotNull(Steps(Pan(0,5)).Error(style,motion));
            Assert.IsNotNull(Steps(Pan(float.NaN)).Error(style,motion));
            Assert.IsNotNull(Steps(Pan(120)).Error(style,motion));
            Assert.IsNotNull(Steps().Error(style,motion));
            var longTake=Steps();
            for(int i=0;i<=StageSequence.MaxSteps;i++)longTake.steps.Add(Card("m"+i));
            Assert.IsNotNull(longTake.Error(style,motion));
        }

        [Test]
        public void IntroIsPureAndReturnsToRest()
        {
            var intro=StageSequence.Intro();
            Assert.IsNull(intro.Error(style,motion));
            track.Play(intro,style,2,true);
            for(int i=0;i<60;i++)Tick(1/60f);
            Assert.IsFalse(track.Active);
            Assert.AreEqual(0,track.MissedDirections);
            Assert.AreEqual(Vector2.zero,director.Pose.Pan);
            Assert.AreEqual(0,director.Pose.ZoomDelta);
            Assert.AreEqual(0,director.Pose.Lift(0,false));
            Assert.IsFalse(motion.Consume(0,"land"));
        }
    }
}
