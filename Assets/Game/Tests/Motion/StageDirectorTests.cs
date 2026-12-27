using NUnit.Framework;
using UnityEngine;

namespace Neon.MotionLab.Tests
{
    public sealed class StageDirectorTests
    {
        [Test]
        public void OppositeBoardsMirrorAndDelayDoesNotExtendTheEffect()
        {
            var d=new StageDirector(new MotionPlayer(null,false));
            var s=new StageStyle();
            int left=d.Play(s,StageCue.Focus,0,seconds:.4f,delay:.2f);
            Assert.Greater(left,0);
            Assert.AreEqual(Vector2.zero,d.Tick(.2f).Pan);
            var pan=d.Tick(.2f).Pan;
            Assert.Greater(pan.x,0);
            Assert.Greater(pan.y,0);
            Assert.AreEqual(Vector2.zero,d.Tick(.2f).Pan);
            Assert.IsFalse(d.Active(left));
            int right=d.Play(s,StageCue.Focus,0,true,.4f);
            var mirror=d.Tick(.2f).Pan;
            Assert.AreEqual(-pan.x,mirror.x,.0001f);
            Assert.AreEqual(pan.y,mirror.y,.0001f);
            Assert.IsFalse(d.Cancel(left));
            Assert.IsTrue(d.Active(right));
        }

        [Test]
        public void StopFreezesPhaseAndSmoothlyReturnsOnlyTheRequestedEffect()
        {
            var d=new StageDirector(new MotionPlayer(null,false));
            var s=new StageStyle();
            int focus=d.Play(s,StageCue.Focus);
            int push=d.Play(s,StageCue.Push);
            float before=d.Tick(.13f).Pan.x;
            Assert.IsTrue(d.Cancel(focus));
            float returning=d.Tick(.05f).Pan.x;
            Assert.Greater(returning,0);
            Assert.Less(returning,before);
            Assert.AreEqual(Vector2.zero,d.Tick(.05f).Pan);
            Assert.IsFalse(d.Active(focus));
            Assert.IsTrue(d.Active(push));
            Assert.Greater(d.Pose.ZoomDelta,0);
            Assert.IsTrue(d.Cancel(push,true));
            Assert.AreEqual(0,d.Pose.ZoomDelta);
            var scheduled=d.Play(s,StageCue.Wave,delay:.4f);
            d.Reset();
            Assert.IsFalse(d.Active(scheduled));
            Assert.AreEqual(0,d.Tick(.55f).Lift(0,false));
        }

        [Test]
        public void ConcurrentEffectsStayInsideSceneBoundsAndRecover()
        {
            var d=new StageDirector(new MotionPlayer(null,false){Strength=2});
            var s=new StageStyle{focusPixels=18,pushPercent=3,wavePixels=8};
            foreach(var cue in new[]{StageCue.Focus,StageCue.Push,StageCue.Wave})
            {
                Assert.Greater(d.Play(s,cue,seconds:.6f,strength:2),0);
                Assert.AreEqual(0,d.Play(s,cue,delay:.05f));
                Assert.Greater(d.Play(s,cue,seconds:.55f,strength:2,delay:.12f),0);
                Assert.AreEqual(0,d.Play(s,cue,delay:.45f));
            }
            bool lifted=false;
            for(int i=0;i<80;i++)
            {
                var state=d.Tick(.01f);
                Assert.LessOrEqual(Mathf.Abs(state.Pan.x),18);
                Assert.LessOrEqual(Mathf.Abs(state.Pan.y),8);
                Assert.LessOrEqual(state.ZoomDelta,.03f);
                for(int j=0;j<2;j++)for(int row=0;row<4;row++)
                {
                    float lift=state.Lift(row,j!=0);
                    lifted|=lift>1;
                    Assert.LessOrEqual(Mathf.Abs(lift),8);
                    if(row>0)Assert.LessOrEqual(Mathf.Abs(lift-state.Lift(row-1,j!=0)),5.0001f);
                }
            }
            Assert.IsTrue(lifted);
            Assert.AreEqual(Vector2.zero,d.Pose.Pan);
            Assert.AreEqual(0,d.Pose.ZoomDelta);
            Assert.AreEqual(0,d.Pose.Lift(3,true));
        }

        [Test]
        public void ReducedMotionClearsPendingWorkAndCannotReplayItLater()
        {
            var player=new MotionPlayer(null,false);
            var d=new StageDirector(player);
            var s=new StageStyle();
            int id=d.Play(s,StageCue.Push);
            int pending=d.Play(s,StageCue.Wave,delay:.2f);
            Assert.Greater(d.Tick(.15f).ZoomDelta,0);
            player.ReducedMotion=true;
            Assert.AreEqual(0,d.Tick(0).ZoomDelta);
            Assert.IsFalse(d.Active(id));
            Assert.IsFalse(d.Active(pending));
            Assert.AreEqual(0,d.Play(s,StageCue.Focus));
            player.ReducedMotion=false;
            Assert.AreEqual(0,d.Tick(.16f).Lift(0,false));
            player.Strength=0;
            Assert.AreEqual(0,d.Play(s,StageCue.Wave));
        }

        [Test]
        public void AuthoredProgressIsIndependentOfGlobalSlotsMarkersAndShake()
        {
            var clip=new MotionClip{id="stage.slow",duration=1};
            clip.tracks.Add(new MotionTrack{channel=Channel.Progress,easing=Easing.InCubic,duration=1});
            clip.tracks.Add(new MotionTrack{channel=Channel.Shake,from=6,to=6,duration=1});
            var player=new MotionPlayer(new[]{clip},true);
            int h=player.Play(clip.id);
            var s=new StageStyle{focusMotion=clip.id};
            var director=new StageDirector(player);
            director.Play(s,StageCue.Focus,seconds:1);
            var styled=director.Tick(.25f);
            Assert.AreEqual(0,player.Sample(h).Progress);
            Assert.AreEqual(0,styled.ZoomDelta);
            Assert.Greater(styled.Pan.x,0);
            director.Reset(true);
            var basic=new StageStyle();
            director.Play(basic,StageCue.Focus,seconds:1);
            Assert.Greater(director.Tick(.25f).Pan.x,styled.Pan.x);
            Assert.AreEqual(0,director.Play(basic,StageCue.Push,motionId:"missing"));
            Assert.IsNull(s.Error(player));
            var copy=new StageStyle();
            copy.CopyFrom(s,false,true);
            Assert.AreEqual(clip.id,copy.focusMotion);
            s.waveMotion="missing";
            Assert.IsNotNull(s.Error(player));
        }

        [Test]
        public void InvalidCommandsAndTimeNeverPoisonTheNextPose()
        {
            var s=new StageStyle();
            var d=new StageDirector(new MotionPlayer(null,false));
            Assert.AreEqual(0,d.Play(s,(StageCue)55));
            Assert.AreEqual(0,d.Play(s,StageCue.Focus,16));
            Assert.AreEqual(0,d.Play(s,StageCue.Focus,-1));
            Assert.AreEqual(0,d.Play(s,StageCue.Focus,seconds:float.NaN));
            Assert.AreEqual(0,d.Play(s,StageCue.Push,delay:-.03f));
            Assert.AreEqual(0,d.Play(s,StageCue.Push,strength:float.PositiveInfinity));
            Assert.AreEqual(0,d.Play(s,StageCue.Wave,seconds:3));
            Assert.Greater(d.Play(s,StageCue.Push),0);
            Assert.AreEqual(0,d.Tick(float.PositiveInfinity).ZoomDelta);
            Assert.AreEqual(0,d.Tick(float.NaN).ZoomDelta);
            Assert.Greater(d.Tick(.16f).ZoomDelta,0);
            s.wavePixels=-1;
            Assert.IsNotNull(s.Error());
            Assert.AreEqual(6,s.DirectionAmount(StageCue.Wave));
        }
    }
}
