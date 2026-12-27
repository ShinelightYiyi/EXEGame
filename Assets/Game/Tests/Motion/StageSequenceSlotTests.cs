using NUnit.Framework;
using UnityEngine;

namespace Neon.MotionLab.Tests
{
    public sealed class StageSequenceSlotTests
    {
        static StageSequence Take(float seconds)=>new StageSequence
        {
            bpm=60,
            steps=new(){new StageStep{key="rails",motion=MotionIds.Point,beats=seconds}}
        };

        [Test]
        public void OnlyExpeditionSlotsAreEnabledAndTheyHaveSeparateSwitches()
        {
            foreach(var style in StageStyle.Defaults())
            {
                bool expedition=(int)style.scene<4;
                Assert.AreEqual(expedition,style.AllowsSequence(false));
                Assert.AreEqual(expedition,style.AllowsSequence(true));
                style.skipEntrySequence=true;
                Assert.IsFalse(style.AllowsSequence(false));
                Assert.AreEqual(expedition,style.AllowsSequence(true));
                style.skipEntrySequence=false;style.skipVictorySequence=true;
                Assert.AreEqual(expedition,style.AllowsSequence(false));
                Assert.IsFalse(style.AllowsSequence(true));
                style.skipVictorySequence=false;style.skipAutoDirection=true;
                Assert.IsFalse(style.AllowsSequence(false));
                Assert.IsFalse(style.AllowsSequence(true));
            }
        }

        [Test]
        public void BudgetIncludesStartOffsetsAndUsesTheLatestParallelEnd()
        {
            var style=new StageStyle();
            var clips=new MotionPlayer(null,true);
            var take=Take(.41f);
            take.steps.Add(new StageStep{key="wave",action=StageAction.Wave,at=.18f,beats=.24f});
            Assert.IsNull(style.SequenceError(take,false,clips,out float length));
            Assert.AreEqual(.42f,length,.00001f);
            take.steps[1].at=.19f;
            Assert.IsNotNull(style.SequenceError(take,false,clips,out _));
            Assert.IsNull(style.SequenceError(take,true,clips,out _));
            Assert.IsNull(style.SequenceError(Take(.72f),true,clips,out _));
            Assert.IsNotNull(style.SequenceError(Take(.73f),true,clips,out _));
            Assert.IsNotNull(style.SequenceError(null,true,clips,out _));
        }

        [Test]
        public void AShorterOpeningAlwaysWinsEvenWithAValidCustomClip()
        {
            var style=new StageStyle();
            var available=new MotionPlayer(null,true);
            style.Find(MotionIds.Opening).id=MotionIds.Point;
            Assert.AreEqual(available.Duration(MotionIds.Point),style.SequenceLimit(false,available));
            Assert.IsNotNull(style.SequenceError(Take(.3f),false,available,out _));
            Assert.IsNull(style.SequenceError(Take(.15f),false,available,out _));
            Assert.IsNull(style.SequenceError(Take(.3f),true,available,out _));
            available.ReducedMotion=true;
            Assert.IsNull(style.SequenceError(Take(.15f),false,available,out _));
        }

        [Test]
        public void SceneSyncRespectsModeAndTrainingCannotWipeExpeditionSlots()
        {
            var summit=new StageStyle{scene=StageScene.Summit};
            var skyline=new StageStyle{skipEntrySequence=true,skipVictorySequence=true};
            summit.CopyFrom(skyline,true,false);
            Assert.IsFalse(summit.skipEntrySequence);
            summit.CopyFrom(skyline,false,true);
            Assert.IsTrue(summit.skipEntrySequence);
            Assert.IsTrue(summit.skipVictorySequence);
            summit.CopyFrom(new StageStyle{scene=StageScene.Practice});
            Assert.IsTrue(summit.skipVictorySequence);
            summit.CopyFrom(new StageStyle());
            Assert.IsFalse(summit.skipVictorySequence);
            Assert.AreEqual(StageScene.Summit,summit.scene);
        }

        [Test]
        public void BundledAssetsImportAndRespectBothPresentationWindows()
        {
            var player=new MotionPlayer(null,true);
            var style=new StageStyle{scene=StageScene.Summit};
            for(int i=0;i<2;i++)
            {
                bool victory=i==1;
                string path=victory?StageStyle.VictoryResource:StageStyle.BossEntryResource;
                var asset=Resources.Load<StageSequenceAsset>(path);
                Assert.IsTrue(asset!=null,path);
                Assert.IsNull(style.SequenceError(asset.sequence,victory,player,out float length));
                Assert.Greater(length,0);
                var director=new StageDirector(player);
                var score=new StageSequencePlayer(player,director);
                Assert.Greater(score.Play(asset.sequence,style,6,!victory),0);
                for(int t=0;t<100;t++){score.Advance(.01f);director.Tick(.01f);}
                Assert.AreEqual(0,score.MissedDirections);
                Assert.IsFalse(score.Active);
                Assert.AreEqual(0,director.Pose.ZoomDelta);
            }
        }
    }
}
