using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Neon.MotionLab.Tests
{
    public sealed class MotionTests
    {
        static MotionPlayer Defaults() => new MotionPlayer(null,true);

        [Test]
        public void PresetsHaveUniqueNamesFiniteSamplesAndValidTimings()
        {
            var ids=new HashSet<string>();
            var clips=MotionDefaults.Catalog();
            Assert.That(clips.Count,Is.GreaterThanOrEqualTo(17));
            foreach (var c in clips)
            {
                Assert.IsNull(c.Error(),c.id);
                Assert.IsTrue(ids.Add(c.id),c.id);
                for (int i=0;i<=30;i++)
                {
                    var f=MotionSampler.Sample(c,c.Length*i/30,c.parts-1);
                    Assert.That(f.Alpha,Is.InRange(0f,1f));
                    Assert.That(f.Progress,Is.InRange(0f,1f));
                    Assert.That(f.Shake,Is.InRange(0f,6f));
                    Assert.That(f.Zoom,Is.InRange(.1f,4f));
                }
            }
        }

        [Test]
        public void StaggeredCardsShareClockButHaveIndependentLocalTime()
        {
            var p=Defaults();int h=p.Play(MotionIds.Deal);
            p.Tick(.18f);
            Assert.IsTrue(p.Sample(h,0).Done);
            Assert.IsFalse(p.Sample(h,2).Done);
            Assert.IsTrue(p.IsPlaying(h));
            Assert.IsTrue(p.Consume(h,"first"));
            Assert.IsFalse(p.Consume(h,"all"));
            p.Tick(.11f);
            Assert.IsFalse(p.IsPlaying(h));
            Assert.IsTrue(p.Consume(h,"all"));
            Assert.AreEqual(.29f,p.Duration(MotionIds.Deal),.00001f);
        }

        [Test]
        public void DelaysDiscardOnlyTheirShareOfTheFrameAndSpeedScalesTheRest()
        {
            var p=Defaults();
            int a=p.Play(MotionIds.Scene,.2f,1,2), b=p.Play(MotionIds.Scene);
            p.Tick(.15f);
            Assert.IsFalse(p.Marker(a,"cover"));
            Assert.IsTrue(p.Marker(b,"cover"));
            p.Tick(.10f);
            Assert.IsTrue(p.Marker(a,"cover"));
            Assert.AreEqual(1,p.Sample(a).Alpha,.001f);
            Assert.IsFalse(p.Marker(a,"reveal"));
        }

        [Test]
        public void SkipCrossesMarkersWithoutRepeatingOrResurrectingStoppedHandles()
        {
            var p=Defaults(); int h=p.Play(MotionIds.Scene,4);
            p.Skip(h); p.Skip(h);
            Assert.IsTrue(p.Marker(h,"cover"));
            Assert.IsTrue(p.Consume(h,"cover"));
            Assert.IsFalse(p.Consume(h,"cover"));
            Assert.IsTrue(p.Consume(h,"reveal"));
            Assert.AreEqual(0,p.Sample(h).Alpha,.001f);
            p.Stop(h);
            Assert.IsFalse(p.Marker(h,"cover"));
            Assert.IsFalse(p.Valid(h));
            Assert.IsTrue(p.Sample(h).Done);
            Assert.AreEqual(0,p.Play("no.such.clip"));
        }

        [Test]
        public void ReducedMotionKeepsTimingOrderAndTerminalOpacity()
        {
            var p=Defaults();p.ReducedMotion=true;
            int h=p.Play(MotionIds.Critical),other=p.Play(MotionIds.Confirm);
            p.Tick(.035f);
            var f=p.Sample(h);
            Assert.AreEqual(0,f.Shake);Assert.AreEqual(0,f.Glow);Assert.AreEqual(1,f.Zoom);
            Assert.AreEqual(0,p.Sample(other).Y);
            p.Tick(.045f);
            Assert.IsFalse(p.IsPlaying(other));Assert.IsFalse(p.IsPlaying(h));
            Assert.AreEqual(0,p.Sample(other).Alpha,.0001f);
            Assert.IsTrue(p.Consume(other,"badge"));
        }

        [Test]
        public void SequencingIndependentOfListOrderAndHoldsGaps()
        {
            var c=new MotionClip { duration=1 };
            c.tracks.Add(new MotionTrack{channel=Channel.X,start=.7f,duration=.3f,from=7,to=9});
            c.tracks.Add(new MotionTrack{channel=Channel.X,start=.1f,duration=.2f,from=-4,to=7});
            c.tracks.Add(new MotionTrack{channel=Channel.Y,start=0,duration=1,from=10,to=20,easing=Easing.Linear});
            Assert.IsNull(c.Error());
            Assert.AreEqual(-4,MotionSampler.Sample(c,0).X);
            var f=MotionSampler.Sample(c,.5f);
            Assert.AreEqual(7,f.X); Assert.AreEqual(15,f.Y);
            Assert.AreEqual(9,MotionSampler.Sample(c,1).X);
            c.tracks[0].start=.2f;
            Assert.NotNull(c.Error());
        }

        [Test]
        public void CustomCurveUsesAuthoredKeysAndSameMarkerNameHasOneMeaning()
        {
            var c=new MotionClip {duration=1};
            var curve=new AnimationCurve(new Keyframe(0,0),new Keyframe(.5f,.2f),new Keyframe(1,1));
            c.tracks.Add(new MotionTrack{channel=Channel.X,duration=1,from=0,to=100,easing=Easing.Custom,curve=curve});
            Assert.AreEqual(20,MotionSampler.Sample(c,.5f).X,.001f);
            c.markers.Add(new MotionMarker{id="test",time=.5f});
            c.markers.Add(new MotionMarker{id="test",time=.7f});
            Assert.NotNull(c.Error());
        }

        [Test]
        public void ActivePlayheadsAreNotEvictedByBurst()
        {
            var p=Defaults(); int first=p.Play(MotionIds.Opening);
            for (int i=1;i<128;i++) Assert.AreNotEqual(0,p.Play(MotionIds.Opening));
            Assert.AreEqual(0,p.Play(MotionIds.Opening));
            p.Tick(float.NaN);p.Tick(-1);
            Assert.IsTrue(p.IsPlaying(first));
            p.SkipAll();
            Assert.AreNotEqual(0,p.Play(MotionIds.Opening));
            Assert.IsFalse(p.Valid(first));p.Clear();
            Assert.IsFalse(p.IsPlaying(first));
        }
    }
}
